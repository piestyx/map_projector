using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using Core.Events;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;
using UnityEngine;

namespace mapproj;

/// <summary>One-file, one-command bridge for the bounded Mini-Miner placement only.</summary>
public partial class Main
{
    private const string NativeCommandSchema = "orielle.shapez2.command.1";
    private const string NativeCommandType = "place_mini_miner_v1";
    private const string NativeCommandOrientation = "NoRotate";
    private readonly HashSet<string> DisposedNativeCommandIds = new HashSet<string>(StringComparer.Ordinal);

    private void TryProcessNativePlacementCommand()
    {
        if (string.IsNullOrWhiteSpace(CommandBridgePath)) return;
        string inbox = Path.Combine(CommandBridgePath, "inbox");
        string outbox = Path.Combine(CommandBridgePath, "outbox");
        try
        {
            Directory.CreateDirectory(inbox);
            Directory.CreateDirectory(outbox);
            string[] files = Directory.GetFiles(inbox, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length == 0) return;
            ProcessNativePlacementCommand(files[0], outbox);
        }
        catch (Exception ex)
        {
            Logger.Error?.Log($"map_projector command bridge poll failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void ProcessNativePlacementCommand(string path, string outbox)
    {
        NativePlacementCommand command = null;
        NativeCommandResult result = new NativeCommandResult { Disposition = "failed", ReasonCode = "unexpected_failure" };
        try
        {
            command = ReadNativePlacementCommand(path);
            StrictCommandEnvelope.ValidateValues(command);
            result.CommandId = command.CommandId;
            result.CorrelationId = command.CorrelationId;
            string response = Path.Combine(outbox, command.CommandId + ".json");
            if (File.Exists(response) || !DisposedNativeCommandIds.Add(command.CommandId))
            {
                if (File.Exists(response)) return;
                result.Disposition = "duplicate";
                result.ReasonCode = "duplicate_command";
                return;
            }
            ExecuteNativePlacementCommand(command, result, outbox);
        }
        catch (SerializationException)
        {
            result.Disposition = "rejected";
            result.ReasonCode = "malformed_command";
        }
        catch (Exception ex)
        {
            result.Disposition = "failed";
            result.ReasonCode = "unexpected_failure";
            result.ExceptionType = ex.GetType().Name;
            Logger.Error?.Log($"map_projector command bridge failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            result.ProcessedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            if (command != null) result.CommandId = command.CommandId;
            WriteNativePlacementResult(outbox, result);
            try { File.Delete(path); } catch (IOException) { }
        }
    }

    private void ExecuteNativePlacementCommand(NativePlacementCommand command, NativeCommandResult result, string outbox)
    {
        result.ReceivedAtUtc = command.IssuedAt;
        if (command.SchemaVersion != NativeCommandSchema || command.CommandType != NativeCommandType ||
            command.Orientation != NativeCommandOrientation || string.IsNullOrWhiteSpace(command.AuthorityDecisionId) ||
            string.IsNullOrWhiteSpace(command.AuthorityPolicyVersion))
        { Reject(result, "malformed_command"); return; }
        if (!DateTime.TryParse(command.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        { result.Disposition = "expired"; result.ReasonCode = "expired_command"; return; }

        SemanticPlacementValidationContext context = CreateSemanticPlacementValidationContext();
        RuntimeStatus runtime = context.Runtime;
        LearningSurfaceStatus learning = context.LearningSurface;
        if (!runtime.GameplaySessionDetected) { Reject(result, "session_unavailable"); return; }
        if (!string.Equals(runtime.GameplaySessionSignal, command.SessionIdentity, StringComparison.Ordinal)) { Reject(result, "session_mismatch"); return; }
        string currentRevision;
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(File.ReadAllBytes(ExportPath));
            StringBuilder revision = new StringBuilder(digest.Length * 2);
            for (int i = 0; i < digest.Length; i++) revision.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
            currentRevision = revision.ToString();
        }
        if (!string.Equals(currentRevision, command.ExpectedStateRevision, StringComparison.Ordinal)) { Reject(result, "revision_mismatch"); return; }
        if (!string.Equals(learning?.Tutorial?.StepId, ExpectedMiniMinerTutorialStep, StringComparison.Ordinal)) { Reject(result, "tutorial_mismatch"); return; }

        List<PlacementDiagnosticCell> highlighted = BuildMiniMinerDiagnosticCells(learning);
        highlighted.Sort(CompareSemanticTargets);
        PlacementDiagnosticCell target = highlighted.Find(item => item.X == command.X && item.Y == command.Y && item.Z == command.Z);
        if (target == null) { Reject(result, "target_not_highlighted"); return; }
        LearningToolItem tool = FindMiniMinerTool(learning);
        object initiatorObject = TryResolvePlacementInitiator(TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()), ExpectedMiniMinerPlacementInitiator);
        if (!(initiatorObject is IPlacementInitiator initiator) || tool == null || !initiator.CanStartPlacement() || initiator.IsPlacing)
        { Reject(result, "initiator_unavailable"); return; }
        object placerObject = TryGetFieldValueRecursive(initiatorObject, "Placer") ?? TryGetPropertyValue(initiatorObject, "Placer");
        object runnerObject = TryGetFieldValueRecursive(initiatorObject, "PlacementRunner") ?? TryGetPropertyValue(initiatorObject, "PlacementRunner");
        if (!(placerObject is IEntityPlacer placer) || !(runnerObject is IEntityPlacementRunner runner) || !IsExpectedModularOverlappingPlacer(placer))
        { Reject(result, "candidate_mismatch"); return; }
        if (!TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool active) || active) { Reject(result, "runner_busy"); return; }
        if (!TryResolveExpectedExtractorDefinitionGroup(placer, out IBuildingDefinitionGroup group, out _)) { Reject(result, "initiator_unavailable"); return; }

        IPlacementData data = null;
        bool started = false;
        try
        {
            runner.StartPlacement(placer, false, GridRotation.NoRotate); started = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer current, out data) || !ReferenceEquals(current, placer) || !(data is OverlappingPlacementData))
            { Reject(result, "candidate_mismatch"); return; }
            object input = ExtractPlacementInput(placer.PlacementInput);
            if (!IsExpectedExtractorPlacementInput(input)) { Reject(result, "candidate_mismatch"); return; }
            GlobalTileCoordinate coordinate = new GlobalTileCoordinate(command.X, command.Y, checked((short)command.Z));
            PopulateSemanticPlacementInput(input, coordinate);
            object errorsObject = TryGetFieldValueRecursive(runnerObject, "PlacementErrors");
            object mapObject = TryGetFieldValueRecursive(runnerObject, "Map") ?? TryGetCurrentMapHandle();
            if (!(errorsObject is IPlacementErrors errors) || !(mapObject is IMapModel map)) { Reject(result, "candidate_mismatch"); return; }
            data.Clear(); errors.ClearFlaggedErrors();
            InvokeNativeProcessorCollection(placer, data, errors, map, map.Layout.ToModel());
            List<BuildingPlacement> buildings = new List<BuildingPlacement>(); List<IslandPlacement> islands = new List<IslandPlacement>(); data.GetAllBuildings(buildings); data.GetAllIslands(islands);
            SemanticPlacementValidationDiagnostic semantic = CreateSemanticDiagnostic(
                runtime,
                learning,
                context.BeforeBuildings,
                highlighted);
            semantic.SelectedTarget = target;
            semantic.PlacementInitiatorId = ExpectedMiniMinerPlacementInitiator;
            semantic.InitiatorType = initiatorObject.GetType().FullName;
            semantic.PlacementInitiatorId = ExpectedMiniMinerPlacementInitiator;
            semantic.PlacerType = placer.GetType().FullName;
            semantic.PlacementDataType = data.GetType().FullName;
            semantic.PlacementInputType = input.GetType().FullName;
            InspectSemanticPlacementResult(semantic, data, errors, group, tool, (List<string>)semantic.RejectionReasons);
            if (semantic.RejectionReasons.Count != 0)
            {
                result.Disposition = "rejected";
                result.ReasonCode = MapSemanticRejection(semantic.RejectionReasons[0]);
                result.Diagnostic = SemanticDiagnosticSummary(semantic);
                return;
            }
            // This is the runner-owned path: it creates and schedules the native action itself.
            SetBoolPropertyRequired(input, "Confirmed", true);
            System.Reflection.MethodInfo execute = runnerObject.GetType().GetMethod(
                "ExecutePlacementAction",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (execute == null) { Reject(result, "scheduling_absent"); return; }
            result.Disposition = "accepted";
            result.ReasonCode = "native_preconditions_passed";
            WriteNativePlacementResult(outbox, result, ".accepted");
            execute.Invoke(runnerObject, null);
            result.Disposition = "executed";
            result.ReasonCode = "native_execution_invoked";
        }
        finally
        {
            // Do not leave placement active after either a rejected or a scheduled command.
            if (started) runner.StopPlacement(placer);
            result.CleanupCompleted = !TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool hasActive) || !hasActive;
        }
    }

    private static void Reject(NativeCommandResult result, string reason) { result.Disposition = "rejected"; result.ReasonCode = reason; }

    private static string MapSemanticRejection(string reason)
    {
        switch (reason)
        {
            case "expected_exactly_one_building": return "candidate_count_mismatch";
            case "unexpected_island_placement": return "candidate_island_count_mismatch";
            case "candidate_outside_expected_extractor_group": return "candidate_definition_group_mismatch";
            case "candidate_position_mismatch": return "candidate_position_mismatch";
            case "candidate_rotation_mismatch": return "candidate_rotation_mismatch";
            case "candidate_allowability_rejected": return "candidate_not_placeable";
            case "cannot_afford":
            case "blueprint_cost_unaffordable": return "candidate_unaffordable";
            case "chunk_limit_exceeded": return "candidate_chunk_limit_failed";
            case "building_removal_requested": return "candidate_requests_building_removal";
            case "island_removal_requested": return "candidate_requests_island_removal";
            case "processor_errors_raised": return "placement_processor_error";
            default: return "semantic_validation_failed";
        }
    }

    private static string SemanticDiagnosticSummary(SemanticPlacementValidationDiagnostic diagnostic)
    {
        return string.Format(
            CultureInfo.InvariantCulture,
            "building_count={0};island_count={1};definition={2};group_match={3};position={4},{5},{6};rotation={7};allowability={8};will_be_placed={9};can_afford={10};can_afford_blueprint={11};can_fit_chunk={12};building_removals={13};island_removals={14};processor_errors={15}",
            diagnostic.BuildingCount,
            diagnostic.IslandCount,
            diagnostic.CandidateDefinitionId,
            diagnostic.CandidateBelongsToExpectedGroup,
            diagnostic.CandidatePosition?.X,
            diagnostic.CandidatePosition?.Y,
            diagnostic.CandidatePosition?.Z,
            diagnostic.CandidateRotation,
            diagnostic.CandidateAllowability,
            diagnostic.WillBePlaced,
            diagnostic.CanAfford,
            diagnostic.CanAffordBlueprintCost,
            diagnostic.CanFitChunkLimit,
            diagnostic.ExtraBuildingRemovalCount,
            diagnostic.ExtraIslandRemovalCount,
            diagnostic.ProcessorErrors?.Count);
    }

    private static NativePlacementCommand ReadNativePlacementCommand(string path)
    {
        string raw = File.ReadAllText(path, Encoding.UTF8);
        StrictCommandEnvelope.Validate(raw);
        using FileStream stream = File.OpenRead(path);
        DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(NativePlacementCommand));
        return (NativePlacementCommand)serializer.ReadObject(stream);
    }

    private static void WriteNativePlacementResult(string outbox, NativeCommandResult result, string suffix = "")
    {
        if (string.IsNullOrWhiteSpace(result.CommandId)) return;
        string destination = Path.Combine(outbox, result.CommandId + suffix + ".json");
        if (File.Exists(destination)) return;
        string temporary = destination + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            new DataContractJsonSerializer(typeof(NativeCommandResult)).WriteObject(stream, result);
            stream.Flush(true);
        }
        File.Move(temporary, destination);
    }
}

[DataContract]
internal sealed class NativePlacementCommand
{
    [DataMember(Name="command_id", IsRequired=true)] public string CommandId;
    [DataMember(Name="correlation_id", IsRequired=true)] public string CorrelationId;
    [DataMember(Name="schema_version", IsRequired=true)] public string SchemaVersion;
    [DataMember(Name="command_type", IsRequired=true)] public string CommandType;
    [DataMember(Name="issued_at", IsRequired=true)] public string IssuedAt;
    [DataMember(Name="expires_at", IsRequired=true)] public string ExpiresAt;
    [DataMember(Name="session_identity", IsRequired=true)] public string SessionIdentity;
    [DataMember(Name="expected_state_revision", IsRequired=true)] public string ExpectedStateRevision;
    [DataMember(Name="orientation", IsRequired=true)] public string Orientation;
    [DataMember(Name="placement_initiator_id", IsRequired=true)] public string PlacementInitiatorId;
    [DataMember(Name="authority_decision_id", IsRequired=true)] public string AuthorityDecisionId;
    [DataMember(Name="authority_policy_version", IsRequired=true)] public string AuthorityPolicyVersion;
    [DataMember(Name="source_proposal_id", IsRequired=true)] public string SourceProposalId;
    [DataMember(Name="source_action_id", IsRequired=true)] public string SourceActionId;
    [DataMember(Name="coordinate", IsRequired=true)] public NativeCoordinate Coordinate;
    public int X => Coordinate?.X ?? 0;
    public int Y => Coordinate?.Y ?? 0;
    public int Z => Coordinate?.Z ?? 0;
}

[DataContract]
internal sealed class NativeCoordinate
{
    [DataMember(Name="x", IsRequired=true)] public int X;
    [DataMember(Name="y", IsRequired=true)] public int Y;
    [DataMember(Name="z", IsRequired=true)] public int Z;
}

[DataContract]
internal sealed class NativeCommandResult
{
    [DataMember(Name="command_id")] public string CommandId;
    [DataMember(Name="correlation_id")] public string CorrelationId;
    [DataMember(Name="received_at_utc")] public string ReceivedAtUtc;
    [DataMember(Name="processed_at_utc")] public string ProcessedAtUtc;
    [DataMember(Name="disposition")] public string Disposition;
    [DataMember(Name="reason_code")] public string ReasonCode;
    [DataMember(Name="exception_type")] public string ExceptionType;
    [DataMember(Name="cleanup_completed")] public bool CleanupCompleted;
    [DataMember(Name="diagnostic")] public string Diagnostic;
}
