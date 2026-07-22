using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace mapproj;

public partial class Main
{
    private void ProcessNextAction()
    {
        if (string.IsNullOrWhiteSpace(ActionRoot)) return;
        string inbox = Path.Combine(ActionRoot, "inbox");
        string processing = Path.Combine(ActionRoot, "processing");
        string archive = Path.Combine(ActionRoot, "archive");
        string results = Path.Combine(ActionRoot, "results");
        string ledger = Path.Combine(ActionRoot, "ledger");
        try
        {
            Directory.CreateDirectory(inbox);
            Directory.CreateDirectory(processing);
            Directory.CreateDirectory(archive);
            Directory.CreateDirectory(results);
            RecoverInterruptedActions(processing, archive, results, ledger);
            string[] files = Directory.GetFiles(inbox, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length == 0) return;
            string claimed = Path.Combine(processing, Path.GetFileName(files[0]));
            if (File.Exists(claimed)) return;
            File.Move(files[0], claimed);
            ProcessAction(claimed, archive, results, ledger);
        }
        catch (Exception error)
        {
            Logger.Error?.Log(
                "map_projector action poll failed: " + error.GetType().Name + ": " + error.Message);
        }
    }

    private void ProcessAction(
        string path,
        string archiveDirectory,
        string resultDirectory,
        string ledgerDirectory)
    {
        string fallbackId = Path.GetFileNameWithoutExtension(path);
        ActionRequest request = null;
        RequestLedgerEntry ledger = null;
        ActionResult result = new ActionResult
        {
            RequestId = fallbackId,
            Action = "unknown",
            Disposition = "failed",
            Reason = "unexpected_failure"
        };
        try
        {
            request = ActionReader.Read(path);
            ActionRequestValidator.Validate(request);
            if (!string.Equals(request.RequestId, fallbackId, StringComparison.Ordinal))
                throw new FormatException("request identifier does not match filename");
            result.RequestId = request.RequestId;
            result.Action = request.Action;
            string digest = RequestLedger.DigestFile(path);
            ledger = RequestLedger.Load(ledgerDirectory, request.RequestId);
            if (ledger != null)
            {
                result.Disposition = string.Equals(
                    ledger.RequestDigest, digest, StringComparison.Ordinal)
                    ? "duplicate"
                    : "rejected";
                result.Reason = result.Disposition == "duplicate"
                    ? "duplicate_original_" + ledger.Disposition
                    : "request_payload_mismatch";
                return;
            }
            ledger = new RequestLedgerEntry
            {
                RequestId = request.RequestId,
                RequestDigest = digest,
                Action = request.Action,
                State = "claimed"
            };
            RequestLedger.Save(ledgerDirectory, ledger);
            if (!DateTime.TryParse(
                    request.ExpiresAt,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal,
                    out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
            {
                result.Disposition = "expired";
                result.Reason = "request_expired";
                return;
            }
            if (!CreatorControl.IsRunning(LegacyBridgeRoot, out string controlReason))
            {
                result.Disposition = "rejected";
                result.Reason = controlReason;
                return;
            }
            GameSnapshot current = ReadGameSnapshot(ExportTick, DateTime.UtcNow);
            SnapshotJson.AssignRevision(current);
            if (!current.GameAvailable)
            {
                result.Disposition = "rejected";
                result.Reason = "game_unavailable";
                return;
            }
            if (!string.Equals(current.Revision, request.SourceRevision, StringComparison.Ordinal))
            {
                result.Disposition = "rejected";
                result.Reason = "snapshot_revision_changed";
                return;
            }
            switch (request.Action)
            {
                case "place_mini_miner":
                    result = ExecuteMiniMiner(request, current, ledger, ledgerDirectory);
                    break;
                case "place_conveyor_route":
                case "place_conveyor_route_elevated":
                    result = ExecuteConveyorRoute(request, current, ledger, ledgerDirectory);
                    break;
                case "delete_building":
                    result = ExecuteDeleteBuilding(request, ledger, ledgerDirectory);
                    break;
            }
        }
        catch (SerializationException)
        {
            result.Disposition = "rejected";
            result.Reason = "malformed_request";
        }
        catch (FormatException)
        {
            result.Disposition = "rejected";
            result.Reason = "malformed_request";
        }
        catch (Exception error)
        {
            string failure = DescribeNativeActionFailure(error);
            result.Disposition = ledger?.State == "executing" ? "uncertain" : "failed";
            result.Reason = ledger?.State == "executing"
                ? "native_execution_result_unknown: " + failure
                : "native_action_failed: " + failure;
            Logger.Error?.Log("map_projector action failed: " + failure);
        }
        finally
        {
            if (request != null)
            {
                result.RequestId = request.RequestId;
                result.Action = request.Action;
            }
            if (ledger != null)
            {
                ledger.State = "terminal";
                ledger.Disposition = result.Disposition;
                ledger.Reason = result.Reason;
                RequestLedger.Save(ledgerDirectory, ledger);
            }
            WriteActionResult(resultDirectory, result);
            ArchiveAction(path, archiveDirectory);
        }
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

    private static void RecoverInterruptedActions(
        string processingDirectory,
        string archiveDirectory,
        string resultDirectory,
        string ledgerDirectory)
    {
        string[] files = Directory.GetFiles(processingDirectory, "*.json");
        Array.Sort(files, StringComparer.Ordinal);
        for (int index = 0; index < files.Length; index++)
        {
            string requestId = Path.GetFileNameWithoutExtension(files[index]);
            RequestLedgerEntry ledger = RequestLedger.Load(ledgerDirectory, requestId);
            ActionResult result = new ActionResult
            {
                RequestId = requestId,
                Action = ledger?.Action ?? "unknown",
                Disposition = ledger?.State == "executing" ? "uncertain" : "failed",
                Reason = ledger?.State == "executing"
                    ? "interrupted_after_native_execution_started"
                    : "interrupted_before_native_execution"
            };
            if (ledger != null)
            {
                ledger.State = "terminal";
                ledger.Disposition = result.Disposition;
                ledger.Reason = result.Reason;
                RequestLedger.Save(ledgerDirectory, ledger);
            }
            WriteActionResult(resultDirectory, result);
            ArchiveAction(files[index], archiveDirectory);
        }
    }

    private static void MarkExecuting(
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ledger.State = "executing";
        RequestLedger.Save(ledgerDirectory, ledger);
    }

    private static void WriteActionResult(string directory, ActionResult result)
    {
        if (string.IsNullOrWhiteSpace(result.RequestId)) return;
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, result.RequestId + ".json");
        if (File.Exists(path)) return;
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            new DataContractJsonSerializer(typeof(ActionResult)).WriteObject(stream, result);
            stream.Flush(true);
        }
        File.Move(temporary, path);
    }

    private static void ArchiveAction(string path, string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            string destination = Path.Combine(directory, Path.GetFileName(path));
            if (!File.Exists(destination)) File.Move(path, destination);
        }
        catch (IOException) { }
    }
}
