using System.Security.Cryptography;
using System.Text;
using mapproj;

internal static class FileConformance
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    public static void Run(string mode)
    {
        string root = Path.Combine(Path.GetTempPath(), "map projector " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            if (mode == "publication") Publication(root);
            else Requests(root);
            Console.WriteLine(mode + ": passed");
        }
        finally { Directory.Delete(root, true); }
    }

    private static void Publication(string root)
    {
        string path = Path.Combine(root, "state.json");
        var snapshot = new GameSnapshot { GameAvailable = true, GameInstanceId = "factory" };
        for (int i = 0; i < 256; i++)
            snapshot.Tiles.Add(new TileSnapshot { Coordinate = Coordinate.At(i, 2, 0) });

        // Compute the old revision from the original UTF-8 JSON representation.
        snapshot.Revision = snapshot.ExportedAt = "";
        using var sha = SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(SnapshotJson.Serialise(snapshot)));
        snapshot.ExportedAt = "2026-01-01T00:00:00Z";
        snapshot.SimulationSeconds = 5;
        snapshot.ExportTick = 7;
        Check(SnapshotJson.AssignRevision(snapshot) ==
            "shapez2:" + BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant(), "revision changed");
        string first = SnapshotJson.Serialise(snapshot);
        SnapshotJson.WriteAtomically(path, snapshot);
        Check(File.ReadAllText(path) == first, "initial publication");
        snapshot.Tiles[0].IslandId = "island";
        string previous = snapshot.Revision;
        Check(SnapshotJson.AssignRevision(snapshot) != previous, "changed facts ignored");
        string second = SnapshotJson.Serialise(snapshot);

        using var stop = new CancellationTokenSource();
        using var ready = new ManualResetEventSlim();
        int reads = 0;
        Task reader = Task.Run(() =>
        {
            do
            {
                string contents = File.ReadAllText(path);
                Check(contents == first || contents == second, "torn snapshot");
                reads++;
                ready.Set();
                // Avoid starving the writer with a tight allocating loop on Mono.
                Thread.Sleep(1);
            } while (!stop.IsCancellationRequested);
        });
        try
        {
            Check(ready.Wait(TimeSpan.FromSeconds(5)), "reader did not start");
            for (int i = 0; i < 100; i++)
            {
                SnapshotJson.WriteAtomically(path, snapshot);
                SnapshotJson.WriteAtomically(path, first);
            }
        }
        finally { stop.Cancel(); reader.GetAwaiter().GetResult(); }

        Check(reads > 1, "no reads during replacement");

        // Lose the staged file just before replacement on Linux.
        try
        {
            AtomicFile.Write(path, stream => File.Delete(((FileStream)stream).Name));
            throw new Exception("missing staging file was published");
        }
        catch (IOException) { }
        Check(File.ReadAllText(path) == first, "last snapshot lost");
        try
        {
            AtomicFile.Write(path, stream => { stream.WriteByte(1); throw new IOException(); });
            throw new Exception("failed serialisation was published");
        }
        catch (IOException) { }
        Check(File.ReadAllText(path) == first && Directory.GetFiles(root).Length == 1,
            "failed write changed state or left staging files");
    }

    private static void Requests(string root)
    {
        var game = new Main(root);
        game.Poll();
        string actions = Path.Combine(root, "actions");
        string ledger = Path.Combine(actions, "ledger");
        string control = Path.Combine(root, "command_bridge", "creator_control", "current.json");
        string FileIn(string dir, string id) => Path.Combine(actions, dir, id + ".json");
        void SetControl(string state) => SnapshotJson.WriteAtomically(control,
            "{\"schema_version\":\"orielle.shapez2.creator_control.1\",\"revision\":1,\"state\":\"" + state + "\"}");
        ActionResult Result(string id) => TrainingBoundary.Read<ActionResult>(FileIn("results", id));
        string revision = SnapshotJson.AssignRevision(game.Current);
        string Send(string id, string dir = "inbox", string source = null, string expiry = null, string bodyId = null)
        {
            string path = FileIn(dir, id);
            var request = new ActionRequest
            {
                SchemaVersion = "orielle.shapez2.action.1", Action = "place_mini_miner",
                SourceRevision = source ?? revision, RequestId = bodyId ?? id,
                ExpiresAt = expiry ?? DateTime.UtcNow.AddHours(1).ToString("o"),
                Parameters = new ActionParameters { Coordinate = Coordinate.At(2, 3, 0), Orientation = "NoRotate" }
            };
            AtomicFile.Write(path, stream => SnapshotJson.Serializer(typeof(ActionRequest)).WriteObject(stream, request));
            return path;
        }

        Send("action-missing");
        game.Poll();
        Check(Result("action-missing").Reason == "creator_control_missing", "missing control");
        SetControl("paused");
        Send("action-paused");
        game.Poll();
        Check(Result("action-paused").Reason == "creator_control_paused", "paused control");
        SetControl("running");
        string running = File.ReadAllText(control);
        File.WriteAllText(control, running.TrimEnd('}'));
        Send("action-incomplete-control");
        game.Poll();
        Check(Result("action-incomplete-control").Reason == "creator_control_invalid",
            "incomplete control authorised a request");
        File.WriteAllText(control, " \n" + running.TrimEnd('}') + ",\"note\":\"\\\" } {\"}\n");
        Check(CreatorControl.IsRunning(Path.Combine(root, "command_bridge"), out _), "quoted braces in control");

        void Reject(string id, Func<string, string> damage)
        {
            string path = Send(id);
            File.WriteAllText(path, damage(File.ReadAllText(path)));
            game.Poll();
            Check(Result(id).Reason == "malformed_request", "accepted " + id);
        }
        Reject("action-truncated", text => text.Substring(0, text.Length - 1));
        Reject("action-extra", text => text + "{}");
        Reject("action-no-x", text => text.Replace("\"x\":2,", ""));
        Reject("action-no-y", text => text.Replace("\"y\":3,", ""));
        Reject("action-no-z", text => text.Replace(",\"z\":0", ""));
        game.BeforeExecution = request => request.ExpiresAt = "2000-01-01T00:00:00Z";
        Send("action-expired-during-validation");
        game.Poll();
        Check(Result("action-expired-during-validation").Disposition == "expired", "late expiry");
        game.BeforeExecution = _ => SetControl("paused");
        Send("action-paused-during-validation");
        game.Poll();
        Check(Result("action-paused-during-validation").Reason == "creator_control_paused", "late pause");
        game.BeforeExecution = null;
        SetControl("running");
        Send("action-old", expiry: "2000-01-01T00:00:00Z");
        Send("action-stale", source: "different");
        game.Poll();
        Check(Result("action-old").Disposition == "expired" && !File.Exists(FileIn("results", "action-stale")),
            "expiry, ordering or per-tick limit");
        game.Poll();
        Check(Result("action-stale").Reason == "snapshot_revision_changed", "stale snapshot");
        Send("action-mismatch", bodyId: "action-unrelated");
        game.Poll();
        Check(Result("action-mismatch").Reason == "malformed_request" &&
            !File.Exists(FileIn("results", "action-unrelated")), "untrusted result name");
        var malformed = new ActionRequest
        {
            SchemaVersion = "orielle.shapez2.action.2", RequestId = "action-invalid", SourceRevision = revision,
            Action = "place_conveyor_route_elevated", ExpiresAt = DateTime.UtcNow.AddHours(1).ToString("o"),
            GameInstanceId = "game", EpisodeId = "current", SaveId = "save", TrainingConfigId = "config",
            Parameters = new ActionParameters
            {
                StartDirection = "East", EndDirection = "East",
                Route = new List<Coordinate> { Coordinate.At(0, 0, 0), null },
                RouteControls = new List<RouteControlAction> {
                    new RouteControlAction { Coordinate = Coordinate.At(0, 0, 0), Kind = "floor_up", Direction = "East" }
                }
            }
        };
        AtomicFile.Write(FileIn("inbox", malformed.RequestId),
            stream => SnapshotJson.Serializer(typeof(ActionRequest)).WriteObject(stream, malformed));
        game.Poll();
        Check(Result(malformed.RequestId).Reason == "malformed_request" &&
            Result(malformed.RequestId).EpisodeId == "current", "invalid route or lost episode identity");
        Send("action-corrupt", "processing");
        File.WriteAllText(FileIn("ledger", "action-corrupt"), "{");
        game.Poll();
        Check(Result("action-corrupt").Disposition == "uncertain" &&
            File.ReadAllText(FileIn("ledger", "action-corrupt")) == "{", "corrupt ledger reused");
        Send("action-legacy", "archive");
        Send("action-legacy", "processing");
        game.Poll();
        Check(Result("action-legacy").Disposition == "uncertain" &&
            !File.Exists(FileIn("ledger", "action-legacy")), "invented a legacy outcome");
        Check(game.Executions == 0, "rejected command reached native code");

        const string id = "action-good";
        string inbox = Send(id);
        game.Poll();
        string archive = FileIn("archive", id);
        string original = File.ReadAllText(archive);
        string entry = File.ReadAllText(FileIn("ledger", id));
        string outcome = File.ReadAllText(FileIn("results", id));
        Check(Result(id).Disposition == "completed" && game.Executions == 1, "first command");
        File.Copy(archive, inbox);
        game.Poll();
        Send(id, source: "changed");
        game.Poll();
        Check(game.Logger.Messages.Exists(message => message.Contains("request_payload_mismatch")),
            "conflicting digest missed");
        Check(File.ReadAllText(archive) == original && File.ReadAllText(FileIn("ledger", id)) == entry &&
            File.ReadAllText(FileIn("results", id)) == outcome, "duplicate changed original evidence");

        // Interrupt after terminal save and before result publication, with an archive already present.
        File.Delete(FileIn("results", id));
        File.Copy(archive, FileIn("processing", id));
        game.Poll();
        Check(File.ReadAllText(FileIn("results", id)) == outcome &&
            File.ReadAllText(FileIn("ledger", id)) == entry, "lost terminal outcome");
        foreach (string state in new[] { "unrecorded", "claimed", "executing" })
        {
            string name = "action-" + state;
            string path = Send(name, "processing");
            if (state != "unrecorded")
                RequestLedger.Save(ledger, new RequestLedgerEntry
                {
                    RequestId = name, RequestDigest = RequestLedger.Digest(File.ReadAllBytes(path)),
                    State = state, Action = "place_mini_miner"
                });
            game.Poll();
            Check(Result(name).Disposition == (state == "executing" ? "uncertain" : "failed"),
                "wrong recovery for " + state);
            File.Copy(FileIn("archive", name), FileIn("inbox", name));
            game.Poll();
        }
        Check(game.Executions == 1 && Directory.GetFiles(Path.Combine(actions, "processing")).Length == 0,
            "re-execution or stuck archive collision");

        // Block result publication, then recover the complete outcome with a fresh instance.
        const string blocked = "action-blocked";
        Directory.CreateDirectory(FileIn("results", blocked));
        Send(blocked);
        game.Poll();
        Check(game.Executions == 2 && File.Exists(FileIn("processing", blocked)), "lost failed publication");
        Send(blocked);
        Send("action-following");
        game.Poll();
        Check(Result("action-following").Disposition == "completed" && game.Executions == 3,
            "blocked result prevented unrelated work");
        Directory.Delete(FileIn("results", blocked));
        game = new Main(root);
        game.Poll();
        Check(game.Executions == 0 && Result(blocked).AffectedCoordinates.Single().X == 2,
            "failed publication lost original coordinates or ran again");
        game.ThrowAfterStart = true;
        Send("action-throw");
        game.Poll();
        Check(Result("action-throw").Disposition == "uncertain", "native exception incorrectly classified");
    }
}
