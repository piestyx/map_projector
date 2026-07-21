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
    private const string NativeCommandSchemaV2 = "orielle.shapez2.command.2";
    private const string NativeCommandTypeV2 = "place_mini_miner_v2";
    private const string NativeHalfDestroyerCommandSchema = "orielle.shapez2.half_destroyer_command.1";
    private const string NativeHalfDestroyerCommandType = "place_half_destroyer_v1";
    private const string ExpectedHalfDestroyerTutorialStep = "tutorial.TSHalfDestroyers_1_PlaceHalfDestroyers";
    private const string ExpectedHalfDestroyerAfterRotatorsTutorialStep =
        "tutorial.TSHalfDestroyers_4_PlaceHalfDestroyersAfterRotators";
    private const string ExpectedHalfDestroyerPlacementInitiator = "HalfDestroyerPlacementInitiator";
    private const string NativeRotatorCommandSchema = "orielle.shapez2.rotator_command.1";
    private const string NativeRotatorCommandType = "place_rotator_v1";
    private const string NativeSquareExtractorCommandSchema =
        "orielle.shapez2.square_extractor_command.1";
    private const string NativeSquareExtractorCommandType = "place_square_extractor_v1";
    private const string ExpectedRotatorTutorialStep =
        "tutorial.TSHalfDestroyers_3_PlaceRotatorsAfterHalfDestroyers";
    private const string ExpectedRotatorPlacementInitiator = "RotatorCwPlacementInitiator";
    private readonly HashSet<string> DisposedNativeCommandIds = new HashSet<string>(StringComparer.Ordinal);

    private void TryProcessNativePlacementCommand()
    {
        if (string.IsNullOrWhiteSpace(CommandBridgePath)) return;
        string inbox = Path.Combine(CommandBridgePath, "inbox");
        string outbox = Path.Combine(CommandBridgePath, "outbox");
        string processing = Path.Combine(CommandBridgePath, "processing");
        string archive = Path.Combine(CommandBridgePath, "archive");
        string ledger = Path.Combine(CommandBridgePath, "ledger");
        try
        {
            Directory.CreateDirectory(inbox);
            Directory.CreateDirectory(outbox);
            Directory.CreateDirectory(processing);
            Directory.CreateDirectory(archive);
            RecoverProcessingCommands(processing, archive, outbox, ledger);
            string[] files = Directory.GetFiles(inbox, "*.json");
            Array.Sort(files, StringComparer.Ordinal);
            if (files.Length == 0) return;
            string claimed = Path.Combine(processing, Path.GetFileName(files[0]));
            if (File.Exists(claimed)) return;
            File.Move(files[0], claimed);
            ProcessNativeCommand(claimed, outbox, archive, ledger);
        }
        catch (Exception ex)
        {
            Logger.Error?.Log($"map_projector command bridge poll failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private void ProcessNativeCommand(string path, string outbox, string archive, string ledgerDirectory)
    {
        string commandType = ReadNativeCommandType(path);
        if (string.Equals(commandType, NativeDeletionCommandType, StringComparison.Ordinal))
        {
            ProcessNativeDeletionCommand(path, outbox, archive, ledgerDirectory);
            return;
        }
        if (string.Equals(commandType, NativeGuidedBeltCommandType, StringComparison.Ordinal) ||
            string.Equals(commandType, NativeSquareDeliveryBeltCommandType, StringComparison.Ordinal))
        {
            ProcessNativeGuidedBeltRouteCommand(path, outbox, archive, ledgerDirectory);
            return;
        }
        if (string.Equals(commandType, NativeTutorialInfoCommandType, StringComparison.Ordinal))
        {
            ProcessNativeTutorialInfoCommand(path, outbox, archive, ledgerDirectory);
            return;
        }
        ProcessNativePlacementCommand(path, outbox, archive, ledgerDirectory);
    }

    private void ProcessNativePlacementCommand(string path, string outbox, string archive, string ledgerDirectory)
    {
        NativePlacementCommand command = null;
        CommandLedgerEntry ledger = null;
        NativeCommandResult result = new NativeCommandResult { Disposition = "failed", ReasonCode = "unexpected_failure" };
        try
        {
            command = ReadNativePlacementCommand(path);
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
                    WriteNativePlacementResult(outbox, result, ".mismatch");
                    return;
                }
                result.Disposition = ledger.State == "terminal" ? "duplicate" : "uncertain";
                result.ReasonCode = ledger.State == "terminal"
                    ? "duplicate_original_" + ledger.TerminalDisposition
                    : "execution_state_" + ledger.State;
                WriteNativePlacementResult(outbox, result, ".recovery");
                return;
            }
            ledger = new CommandLedgerEntry
            {
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                SessionIdentity = command.SessionIdentity,
                CommandType = command.CommandType,
                Orientation = command.Orientation,
                CoordinateX = command.X,
                CoordinateY = command.Y,
                CoordinateZ = command.Z,
                CommandDigest = digest,
                State = "claimed"
            };
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            if (!CreatorControlReader.TryRead(CommandBridgePath, out CreatorControlRecord creatorControl, out string controlReason))
            {
                result.Disposition = "rejected";
                result.ReasonCode = controlReason;
                return;
            }
            if (creatorControl.State != "running")
            {
                result.Disposition = "rejected";
                result.ReasonCode = "creator_control_" + creatorControl.State;
                return;
            }
            string response = Path.Combine(outbox, command.CommandId + ".json");
            if (File.Exists(response) || !DisposedNativeCommandIds.Add(command.CommandId))
            {
                if (File.Exists(response)) return;
                result.Disposition = "duplicate";
                result.ReasonCode = "duplicate_command";
                return;
            }
            ExecuteNativePlacementCommand(command, result, outbox, ledger, ledgerDirectory);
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

    private void ExecuteNativePlacementCommand(
        NativePlacementCommand command,
        NativeCommandResult result,
        string outbox,
        CommandLedgerEntry ledger,
        string ledgerDirectory)
    {
        result.ReceivedAtUtc = command.IssuedAt;
        bool halfDestroyer = command.SchemaVersion == NativeHalfDestroyerCommandSchema && command.CommandType == NativeHalfDestroyerCommandType;
        bool rotator = command.SchemaVersion == NativeRotatorCommandSchema && command.CommandType == NativeRotatorCommandType;
        bool squareExtractor = command.SchemaVersion == NativeSquareExtractorCommandSchema &&
                               command.CommandType == NativeSquareExtractorCommandType;
        bool versionOne = command.SchemaVersion == NativeCommandSchema && command.CommandType == NativeCommandType;
        bool versionTwo = command.SchemaVersion == NativeCommandSchemaV2 && command.CommandType == NativeCommandTypeV2;
        if ((!versionOne && !versionTwo && !halfDestroyer && !rotator && !squareExtractor) ||
            !TryParseNativeOrientation(command.Orientation, out GridRotation requestedRotation) ||
            (versionOne && requestedRotation != GridRotation.NoRotate) || string.IsNullOrWhiteSpace(command.AuthorityDecisionId) ||
            string.IsNullOrWhiteSpace(command.AuthorityPolicyVersion))
        { Reject(result, "malformed_command"); return; }
        if (!DateTime.TryParse(command.ExpiresAt, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        { result.Disposition = "expired"; result.ReasonCode = "expired_command"; return; }

        SemanticPlacementValidationContext context = CreateSemanticPlacementValidationContext();
        RuntimeStatus runtime = context.Runtime;
        LearningSurfaceStatus learning = context.LearningSurface;
        if (!runtime.GameplaySessionDetected) { Reject(result, "session_unavailable"); return; }
        if (!CreatorControlReader.TryRead(CommandBridgePath, out CreatorControlRecord creatorControl, out string controlReason))
        { Reject(result, controlReason); return; }
        if (creatorControl.State != "running") { Reject(result, "creator_control_" + creatorControl.State); return; }
        if (string.IsNullOrWhiteSpace(runtime.GameInstanceId)) { Reject(result, "session_unavailable"); return; }
        if (!string.Equals(runtime.GameInstanceId, command.SessionIdentity, StringComparison.Ordinal)) { Reject(result, "session_mismatch"); return; }
        string currentRevision;
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(File.ReadAllBytes(ExportPath));
            StringBuilder revision = new StringBuilder(digest.Length * 2);
            for (int i = 0; i < digest.Length; i++) revision.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
            currentRevision = revision.ToString();
        }
        if (!string.Equals(currentRevision, command.ExpectedStateRevision, StringComparison.Ordinal)) { Reject(result, "revision_mismatch"); return; }
        result.CurrentRevision = currentRevision;
        ledger.GameInstanceId = runtime.GameInstanceId;
        string expectedTutorial = ExpectedMiniMinerTutorialStep;
        string expectedInitiator = ExpectedMiniMinerPlacementInitiator;
        if (halfDestroyer)
        {
            expectedTutorial = ExpectedHalfDestroyerTutorialStep;
            expectedInitiator = ExpectedHalfDestroyerPlacementInitiator;
        }
        else if (rotator)
        {
            expectedTutorial = ExpectedRotatorTutorialStep;
            expectedInitiator = ExpectedRotatorPlacementInitiator;
        }
        bool tutorialMatches = squareExtractor
            ? IsActiveSquareDeliveryObjective(learning)
            : string.Equals(learning?.Tutorial?.StepId, expectedTutorial, StringComparison.Ordinal) ||
            (halfDestroyer && string.Equals(
                learning?.Tutorial?.StepId,
                ExpectedHalfDestroyerAfterRotatorsTutorialStep,
                StringComparison.Ordinal));
        if (!tutorialMatches) { Reject(result, squareExtractor ? "delivery_objective_mismatch" : "tutorial_mismatch"); return; }

        List<PlacementDiagnosticCell> highlighted = squareExtractor
            ? BuildSquareExtractionDiagnosticCells(learning, command, requestedRotation)
            : BuildPlacementDiagnosticCellsForInitiator(learning, expectedInitiator);
        highlighted.Sort(CompareSemanticTargets);
        PlacementDiagnosticCell target = highlighted.Find(item => item.X == command.X && item.Y == command.Y && item.Z == command.Z);
        if (target == null) { Reject(result, squareExtractor ? "square_resource_candidate_mismatch" : "target_not_highlighted"); return; }
        LearningToolItem tool = FindPlacementTool(learning, expectedInitiator);
        object initiatorObject = TryResolvePlacementInitiator(TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()), expectedInitiator);
        if (!(initiatorObject is IPlacementInitiator initiator) || tool == null || !initiator.CanStartPlacement() || initiator.IsPlacing)
        { Reject(result, "initiator_unavailable"); return; }
        object placerObject = TryGetFieldValueRecursive(initiatorObject, "Placer") ?? TryGetPropertyValue(initiatorObject, "Placer");
        object runnerObject = TryGetFieldValueRecursive(initiatorObject, "PlacementRunner") ?? TryGetPropertyValue(initiatorObject, "PlacementRunner");
        if (!(placerObject is IEntityPlacer placer) || !(runnerObject is IEntityPlacementRunner runner))
        { Reject(result, "placer_or_runner_unavailable"); result.Diagnostic = "placer=" + TypeName(placerObject) + ";runner=" + TypeName(runnerObject); return; }
        if (!IsExpectedModularOverlappingPlacer(placer))
        { Reject(result, "native_placer_type_mismatch"); result.Diagnostic = "placer=" + TypeName(placer) + ";data=" + TypeName(placer.PlacementDataType); return; }
        if (!TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool active) || active) { Reject(result, "runner_busy"); return; }
        if (!TryResolveExpectedExtractorDefinitionGroup(placer, out IBuildingDefinitionGroup group, out _)) { Reject(result, "initiator_unavailable"); return; }

        IPlacementData data = null;
        bool started = false;
        try
        {
            runner.StartPlacement(placer, false, requestedRotation); started = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer current, out data) || !ReferenceEquals(current, placer) || !(data is OverlappingPlacementData))
            { Reject(result, "placement_data_mismatch"); result.Diagnostic = "active=" + TypeName(current) + ";data=" + TypeName(data); return; }
            object input = ExtractPlacementInput(placer.PlacementInput);
            bool expectedInput = rotator
                ? IsExpectedRotatorPlacementInput(input)
                : IsExpectedExtractorPlacementInput(input);
            if (!expectedInput) { Reject(result, "native_input_type_mismatch"); result.Diagnostic = "input=" + TypeName(input); return; }
            GlobalTileCoordinate coordinate = new GlobalTileCoordinate(command.X, command.Y, checked((short)command.Z));
            PopulateSemanticPlacementInput(input, coordinate, requestedRotation);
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
            semantic.PlacementInitiatorId = expectedInitiator;
            semantic.InitiatorType = initiatorObject.GetType().FullName;
            semantic.PlacementInitiatorId = expectedInitiator;
            semantic.PlacerType = placer.GetType().FullName;
            semantic.PlacementDataType = data.GetType().FullName;
            semantic.PlacementInputType = input.GetType().FullName;
            InspectSemanticPlacementResult(
                semantic,
                data,
                errors,
                group,
                tool,
                (List<string>)semantic.RejectionReasons,
                requestedRotation);
            if (semantic.RejectionReasons.Count != 0)
            {
                result.Disposition = "rejected";
                result.ReasonCode = MapSemanticRejection(semantic.RejectionReasons[0]);
                result.Diagnostic = SemanticDiagnosticSummary(semantic);
                return;
            }
            ledger.State = "validated";
            ledger.ObservationRevision = currentRevision;
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            if (!CreatorControlReader.TryRead(CommandBridgePath, out creatorControl, out controlReason))
            { Reject(result, controlReason); return; }
            if (creatorControl.State != "running") { Reject(result, "creator_control_" + creatorControl.State); return; }
            // This is the runner-owned path: it creates and schedules the native action itself.
            SetBoolPropertyRequired(input, "Confirmed", true);
            System.Reflection.MethodInfo execute = runnerObject.GetType().GetMethod(
                "ExecutePlacementAction",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
            if (execute == null) { Reject(result, "scheduling_absent"); return; }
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
            execute.Invoke(runnerObject, null);
            result.Disposition = "executed";
            result.ReasonCode = "native_execution_invoked";
            ledger.State = "terminal";
            ledger.TerminalDisposition = result.Disposition;
            ledger.TerminalReason = result.ReasonCode;
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
        }
        finally
        {
            // Do not leave placement active after either a rejected or a scheduled command.
            if (started) runner.StopPlacement(placer);
            result.CleanupCompleted = !TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool hasActive) || !hasActive;
        }
    }

    private static void Reject(NativeCommandResult result, string reason) { result.Disposition = "rejected"; result.ReasonCode = reason; }

    private static bool IsActiveSquareDeliveryObjective(LearningSurfaceStatus learning)
    {
        DeliveryObjectiveSurface objective = learning?.DeliveryObjective;
        return objective != null && objective.Available &&
               string.Equals(objective.GoalId, "MS1_ClassicOnboarding", StringComparison.Ordinal) &&
               string.Equals(objective.ShapeCode, "RrRrRrRr", StringComparison.Ordinal) &&
               string.Equals(objective.DestinationId, "Vortex", StringComparison.Ordinal) &&
               objective.Current.HasValue && objective.Required.HasValue &&
               objective.Current.Value < objective.Required.Value;
    }

    private static List<PlacementDiagnosticCell> BuildSquareExtractionDiagnosticCells(
        LearningSurfaceStatus learning,
        NativePlacementCommand command,
        GridRotation requestedRotation)
    {
        List<PlacementDiagnosticCell> cells = new List<PlacementDiagnosticCell>();
        SquareExtractionSurface surface = learning?.SquareExtraction;
        if (surface == null || !surface.Available ||
            !string.Equals(surface.ShapeCode, "RrRrRrRr", StringComparison.Ordinal) ||
            !string.Equals(surface.PlacementInitiatorId, ExpectedMiniMinerPlacementInitiator,
                StringComparison.Ordinal) || surface.Candidates == null)
        {
            return cells;
        }
        for (int i = 0; i < surface.Candidates.Count; i++)
        {
            SquareExtractionCandidate candidate = surface.Candidates[i];
            if (candidate.X != command.X || candidate.Y != command.Y || candidate.Z != command.Z ||
                !string.Equals(candidate.Orientation, requestedRotation.ToString(),
                    StringComparison.Ordinal) || !candidate.ResourceRequirementValid ||
                candidate.TargetOccupied)
            {
                continue;
            }
            cells.Add(new PlacementDiagnosticCell
            {
                TargetKey = ExpectedMiniMinerPlacementInitiator,
                X = candidate.X,
                Y = candidate.Y,
                Z = candidate.Z,
                CoordinateSpace = "global_tile"
            });
        }
        return cells;
    }

    private static bool TryParseNativeOrientation(string value, out GridRotation rotation)
    {
        switch (value)
        {
            case "NoRotate": rotation = GridRotation.NoRotate; return true;
            case "RotateCW": rotation = GridRotation.RotateCW; return true;
            case "Rotate180": rotation = GridRotation.Rotate180; return true;
            case "RotateCCW": rotation = GridRotation.RotateCCW; return true;
            default: rotation = GridRotation.NoRotate; return false;
        }
    }

    private void RecoverProcessingCommands(
        string processing,
        string archive,
        string outbox,
        string ledgerDirectory)
    {
        string[] files = Directory.GetFiles(processing, "*.json");
        Array.Sort(files, StringComparer.Ordinal);
        for (int i = 0; i < files.Length; i++)
        {
            string commandId;
            string correlationId;
            try
            {
                string commandType = ReadNativeCommandType(files[i]);
                if (string.Equals(commandType, NativeDeletionCommandType, StringComparison.Ordinal))
                {
                    NativeDeletionCommand deletion = ReadNativeDeletionCommand(files[i]);
                    commandId = deletion.CommandId;
                    correlationId = deletion.CorrelationId;
                }
                else if (string.Equals(commandType, NativeGuidedBeltCommandType, StringComparison.Ordinal))
                {
                    NativeGuidedBeltRouteCommand route = ReadNativeGuidedBeltRouteCommand(files[i]);
                    commandId = route.CommandId;
                    correlationId = route.CorrelationId;
                }
                else if (string.Equals(commandType, NativeTutorialInfoCommandType, StringComparison.Ordinal))
                {
                    NativeTutorialInfoCommand tutorialInfo = ReadNativeTutorialInfoCommand(files[i]);
                    commandId = tutorialInfo.CommandId;
                    correlationId = tutorialInfo.CorrelationId;
                }
                else
                {
                    NativePlacementCommand placement = ReadNativePlacementCommand(files[i]);
                    commandId = placement.CommandId;
                    correlationId = placement.CorrelationId;
                }
            }
            catch { continue; }
            CommandLedgerEntry ledger = PersistentCommandLedger.Load(ledgerDirectory, commandId);
            NativeCommandResult result = new NativeCommandResult
            {
                CommandId = commandId,
                CorrelationId = correlationId,
                ProcessedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                CleanupCompleted = true
            };
            if (ledger == null)
            {
                result.Disposition = "rejected";
                result.ReasonCode = "orphaned_processing_without_ledger";
            }
            else if (ledger.State == "terminal")
            {
                result.Disposition = "duplicate";
                result.ReasonCode = "duplicate_original_" + ledger.TerminalDisposition;
            }
            else if (ledger.State == "execution_started" || ledger.State == "uncertain")
            {
                ledger.State = "uncertain";
                ledger.TerminalReason = "recovered_after_execution_started";
                PersistentCommandLedger.Save(ledgerDirectory, ledger);
                result.Disposition = "uncertain";
                result.ReasonCode = "execution_started_terminal_unknown";
            }
            else
            {
                ledger.State = "terminal";
                ledger.TerminalDisposition = "rejected";
                ledger.TerminalReason = "interrupted_before_execution";
                PersistentCommandLedger.Save(ledgerDirectory, ledger);
                result.Disposition = "rejected";
                result.ReasonCode = "interrupted_before_execution";
            }
            WriteNativePlacementResult(outbox, result, ".recovery");
            string archived = Path.Combine(archive, Path.GetFileName(files[i]));
            if (!File.Exists(archived)) File.Move(files[i], archived);
        }
    }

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

    private LastOrielleCommandStatus ReadLatestOrielleCommandStatus()
    {
        if (string.IsNullOrWhiteSpace(CommandBridgePath))
        {
            return null;
        }

        CommandLedgerEntry ledger = PersistentCommandLedger.LoadLatest(Path.Combine(CommandBridgePath, "ledger"));
        if (ledger == null ||
            string.IsNullOrWhiteSpace(ledger.CommandId) ||
            string.IsNullOrWhiteSpace(ledger.CorrelationId) ||
            string.IsNullOrWhiteSpace(ledger.CommandType) ||
            string.IsNullOrWhiteSpace(ledger.State) ||
            string.IsNullOrWhiteSpace(ledger.UpdatedAtUtc))
        {
            return null;
        }

        return new LastOrielleCommandStatus
        {
            GameInstanceId = ledger.GameInstanceId,
            CommandId = ledger.CommandId,
            CorrelationId = ledger.CorrelationId,
            CommandType = ledger.CommandType,
            LifecycleState = ledger.State,
            TerminalDisposition = ledger.TerminalDisposition,
            TerminalReason = ledger.TerminalReason,
            ProcessedAtUtc = ledger.UpdatedAtUtc,
            CurrentRevision = ledger.ObservationRevision,
            AcceptedRevision = ledger.AcceptedRevision,
            Orientation = ledger.Orientation,
            Coordinate = new LastOrielleCommandCoordinate
            {
                X = ledger.CoordinateX,
                Y = ledger.CoordinateY,
                Z = ledger.CoordinateZ
            }
        };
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
    [DataMember(Name="current_revision")] public string CurrentRevision;
    [DataMember(Name="accepted_revision")] public string AcceptedRevision;
}
