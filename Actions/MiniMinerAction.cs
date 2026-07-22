using System;
using System.Collections.Generic;
using System.Reflection;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;

namespace mapproj;

public partial class Main
{
    private ActionResult ExecuteMiniMiner(
        ActionRequest request,
        GameSnapshot snapshot,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        Coordinate coordinate = request.Parameters.Coordinate;
        ExtractorOptionSnapshot option = snapshot.ExtractorOptions.Find(item =>
            item.Coordinate.Key == coordinate.Key &&
            item.Orientation == request.Parameters.Orientation &&
            item.ResourceValid && item.PlacementValid && !item.Occupied);
        if (option == null) return Rejected(result, "extractor_option_not_placeable");
        if (!TryParseRotation(request.Parameters.Orientation, out GridRotation rotation))
            return Rejected(result, "invalid_orientation");
        object initiatorValue = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            MiniMinerInitiatorId);
        if (!(initiatorValue is IPlacementInitiator initiator) ||
            !initiator.CanStartPlacement() || initiator.IsPlacing)
            return Rejected(result, "mini_miner_tool_unavailable");
        object placerValue = TryGetFieldValueRecursive(initiatorValue, "Placer") ??
                             TryGetPropertyValue(initiatorValue, "Placer");
        object runnerValue = TryGetFieldValueRecursive(initiatorValue, "PlacementRunner") ??
                             TryGetPropertyValue(initiatorValue, "PlacementRunner");
        if (!(placerValue is IEntityPlacer placer) ||
            !(runnerValue is IEntityPlacementRunner runner) ||
            !IsExpectedModularPlacer(placer) ||
            !TryResolveExtractorDefinitionGroup(
                placer, out IBuildingDefinitionGroup group, out _))
            return Rejected(result, "mini_miner_native_placer_unavailable");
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
                return Rejected(result, "mini_miner_placement_data_unavailable");
            object input = ExtractPlacementInput(placer.PlacementInput);
            if (!IsExpectedExtractorInput(input))
                return Rejected(result, "mini_miner_input_unavailable");
            PopulateExtractorInput(input, ToGlobal(coordinate), rotation);
            object errorsValue = TryGetFieldValueRecursive(runnerValue, "PlacementErrors");
            object mapValue = TryGetFieldValueRecursive(runnerValue, "Map") ??
                              TryGetCurrentMapHandle();
            if (!(errorsValue is IPlacementErrors errors) || !(mapValue is IMapModel map))
                return Rejected(result, "mini_miner_validation_unavailable");
            data.Clear();
            errors.ClearFlaggedErrors();
            InvokeProcessors(placer, data, errors, map);
            List<BuildingPlacement> buildings = new List<BuildingPlacement>();
            List<IslandPlacement> islands = new List<IslandPlacement>();
            data.GetAllBuildings(buildings);
            data.GetAllIslands(islands);
            if (buildings.Count != 1 || islands.Count != 0)
                return Rejected(result, "mini_miner_candidate_mismatch");
            BuildingPlacement candidate = buildings[0];
            GlobalTileTransform transform = candidate.Descriptor.Transform;
            bool placeable = candidate.PlacementAllowability != PlacementAllowability.InvalidPlacement &&
                             candidate.PlacementAllowability !=
                                 PlacementAllowability.ValidPlacementButRequiresAcknowledge &&
                             BuildingPlacementFeedbackExtensions.WillBePlaced(
                                 candidate.PlacementAllowability);
            if (!DefinitionBelongsToGroup(candidate.Descriptor.Definition, group) ||
                transform.Position != ToGlobal(coordinate) || transform.Rotation != rotation ||
                !placeable || !data.CanAfford || !data.CanAffordBlueprintCost ||
                !data.CanFitChunkLimit ||
                CountCollection(TryGetPropertyValue(data, "ExtraBuildingsToRemovePositions")) != 0 ||
                CountCollection(TryGetPropertyValue(data, "ExtraIslandsToRemovePositions")) != 0 ||
                GatherPlacementErrors(errors).Count != 0)
                return Rejected(result, "mini_miner_native_validation_failed");
            if (!CreatorControl.IsRunning(LegacyBridgeRoot, out string controlReason))
                return Rejected(result, controlReason);
            MethodInfo execute = runnerValue.GetType().GetMethod(
                "ExecutePlacementAction",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (execute == null) return Rejected(result, "native_execution_unavailable");
            SetBoolPropertyRequired(input, "Confirmed", true);
            MarkExecuting(ledger, ledgerDirectory);
            execute.Invoke(runnerValue, null);
            result.Disposition = "completed";
            result.Reason = "native_mini_miner_action_scheduled";
            result.AffectedEntityCount = 1;
            result.AffectedCoordinates.Add(coordinate);
            return result;
        }
        finally
        {
            if (started) runner.StopPlacement(placer);
        }
    }

    private static ActionResult NewResult(ActionRequest request) => new ActionResult
    {
        RequestId = request.RequestId,
        Action = request.Action,
        Disposition = "failed",
        Reason = "native_action_failed"
    };

    private static ActionResult Rejected(ActionResult result, string reason)
    {
        result.Disposition = "rejected";
        result.Reason = reason;
        return result;
    }
}

