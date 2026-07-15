using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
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

public partial class Main
{
    private const string ExpectedPlacementDataType = "Game.Placement.Data.OverlappingPlacementData";

    private SemanticPlacementValidationContext CreateSemanticPlacementValidationContext()
    {
        RuntimeStatus runtime = ProbeRuntimeStatus();
        LearningSurfaceStatus learning = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        PlacedBuildingsSurface beforeBuildings = runtime.GameplaySessionDetected
            ? ProbePlacedBuildings(runtime, learning)
            : PlacedBuildingsSurface.SkippedNotInGameplay();
        return new SemanticPlacementValidationContext
        {
            Runtime = runtime,
            LearningSurface = learning,
            BeforeBuildings = beforeBuildings
        };
    }

    private void RunSemanticPlacementValidation(SemanticPlacementValidationContext context)
    {
        RuntimeStatus runtime = context.Runtime;
        LearningSurfaceStatus learning = context.LearningSurface;
        PlacedBuildingsSurface beforeBuildings = context.BeforeBuildings;
        List<PlacementDiagnosticCell> highlighted = BuildMiniMinerDiagnosticCells(learning);
        highlighted.Sort(CompareSemanticTargets);

        SemanticPlacementValidationDiagnostic diagnostic = CreateSemanticDiagnostic(
            runtime,
            learning,
            beforeBuildings,
            highlighted);
        List<string> rejectionReasons = (List<string>)diagnostic.RejectionReasons;
        object runnerObject = null;
        IEntityPlacementRunner runner = null;
        IEntityPlacer placer = null;
        IPlacementData placementData = null;
        object placementInput = null;
        bool placementStarted = false;
        bool runnerActionFlagBefore = false;
        object preferredRotationBefore = null;
        bool? flippingPreferenceBefore = null;
        IEvent validExecutionEvent = null;
        IEvent invalidExecutionEvent = null;
        IEvent failedExecutionEvent = null;
        Action validExecutionCallback = () => diagnostic.ValidExecutionEventObserved = true;
        Action invalidExecutionCallback = () => diagnostic.InvalidExecutionEventObserved = true;
        Action failedExecutionCallback = () => diagnostic.FailedExecutionEventObserved = true;

        try
        {
            if (!runtime.GameplaySessionDetected)
            {
                Reject(rejectionReasons, "gameplay_session_unavailable");
                return;
            }

            if (!string.Equals(learning?.Tutorial?.StepId, ExpectedMiniMinerTutorialStep, StringComparison.Ordinal))
            {
                Reject(rejectionReasons, "unexpected_tutorial_step");
                return;
            }

            if (highlighted.Count == 0)
            {
                Reject(rejectionReasons, "highlighted_target_unavailable");
                return;
            }

            if (beforeBuildings?.Count == null)
            {
                Reject(rejectionReasons, "pre_state_building_count_unavailable");
                return;
            }

            diagnostic.SelectedTarget = highlighted[0];
            if (!string.Equals(diagnostic.SelectedTarget.CoordinateSpace, "global_tile", StringComparison.Ordinal))
            {
                Reject(rejectionReasons, "selected_target_not_global_tile");
                return;
            }

            LearningToolItem tool = FindMiniMinerTool(learning);
            if (tool == null ||
                !string.Equals(
                    tool.PlacementInitiatorId,
                    ExpectedMiniMinerPlacementInitiator,
                    StringComparison.Ordinal))
            {
                Reject(rejectionReasons, "extractor_tool_unavailable");
                return;
            }

            object playerInteraction = TryGetPlayerInteractionOrchestrator();
            object registry = TryGetPlacementInitiatorRegistry(playerInteraction);
            object initiatorObject = TryResolvePlacementInitiator(
                registry,
                ExpectedMiniMinerPlacementInitiator);
            diagnostic.PlacementInitiatorId = tool.PlacementInitiatorId;
            diagnostic.InitiatorType = TypeName(initiatorObject);
            if (!(initiatorObject is IPlacementInitiator initiator))
            {
                Reject(rejectionReasons, "extractor_initiator_unresolved");
                return;
            }

            diagnostic.CanStartPlacement = initiator.CanStartPlacement();
            if (diagnostic.CanStartPlacement != true || initiator.IsPlacing)
            {
                Reject(rejectionReasons, initiator.IsPlacing
                    ? "placement_already_active"
                    : "extractor_placement_unavailable");
                return;
            }

            object placerObject = TryGetFieldValueRecursive(initiatorObject, "Placer") ??
                                  TryGetPropertyValue(initiatorObject, "Placer");
            runnerObject = TryGetFieldValueRecursive(initiatorObject, "PlacementRunner") ??
                           TryGetPropertyValue(initiatorObject, "PlacementRunner");
            diagnostic.PlacerType = TypeName(placerObject);
            if (!(placerObject is IEntityPlacer typedPlacer) ||
                !(runnerObject is IEntityPlacementRunner typedRunner))
            {
                Reject(rejectionReasons, "registered_placer_or_runner_unresolved");
                return;
            }

            placer = typedPlacer;
            runner = typedRunner;
            if (!TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool runnerHasActivePlacer) ||
                runnerHasActivePlacer)
            {
                Reject(rejectionReasons, runnerHasActivePlacer
                    ? "another_placement_is_active"
                    : "runner_placement_state_unavailable");
                return;
            }
            if (!IsExpectedModularOverlappingPlacer(placer))
            {
                Reject(rejectionReasons, "unexpected_extractor_placer_type");
                return;
            }

            if (!TryResolveExpectedExtractorDefinitionGroup(
                    placer,
                    out IBuildingDefinitionGroup expectedDefinitionGroup,
                    out string representingDefinitionId))
            {
                Reject(rejectionReasons, "extractor_definition_group_unavailable");
                return;
            }
            diagnostic.ExpectedDefinitionGroupId =
                TryGetPropertyValue(expectedDefinitionGroup, "Id")?.ToString();
            if (string.IsNullOrWhiteSpace(diagnostic.ExpectedDefinitionGroupId))
            {
                Reject(rejectionReasons, "extractor_definition_group_id_unavailable");
                return;
            }
            diagnostic.ExpectedSemanticIdentity = ExpectedMiniMinerPlacementInitiator;
            diagnostic.RepresentingDefinitionId = representingDefinitionId;

            diagnostic.TrackerTypes = CollectConcreteTypes(TryGetPropertyValue(placer, "PlacementTrackers"));
            object processors = TryGetPropertyValue(placer, "PlacementProcessors");
            diagnostic.ProcessorTypes = CollectConcreteTypes(processors);
            if (diagnostic.ProcessorTypes.Count == 0 ||
                !ContainsTypeFragment(diagnostic.ProcessorTypes, "LineEntityProcessor`8"))
            {
                Reject(rejectionReasons, "native_extractor_line_processor_unavailable");
                return;
            }

            object playerActions = TryGetFieldValueRecursive(runnerObject, "PlayerActions");
            object scheduledActions = TryGetFieldValueRecursive(playerActions, "ScheduledActions");
            if (playerActions == null || scheduledActions == null ||
                !(TryGetFieldValueRecursive(runnerObject, "PlacementActionOccuredSinceLastUpdate") is bool))
            {
                Reject(rejectionReasons, "action_mutation_guard_unavailable");
                return;
            }
            diagnostic.PreScheduledActionCount = CountCollection(
                scheduledActions);
            runnerActionFlagBefore = ReadBoolField(
                runnerObject,
                "PlacementActionOccuredSinceLastUpdate");
            preferredRotationBefore = TryGetFieldValueRecursive(runnerObject, "PreferredBuildingRotation");
            flippingPreferenceBefore = ContainsCollectionItem(
                TryGetFieldValueRecursive(runnerObject, "FlippingPreferencePerPlacer"),
                placer);

            validExecutionEvent = TryGetPropertyValue(runnerObject, "OnExecuteValidPlacement") as IEvent;
            invalidExecutionEvent = TryGetPropertyValue(runnerObject, "OnExecuteInvalidPlacement") as IEvent;
            failedExecutionEvent =
                TryGetPropertyValue(runnerObject, "OnPlacementFailsToExecuteDueToUnexpectedErrors") as IEvent ??
                TryGetFieldValueRecursive(
                    runnerObject,
                    "OnPlacementFailsToExecuteDueToUnexpectedErrors") as IEvent;
            if (validExecutionEvent == null || invalidExecutionEvent == null || failedExecutionEvent == null)
            {
                Reject(rejectionReasons, "placement_execution_event_guard_unavailable");
                return;
            }
            validExecutionEvent?.Register(validExecutionCallback);
            invalidExecutionEvent?.Register(invalidExecutionCallback);
            failedExecutionEvent?.Register(failedExecutionCallback);

            runner.StartPlacement(placer, false, GridRotation.NoRotate);
            placementStarted = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer activePlacer, out placementData) ||
                !ReferenceEquals(activePlacer, placer) ||
                placementData == null)
            {
                Reject(rejectionReasons, "pooled_placement_data_unavailable");
                return;
            }

            diagnostic.PlacementDataType = placementData.GetType().FullName;
            if (!string.Equals(
                    diagnostic.PlacementDataType,
                    ExpectedPlacementDataType,
                    StringComparison.Ordinal))
            {
                Reject(rejectionReasons, "unexpected_placement_data_type");
                return;
            }

            placementInput = ExtractPlacementInput(placer.PlacementInput);
            diagnostic.PlacementInputType = TypeName(placementInput);
            if (!IsExpectedExtractorPlacementInput(placementInput))
            {
                Reject(rejectionReasons, "unexpected_placement_input_type");
                return;
            }

            GlobalTileCoordinate coordinate = new GlobalTileCoordinate(
                diagnostic.SelectedTarget.X,
                diagnostic.SelectedTarget.Y,
                checked((short)(diagnostic.SelectedTarget.Z ?? 0)));
            PopulateSemanticPlacementInput(placementInput, coordinate);
            if (ReadBoolProperty(placementInput, "Confirmed") ||
                ReadBoolProperty(placementInput, "Cancelled") ||
                ReadBoolProperty(placementInput, "UseForce") ||
                ReadBoolProperty(placementInput, "IsFlipped"))
            {
                Reject(rejectionReasons, "semantic_input_safety_flags_invalid");
                return;
            }

            object errorsObject = TryGetFieldValueRecursive(runnerObject, "PlacementErrors");
            if (!(errorsObject is IPlacementErrors placementErrors))
            {
                Reject(rejectionReasons, "placement_error_collection_unavailable");
                return;
            }

            object mapObject = TryGetFieldValueRecursive(runnerObject, "Map") ?? TryGetCurrentMapHandle();
            if (!(mapObject is IMapModel map))
            {
                Reject(rejectionReasons, "map_unavailable");
                return;
            }

            placementData.Clear();
            placementErrors.ClearFlaggedErrors();
            IReadOnlyMapLayoutModel layoutModel = map.Layout.ToModel();
            InvokeNativeProcessorCollection(placer, placementData, placementErrors, map, layoutModel);
            InspectSemanticPlacementResult(
                diagnostic,
                placementData,
                placementErrors,
                expectedDefinitionGroup,
                tool,
                rejectionReasons);

            diagnostic.Confirmed = ReadBoolProperty(placementInput, "Confirmed");
            diagnostic.Cancelled = ReadBoolProperty(placementInput, "Cancelled");
            diagnostic.UseForce = ReadBoolProperty(placementInput, "UseForce");
            diagnostic.IsFlipped = ReadBoolProperty(placementInput, "IsFlipped");
            if (diagnostic.Confirmed) Reject(rejectionReasons, "placement_became_confirmed");
            if (diagnostic.Cancelled) Reject(rejectionReasons, "placement_became_cancelled");
        }
        catch (Exception ex)
        {
            diagnostic.ExceptionType = UnwrapInvocationException(ex).GetType().FullName;
            diagnostic.ExceptionMessage = UnwrapInvocationException(ex).Message;
            rejectionReasons.Add("semantic_validation_exception");
            diagnostic.Result = "error";
            Logger.Error?.Log($"map_projector semantic placement validation failed: {ex}");
        }
        finally
        {
            SetBoolPropertyIfPresent(placementInput, "Confirmed", false);
            SetBoolPropertyIfPresent(placementInput, "Cancelled", false);
            SetBoolPropertyIfPresent(placementInput, "UseForce", false);
            try
            {
                if (placementStarted && runner != null && placer != null)
                {
                    runner.StopPlacement(placer);
                }
            }
            catch (Exception cleanupException)
            {
                rejectionReasons.Add("placement_cleanup_failed");
                diagnostic.ExceptionType ??= UnwrapInvocationException(cleanupException).GetType().FullName;
                diagnostic.ExceptionMessage ??= UnwrapInvocationException(cleanupException).Message;
                diagnostic.Result = "error";
            }

            RestoreRunnerPreference(runnerObject, "PreferredBuildingRotation", preferredRotationBefore);
            RestoreCollectionMembership(
                TryGetFieldValueRecursive(runnerObject, "FlippingPreferencePerPlacer"),
                placer,
                flippingPreferenceBefore);
            validExecutionEvent?.TryUnregister(validExecutionCallback);
            invalidExecutionEvent?.TryUnregister(invalidExecutionCallback);
            failedExecutionEvent?.TryUnregister(failedExecutionCallback);

            diagnostic.PlacementStateCleanedUp = runnerObject == null ||
                (TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool hasActivePlacer) &&
                 !hasActivePlacer);
            if (!diagnostic.PlacementStateCleanedUp)
            {
                rejectionReasons.Add("placement_state_remained_active");
            }

            CompleteSemanticMutationGuard(
                diagnostic,
                runtime,
                runnerObject,
                runnerObject == null ? null : TryGetFieldValueRecursive(runnerObject, "PlayerActions"),
                runnerActionFlagBefore);
            if (diagnostic.ValidExecutionEventObserved ||
                diagnostic.InvalidExecutionEventObserved ||
                diagnostic.FailedExecutionEventObserved ||
                diagnostic.RunnerActionFlagObserved ||
                diagnostic.ActionSchedulingObserved ||
                !diagnostic.MapStateEquivalent)
            {
                if (!rejectionReasons.Contains("mutation_guard_triggered"))
                {
                    rejectionReasons.Add("mutation_guard_triggered");
                }
                Logger.Error?.Log("map_projector semantic placement validation mutation guard triggered");
            }

            if (diagnostic.Result != "error")
            {
                diagnostic.Result = rejectionReasons.Count == 0 ? "validated" : "rejected";
            }
            TryAppendSemanticPlacementValidation(diagnostic);
        }
    }

    private SemanticPlacementValidationDiagnostic CreateSemanticDiagnostic(
        RuntimeStatus runtime,
        LearningSurfaceStatus learning,
        PlacedBuildingsSurface beforeBuildings,
        IReadOnlyList<PlacementDiagnosticCell> highlighted)
    {
        return new SemanticPlacementValidationDiagnostic
        {
            SchemaVersion = "semantic_placement_validation.0.1",
            RecordedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            GameVersion = Application.version,
            ModVersion = "0.0.1",
            StateSchemaVersion = "1.6",
            ExportTick = ExportTick,
            ThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId,
            ThreadContext = "ShapezShifter.Flow.GameFlowExtensions.OnTick -> ITickRewirer.Tick",
            SessionIdentity = runtime?.GameplaySessionSignal,
            TutorialStep = learning?.Tutorial?.StepId,
            HighlightedCells = highlighted,
            SelectedTarget = null,
            PlacementInitiatorId = null,
            InitiatorType = null,
            CanStartPlacement = null,
            PlacerType = null,
            PlacementDataType = null,
            PlacementInputType = null,
            TrackerTypes = new List<string>(),
            ProcessorTypes = new List<string>(),
            FixedRotation = GridRotation.NoRotate.ToString(),
            IsFlipped = false,
            UseForce = false,
            Confirmed = false,
            Cancelled = false,
            BuildingCount = null,
            IslandCount = null,
            ExpectedDefinitionGroupId = null,
            ExpectedSemanticIdentity = ExpectedMiniMinerPlacementInitiator,
            RepresentingDefinitionId = null,
            CandidateDefinitionId = null,
            CandidateBelongsToExpectedGroup = null,
            CandidateTitle = null,
            CandidatePosition = null,
            CandidateRotation = null,
            CandidateAllowability = null,
            CandidateAllowabilityValue = null,
            WillBePlaced = null,
            CanAfford = null,
            CanAffordBlueprintCost = null,
            CanFitChunkLimit = null,
            ExtraBuildingRemovalCount = null,
            ExtraIslandRemovalCount = null,
            ProcessorErrors = new List<string>(),
            PreStateHash = ComputeSemanticStateHash(learning, beforeBuildings),
            PostStateHash = null,
            PrePlacedBuildingCount = beforeBuildings?.Count,
            PostPlacedBuildingCount = null,
            PreScheduledActionCount = 0,
            PostScheduledActionCount = 0,
            ValidExecutionEventObserved = false,
            InvalidExecutionEventObserved = false,
            FailedExecutionEventObserved = false,
            RunnerActionFlagObserved = false,
            ActionSchedulingObserved = false,
            MapStateEquivalent = false,
            PlacementStateCleanedUp = false,
            Result = "rejected",
            RejectionReasons = new List<string>(),
            ExceptionType = null,
            ExceptionMessage = null
        };
    }

    private static int CompareSemanticTargets(PlacementDiagnosticCell left, PlacementDiagnosticCell right)
    {
        int z = (left?.Z ?? 0).CompareTo(right?.Z ?? 0);
        if (z != 0) return z;
        int y = (left?.Y ?? 0).CompareTo(right?.Y ?? 0);
        return y != 0 ? y : (left?.X ?? 0).CompareTo(right?.X ?? 0);
    }

    private static List<PlacementDiagnosticCell> BuildMiniMinerDiagnosticCells(
        LearningSurfaceStatus learning)
    {
        IReadOnlyList<PlacementDiagnosticCell> cells = BuildPlacementDiagnosticCells(learning);
        List<PlacementDiagnosticCell> result = new List<PlacementDiagnosticCell>();
        for (int i = 0; i < cells.Count; i++)
        {
            PlacementDiagnosticCell cell = cells[i];
            if (cell != null && string.Equals(
                    cell.TargetKey,
                    ExpectedMiniMinerPlacementInitiator,
                    StringComparison.Ordinal))
            {
                result.Add(cell);
            }
        }
        return result;
    }

    private static List<PlacementDiagnosticCell> BuildPlacementDiagnosticCellsForInitiator(
        LearningSurfaceStatus learning, string initiatorId)
    {
        IReadOnlyList<PlacementDiagnosticCell> cells = BuildPlacementDiagnosticCells(learning);
        List<PlacementDiagnosticCell> result = new List<PlacementDiagnosticCell>();
        for (int i = 0; i < cells.Count; i++)
            if (cells[i] != null && string.Equals(cells[i].TargetKey, initiatorId, StringComparison.Ordinal))
                result.Add(cells[i]);
        return result;
    }

    private static LearningToolItem FindPlacementTool(LearningSurfaceStatus learning, string initiatorId)
    {
        IReadOnlyList<LearningToolItem> tools = learning?.AvailableTools?.Items;
        if (tools == null) return null;
        for (int i = 0; i < tools.Count; i++)
            if (tools[i] != null && string.Equals(tools[i].PlacementInitiatorId, initiatorId, StringComparison.Ordinal))
                return tools[i];
        return null;
    }

    private static bool IsExpectedModularOverlappingPlacer(IEntityPlacer placer)
    {
        string typeName = placer?.GetType().FullName ?? string.Empty;
        return typeName.StartsWith(
                   "Game.Interaction.EntitiesPlacement.ModularEntityPlacer`1",
                   StringComparison.Ordinal) &&
               string.Equals(
                   placer.PlacementDataType?.FullName,
                   ExpectedPlacementDataType,
                   StringComparison.Ordinal);
    }

    private static bool TryResolveExpectedExtractorDefinitionGroup(
        IEntityPlacer placer,
        out IBuildingDefinitionGroup definitionGroup,
        out string representingDefinitionId)
    {
        definitionGroup = null;
        representingDefinitionId = null;
        try
        {
            object definitionObject = TryGetFieldValueRecursive(placer?.PlacerData, "Definition") ??
                                      TryGetPropertyValue(placer?.PlacerData, "Definition");
            if (!(definitionObject is IBuildingDefinition representingDefinition))
            {
                return false;
            }

            representingDefinitionId = representingDefinition.Id.Name;
            definitionGroup = representingDefinition.CustomData.Get<IBuildingDefinitionGroup>();
            return definitionGroup != null && definitionGroup.Definitions != null;
        }
        catch
        {
            definitionGroup = null;
            representingDefinitionId = null;
            return false;
        }
    }

    private static bool DefinitionBelongsToGroup(
        IBuildingDefinition candidate,
        IBuildingDefinitionGroup expectedGroup)
    {
        if (candidate == null || expectedGroup?.Definitions == null)
        {
            return false;
        }

        for (int i = 0; i < expectedGroup.Definitions.Count; i++)
        {
            IBuildingDefinition member = expectedGroup.Definitions[i];
            if (ReferenceEquals(candidate, member) || candidate.Id == member.Id)
            {
                return true;
            }
        }

        return false;
    }

    private static object ExtractPlacementInput(PlacementInputHolder holder)
    {
        return TryGetFieldValueRecursive(holder, "Input");
    }

    private static bool IsExpectedExtractorPlacementInput(object input)
    {
        Type type = input?.GetType();
        if (type == null || !type.IsGenericType ||
            type.GetGenericTypeDefinition().FullName != "LinePlacementInput`3")
        {
            return false;
        }

        Type[] arguments = type.GetGenericArguments();
        return arguments.Length == 3 &&
               arguments[0].FullName == "Game.Core.Coordinates.GlobalTileCoordinate" &&
               arguments[1].FullName == "TileDirection" &&
               arguments[2].FullName == "Game.Core.Coordinates.GlobalTilePivot";
    }

    private static bool IsExpectedRotatorPlacementInput(object input)
    {
        return NativePlacementInputIdentity.IsRotatorAreaInput(input?.GetType());
    }

    private static void PopulateSemanticPlacementInput(object input, GlobalTileCoordinate coordinate)
    {
        PopulateSemanticPlacementInput(input, coordinate, GridRotation.NoRotate);
    }

    private static void PopulateSemanticPlacementInput(
        object input,
        GlobalTileCoordinate coordinate,
        GridRotation rotation)
    {
        MethodInfo updatePosition = input.GetType().GetMethod(
            "UpdateDraggedPosition",
            BindingFlags.Public | BindingFlags.Instance,
            null,
            new[] { typeof(GlobalTileCoordinate) },
            null);
        if (updatePosition == null)
        {
            throw new MissingMethodException(input.GetType().FullName, "UpdateDraggedPosition");
        }

        SetPropertyRequired(input, "PreferredRotation", rotation);
        SetBoolPropertyRequired(input, "IsFlipped", false);
        SetBoolPropertyRequired(input, "UseForce", false);
        SetBoolPropertyRequired(input, "Confirmed", false);
        SetBoolPropertyRequired(input, "Cancelled", false);
        updatePosition.Invoke(input, new object[] { coordinate });
        SetBoolPropertyRequired(input, "StartedPlacement", true);
    }

    private static void InvokeNativeProcessorCollection(
        IEntityPlacer placer,
        IPlacementData placementData,
        IPlacementErrors errors,
        IMapModel map,
        IReadOnlyMapLayoutModel layoutModel)
    {
        MethodInfo process = placer.GetType().GetMethod(
            "ProcessPlacementProcessors",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (process == null)
        {
            throw new MissingMethodException(placer.GetType().FullName, "ProcessPlacementProcessors");
        }

        process.Invoke(placer, new object[] { placementData, errors, map, layoutModel });
    }

    private static void InspectSemanticPlacementResult(
        SemanticPlacementValidationDiagnostic diagnostic,
        IPlacementData placementData,
        IPlacementErrors placementErrors,
        IBuildingDefinitionGroup expectedDefinitionGroup,
        LearningToolItem tool,
        List<string> rejectionReasons)
    {
        InspectSemanticPlacementResult(
            diagnostic,
            placementData,
            placementErrors,
            expectedDefinitionGroup,
            tool,
            rejectionReasons,
            GridRotation.NoRotate);
    }

    private static void InspectSemanticPlacementResult(
        SemanticPlacementValidationDiagnostic diagnostic,
        IPlacementData placementData,
        IPlacementErrors placementErrors,
        IBuildingDefinitionGroup expectedDefinitionGroup,
        LearningToolItem tool,
        List<string> rejectionReasons,
        GridRotation expectedRotation)
    {
        List<BuildingPlacement> buildings = new List<BuildingPlacement>();
        List<IslandPlacement> islands = new List<IslandPlacement>();
        placementData.GetAllBuildings(buildings);
        placementData.GetAllIslands(islands);
        diagnostic.BuildingCount = buildings.Count;
        diagnostic.IslandCount = islands.Count;
        diagnostic.CanAfford = placementData.CanAfford;
        diagnostic.CanAffordBlueprintCost = placementData.CanAffordBlueprintCost;
        diagnostic.CanFitChunkLimit = placementData.CanFitChunkLimit;
        diagnostic.ExtraBuildingRemovalCount = CountCollection(
            TryGetPropertyValue(placementData, "ExtraBuildingsToRemovePositions"));
        diagnostic.ExtraIslandRemovalCount = CountCollection(
            TryGetPropertyValue(placementData, "ExtraIslandsToRemovePositions"));
        diagnostic.ProcessorErrors = GatherPlacementErrors(placementErrors);

        if (buildings.Count != 1) Reject(rejectionReasons, "expected_exactly_one_building");
        if (islands.Count != 0) Reject(rejectionReasons, "unexpected_island_placement");
        if (buildings.Count == 1)
        {
            BuildingPlacement candidate = buildings[0];
            diagnostic.CandidateDefinitionId = candidate.Descriptor.Definition?.Id.Name;
            diagnostic.CandidateTitle = tool.Label;
            diagnostic.CandidateBelongsToExpectedGroup = DefinitionBelongsToGroup(
                candidate.Descriptor.Definition,
                expectedDefinitionGroup);
            diagnostic.CandidatePosition = ReadSemanticCoordinate(candidate.Descriptor.Transform.Position);
            diagnostic.CandidateRotation = candidate.Descriptor.Transform.Rotation.ToString();
            diagnostic.CandidateAllowability = candidate.PlacementAllowability.ToString();
            diagnostic.CandidateAllowabilityValue = (int)candidate.PlacementAllowability;
            diagnostic.WillBePlaced = BuildingPlacementFeedbackExtensions.WillBePlaced(
                candidate.PlacementAllowability);
            if (diagnostic.CandidateBelongsToExpectedGroup != true)
            {
                Reject(rejectionReasons, "candidate_outside_expected_extractor_group");
            }
            if (diagnostic.CandidatePosition == null || diagnostic.SelectedTarget == null ||
                diagnostic.CandidatePosition.X != diagnostic.SelectedTarget.X ||
                diagnostic.CandidatePosition.Y != diagnostic.SelectedTarget.Y ||
                (diagnostic.CandidatePosition.Z ?? 0) != (diagnostic.SelectedTarget.Z ?? 0))
            {
                Reject(rejectionReasons, "candidate_position_mismatch");
            }
            if (!string.Equals(
                    diagnostic.CandidateRotation,
                    expectedRotation.ToString(),
                    StringComparison.Ordinal))
            {
                Reject(rejectionReasons, "candidate_rotation_mismatch");
            }
            if (candidate.PlacementAllowability == PlacementAllowability.InvalidPlacement ||
                candidate.PlacementAllowability == PlacementAllowability.ValidPlacementButRequiresAcknowledge ||
                diagnostic.WillBePlaced != true)
            {
                Reject(rejectionReasons, "candidate_allowability_rejected");
            }
        }

        if (diagnostic.CanAfford != true) Reject(rejectionReasons, "cannot_afford");
        if (diagnostic.CanAffordBlueprintCost != true) Reject(rejectionReasons, "blueprint_cost_unaffordable");
        if (diagnostic.CanFitChunkLimit != true) Reject(rejectionReasons, "chunk_limit_exceeded");
        if (diagnostic.ExtraBuildingRemovalCount != 0) Reject(rejectionReasons, "building_removal_requested");
        if (diagnostic.ExtraIslandRemovalCount != 0) Reject(rejectionReasons, "island_removal_requested");
        if (diagnostic.ProcessorErrors.Count != 0) Reject(rejectionReasons, "processor_errors_raised");
    }

    private void CompleteSemanticMutationGuard(
        SemanticPlacementValidationDiagnostic diagnostic,
        RuntimeStatus runtime,
        object runnerObject,
        object playerActions,
        bool runnerActionFlagBefore)
    {
        LearningSurfaceStatus afterLearning = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        PlacedBuildingsSurface afterBuildings = runtime.GameplaySessionDetected
            ? ProbePlacedBuildings(runtime, afterLearning)
            : PlacedBuildingsSurface.SkippedNotInGameplay();
        diagnostic.PostStateHash = ComputeSemanticStateHash(afterLearning, afterBuildings);
        diagnostic.PostPlacedBuildingCount = afterBuildings?.Count;
        diagnostic.PostScheduledActionCount = CountCollection(
            TryGetFieldValueRecursive(playerActions, "ScheduledActions"));
        diagnostic.RunnerActionFlagObserved = !runnerActionFlagBefore && ReadBoolField(
            runnerObject,
            "PlacementActionOccuredSinceLastUpdate");
        diagnostic.ActionSchedulingObserved =
            diagnostic.PostScheduledActionCount != diagnostic.PreScheduledActionCount;
        diagnostic.MapStateEquivalent =
            diagnostic.PrePlacedBuildingCount == diagnostic.PostPlacedBuildingCount &&
            string.Equals(diagnostic.PreStateHash, diagnostic.PostStateHash, StringComparison.Ordinal);
    }

    private static string ComputeSemanticStateHash(
        LearningSurfaceStatus learning,
        PlacedBuildingsSurface buildings)
    {
        StringBuilder state = new StringBuilder();
        state.Append(learning?.Tutorial?.StepId).Append('|')
            .Append(learning?.Tutorial?.ProgressCurrent).Append('|')
            .Append(learning?.Tutorial?.ProgressRequired).Append('|')
            .Append(buildings?.Count).Append('|');
        if (buildings?.Items != null)
        {
            for (int i = 0; i < buildings.Items.Count; i++)
            {
                PlacedBuildingItem item = buildings.Items[i];
                state.Append(item?.DefinitionId).Append(':')
                    .Append(item?.TransformPosition?.X).Append(',')
                    .Append(item?.TransformPosition?.Y).Append(',')
                    .Append(item?.TransformPosition?.Z).Append(':')
                    .Append(item?.Orientation?.Raw).Append('|');
            }
        }
        using SHA256 sha = SHA256.Create();
        byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(state.ToString()));
        StringBuilder hex = new StringBuilder(hash.Length * 2);
        for (int i = 0; i < hash.Length; i++) hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }

    private static SemanticCoordinate ReadSemanticCoordinate(object coordinate)
    {
        if (coordinate == null ||
            !TryReadCoordinateComponent(coordinate, "x", "X", out int x) ||
            !TryReadCoordinateComponent(coordinate, "y", "Y", out int y))
        {
            return null;
        }
        int? z = TryReadCoordinateComponent(coordinate, "z", "Z", out int zValue) ? zValue : null;
        return new SemanticCoordinate { X = x, Y = y, Z = z };
    }

    private static IReadOnlyList<string> GatherPlacementErrors(IPlacementErrors errors)
    {
        List<Exception> exceptions = new List<Exception>();
        errors.GatherExceptions(exceptions);
        List<string> result = new List<string>();
        for (int i = 0; i < exceptions.Count; i++)
        {
            Exception error = exceptions[i];
            result.Add($"{error.GetType().FullName}:{error.Message}");
        }
        return result;
    }

    private static IReadOnlyList<string> CollectConcreteTypes(object values)
    {
        List<string> result = new List<string>();
        if (values is IEnumerable enumerable)
        {
            foreach (object value in enumerable)
            {
                result.Add(TypeName(value));
            }
        }
        return result;
    }

    private static bool ContainsTypeFragment(IReadOnlyList<string> types, string fragment)
    {
        for (int i = 0; i < types.Count; i++)
        {
            if (types[i]?.IndexOf(fragment, StringComparison.Ordinal) >= 0) return true;
        }
        return false;
    }

    private static int CountCollection(object value)
    {
        if (value is ICollection collection) return collection.Count;
        return TryGetIntProperty(value, "Count", out int count) ? count : 0;
    }

    private static bool? ContainsCollectionItem(object collection, object item)
    {
        if (collection == null || item == null) return null;
        MethodInfo contains = collection.GetType().GetMethod("Contains", BindingFlags.Public | BindingFlags.Instance);
        return contains?.Invoke(collection, new[] { item }) as bool?;
    }

    private static void RestoreCollectionMembership(object collection, object item, bool? shouldContain)
    {
        if (collection == null || item == null || !shouldContain.HasValue) return;
        bool contains = ContainsCollectionItem(collection, item) == true;
        string methodName = shouldContain.Value && !contains ? "Add" : !shouldContain.Value && contains ? "Remove" : null;
        if (methodName != null)
        {
            collection.GetType().GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance)
                ?.Invoke(collection, new[] { item });
        }
    }

    private static void RestoreRunnerPreference(object runner, string fieldName, object value)
    {
        if (runner == null || value == null) return;
        Type type = runner.GetType();
        while (type != null)
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(runner, value);
                return;
            }
            type = type.BaseType;
        }
    }

    private static void SetBoolPropertyRequired(object target, string name, bool value)
    {
        SetPropertyRequired(target, name, value);
    }

    private static void SetBoolPropertyIfPresent(object target, string name, bool value)
    {
        target?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)?.SetValue(target, value);
    }

    private static void SetPropertyRequired(object target, string name, object value)
    {
        PropertyInfo property = target?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (property?.CanWrite != true) throw new MissingMemberException(target?.GetType().FullName, name);
        property.SetValue(target, value);
    }

    private static bool ReadBoolProperty(object target, string name)
    {
        return TryGetBoolProperty(target, name, out bool value) && value;
    }

    private static bool ReadBoolField(object target, string name)
    {
        object value = TryGetFieldValueRecursive(target, name);
        return value is bool boolValue && boolValue;
    }

    private static string TypeName(object value)
    {
        return value?.GetType().FullName;
    }

    private static Exception UnwrapInvocationException(Exception exception)
    {
        return exception is TargetInvocationException { InnerException: not null } invocation
            ? invocation.InnerException
            : exception;
    }

    private static void Reject(List<string> reasons, string reason)
    {
        if (!reasons.Contains(reason)) reasons.Add(reason);
    }
}
