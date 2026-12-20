using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace mapproj;

public partial class Main
{
    private string InboxDirectory;
    private string ProcessingDirectory;
    private string ArchiveDirectory;
    private string ResultDirectory;
    private string LedgerDirectory;

    private void ProcessNextAction()
    {
        if (string.IsNullOrWhiteSpace(ActionRoot)) return;
        try
        {
            if (InboxDirectory == null)
            {
                ProcessingDirectory = Path.Combine(ActionRoot, "processing");
                ArchiveDirectory = Path.Combine(ActionRoot, "archive");
                ResultDirectory = Path.Combine(ActionRoot, "results");
                LedgerDirectory = Path.Combine(ActionRoot, "ledger");
                Directory.CreateDirectory(ArchiveDirectory);
                Directory.CreateDirectory(ResultDirectory);
                InboxDirectory = Path.Combine(ActionRoot, "inbox");
            }
            // Recover even late interruptions before claiming one new request per tick.
            foreach (string path in PendingFiles(ProcessingDirectory))
            {
                try { ProcessAction(path, interrupted: true); }
                catch (IOException error) { LogPollFailure(error); }
                catch (UnauthorizedAccessException error) { LogPollFailure(error); }
            }
            foreach (string path in PendingFiles(InboxDirectory))
            {
                string claimed = Path.Combine(ProcessingDirectory, Path.GetFileName(path));
                if (File.Exists(claimed)) continue;
                File.Move(path, claimed);
                ProcessAction(claimed, interrupted: false);
                break;
            }
        }
        catch (Exception error)
        {
            LogPollFailure(error);
        }
    }

    private void LogPollFailure(Exception error) =>
        Logger.Error?.Log("map_projector action poll failed: " + error.GetType().Name + ": " + error.Message);

    private static string[] PendingFiles(string directory)
    {
        try
        {
            string[] files = Directory.GetFiles(directory, "*.json");
            if (files.Length > 1) Array.Sort(files, StringComparer.Ordinal);
            return files;
        }
        catch (DirectoryNotFoundException)
        {
            Directory.CreateDirectory(directory);
            return Array.Empty<string>();
        }
    }

    private void ProcessAction(string path, bool interrupted)
    {
        // The filename owns the result path, even for a malformed or mismatched envelope.
        string id = Path.GetFileNameWithoutExtension(path);
        string resultPath = Path.Combine(ResultDirectory, Path.GetFileName(path));
        string archivePath = Path.Combine(ArchiveDirectory, Path.GetFileName(path));
        byte[] bytes = File.ReadAllBytes(path);
        string digest = RequestLedger.Digest(bytes);
        RequestLedgerEntry ledger;
        try { ledger = RequestLedger.Load(LedgerDirectory, id); }
        catch (Exception error) when (error is SerializationException || error is InvalidDataException)
        {
            // Keep the corrupt ledger for inspection and never retry a possible native action.
            LogPollFailure(error);
            WriteActionResult(resultPath, new ActionResult
            {
                RequestId = id, Action = "unknown",
                Disposition = "uncertain", Reason = "invalid_request_ledger"
            });
            ArchiveAction(path, archivePath);
            return;
        }
        bool mismatch = ledger != null && ledger.RequestDigest != digest;
        if (mismatch)
            Logger.Warning?.Log("map_projector rejected request_payload_mismatch for " + id);

        // Never replace a terminal outcome with a duplicate or interruption diagnostic.
        if (ledger?.State == "terminal")
        {
            WriteActionResult(resultPath, ledger.Result ?? new ActionResult
            {
                RequestId = id, Action = ledger.Action,
                Disposition = ledger.Disposition, Reason = ledger.Reason
            });
            ArchiveAction(path, archivePath);
            return;
        }

        ActionRequest request = null;
        bool valid = !mismatch && ActionReader.TryRead(bytes, id, out request);
        ActionResult result = new ActionResult
        {
            RequestId = id, Action = ledger?.Action ?? request?.Action ?? "unknown",
            Disposition = "rejected", Reason = "malformed_request"
        };
        if (ledger == null && (File.Exists(resultPath) || File.Exists(archivePath)))
        {
            // An older installation may have retained only the result or archive.
            result.Disposition = "uncertain";
            result.Reason = "previous_request_outcome_unavailable";
            WriteActionResult(resultPath, result);
            ArchiveAction(path, archivePath);
            return;
        }
        if (ledger != null || interrupted)
        {
            bool executing = ledger?.State == "executing";
            result.Disposition = executing ? "uncertain" : "failed";
            result.Reason = executing
                ? "interrupted_after_native_execution_started"
                : "interrupted_before_native_execution";
        }
        else if (valid)
        {
            ledger = new RequestLedgerEntry
            {
                RequestId = id, RequestDigest = digest, Action = request.Action, State = "claimed"
            };
            RequestLedger.Save(LedgerDirectory, ledger);
            try
            {
                result = ExecuteAction(request, ledger, result);
            }
            catch (Exception error)
            {
                string failure = DescribeNativeActionFailure(error);
                result.Disposition = ledger.State == "executing" ? "uncertain" : "failed";
                result.Reason = ledger.State == "executing"
                    ? "native_execution_result_unknown: " + failure
                    : "native_action_failed: " + failure;
                Logger.Error?.Log("map_projector action failed: " + failure);
            }
        }

        result.GameInstanceId = request?.GameInstanceId;
        result.EpisodeId = request?.EpisodeId;
        ledger ??= new RequestLedgerEntry
        {
            RequestId = id, RequestDigest = digest, Action = result.Action
        };
        ledger.State = "terminal";
        ledger.Disposition = result.Disposition;
        ledger.Reason = result.Reason;
        ledger.Result = result;
        RequestLedger.Save(LedgerDirectory, ledger);
        WriteActionResult(resultPath, result);
        ArchiveAction(path, archivePath);
    }

    // Snapshotting and native placement validation can outlast a request.
    // Check the same conditions on receipt and again before committing the move.
    private bool CanExecute(ActionRequest request, ActionResult result)
    {
        if (!DateTime.TryParse(
                request.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal,
                out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        {
            result.Disposition = "expired";
            result.Reason = "request_expired";
            return false;
        }
        if (!CreatorControl.IsRunning(LegacyBridgeRoot, out string controlReason))
        {
            result.Disposition = "rejected";
            result.Reason = controlReason;
            return false;
        }
        return true;
    }

    private ActionResult ExecuteAction(ActionRequest request, RequestLedgerEntry ledger, ActionResult result)
    {
        if (!CanExecute(request, result)) return result;
        GameSnapshot current = ReadGameSnapshot(ExportTick, DateTime.UtcNow);
        SnapshotJson.AssignRevision(current);
        if (!current.GameAvailable)
        {
            result.Disposition = "rejected";
            result.Reason = "game_unavailable";
            return result;
        }
        if (!string.Equals(current.Revision, request.SourceRevision, StringComparison.Ordinal))
        {
            result.Disposition = "rejected";
            result.Reason = "snapshot_revision_changed";
            return result;
        }
        string configPath = Path.Combine(InterfaceRoot, "training.json");
        if (File.Exists(configPath))
        {
            string reject = TrainingBoundary.Reject(request, current, TrainingBoundary.ReadConfig(configPath));
            if (reject != null) { result.Disposition = "rejected"; result.Reason = reject; return result; }
        }
        else if (request.SchemaVersion == "orielle.shapez2.action.2")
        {
            result.Disposition = "rejected"; result.Reason = "training_config_missing"; return result;
        }
        switch (request.Action)
        {
            case "place_mini_miner":
                return ExecuteMiniMiner(request, current, ledger, LedgerDirectory);
            case "place_half_destroyer":
                return ExecuteHalfDestroyer(request, current, ledger, LedgerDirectory);
            case "place_conveyor_route":
            case "place_conveyor_route_elevated":
                return ExecuteConveyorRoute(request, current, ledger, LedgerDirectory);
            case "delete_building":
                return ExecuteDeleteBuilding(request, ledger, LedgerDirectory);
        }
        throw new InvalidOperationException("unsupported action");
    }

    private static string DescribeNativeActionFailure(Exception error)
    {
        Exception concrete = error;
        while (concrete is System.Reflection.TargetInvocationException invocation &&
               invocation.InnerException != null)
            concrete = invocation.InnerException;
        string type = concrete.GetType().Name;
        string declaringType = concrete.TargetSite?.DeclaringType?.Name;
        string method = concrete.TargetSite?.Name;
        string location = string.IsNullOrWhiteSpace(declaringType) || string.IsNullOrWhiteSpace(method)
            ? "native boundary"
            : declaringType + "." + method;
        string message = (concrete.Message ?? "native call failed")
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();
        if (message.Length > 180) message = message.Substring(0, 180);
        return type + " at " + location + ": " + message;
    }

    private static void MarkExecuting(
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ledger.State = "executing";
        RequestLedger.Save(ledgerDirectory, ledger);
    }

    private static void WriteActionResult(string path, ActionResult result)
    {
        if (File.Exists(path)) return;
        AtomicFile.Write(path, stream =>
            new DataContractJsonSerializer(typeof(ActionResult)).WriteObject(stream, result),
            durable: true, replace: false);
    }

    private void ArchiveAction(string path, string destination)
    {
        Directory.CreateDirectory(ArchiveDirectory);
        if (File.Exists(destination))
            destination = Path.Combine(ArchiveDirectory,
                Path.GetFileNameWithoutExtension(path) + "." + Guid.NewGuid().ToString("N") + ".json");
        File.Move(path, destination);
    }
}
