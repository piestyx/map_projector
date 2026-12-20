using System;
using System.Collections.Generic;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;

namespace mapproj;

public partial class Main
{
    private ActionResult ExecuteSingleBuildingPlacement(
        ActionRequest request,
        string initiatorId,
        string reasonPrefix,
        string completedReason,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        Coordinate coordinate = request.Parameters.Coordinate;
        if (!TryParseRotation(request.Parameters.Orientation, out GridRotation rotation))
            return Rejected(result, "invalid_orientation");
        object initiatorValue = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            initiatorId);
        if (!(initiatorValue is IPlacementInitiator initiator) ||
            !initiator.CanStartPlacement() || initiator.IsPlacing)
            return Rejected(result, reasonPrefix + "_tool_unavailable");
        object placerValue = TryGetFieldValueRecursive(initiatorValue, "Placer") ??
                             TryGetPropertyValue(initiatorValue, "Placer");
        object runnerValue = TryGetFieldValueRecursive(initiatorValue, "PlacementRunner") ??
                             TryGetPropertyValue(initiatorValue, "PlacementRunner");
        if (!(placerValue is IEntityPlacer placer) ||
            !(runnerValue is IEntityPlacementRunner runner) ||
            !IsExpectedModularPlacer(placer) ||
            !TryResolveBuildingDefinitionGroup(
                placer, out IBuildingDefinitionGroup group, out _))
            return Rejected(result, reasonPrefix + "_native_placer_unavailable");
        if (!TryGetBoolProperty(runnerValue, "HasActivePlacer", out bool active) || active)
            return Rejected(result, "placement_runner_busy");

        IPlacementData data = null;
        bool started = false;
        try
        {
            runner.StartPlacement(placer, false, rotation);
            started = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer current, out data) ||
                !ReferenceEquals(current, placer) || !(data is OverlappingPlacementData))
                return Rejected(result, reasonPrefix + "_placement_data_unavailable");
            object input = ExtractPlacementInput(placer.PlacementInput);
            if (!IsExpectedSingleBuildingInput(input))
                return Rejected(result, reasonPrefix + "_input_unavailable");
            PopulateSingleBuildingInput(input, ToGlobal(coordinate), rotation);
            object errorsValue = TryGetFieldValueRecursive(runnerValue, "PlacementErrors");
            object mapValue = TryGetFieldValueRecursive(runnerValue, "Map") ??
                              TryGetCurrentMapHandle();
            if (!(errorsValue is IPlacementErrors errors) || !(mapValue is IMapModel map))
                return Rejected(result, reasonPrefix + "_validation_unavailable");
            data.Clear();
            errors.ClearFlaggedErrors();
            InvokeProcessors(placer, data, errors, map);
            List<BuildingPlacement> buildings = new List<BuildingPlacement>();
            List<IslandPlacement> islands = new List<IslandPlacement>();
            data.GetAllBuildings(buildings);
            data.GetAllIslands(islands);
            if (buildings.Count != 1 || islands.Count != 0)
                return Rejected(result, reasonPrefix + "_candidate_mismatch");
            BuildingPlacement candidate = buildings[0];
            GlobalTileTransform transform = candidate.Descriptor.Transform;
            bool placeable = candidate.PlacementAllowability !=
                                 PlacementAllowability.InvalidPlacement &&
                             candidate.PlacementAllowability !=
                                 PlacementAllowability.ValidPlacementButRequiresAcknowledge &&
                             BuildingPlacementFeedbackExtensions.WillBePlaced(
                                 candidate.PlacementAllowability);
            if (!DefinitionBelongsToGroup(candidate.Descriptor.Definition, group) ||
                transform.Position != ToGlobal(coordinate) || transform.Rotation != rotation ||
                !placeable || !data.CanAfford || !data.CanAffordBlueprintCost ||
                !data.CanFitChunkLimit ||
                CountCollection(TryGetPropertyValue(
                    data, "ExtraBuildingsToRemovePositions")) != 0 ||
                CountCollection(TryGetPropertyValue(
                    data, "ExtraIslandsToRemovePositions")) != 0 ||
                GatherPlacementErrors(errors).Count != 0)
                return Rejected(result, reasonPrefix + "_native_validation_failed");
            if (!TrainingFootprintAllowed(candidate.Descriptor.Definition, transform))
                return Rejected(result, "outside_training_region");
            if (!CanExecute(request, result)) return result;
            if (!TrySchedulePlacement(runnerValue, input, ledger, ledgerDirectory, result))
                return result;
            result.Disposition = "completed";
            result.Reason = completedReason;
            result.AffectedEntityCount = 1;
            result.AffectedCoordinates.Add(coordinate);
            return result;
        }
        finally
        {
            if (started) runner.StopPlacement(placer);
        }
    }
}
