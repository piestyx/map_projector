using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace mapproj;

/// <summary>Acknowledge one exact supported non-destructive tutorial information dialog.</summary>
public partial class Main
{
    private const string NativeTutorialInfoCommandType = "acknowledge_tutorial_info_v1";

    private void ProcessNativeTutorialInfoCommand(
        string path,
        string outbox,
        string archive,
        string ledgerDirectory)
    {
        NativeTutorialInfoCommand command = null;
        CommandLedgerEntry ledger = null;
        NativeCommandResult result = new NativeCommandResult
        {
            Disposition = "failed",
            ReasonCode = "unexpected_failure"
        };
        try
        {
            command = ReadNativeTutorialInfoCommand(path);
            StrictCommandEnvelope.ValidateValues(command);
            result.CommandId = command.CommandId;
            result.CorrelationId = command.CorrelationId;
            string digest = PersistentCommandLedger.DigestFile(path);
            ledger = PersistentCommandLedger.Load(ledgerDirectory, command.CommandId);
            if (ledger != null)
            {
                if (!string.Equals(ledger.CommandDigest, digest, StringComparison.Ordinal))
                {
                    result.Disposition = "rejected";
                    result.ReasonCode = "command_payload_mismatch";
                }
                else
                {
                    result.Disposition = ledger.State == "terminal" ? "duplicate" : "uncertain";
                    result.ReasonCode = ledger.State == "terminal"
                        ? "duplicate_original_" + ledger.TerminalDisposition
                        : "execution_state_" + ledger.State;
                }
                return;
            }
            ledger = new CommandLedgerEntry
            {
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                SessionIdentity = command.SessionIdentity,
                CommandType = command.CommandType,
                Orientation = null,
                CoordinateX = 0,
                CoordinateY = 0,
                CoordinateZ = 0,
                CommandDigest = digest,
                State = "claimed"
            };
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            ExecuteNativeTutorialInfoCommand(command, result, outbox, ledger, ledgerDirectory);
        }
        catch (SerializationException)
        {
            result.Disposition = "rejected";
            result.ReasonCode = "malformed_command";
        }
        catch (FormatException)
        {
            result.Disposition = "rejected";
            result.ReasonCode = "malformed_command";
        }
        catch (Exception ex)
        {
            result.Disposition = "failed";
            result.ReasonCode = "unexpected_failure";
            result.ExceptionType = ex.GetType().Name;
            Logger.Error?.Log($"map_projector tutorial info bridge failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            result.CleanupCompleted = true;
            result.ProcessedAtUtc = DateTime.UtcNow.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                CultureInfo.InvariantCulture);
            if (command != null)
            {
                result.CommandId = command.CommandId;
                result.CorrelationId = command.CorrelationId;
            }
            if (ledger != null && ledger.State != "terminal")
            {
                if (ledger.State == "execution_started")
                {
                    ledger.State = "uncertain";
                    ledger.TerminalReason = "terminal_response_missing_after_execution_started";
                }
                else
                {
                    ledger.State = "terminal";
                    ledger.TerminalDisposition = result.Disposition;
                    ledger.TerminalReason = result.ReasonCode;
                }
                PersistentCommandLedger.Save(ledgerDirectory, ledger);
            }
            WriteNativePlacementResult(outbox, result);
            try
            {
                string archived = Path.Combine(archive, Path.GetFileName(path));
                if (!File.Exists(archived)) File.Move(path, archived);
            }
            catch (IOException) { }
        }
    }

    private void ExecuteNativeTutorialInfoCommand(
        NativeTutorialInfoCommand command,
        NativeCommandResult result,
        string outbox,
        CommandLedgerEntry ledger,
        string ledgerDirectory)
    {
        result.ReceivedAtUtc = command.IssuedAt;
        if (!DateTime.TryParse(
                command.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal,
                out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        {
            result.Disposition = "expired";
            result.ReasonCode = "expired_command";
            return;
        }
        RuntimeStatus runtime = ProbeRuntimeStatus();
        LearningSurfaceStatus learning = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        if (!runtime.GameplaySessionDetected) { Reject(result, "session_unavailable"); return; }
        if (string.IsNullOrWhiteSpace(runtime.GameInstanceId) ||
            !string.Equals(runtime.GameInstanceId, command.SessionIdentity, StringComparison.Ordinal))
        { Reject(result, "session_mismatch"); return; }
        if (!CreatorControlReader.TryRead(
                CommandBridgePath,
                out CreatorControlRecord control,
                out string controlReason))
        { Reject(result, controlReason); return; }
        if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
        if (control.Revision != command.CreatorControlRevision)
        { Reject(result, "creator_control_revision_mismatch"); return; }
        string currentRevision = DigestCurrentState();
        result.CurrentRevision = currentRevision;
        if (!string.Equals(currentRevision, command.ExpectedStateRevision, StringComparison.Ordinal))
        { Reject(result, "revision_mismatch"); return; }
        InteractiveTutorialSurface interactive = learning?.InteractiveTutorial;
        if (interactive == null || !interactive.Visible ||
            !string.Equals(interactive.DialogType, command.DialogType, StringComparison.Ordinal) ||
            !string.Equals(interactive.DialogIdentity, command.DialogIdentity, StringComparison.Ordinal) ||
            !string.Equals(interactive.TitleTextKey, command.TitleTextKey, StringComparison.Ordinal) ||
            interactive.ExpectedInteraction != "acknowledge_info")
        { Reject(result, "tutorial_dialog_mismatch"); return; }
        HUDDialogSimpleInfo dialog = FindVisibleSupportedSimpleInfoDialog(
            out string identity,
            out string titleTextKey);
        if (dialog == null || identity != command.DialogIdentity || titleTextKey != command.TitleTextKey)
        { Reject(result, "tutorial_dialog_unavailable"); return; }
        MethodInfo confirm = dialog.GetType().GetMethod(
            "HandleConfirm",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (confirm == null || confirm.GetParameters().Length != 0)
        { Reject(result, "tutorial_acknowledgement_unavailable"); return; }
        ledger.GameInstanceId = runtime.GameInstanceId;
        ledger.ObservationRevision = currentRevision;
        ledger.State = "validated";
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        if (!CreatorControlReader.TryRead(CommandBridgePath, out control, out controlReason))
        { Reject(result, controlReason); return; }
        if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
        if (control.Revision != command.CreatorControlRevision)
        { Reject(result, "creator_control_revision_mismatch"); return; }
        result.Disposition = "accepted";
        result.ReasonCode = "native_preconditions_passed";
        result.AcceptedRevision = currentRevision;
        ledger.State = "accepted";
        ledger.AcceptedDisposition = result.Disposition;
        ledger.AcceptedRevision = currentRevision;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        WriteNativePlacementResult(outbox, result, ".accepted");
        ledger.State = "execution_started";
        ledger.ExecutionAttempted = true;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        confirm.Invoke(dialog, null);
        result.Disposition = "executed";
        result.ReasonCode = "native_dialog_acknowledgement_invoked";
        ledger.State = "terminal";
        ledger.TerminalDisposition = result.Disposition;
        ledger.TerminalReason = result.ReasonCode;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
    }

    private static NativeTutorialInfoCommand ReadNativeTutorialInfoCommand(string path)
    {
        string raw = File.ReadAllText(path);
        StrictCommandEnvelope.ValidateTutorialInfo(raw);
        using FileStream stream = File.OpenRead(path);
        return (NativeTutorialInfoCommand)new DataContractJsonSerializer(
            typeof(NativeTutorialInfoCommand)).ReadObject(stream);
    }
}

[DataContract]
internal sealed class NativeTutorialInfoCommand
{
    [DataMember(Name="command_id", IsRequired=true)] public string CommandId;
    [DataMember(Name="correlation_id", IsRequired=true)] public string CorrelationId;
    [DataMember(Name="schema_version", IsRequired=true)] public string SchemaVersion;
    [DataMember(Name="command_type", IsRequired=true)] public string CommandType;
    [DataMember(Name="issued_at", IsRequired=true)] public string IssuedAt;
    [DataMember(Name="expires_at", IsRequired=true)] public string ExpiresAt;
    [DataMember(Name="session_identity", IsRequired=true)] public string SessionIdentity;
    [DataMember(Name="expected_state_revision", IsRequired=true)] public string ExpectedStateRevision;
    [DataMember(Name="dialog_type", IsRequired=true)] public string DialogType;
    [DataMember(Name="dialog_identity", IsRequired=true)] public string DialogIdentity;
    [DataMember(Name="title_text_key", IsRequired=true)] public string TitleTextKey;
    [DataMember(Name="creator_control_revision", IsRequired=true)] public int CreatorControlRevision;
    [DataMember(Name="authority_decision_id", IsRequired=true)] public string AuthorityDecisionId;
    [DataMember(Name="authority_policy_version", IsRequired=true)] public string AuthorityPolicyVersion;
    [DataMember(Name="source_proposal_id", IsRequired=true)] public string SourceProposalId;
    [DataMember(Name="source_action_id", IsRequired=true)] public string SourceActionId;
}
