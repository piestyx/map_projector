using mapproj;

internal static class TrainingConformance
{
    private static void Check(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    public static void Run()
    {
        TrainingConfig config = new TrainingConfig {
            SaveId = "disposable", Digest = "config", ObjectiveIdentifier = "level:line:0:cost:0",
            TargetShape = "CuCuCuCu", Required = 10, SegmentTiles = 2,
            Region = new TrainingRegion { MinX = 0, MaxX = 3, MinY = 0, MaxY = 3 }
        };
        TrainingBoundary.ValidateConfig(config);
        TrainingRegion region = config.Region;
        config.Region = new TrainingRegion {
            MinX = int.MinValue, MaxX = int.MaxValue, MinY = int.MinValue, MaxY = int.MaxValue
        };
        try { TrainingBoundary.ValidateConfig(config); throw new Exception("region size overflow"); }
        catch (FormatException) { }
        config.Region = region;
        GameSnapshot snapshot = new GameSnapshot {
            SchemaVersion = "orielle.shapez2.snapshot.2", GameAvailable = true,
            SaveId = "disposable", GameInstanceId = "game-a", EpisodeId = "episode-a",
            TrainingConfigId = "config", SimulationSeconds = 1.5, ExportTick = 1,
            Objective = new ObjectiveSnapshot { Identifier = config.ObjectiveIdentifier,
                TargetShape = config.TargetShape, Current = null, Required = 10, Destination = "Vortex" }
        };
        ActionRequest request = new ActionRequest {
            SchemaVersion = "orielle.shapez2.action.2", RequestId = "action-test", SourceRevision = "r",
            ExpiresAt = "2030-01-01T00:00:00Z", Action = "place_conveyor_route",
            SaveId = "disposable", GameInstanceId = "game-a", EpisodeId = "episode-a", TrainingConfigId = "config",
            Parameters = new ActionParameters {
                Route = new List<Coordinate> { Coordinate.At(0,0,0), Coordinate.At(1,0,0) },
                StartDirection = "East", EndDirection = "North"
            }
        };
        ActionRequestValidator.Validate(request);
        Check(TrainingBoundary.Reject(request, snapshot, config) == null, "in-region primitive rejected");
        request.EpisodeId = "earlier-episode";
        Check(TrainingBoundary.Reject(request, snapshot, config) == "episode_boundary_mismatch", "cross-episode action allowed");
        request.EpisodeId = snapshot.EpisodeId;
        request.Parameters.Route[1].X = 4;
        Check(TrainingBoundary.Reject(request, snapshot, config) == "outside_training_region", "out-of-region action allowed");
        request.Parameters.Route[1].X = 2;
        Check(TrainingBoundary.Reject(request, snapshot, config) == "non_primitive_segment", "long jump allowed");
        config.Region.MaxX = 8;
        request.Parameters.Route = Enumerable.Range(0, 6).Select(x => Coordinate.At(x,0,0)).ToList();
        Check(TrainingBoundary.Reject(request, snapshot, config) == "segment_size_mismatch", "invented gap segment allowed");
        snapshot.IslandTransitions.Add(new IslandTransitionSnapshot { Start=Coordinate.At(0,0,0), End=Coordinate.At(5,0,0) });
        Check(TrainingBoundary.Reject(request, snapshot, config) == null, "factual native notch connection excluded");
        string first = SnapshotJson.AssignRevision(snapshot);
        snapshot.SimulationSeconds = 2.5;
        snapshot.ExportTick++;
        Check(first == SnapshotJson.AssignRevision(snapshot), "clock invalidates factual revision");
        snapshot.EpisodeId = "episode-b";
        Check(first != SnapshotJson.AssignRevision(snapshot), "episode not bound into revision");
        Check(SnapshotJson.Serialise(snapshot).Contains("\"current\":null"), "unknown count became zero");
        string root = Path.Combine(Path.GetTempPath(), "orielle-control-" + Guid.NewGuid().ToString("N"));
        try {
            string path = Path.Combine(root, "creator_control", "current.json");
            SnapshotJson.WriteAtomically(path, "{\"schema_version\":\"orielle.shapez2.creator_control.1\",\"state\":\"running\",\"revision\":1,\"expires_at\":null}");
            Check(CreatorControl.IsRunning(root, out _), "initialise running failed");
            foreach (string state in new[] { "paused", "stopped" }) {
                SnapshotJson.WriteAtomically(path, "{\"schema_version\":\"orielle.shapez2.creator_control.1\",\"state\":\"" + state + "\",\"revision\":2,\"expires_at\":null}");
                Check(!CreatorControl.IsRunning(root, out _), state + " allowed execution");
            }
            SnapshotJson.WriteAtomically(path, "{\"schema_version\":\"orielle.shapez2.creator_control.1\",\"state\":\"running\",\"revision\":3,\"expires_at\":null}");
            Check(CreatorControl.IsRunning(root, out _), "resume failed");
            SnapshotJson.WriteAtomically(path, "{\"state\":\"running\",\"revision\":4,\"expires_at\":\"2030-01-01\"}");
            Check(!CreatorControl.IsRunning(root, out _), "unsupported expiry semantics accepted");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        Console.WriteLine("training: identity, region, primitive, clock, null counts and creator controls passed");
    }
}
