using System;
using System.Collections.Generic;
using System.Globalization;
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
    private const int OrientationGeometrySampleRadius = 8;

    private static readonly GridRotation[] MiniMinerOrientations =
    {
        GridRotation.NoRotate,
        GridRotation.RotateCW,
        GridRotation.Rotate180,
        GridRotation.RotateCCW
    };

    private static readonly TileDirection[] HorizontalDirections =
    {
        TileDirection.East,
        TileDirection.South,
        TileDirection.West,
        TileDirection.North
    };

    private void RunOrientationAnalysis(SemanticPlacementValidationContext context)
    {
        RuntimeStatus runtime = context.Runtime;
        LearningSurfaceStatus learning = context.LearningSurface;
        PlacedBuildingsSurface beforeBuildings = context.BeforeBuildings;
        List<PlacementDiagnosticCell> highlighted = BuildMiniMinerDiagnosticCells(learning);
        highlighted.Sort(CompareSemanticTargets);
        OrientationAnalysisDiagnostic diagnostic = CreateOrientationAnalysisDiagnostic(
            runtime,
            learning,
            beforeBuildings,
            highlighted);
        bool fullOrientationContext =
            string.Equals(
                learning?.Tutorial?.StepId,
                ExpectedMiniMinerTutorialStep,
                StringComparison.Ordinal) &&
            highlighted.Count > 0;
        diagnostic.Mode = fullOrientationContext
            ? OrientationAnalysisModeValues.FullOrientationProbe
            : OrientationAnalysisModeValues.GeometryOnlyObservation;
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
            if (string.IsNullOrWhiteSpace(runtime.GameInstanceId))
            {
                Reject(rejectionReasons, "game_instance_identity_unavailable");
                return;
            }
            if (beforeBuildings?.Count == null)
            {
                Reject(rejectionReasons, "pre_state_building_count_unavailable");
                return;
            }

            object currentMapObject = TryGetCurrentMapHandle();
            if (!(currentMapObject is IMapModel map))
            {
                Reject(rejectionReasons, "map_unavailable");
                return;
            }
            if (!fullOrientationContext)
            {
                if (!TryPopulateGeometryOnlyDiagnostic(
                        diagnostic,
                        runtime,
                        learning,
                        map,
                        highlighted,
                        out string geometryFailureTool))
                {
                    Reject(rejectionReasons, geometryFailureTool);
                }
                return;
            }

            diagnostic.Target = highlighted[0];
            diagnostic.TargetSource = "current_highlight";
            GlobalTileCoordinate target = ToGlobalTileCoordinate(diagnostic.Target);
            diagnostic.TargetObservation = ObserveOrientationTarget(map, target, highlighted);
            diagnostic.TargetFootprintObservation = ObserveOrientationFootprint(
                map,
                new[] { ReadSemanticCoordinate(target) },
                learning);
            diagnostic.ObservedGeometry = BuildOrientationObservedGeometry(map, target, highlighted);

            LearningToolItem tool = FindMiniMinerTool(learning);
            if (tool == null ||
                !string.Equals(tool.PlacementInitiatorId, ExpectedMiniMinerPlacementInitiator, StringComparison.Ordinal))
            {
                if (!TryPopulateGeometryOnlyDiagnostic(
                        diagnostic,
                        runtime,
                        learning,
                        map,
                        highlighted,
                        out string geometryFailureInitiator))
                {
                    Reject(rejectionReasons, geometryFailureInitiator);
                }
                return;
            }

            object playerInteraction = TryGetPlayerInteractionOrchestrator();
            object registry = TryGetPlacementInitiatorRegistry(playerInteraction);
            object initiatorObject = TryResolvePlacementInitiator(registry, ExpectedMiniMinerPlacementInitiator);
            diagnostic.PlacementInitiatorId = tool.PlacementInitiatorId;
            diagnostic.InitiatorType = TypeName(initiatorObject);
            if (!(initiatorObject is IPlacementInitiator initiator))
            {
                if (!TryPopulateGeometryOnlyDiagnostic(
                        diagnostic,
                        runtime,
                        learning,
                        map,
                        highlighted,
                        out string geometryFailureAvailability))
                {
                    Reject(rejectionReasons, geometryFailureAvailability);
                }
                return;
            }

            diagnostic.CanStartPlacement = initiator.CanStartPlacement();
            if (diagnostic.CanStartPlacement != true || initiator.IsPlacing)
            {
                if (!TryPopulateGeometryOnlyDiagnostic(
                        diagnostic,
                        runtime,
                        learning,
                        map,
                        highlighted,
                        out string geometryFailure))
                {
                    Reject(rejectionReasons, geometryFailure);
                }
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
            diagnostic.RepresentingDefinitionId = representingDefinitionId;
            if (string.IsNullOrWhiteSpace(diagnostic.ExpectedDefinitionGroupId))
            {
                Reject(rejectionReasons, "extractor_definition_group_id_unavailable");
                return;
            }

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
            diagnostic.PreScheduledActionCount = CountCollection(scheduledActions);
            runnerActionFlagBefore = ReadBoolField(runnerObject, "PlacementActionOccuredSinceLastUpdate");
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
            validExecutionEvent.Register(validExecutionCallback);
            invalidExecutionEvent.Register(invalidExecutionCallback);
            failedExecutionEvent.Register(failedExecutionCallback);

            object errorsObject = TryGetFieldValueRecursive(runnerObject, "PlacementErrors");
            if (!(errorsObject is IPlacementErrors placementErrors))
            {
                Reject(rejectionReasons, "placement_error_collection_unavailable");
                return;
            }
            object runnerMapObject = TryGetFieldValueRecursive(runnerObject, "Map");
            if (!(runnerMapObject is IMapModel runnerMap) || !ReferenceEquals(runnerMap, map))
            {
                Reject(rejectionReasons, "runner_map_mismatch");
                return;
            }
            IReadOnlyMapLayoutModel layoutModel = map.Layout.ToModel();

            List<OrientationAnalysisResult> results = (List<OrientationAnalysisResult>)diagnostic.OrientationResults;
            for (int i = 0; i < MiniMinerOrientations.Length; i++)
            {
                GridRotation rotation = MiniMinerOrientations[i];
                runner.StartPlacement(placer, false, rotation);
                placementStarted = true;
                diagnostic.PlacementLifecycleStarted = true;
                if (!runner.TryGetCurrentPlacer(out IEntityPlacer activePlacer, out placementData) ||
                    !ReferenceEquals(activePlacer, placer) || placementData == null)
                {
                    Reject(rejectionReasons, "pooled_placement_data_unavailable");
                    break;
                }
                string placementDataType = placementData.GetType().FullName;
                diagnostic.PlacementDataType ??= placementDataType;
                if (!string.Equals(placementDataType, ExpectedPlacementDataType, StringComparison.Ordinal) ||
                    !string.Equals(diagnostic.PlacementDataType, placementDataType, StringComparison.Ordinal))
                {
                    Reject(rejectionReasons, "unexpected_placement_data_type");
                    break;
                }

                placementInput = ExtractPlacementInput(placer.PlacementInput);
                string placementInputType = TypeName(placementInput);
                diagnostic.PlacementInputType ??= placementInputType;
                if (!IsExpectedExtractorPlacementInput(placementInput) ||
                    !string.Equals(diagnostic.PlacementInputType, placementInputType, StringComparison.Ordinal))
                {
                    Reject(rejectionReasons, "unexpected_placement_input_type");
                    break;
                }

                placementData.Clear();
                placementErrors.ClearFlaggedErrors();
                PopulateSemanticPlacementInput(placementInput, target, rotation);
                if (ReadBoolProperty(placementInput, "Confirmed") ||
                    ReadBoolProperty(placementInput, "Cancelled") ||
                    ReadBoolProperty(placementInput, "UseForce") ||
                    ReadBoolProperty(placementInput, "IsFlipped"))
                {
                    Reject(rejectionReasons, "semantic_input_safety_flags_invalid");
                    break;
                }

                string inputPreferredRotation =
                    TryGetPropertyValue(placementInput, "PreferredRotation")?.ToString();
                OrientationLinePivot lineStartPivot = ReadOrientationLinePivot(
                    placementInput,
                    "StartPivot");
                OrientationLinePivot lineEndPivot = ReadOrientationLinePivot(
                    placementInput,
                    "EndPivot");

                diagnostic.PlacementProcessorsRun = true;
                InvokeNativeProcessorCollection(placer, placementData, placementErrors, map, layoutModel);
                OrientationAnalysisResult result = InspectOrientationResult(
                    rotation,
                    inputPreferredRotation,
                    lineStartPivot,
                    lineEndPivot,
                    target,
                    placementData,
                    placementErrors,
                    expectedDefinitionGroup,
                    map,
                    highlighted,
                    diagnostic.ObservedGeometry);
                results.Add(result);
                if (result.NativeOutputs.Count == 0)
                {
                    Reject(rejectionReasons, "native_item_output_geometry_unavailable");
                }

                SetBoolPropertyIfPresent(placementInput, "Confirmed", false);
                SetBoolPropertyIfPresent(placementInput, "Cancelled", false);
                SetBoolPropertyIfPresent(placementInput, "UseForce", false);
                runner.StopPlacement(placer);
                placementStarted = false;
                placementInput = null;
                placementData = null;
            }

            diagnostic.OrientationCoverageComplete = HasCompleteNativeOrientationCoverage(results);
            if (!diagnostic.OrientationCoverageComplete)
            {
                Reject(rejectionReasons, "orientation_coverage_incomplete");
            }
            else
            {
                diagnostic.CurrentOutputRelationships = BuildCurrentOutputRelationships(
                    map,
                    highlighted,
                    results);
                diagnostic.TargetFootprintObservation = ObserveOrientationFootprint(
                    map,
                    results[0].CandidateFootprint,
                    learning);
            }
        }
        catch (Exception ex)
        {
            Exception actual = UnwrapInvocationException(ex);
            diagnostic.ExceptionType = actual.GetType().FullName;
            diagnostic.ExceptionMessage = actual.Message;
            Reject(rejectionReasons, "orientation_analysis_exception");
            diagnostic.Result = "error";
            Logger.Error?.Log($"map_projector orientation analysis failed: {ex}");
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
                Exception actual = UnwrapInvocationException(cleanupException);
                Reject(rejectionReasons, "placement_cleanup_failed");
                diagnostic.ExceptionType ??= actual.GetType().FullName;
                diagnostic.ExceptionMessage ??= actual.Message;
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
                Reject(rejectionReasons, "placement_state_remained_active");
            }

            CompleteOrientationMutationGuard(
                diagnostic,
                runtime,
                runnerObject,
                runnerObject == null ? null : TryGetFieldValueRecursive(runnerObject, "PlayerActions"),
                runnerActionFlagBefore);
            diagnostic.MutationPerformed =
                diagnostic.ValidExecutionEventObserved ||
                diagnostic.InvalidExecutionEventObserved ||
                diagnostic.FailedExecutionEventObserved ||
                diagnostic.RunnerActionFlagObserved ||
                diagnostic.ActionSchedulingObserved ||
                !diagnostic.MapStateEquivalent;
            if (diagnostic.MutationPerformed)
            {
                Reject(rejectionReasons, "mutation_guard_triggered");
                Logger.Error?.Log("map_projector orientation analysis mutation guard triggered");
            }

            if (diagnostic.Result != "error")
            {
                if (rejectionReasons.Count != 0)
                {
                    diagnostic.Result = "rejected";
                }
                else if (diagnostic.OrientationCoverageComplete)
                {
                    diagnostic.Result = "analysed";
                }
            }
            WriteOrientationAnalysis(diagnostic);
        }
    }

    private bool TryPopulateGeometryOnlyDiagnostic(
        OrientationAnalysisDiagnostic diagnostic,
        RuntimeStatus runtime,
        LearningSurfaceStatus learning,
        IMapModel map,
        IReadOnlyList<PlacementDiagnosticCell> highlighted,
        out string failureReason)
    {
        diagnostic.Mode = OrientationAnalysisModeValues.GeometryOnlyObservation;
        diagnostic.OrientationsProbed = new List<string>();
        diagnostic.OrientationCoverageComplete = false;
        diagnostic.PlacementLifecycleStarted = false;
        diagnostic.PlacementProcessorsRun = false;
        diagnostic.PlacementInitiatorId = null;
        diagnostic.InitiatorType = null;
        diagnostic.CanStartPlacement = null;
        diagnostic.PlacerType = null;
        diagnostic.PlacementDataType = null;
        diagnostic.PlacementInputType = null;
        diagnostic.ProcessorTypes = new List<string>();
        diagnostic.ExpectedDefinitionGroupId = null;
        diagnostic.RepresentingDefinitionId = null;
        diagnostic.OrientationResults = new List<OrientationAnalysisResult>();

        if (!TryLoadVerifiedOrientationSource(
                runtime?.GameInstanceId,
                out VerifiedOrientationSource source,
                out failureReason))
        {
            return false;
        }

        diagnostic.Target = source.Target;
        diagnostic.TargetSource = "prior_verified_orientation_target";
        diagnostic.SourceAnalysis = source.Reference;
        GlobalTileCoordinate target = ToGlobalTileCoordinate(source.Target);
        diagnostic.TargetObservation = ObserveOrientationTarget(map, target, highlighted);
        diagnostic.TargetFootprintObservation = ObserveOrientationFootprint(
            map,
            source.GeometryResults[0].CandidateFootprint,
            learning);
        diagnostic.ObservedGeometry = BuildOrientationObservedGeometry(map, target, highlighted);
        diagnostic.CurrentOutputRelationships = BuildCurrentOutputRelationships(
            map,
            highlighted,
            source.GeometryResults);
        ((List<string>)diagnostic.Limitations).Add(
            "placement_lifecycle_and_processors_not_run_geometry_only");
        diagnostic.Result = "analysed";
        failureReason = null;
        return true;
    }

    private static OrientationTargetObservation ObserveOrientationTarget(
        IMapModel map,
        GlobalTileCoordinate target,
        IReadOnlyList<PlacementDiagnosticCell> highlighted)
    {
        return new OrientationTargetObservation
        {
            Coordinate = ReadSemanticCoordinate(target),
            IslandBuildingSurfaceAvailable = IsIslandBuildingSurfaceAvailable(map, target),
            Occupied = IsOccupied(map, target),
            HighlightedExtractorTarget = IsHighlighted(highlighted, target),
            GeneralBuildingPlacementAvailable = null,
            RoutingSurfaceAvailable = null
        };
    }

    private static OrientationFootprintObservation ObserveOrientationFootprint(
        IMapModel map,
        IReadOnlyList<SemanticCoordinate> footprint,
        LearningSurfaceStatus learning)
    {
        List<OrientationFootprintTileObservation> tiles =
            new List<OrientationFootprintTileObservation>();
        HashSet<string> observed = new HashSet<string>(StringComparer.Ordinal);
        int occupied = 0;
        if (map == null || footprint == null)
        {
            return new OrientationFootprintObservation { Tiles = tiles, OccupiedTileCount = 0 };
        }

        for (int i = 0; i < footprint.Count; i++)
        {
            SemanticCoordinate source = footprint[i];
            if (source == null)
            {
                continue;
            }
            string key = source.X.ToString(CultureInfo.InvariantCulture) + ":" +
                         source.Y.ToString(CultureInfo.InvariantCulture) + ":" +
                         (source.Z ?? 0).ToString(CultureInfo.InvariantCulture);
            if (!observed.Add(key))
            {
                continue;
            }
            GlobalTileCoordinate coordinate = new GlobalTileCoordinate(
                source.X,
                source.Y,
                checked((short)(source.Z ?? 0)));
            OrientationFootprintTileObservation tile = new OrientationFootprintTileObservation
            {
                Coordinate = ReadSemanticCoordinate(coordinate),
                Occupied = false,
                DefinitionId = null,
                VariantId = null,
                Orientation = null
            };
            if (map.TryGetBuilding(coordinate, out BuildingModel building))
            {
                PlacedBuildingItem item = BuildPlacedBuildingItem(building, i, learning);
                tile.Occupied = true;
                tile.DefinitionId = item.DefinitionId;
                tile.VariantId = item.VariantId;
                tile.Orientation = item.Orientation?.Value;
                occupied++;
            }
            tiles.Add(tile);
        }
        return new OrientationFootprintObservation
        {
            Tiles = tiles,
            OccupiedTileCount = occupied
        };
    }

    private static OrientationLinePivot ReadOrientationLinePivot(object input, string propertyName)
    {
        object value = TryGetPropertyValue(input, propertyName);
        if (!(value is GlobalTilePivot pivot))
        {
            return null;
        }

        return new OrientationLinePivot
        {
            Coordinate = ReadSemanticCoordinate(pivot.Position),
            Direction = pivot.Direction.ToString()
        };
    }

    private static bool HasCompleteNativeOrientationCoverage(
        IReadOnlyList<OrientationAnalysisResult> results)
    {
        if (results == null || results.Count != MiniMinerOrientations.Length)
        {
            return false;
        }

        HashSet<string> candidateRotations = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> lineDirections = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> outputDirections = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> outputTiles = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < MiniMinerOrientations.Length; i++)
        {
            string requested = MiniMinerOrientations[i].ToString();
            OrientationAnalysisResult result = results[i];
            if (result == null ||
                !string.Equals(result.CanonicalCommandValue, requested, StringComparison.Ordinal) ||
                !string.Equals(
                    result.PlacementLifecycleStartRotation,
                    requested,
                    StringComparison.Ordinal) ||
                !string.Equals(result.InputPreferredRotation, requested, StringComparison.Ordinal) ||
                !string.Equals(result.NativeRotationValue, requested, StringComparison.Ordinal) ||
                !string.Equals(result.CandidateRotation, requested, StringComparison.Ordinal) ||
                result.LineStartPivot == null ||
                result.LineEndPivot == null ||
                !string.Equals(
                    result.LineStartPivot.Direction,
                    result.LineEndPivot.Direction,
                    StringComparison.Ordinal) ||
                result.NativeOutputs == null ||
                result.NativeOutputs.Count != 1 ||
                string.IsNullOrWhiteSpace(result.NativeOutputs[0]?.Direction) ||
                result.DerivedOutputRelationships == null ||
                result.DerivedOutputRelationships.Count != 1 ||
                result.DerivedOutputRelationships[0]?.OutputTile == null)
            {
                return false;
            }
            candidateRotations.Add(result.CandidateRotation);
            lineDirections.Add(result.LineStartPivot.Direction);
            outputDirections.Add(result.NativeOutputs[0].Direction);
            SemanticCoordinate outputTile = result.DerivedOutputRelationships[0].OutputTile;
            outputTiles.Add(
                outputTile.X.ToString(CultureInfo.InvariantCulture) + ":" +
                outputTile.Y.ToString(CultureInfo.InvariantCulture) + ":" +
                (outputTile.Z ?? 0).ToString(CultureInfo.InvariantCulture));
        }

        return candidateRotations.Count == MiniMinerOrientations.Length &&
               lineDirections.Count == MiniMinerOrientations.Length &&
               outputDirections.Count == MiniMinerOrientations.Length &&
               outputTiles.Count == MiniMinerOrientations.Length;
    }

    private OrientationAnalysisDiagnostic CreateOrientationAnalysisDiagnostic(
        RuntimeStatus runtime,
        LearningSurfaceStatus learning,
        PlacedBuildingsSurface beforeBuildings,
        IReadOnlyList<PlacementDiagnosticCell> highlighted)
    {
        List<string> vocabulary = new List<string>();
        for (int i = 0; i < MiniMinerOrientations.Length; i++)
        {
            vocabulary.Add(MiniMinerOrientations[i].ToString());
        }
        return new OrientationAnalysisDiagnostic
        {
            SchemaVersion = "shapez2.orientation_analysis.v3",
            CaptureId = "orientation-capture-" + Guid.NewGuid().ToString("N"),
            Mode = null,
            RecordedAtUtc = DateTime.UtcNow.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                CultureInfo.InvariantCulture),
            GameVersion = Application.version,
            ModVersion = "0.0.1",
            ProbeVersion = "0.0.3",
            StateSchemaVersion = "1.6",
            GameInstanceId = runtime?.GameInstanceId,
            StateRevision = ExportTick.ToString(CultureInfo.InvariantCulture),
            ExportTick = ExportTick,
            TutorialStep = learning?.Tutorial?.StepId,
            Target = null,
            TargetSource = null,
            SourceAnalysis = null,
            TargetObservation = null,
            TargetFootprintObservation = null,
            HighlightedTargets = highlighted,
            OrientationsProbed = vocabulary,
            OrientationCoverageComplete = false,
            PlacementLifecycleStarted = false,
            PlacementProcessorsRun = false,
            PlacementInitiatorId = null,
            InitiatorType = null,
            CanStartPlacement = null,
            PlacerType = null,
            PlacementDataType = null,
            PlacementInputType = null,
            ProcessorTypes = new List<string>(),
            ExpectedDefinitionGroupId = null,
            ExpectedSemanticIdentity = ExpectedMiniMinerPlacementInitiator,
            RepresentingDefinitionId = null,
            IslandSurfaceQuery = "IslandLayoutQuery.IsValidAndFilledTile_G",
            RoutingAvailability = "unavailable_no_native_routing_query",
            ObservedGeometry = null,
            CurrentOutputRelationships = new List<OrientationCurrentOutputRelationship>(),
            OrientationResults = new List<OrientationAnalysisResult>(),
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
            MutationPerformed = false,
            Result = "rejected",
            RejectionReasons = new List<string>(),
            Limitations = new List<string>(),
            ExceptionType = null,
            ExceptionMessage = null
        };
    }

    private static OrientationAnalysisResult InspectOrientationResult(
        GridRotation orientation,
        string inputPreferredRotation,
        OrientationLinePivot lineStartPivot,
        OrientationLinePivot lineEndPivot,
        GlobalTileCoordinate target,
        IPlacementData placementData,
        IPlacementErrors placementErrors,
        IBuildingDefinitionGroup expectedDefinitionGroup,
        IMapModel map,
        IReadOnlyList<PlacementDiagnosticCell> highlighted,
        OrientationObservedGeometry observedGeometry)
    {
        List<BuildingPlacement> buildings = new List<BuildingPlacement>();
        List<IslandPlacement> islands = new List<IslandPlacement>();
        placementData.GetAllBuildings(buildings);
        placementData.GetAllIslands(islands);
        List<string> reasons = new List<string>();
        List<SemanticCoordinate> footprint = new List<SemanticCoordinate>();
        List<OrientationNativeOutput> nativeOutputs = new List<OrientationNativeOutput>();
        List<OrientationOutputRelationship> relationships = new List<OrientationOutputRelationship>();

        OrientationAnalysisResult result = new OrientationAnalysisResult
        {
            CanonicalCommandValue = orientation.ToString(),
            PlacementLifecycleStartRotation = orientation.ToString(),
            InputPreferredRotation = inputPreferredRotation,
            NativeRotationValue = orientation.ToString(),
            LineStartPivot = lineStartPivot,
            LineEndPivot = lineEndPivot,
            CandidateCount = buildings.Count,
            IslandCount = islands.Count,
            ConcreteDefinitionId = null,
            CandidateBelongsToExpectedGroup = false,
            CandidatePosition = null,
            CandidateRotation = null,
            Allowability = null,
            AllowabilityValue = null,
            WillBePlaced = false,
            CanAfford = placementData.CanAfford,
            CanAffordBlueprintCost = placementData.CanAffordBlueprintCost,
            CanFitChunkLimit = placementData.CanFitChunkLimit,
            BuildingRemovalCount = CountCollection(
                TryGetPropertyValue(placementData, "ExtraBuildingsToRemovePositions")),
            IslandRemovalCount = CountCollection(
                TryGetPropertyValue(placementData, "ExtraIslandsToRemovePositions")),
            ProcessorErrors = GatherPlacementErrors(placementErrors),
            CandidateFootprint = footprint,
            NativeOutputs = nativeOutputs,
            DerivedOutputRelationships = relationships,
            NearbyOccupiedTiles = NearbyOccupiedTiles(observedGeometry),
            DirectionalGeometrySummaries = BuildDirectionalGeometrySummaries(observedGeometry),
            ExtractorPlacementValid = false,
            RejectionReasons = reasons
        };

        if (buildings.Count != 1) AddOrientationReason(reasons, "candidate_count_mismatch");
        if (islands.Count != 0) AddOrientationReason(reasons, "island_count_mismatch");
        if (buildings.Count == 1)
        {
            BuildingPlacement candidate = buildings[0];
            IBuildingDefinition definition = candidate.Descriptor.Definition;
            result.ConcreteDefinitionId = definition?.Id.Name;
            result.CandidateBelongsToExpectedGroup = DefinitionBelongsToGroup(
                definition,
                expectedDefinitionGroup);
            result.CandidatePosition = ReadSemanticCoordinate(candidate.Descriptor.Transform.Position);
            result.CandidateRotation = candidate.Descriptor.Transform.Rotation.ToString();
            result.Allowability = candidate.PlacementAllowability.ToString();
            result.AllowabilityValue = (int)candidate.PlacementAllowability;
            result.WillBePlaced = BuildingPlacementFeedbackExtensions.WillBePlaced(
                candidate.PlacementAllowability);

            if (!result.CandidateBelongsToExpectedGroup)
                AddOrientationReason(reasons, "candidate_definition_group_mismatch");
            if (!CoordinatesEqual(result.CandidatePosition, target))
                AddOrientationReason(reasons, "candidate_position_mismatch");
            if (!string.Equals(result.CandidateRotation, orientation.ToString(), StringComparison.Ordinal))
                AddOrientationReason(reasons, "candidate_rotation_mismatch");
            if (candidate.PlacementAllowability == PlacementAllowability.InvalidPlacement)
                AddOrientationReason(reasons, "candidate_not_placeable");
            if (candidate.PlacementAllowability == PlacementAllowability.ValidPlacementButRequiresAcknowledge)
                AddOrientationReason(reasons, "candidate_requires_acknowledgement");
            if (!result.WillBePlaced)
                AddOrientationReason(reasons, "candidate_will_not_be_placed");

            IBuildingConnectorData connectorData = definition?.CustomData.Get<IBuildingConnectorData>();
            if (connectorData?.Tiles != null)
            {
                TileVector[] tiles = connectorData.Tiles;
                for (int i = 0; i < tiles.Length; i++)
                {
                    footprint.Add(ReadSemanticCoordinate(
                        tiles[i].ToGlobal(candidate.Descriptor.Transform)));
                }
            }
            IReadOnlyList<BuildingItemOutput> outputs =
                connectorData?.BuildingConnectorsOfType<BuildingItemOutput>();
            if (outputs != null)
            {
                for (int i = 0; i < outputs.Count; i++)
                {
                    BuildingItemOutput output = outputs[i];
                    GlobalTilePivot pivot = output.Pivot(candidate.Descriptor.Transform);
                    GlobalTilePivot counterpart = BuildingConnectorExtensions.CounterpartConnector(pivot);
                    nativeOutputs.Add(new OrientationNativeOutput
                    {
                        ConnectorType = output.GetType().FullName,
                        PivotCoordinate = ReadSemanticCoordinate(pivot.Position),
                        Direction = pivot.Direction.ToString()
                    });
                    bool occupied = IsOccupied(map, counterpart.Position);
                    bool islandSurfaceAvailable = IsIslandBuildingSurfaceAvailable(
                        map,
                        counterpart.Position);
                    relationships.Add(new OrientationOutputRelationship
                    {
                        OutputTile = ReadSemanticCoordinate(counterpart.Position),
                        SourceFootprintOccupied = IsAnyFootprintTileOccupied(map, footprint),
                        OutputTileOccupied = occupied,
                        OutputTileHighlightedExtractorTarget = IsHighlighted(
                            highlighted,
                            counterpart.Position),
                        OutputTileIslandBuildingSurfaceAvailable = islandSurfaceAvailable,
                        GeneralBuildingPlacementAvailable = null,
                        RoutingSurfaceAvailable = null
                    });
                }
            }
            if (nativeOutputs.Count == 0)
                AddOrientationReason(reasons, "native_item_output_unavailable");
        }

        if (!result.CanAfford) AddOrientationReason(reasons, "candidate_unaffordable");
        if (!result.CanAffordBlueprintCost) AddOrientationReason(reasons, "blueprint_cost_unaffordable");
        if (!result.CanFitChunkLimit) AddOrientationReason(reasons, "candidate_chunk_limit_failed");
        if (result.BuildingRemovalCount != 0)
            AddOrientationReason(reasons, "candidate_requests_building_removal");
        if (result.IslandRemovalCount != 0)
            AddOrientationReason(reasons, "candidate_requests_island_removal");
        if (result.ProcessorErrors.Count != 0)
            AddOrientationReason(reasons, "placement_processor_error");
        result.ExtractorPlacementValid = reasons.Count == 0;
        return result;
    }

    private static OrientationObservedGeometry BuildOrientationObservedGeometry(
        IMapModel map,
        GlobalTileCoordinate target,
        IReadOnlyList<PlacementDiagnosticCell> highlighted)
    {
        List<OrientationGeometryCell> cells = new List<OrientationGeometryCell>();
        for (int directionIndex = 0; directionIndex < HorizontalDirections.Length; directionIndex++)
        {
            TileDirection direction = HorizontalDirections[directionIndex];
            for (int distance = 1; distance <= OrientationGeometrySampleRadius; distance++)
            {
                GlobalTileCoordinate coordinate = target.Move(direction, distance);
                cells.Add(new OrientationGeometryCell
                {
                    Coordinate = ReadSemanticCoordinate(coordinate),
                    DirectionFromTarget = direction.ToString(),
                    Distance = distance,
                    IslandBuildingSurfaceAvailable = IsIslandBuildingSurfaceAvailable(
                        map,
                        coordinate),
                    Occupied = IsOccupied(map, coordinate),
                    HighlightedExtractorTarget = IsHighlighted(highlighted, coordinate),
                    GeneralBuildingPlacementAvailable = null,
                    RoutingSurfaceAvailable = null
                });
            }
        }
        return new OrientationObservedGeometry
        {
            SampleRadius = OrientationGeometrySampleRadius,
            Cells = cells
        };
    }

    private static IReadOnlyList<OrientationDirectionalGeometrySummary>
        BuildDirectionalGeometrySummaries(
        OrientationObservedGeometry geometry)
    {
        List<OrientationDirectionalGeometrySummary> counts =
            new List<OrientationDirectionalGeometrySummary>();
        for (int directionIndex = 0; directionIndex < HorizontalDirections.Length; directionIndex++)
        {
            string direction = HorizontalDirections[directionIndex].ToString();
            int sampled = 0;
            int islandSurface = 0;
            int occupied = 0;
            int highlighted = 0;
            if (geometry?.Cells != null)
            {
                for (int i = 0; i < geometry.Cells.Count; i++)
                {
                    OrientationGeometryCell cell = geometry.Cells[i];
                    if (!string.Equals(cell?.DirectionFromTarget, direction, StringComparison.Ordinal)) continue;
                    sampled++;
                    if (cell.IslandBuildingSurfaceAvailable) islandSurface++;
                    if (cell.Occupied) occupied++;
                    if (cell.HighlightedExtractorTarget) highlighted++;
                }
            }
            counts.Add(new OrientationDirectionalGeometrySummary
            {
                Direction = direction,
                SampledTileCount = sampled,
                IslandBuildingSurfaceTileCount = islandSurface,
                OccupiedTileCount = occupied,
                UnoccupiedTileCount = sampled - occupied,
                HighlightedExtractorTargetCount = highlighted,
                GeneralBuildingPlacementAvailableCount = null,
                RoutingSurfaceAvailableCount = null
            });
        }
        return counts;
    }

    private static IReadOnlyList<SemanticCoordinate> NearbyOccupiedTiles(
        OrientationObservedGeometry geometry)
    {
        List<SemanticCoordinate> occupied = new List<SemanticCoordinate>();
        if (geometry?.Cells == null) return occupied;
        for (int i = 0; i < geometry.Cells.Count; i++)
        {
            OrientationGeometryCell cell = geometry.Cells[i];
            if (cell?.Occupied == true) occupied.Add(cell.Coordinate);
        }
        return occupied;
    }

    private static bool IsIslandBuildingSurfaceAvailable(
        IMapModel map,
        GlobalTileCoordinate coordinate)
    {
        if (map == null ||
            !map.TryGetIsland(coordinate, out IslandModel island) ||
            !TryGetIntProperty(map, "MaxBuildingLayer", out int maxBuildingLayer))
        {
            return false;
        }

        IslandLayoutQuery query = new IslandLayoutQuery(island.ToDescriptor(), maxBuildingLayer);
        return query.IsValidAndFilledTile_G(coordinate);
    }

    private static bool IsOccupied(IMapModel map, GlobalTileCoordinate coordinate)
    {
        return map != null && map.TryGetBuilding(coordinate, out BuildingModel _);
    }

    private static bool IsAnyFootprintTileOccupied(
        IMapModel map,
        IReadOnlyList<SemanticCoordinate> footprint)
    {
        if (map == null || footprint == null)
        {
            return false;
        }

        for (int i = 0; i < footprint.Count; i++)
        {
            SemanticCoordinate coordinate = footprint[i];
            if (coordinate != null && IsOccupied(
                    map,
                    new GlobalTileCoordinate(
                        coordinate.X,
                        coordinate.Y,
                        checked((short)(coordinate.Z ?? 0)))))
            {
                return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<OrientationCurrentOutputRelationship>
        BuildCurrentOutputRelationships(
            IMapModel map,
            IReadOnlyList<PlacementDiagnosticCell> highlighted,
            IReadOnlyList<OrientationAnalysisResult> results)
    {
        List<OrientationCurrentOutputRelationship> current =
            new List<OrientationCurrentOutputRelationship>();
        if (map == null || results == null)
        {
            return current;
        }

        for (int i = 0; i < results.Count; i++)
        {
            OrientationAnalysisResult result = results[i];
            if (result?.DerivedOutputRelationships == null ||
                result.DerivedOutputRelationships.Count != 1 ||
                result.DerivedOutputRelationships[0]?.OutputTile == null)
            {
                continue;
            }

            SemanticCoordinate output = result.DerivedOutputRelationships[0].OutputTile;
            GlobalTileCoordinate outputTile = new GlobalTileCoordinate(
                output.X,
                output.Y,
                checked((short)(output.Z ?? 0)));
            current.Add(new OrientationCurrentOutputRelationship
            {
                CanonicalCommandValue = result.CanonicalCommandValue,
                Relationship = new OrientationOutputRelationship
                {
                    OutputTile = ReadSemanticCoordinate(outputTile),
                    SourceFootprintOccupied = IsAnyFootprintTileOccupied(
                        map,
                        result.CandidateFootprint),
                    OutputTileOccupied = IsOccupied(map, outputTile),
                    OutputTileHighlightedExtractorTarget = IsHighlighted(
                        highlighted,
                        outputTile),
                    OutputTileIslandBuildingSurfaceAvailable =
                        IsIslandBuildingSurfaceAvailable(map, outputTile),
                    GeneralBuildingPlacementAvailable = null,
                    RoutingSurfaceAvailable = null
                }
            });
        }
        return current;
    }

    private static IReadOnlyList<OrientationCurrentOutputRelationship>
        BuildCurrentOutputRelationships(
            IMapModel map,
            IReadOnlyList<PlacementDiagnosticCell> highlighted,
            IReadOnlyList<OrientationSourceGeometryResult> results)
    {
        List<OrientationCurrentOutputRelationship> current =
            new List<OrientationCurrentOutputRelationship>();
        if (map == null || results == null)
        {
            return current;
        }
        for (int i = 0; i < results.Count; i++)
        {
            OrientationSourceGeometryResult result = results[i];
            if (result?.OutputTile == null)
            {
                continue;
            }
            GlobalTileCoordinate outputTile = new GlobalTileCoordinate(
                result.OutputTile.X,
                result.OutputTile.Y,
                checked((short)(result.OutputTile.Z ?? 0)));
            current.Add(new OrientationCurrentOutputRelationship
            {
                CanonicalCommandValue = result.CanonicalCommandValue,
                Relationship = new OrientationOutputRelationship
                {
                    OutputTile = ReadSemanticCoordinate(outputTile),
                    SourceFootprintOccupied = IsAnyFootprintTileOccupied(
                        map,
                        result.CandidateFootprint),
                    OutputTileOccupied = IsOccupied(map, outputTile),
                    OutputTileHighlightedExtractorTarget = IsHighlighted(
                        highlighted,
                        outputTile),
                    OutputTileIslandBuildingSurfaceAvailable =
                        IsIslandBuildingSurfaceAvailable(map, outputTile),
                    GeneralBuildingPlacementAvailable = null,
                    RoutingSurfaceAvailable = null
                }
            });
        }
        return current;
    }

    private static bool IsHighlighted(
        IReadOnlyList<PlacementDiagnosticCell> highlighted,
        GlobalTileCoordinate coordinate)
    {
        if (highlighted == null) return false;
        for (int i = 0; i < highlighted.Count; i++)
        {
            PlacementDiagnosticCell cell = highlighted[i];
            if (cell != null && cell.X == coordinate.x && cell.Y == coordinate.y &&
                (cell.Z ?? 0) == coordinate.z)
            {
                return true;
            }
        }
        return false;
    }

    private static bool CoordinatesEqual(SemanticCoordinate coordinate, GlobalTileCoordinate target)
    {
        return coordinate != null && coordinate.X == target.x && coordinate.Y == target.y &&
               (coordinate.Z ?? 0) == target.z;
    }

    private static GlobalTileCoordinate ToGlobalTileCoordinate(PlacementDiagnosticCell cell)
    {
        return new GlobalTileCoordinate(cell.X, cell.Y, checked((short)(cell.Z ?? 0)));
    }

    private void CompleteOrientationMutationGuard(
        OrientationAnalysisDiagnostic diagnostic,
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

    private static void AddOrientationReason(List<string> reasons, string reason)
    {
        if (!reasons.Contains(reason)) reasons.Add(reason);
    }
}
