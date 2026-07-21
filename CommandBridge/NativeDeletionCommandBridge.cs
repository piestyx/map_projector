using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using Game.Core.Coordinates;
using ShapezShifter.Kit;

namespace mapproj;

/// <summary>Strict bridge path for deleting one observed Mini-Miner through a native player action.</summary>
public partial class Main
{
    private const string NativeDeletionCommandSchema = "orielle.shapez2.delete_command.1";
    private const string NativeDeletionCommandType = "delete_mini_miner_v1";
    private const string ExpectedDeletionTutorialStep = "tutorial.TSExtractorBelts_1_DeleteWrongExtractors";

    private void ProcessNativeDeletionCommand(string path, string outbox, string archive, string ledgerDirectory)
    {
        NativeDeletionCommand command = null;
        CommandLedgerEntry ledger = null;
        NativeCommandResult result = new NativeCommandResult { Disposition = "failed", ReasonCode = "unexpected_failure" };
        try
        {
            command = ReadNativeDeletionCommand(path);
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
                Orientation = command.ExpectedOrientation,
                CoordinateX = command.X,
                CoordinateY = command.Y,
                CoordinateZ = command.Z,
                CommandDigest = digest,
                State = "claimed"
            };
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            ExecuteNativeDeletionCommand(command, result, outbox, ledger, ledgerDirectory);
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
            Logger.Error?.Log($"map_projector deletion bridge failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            result.CleanupCompleted = true;
            result.ProcessedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            if (command != null) result.CommandId = command.CommandId;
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

    private void ExecuteNativeDeletionCommand(
        NativeDeletionCommand command,
        NativeCommandResult result,
        string outbox,
        CommandLedgerEntry ledger,
        string ledgerDirectory)
    {
        result.ReceivedAtUtc = command.IssuedAt;
        if (command.SchemaVersion != NativeDeletionCommandSchema ||
            command.CommandType != NativeDeletionCommandType)
        { Reject(result, "malformed_command"); return; }
        if (!DateTime.TryParse(command.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        { result.Disposition = "expired"; result.ReasonCode = "expired_command"; return; }

        RuntimeStatus runtime = ProbeRuntimeStatus();
        LearningSurfaceStatus learning = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        if (!runtime.GameplaySessionDetected) { Reject(result, "session_unavailable"); return; }
        if (string.IsNullOrWhiteSpace(runtime.GameInstanceId) ||
            !string.Equals(runtime.GameInstanceId, command.SessionIdentity, StringComparison.Ordinal))
        { Reject(result, "session_mismatch"); return; }
        bool squareExtractorRecovery = IsSquareExtractorRecoveryDeletion(learning, command);
        if (!string.Equals(learning?.Tutorial?.StepId, ExpectedDeletionTutorialStep, StringComparison.Ordinal) &&
            !squareExtractorRecovery)
        { Reject(result, "tutorial_mismatch"); return; }
        if (!CreatorControlReader.TryRead(CommandBridgePath, out CreatorControlRecord control, out string controlReason))
        { Reject(result, controlReason); return; }
        if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
        if (control.Revision != command.CreatorControlRevision) { Reject(result, "creator_control_revision_mismatch"); return; }

        string currentRevision = DigestCurrentState();
        result.CurrentRevision = currentRevision;
        if (!string.Equals(currentRevision, command.ExpectedStateRevision, StringComparison.Ordinal))
        { Reject(result, "revision_mismatch"); return; }
        ledger.GameInstanceId = runtime.GameInstanceId;
        ledger.ObservationRevision = currentRevision;

        if (!(TryGetCurrentMapHandle() is IMapModel map)) { Reject(result, "map_unavailable"); return; }
        GlobalTileCoordinate coordinate = new GlobalTileCoordinate(command.X, command.Y, checked((short)command.Z));
        if (!map.TryGetBuilding(coordinate, out BuildingModel building))
        { Reject(result, "deletion_target_absent"); return; }
        string definitionId = TryReadStableId(building.Definition);
        if (!string.Equals(definitionId, command.ExpectedDefinitionId, StringComparison.Ordinal) ||
            !IsSupportedMiniMinerDefinition(definitionId))
        { Reject(result, "deletion_target_mismatch"); return; }
        string orientation = building.Transform.Rotation.ToString();
        if (command.ExpectedOrientation != null &&
            !string.Equals(orientation, command.ExpectedOrientation, StringComparison.Ordinal))
        { Reject(result, "deletion_orientation_mismatch"); return; }

        object initiatorObject = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            ExpectedMiniMinerPlacementInitiator);
        object runnerObject = TryGetFieldValueRecursive(initiatorObject, "PlacementRunner") ??
                              TryGetPropertyValue(initiatorObject, "PlacementRunner");
        object managerObject = TryGetFieldValueRecursive(runnerObject, "PlayerActions") ??
                               TryGetFieldValueRecursive(TryGetPlayerInteractionOrchestrator(), "PlayerActions");
        if (!(managerObject is PlayerActionManager playerActions))
        { Reject(result, "player_action_manager_unavailable"); return; }
        object interactionMode = TryGetFieldValueRecursive(playerActions, "InteractionMode");
        if (!(interactionMode is IInteractionMode mode))
        { Reject(result, "interaction_mode_unavailable"); return; }

        List<DeleteBuildingPayload> deletions = new List<DeleteBuildingPayload>
        {
            new DeleteBuildingPayload(building, false)
        };
        ModifyBuildingsPayload payload = new ModifyBuildingsPayload(deletions);
        ActionModifyBuildings action = new ActionModifyBuildings(map, GameHelper.Core.LocalPlayer, payload, false);
        if (!action.IsPossible(mode)) { Reject(result, "native_deletion_not_allowed"); return; }

        ledger.State = "validated";
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        if (!CreatorControlReader.TryRead(CommandBridgePath, out control, out controlReason))
        { Reject(result, controlReason); return; }
        if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
        if (control.Revision != command.CreatorControlRevision) { Reject(result, "creator_control_revision_mismatch"); return; }

        result.Disposition = "accepted";
        result.ReasonCode = "native_deletion_preconditions_passed";
        result.AcceptedRevision = currentRevision;
        ledger.State = "accepted";
        ledger.AcceptedDisposition = result.Disposition;
        ledger.AcceptedRevision = currentRevision;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        WriteNativePlacementResult(outbox, result, ".accepted");

        ledger.State = "execution_started";
        ledger.ExecutionAttempted = true;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
        if (!playerActions.TryScheduleAction(action))
        { result.Disposition = "failed"; result.ReasonCode = "deletion_scheduling_absent"; return; }
        result.Disposition = "executed";
        result.ReasonCode = "native_deletion_scheduled";
        result.CleanupCompleted = true;
        ledger.State = "terminal";
        ledger.TerminalDisposition = result.Disposition;
        ledger.TerminalReason = result.ReasonCode;
        PersistentCommandLedger.Save(ledgerDirectory, ledger);
    }

    private string DigestCurrentState()
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(File.ReadAllBytes(ExportPath));
        StringBuilder revision = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++)
            revision.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        return revision.ToString();
    }

    private static bool IsSupportedMiniMinerDefinition(string definitionId)
    {
        return string.Equals(definitionId, "ExtractorDefaultVariant", StringComparison.Ordinal) ||
               string.Equals(definitionId, "ExtractorDefaultInternalVariant", StringComparison.Ordinal);
    }

    private static bool IsSquareExtractorRecoveryDeletion(
        LearningSurfaceStatus learning,
        NativeDeletionCommand command)
    {
        SquareExtractionSurface surface = learning?.SquareExtraction;
        if (!IsActiveSquareDeliveryObjective(learning) || surface == null ||
            !surface.Available || !surface.DeliveryRouteAvailable ||
            !surface.DeliveryRouteRequiresExtractorReplacement ||
            surface.DeliveryRouteSourceTarget == null ||
            string.IsNullOrWhiteSpace(surface.DeliveryRouteSourceOrientation) ||
            surface.DeliveryRouteSourceTarget.X != command.X ||
            surface.DeliveryRouteSourceTarget.Y != command.Y ||
            (surface.DeliveryRouteSourceTarget.Z ?? 0) != command.Z ||
            string.Equals(surface.DeliveryRouteSourceOrientation,
                command.ExpectedOrientation, StringComparison.Ordinal) ||
            surface.Candidates == null)
            return false;
        int matches = 0;
        for (int i = 0; i < surface.Candidates.Count; i++)
        {
            SquareExtractionCandidate candidate = surface.Candidates[i];
            if (candidate.X != command.X || candidate.Y != command.Y || candidate.Z != command.Z ||
                !candidate.TargetOccupied ||
                !string.Equals(candidate.ObservedDefinitionId,
                    command.ExpectedDefinitionId, StringComparison.Ordinal) ||
                !string.Equals(candidate.ObservedOrientation,
                    command.ExpectedOrientation, StringComparison.Ordinal) ||
                !string.Equals(candidate.Orientation,
                    command.ExpectedOrientation, StringComparison.Ordinal))
                continue;
            matches++;
        }
        return matches == 1;
    }

    private static string ReadNativeCommandType(string path)
    {
        using FileStream stream = File.OpenRead(path);
        CommandDiscriminator value = (CommandDiscriminator)new DataContractJsonSerializer(typeof(CommandDiscriminator)).ReadObject(stream);
        return value?.CommandType;
    }

    private static NativeDeletionCommand ReadNativeDeletionCommand(string path)
    {
        string raw = File.ReadAllText(path, Encoding.UTF8);
        StrictCommandEnvelope.ValidateDelete(raw);
        using FileStream stream = File.OpenRead(path);
        return (NativeDeletionCommand)new DataContractJsonSerializer(typeof(NativeDeletionCommand)).ReadObject(stream);
    }
}

[DataContract]
internal sealed class CommandDiscriminator
{
    [DataMember(Name="command_type", IsRequired=true)] public string CommandType;
}

[DataContract]
internal sealed class NativeDeletionCommand
{
    [DataMember(Name="command_id", IsRequired=true)] public string CommandId;
    [DataMember(Name="correlation_id", IsRequired=true)] public string CorrelationId;
    [DataMember(Name="schema_version", IsRequired=true)] public string SchemaVersion;
    [DataMember(Name="command_type", IsRequired=true)] public string CommandType;
    [DataMember(Name="issued_at", IsRequired=true)] public string IssuedAt;
    [DataMember(Name="expires_at", IsRequired=true)] public string ExpiresAt;
    [DataMember(Name="session_identity", IsRequired=true)] public string SessionIdentity;
    [DataMember(Name="expected_state_revision", IsRequired=true)] public string ExpectedStateRevision;
    [DataMember(Name="expected_definition_id", IsRequired=true)] public string ExpectedDefinitionId;
    [DataMember(Name="expected_orientation", IsRequired=true)] public string ExpectedOrientation;
    [DataMember(Name="creator_control_revision", IsRequired=true)] public int CreatorControlRevision;
    [DataMember(Name="authority_decision_id", IsRequired=true)] public string AuthorityDecisionId;
    [DataMember(Name="authority_policy_version", IsRequired=true)] public string AuthorityPolicyVersion;
    [DataMember(Name="source_proposal_id", IsRequired=true)] public string SourceProposalId;
    [DataMember(Name="source_action_id", IsRequired=true)] public string SourceActionId;
    [DataMember(Name="coordinate", IsRequired=true)] public NativeCoordinate Coordinate;
    public int X => Coordinate?.X ?? 0;
    public int Y => Coordinate?.Y ?? 0;
    public int Z => Coordinate?.Z ?? 0;
}
