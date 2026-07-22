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
    private ActionResult ExecuteConveyorRoute(
        ActionRequest request,
        GameSnapshot snapshot,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        NativeConveyorRouteEncoding encoding;
        try
        {
            encoding = ConveyorRouteEncoding.Build(
                request.Parameters,
                snapshot.IslandTransitions);
        }
        catch (FormatException)
        {
            return Rejected(result, "conveyor_route_encoding_invalid");
        }
        object initiatorValue = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            ConveyorInitiatorId);
        if (!(initiatorValue is IPlacementInitiator initiator) ||
            !initiator.CanStartPlacement() || initiator.IsPlacing)
            return Rejected(result, "conveyor_tool_unavailable");
        object placerValue = TryGetFieldValueRecursive(initiatorValue, "Placer") ??
                             TryGetPropertyValue(initiatorValue, "Placer");
        object runnerValue = TryGetFieldValueRecursive(initiatorValue, "PlacementRunner") ??
                             TryGetPropertyValue(initiatorValue, "PlacementRunner");
        if (!(placerValue is IEntityPlacer placer) ||
            !(runnerValue is IEntityPlacementRunner runner) ||
            !IsExpectedModularPlacer(placer))
            return Rejected(result, "conveyor_native_placer_unavailable");
        if (!TryGetBoolProperty(runnerValue, "HasActivePlacer", out bool active) || active)
            return Rejected(result, "placement_runner_busy");

        IPlacementData data = null;
        bool started = false;
        try
        {
            runner.StartPlacement(
                placer,
                false,
                RotationForDirection(request.Parameters.StartDirection));
            started = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer current, out data) ||
                !ReferenceEquals(current, placer) || !(data is OverlappingPlacementData))
                return Rejected(result, "conveyor_placement_data_unavailable");
            object inputValue = ExtractPlacementInput(placer.PlacementInput);
            if (!(inputValue is
                    IPathPlacementInput<GlobalTileCoordinate, GlobalTilePivot, TileDirection> input))
                return Rejected(result, "conveyor_input_unavailable");
            PopulateConveyorInput(inputValue, input, encoding);
            object errorsValue = TryGetFieldValueRecursive(runnerValue, "PlacementErrors");
            object mapValue = TryGetFieldValueRecursive(runnerValue, "Map") ??
                              TryGetCurrentMapHandle();
            if (!(errorsValue is IPlacementErrors errors) || !(mapValue is IMapModel map))
                return Rejected(result, "conveyor_validation_unavailable");
            data.Clear();
            errors.ClearFlaggedErrors();
            InvokeProcessors(placer, data, errors, map);
            if (!TryResolveNativeBeltDefinitions(placer, out HashSet<string> definitions))
                return Rejected(result, "conveyor_definition_family_unavailable");
            List<BuildingPlacement> buildings = new List<BuildingPlacement>();
            List<IslandPlacement> islands = new List<IslandPlacement>();
            data.GetAllBuildings(buildings);
            data.GetAllIslands(islands);
            if (buildings.Count == 0 || islands.Count != 0 ||
                !data.CanAfford || !data.CanAffordBlueprintCost || !data.CanFitChunkLimit ||
                CountCollection(TryGetPropertyValue(data, "ExtraBuildingsToRemovePositions")) != 0 ||
                CountCollection(TryGetPropertyValue(data, "ExtraIslandsToRemovePositions")) != 0 ||
                GatherPlacementErrors(errors).Count != 0)
                return Rejected(result, "conveyor_native_validation_failed");
            if (encoding.FloorTransitions.Count != 0 &&
                !HasNativeLiftPlacements(buildings, encoding.FloorTransitions))
                return Rejected(result, "conveyor_floor_transition_not_realised");
            for (int index = 0; index < buildings.Count; index++)
            {
                BuildingPlacement building = buildings[index];
                GlobalTileCoordinate position = building.Descriptor.Transform.Position;
                string key = position.x + ":" + position.y + ":" + position.z;
                bool placeable = building.PlacementAllowability !=
                                     PlacementAllowability.InvalidPlacement &&
                                 building.PlacementAllowability !=
                                     PlacementAllowability.ValidPlacementButRequiresAcknowledge &&
                                 BuildingPlacementFeedbackExtensions.WillBePlaced(
                                     building.PlacementAllowability);
                if (!encoding.RequestedCoordinateKeys.Contains(key) ||
                    !IsNativeConveyorDefinition(
                        definitions,
                        building.Descriptor.Definition?.Id.Name) || !placeable)
                    return Rejected(result, "conveyor_candidate_mismatch");
                result.AffectedCoordinates.Add(Coordinate.At(position.x, position.y, position.z));
            }
            if (!CreatorControl.IsRunning(LegacyBridgeRoot, out string controlReason))
                return Rejected(result, controlReason);
            MethodInfo execute = runnerValue.GetType().GetMethod(
                "ExecutePlacementAction",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (execute == null) return Rejected(result, "native_execution_unavailable");
            SetBoolPropertyRequired(inputValue, "Confirmed", true);
            MarkExecuting(ledger, ledgerDirectory);
            execute.Invoke(runnerValue, null);
            result.Disposition = "completed";
            result.Reason = "native_conveyor_action_scheduled";
            result.AffectedEntityCount = buildings.Count;
            return result;
        }
        finally
        {
            if (started) runner.StopPlacement(placer);
        }
    }

    private static bool HasNativeLiftPlacements(
        IReadOnlyList<BuildingPlacement> buildings,
        IReadOnlyList<FloorTransitionAction> transitions)
    {
        List<NativePlacementFact> facts = new List<NativePlacementFact>();
        for (int index = 0; index < buildings.Count; index++)
        {
            BuildingPlacement building = buildings[index];
            GlobalTileCoordinate position = building.Descriptor.Transform.Position;
            facts.Add(new NativePlacementFact
            {
                Coordinate = Coordinate.At(position.x, position.y, position.z),
                Definition = building.Descriptor.Definition?.Id.Name,
                DefinitionType = building.Descriptor.Definition?.GetType().Name
            });
        }
        return ConveyorLiftRealisation.HasAll(facts, transitions);
    }
}
