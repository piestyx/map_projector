using System;
using System.Collections.Generic;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using ShapezShifter.Kit;

namespace mapproj;

public partial class Main
{
    private ActionResult ExecuteDeleteBuilding(
        ActionRequest request,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        if (!(TryGetCurrentMapHandle() is IMapModel map))
            return Rejected(result, "map_unavailable");
        Coordinate requested = request.Parameters.Coordinate;
        GlobalTileCoordinate coordinate = ToGlobal(requested);
        if (!map.TryGetBuilding(coordinate, out BuildingModel building))
            return Rejected(result, "deletion_target_absent");
        string definition = building.Definition?.Id.Name;
        if (!string.Equals(
                definition, request.Parameters.ExpectedDefinition, StringComparison.Ordinal))
            return Rejected(result, "deletion_target_changed");
        object initiator = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            MiniMinerInitiatorId);
        object runner = TryGetFieldValueRecursive(initiator, "PlacementRunner") ??
                        TryGetPropertyValue(initiator, "PlacementRunner");
        object playerActionsValue = TryGetFieldValueRecursive(runner, "PlayerActions") ??
                                    TryGetFieldValueRecursive(
                                        TryGetPlayerInteractionOrchestrator(), "PlayerActions");
        if (!(playerActionsValue is PlayerActionManager playerActions) ||
            !(TryGetFieldValueRecursive(playerActions, "InteractionMode") is IInteractionMode mode))
            return Rejected(result, "deletion_action_manager_unavailable");
        ModifyBuildingsPayload payload = new ModifyBuildingsPayload(
            new List<DeleteBuildingPayload> { new DeleteBuildingPayload(building, false) });
        ActionModifyBuildings action = new ActionModifyBuildings(
            map, GameHelper.Core.LocalPlayer, payload, false);
        if (!action.IsPossible(mode)) return Rejected(result, "native_deletion_not_allowed");
        if (!CreatorControl.IsRunning(LegacyBridgeRoot, out string controlReason))
            return Rejected(result, controlReason);
        MarkExecuting(ledger, ledgerDirectory);
        if (!playerActions.TryScheduleAction(action))
            return Rejected(result, "native_deletion_not_scheduled");
        result.Disposition = "completed";
        result.Reason = "native_deletion_action_scheduled";
        result.AffectedEntityCount = 1;
        result.AffectedCoordinates.Add(requested);
        return result;
    }
}

