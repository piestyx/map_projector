using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;
using UnityEngine;

namespace mapproj;

public partial class Main
{
    private const string MiniMinerInitiatorId = "ExtractorPlacementInitiator";
    private const string HalfDestroyerInitiatorId = "HalfDestroyerPlacementInitiator";
    private const string ConveyorInitiatorId = "ConveyorPathPlacementInitiator";
    private const string ExpectedPlacementDataType = "Game.Placement.Data.OverlappingPlacementData";

    private static bool TrySchedulePlacement(
        object runner, object input, RequestLedgerEntry ledger, string ledgerDirectory, ActionResult result)
    {
        MethodInfo execute = runner.GetType().GetMethod(
            "ExecutePlacementAction", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null, Type.EmptyTypes, null);
        if (execute == null ||
            !(TryGetPropertyValue(runner, "OnExecuteValidPlacement") is Core.Events.IEvent valid))
        {
            Rejected(result, "native_execution_unavailable");
            return false;
        }

        // The runner returns an action even if scheduling fails. Only the synchronous
        // valid-placement event confirms both a valid candidate and a successful schedule.
        bool scheduled = false;
        void Accepted() => scheduled = true;
        valid.Register(Accepted);
        try
        {
            SetBoolPropertyRequired(input, "Confirmed", true);
            MarkExecuting(ledger, ledgerDirectory);
            object action = execute.Invoke(runner, null);
            if (scheduled) return true;
            if (action == null) Rejected(result, "native_placement_not_scheduled");
            else
            {
                result.Disposition = "uncertain";
                result.Reason = "native_placement_not_confirmed";
            }
            return false;
        }
        finally
        {
            valid.TryUnregister(Accepted);
        }
    }

    private static bool IsExpectedModularPlacer(IEntityPlacer placer) =>
        placer?.GetType().FullName?.StartsWith(
            "Game.Interaction.EntitiesPlacement.ModularEntityPlacer`1",
            StringComparison.Ordinal) == true &&
        string.Equals(
            placer.PlacementDataType?.FullName,
            ExpectedPlacementDataType,
            StringComparison.Ordinal);

    private static bool TryResolveBuildingDefinitionGroup(
        IEntityPlacer placer,
        out IBuildingDefinitionGroup group,
        out IBuildingDefinition representingDefinition)
    {
        group = null;
        representingDefinition = TryGetFieldValueRecursive(placer?.PlacerData, "Definition") as
            IBuildingDefinition ?? TryGetPropertyValue(placer?.PlacerData, "Definition") as
            IBuildingDefinition;
        if (representingDefinition == null) return false;
        group = representingDefinition.CustomData.Get<IBuildingDefinitionGroup>();
        return group?.Definitions != null;
    }

    private static bool DefinitionBelongsToGroup(
        IBuildingDefinition candidate,
        IBuildingDefinitionGroup group)
    {
        if (candidate == null || group?.Definitions == null) return false;
        for (int index = 0; index < group.Definitions.Count; index++)
            if (ReferenceEquals(candidate, group.Definitions[index]) ||
                candidate.Id == group.Definitions[index].Id)
                return true;
        return false;
    }

    private static object ExtractPlacementInput(PlacementInputHolder holder) =>
        TryGetFieldValueRecursive(holder, "Input");

    private static bool IsExpectedSingleBuildingInput(object input)
    {
        Type type = input?.GetType();
        if (type == null || !type.IsGenericType ||
            type.GetGenericTypeDefinition().FullName != "LinePlacementInput`3") return false;
        Type[] arguments = type.GetGenericArguments();
        return arguments.Length == 3 &&
               arguments[0].FullName == "Game.Core.Coordinates.GlobalTileCoordinate" &&
               arguments[1].FullName == "TileDirection" &&
               arguments[2].FullName == "Game.Core.Coordinates.GlobalTilePivot";
    }

    private static void PopulateSingleBuildingInput(
        object input,
        GlobalTileCoordinate coordinate,
        GridRotation rotation)
    {
        MethodInfo update = input.GetType().GetMethod(
            "UpdateDraggedPosition",
            BindingFlags.Public | BindingFlags.Instance,
            null,
            new[] { typeof(GlobalTileCoordinate) },
            null);
        if (update == null) throw new MissingMethodException(input.GetType().FullName, "UpdateDraggedPosition");
        SetPropertyRequired(input, "PreferredRotation", rotation);
        SetBoolPropertyRequired(input, "IsFlipped", false);
        SetBoolPropertyRequired(input, "UseForce", false);
        SetBoolPropertyRequired(input, "Confirmed", false);
        SetBoolPropertyRequired(input, "Cancelled", false);
        update.Invoke(input, new object[] { coordinate });
        SetBoolPropertyRequired(input, "StartedPlacement", true);
    }

    private static void InvokeProcessors(
        IEntityPlacer placer,
        IPlacementData data,
        IPlacementErrors errors,
        IMapModel map)
    {
        MethodInfo process = placer.GetType().GetMethod(
            "ProcessPlacementProcessors", BindingFlags.NonPublic | BindingFlags.Instance);
        if (process == null)
            throw new MissingMethodException(placer.GetType().FullName, "ProcessPlacementProcessors");
        process.Invoke(placer, new object[] { data, errors, map, map.Layout.ToModel() });
    }

    private static bool TryParseRotation(string value, out GridRotation rotation)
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

    private static GridRotation RotationForDirection(string value)
    {
        switch (value)
        {
            case "East": return GridRotation.NoRotate;
            case "South": return GridRotation.RotateCW;
            case "West": return GridRotation.Rotate180;
            case "North": return GridRotation.RotateCCW;
            default: throw new FormatException("unsupported direction");
        }
    }

    private static TileDirection TileDirectionFor(string value)
    {
        switch (value)
        {
            case "East": return TileDirection.East;
            case "South": return TileDirection.South;
            case "West": return TileDirection.West;
            case "North": return TileDirection.North;
            default: throw new FormatException("unsupported direction");
        }
    }

    private static GlobalTileCoordinate ToGlobal(Coordinate coordinate) =>
        new GlobalTileCoordinate(coordinate.X, coordinate.Y, checked((short)coordinate.Z));

    private static void PopulateConveyorInput(
        object inputObject,
        IPathPlacementInput<GlobalTileCoordinate, GlobalTilePivot, TileDirection> input,
        NativeConveyorRouteEncoding encoding)
    {
        input.SegmentsStack.Clear();
        for (int index = 0; index < encoding.Segments.Count; index++)
        {
            NativeConveyorRouteSegment segment = encoding.Segments[index];
            input.SegmentsStack.Push(
                new PathPlacementInputSegment<GlobalTilePivot, TileDirection>(
                    new GlobalTilePivot(
                        ToGlobal(segment.Start),
                        TileDirectionFor(segment.StartDirection)),
                    new GlobalTilePivot(
                        ToGlobal(segment.End),
                        TileDirectionFor(segment.EndDirection)),
                    TileDirectionFor(segment.Direction)));
        }
        SetBoolPropertyRequired(inputObject, "UseForce", false);
        SetBoolPropertyRequired(inputObject, "Cancelled", false);
        SetBoolPropertyRequired(inputObject, "Confirmed", false);
        SetBoolPropertyRequired(inputObject, "StartedDragging", true);
    }

    private static bool TryResolveNativeBeltDefinitions(
        IEntityPlacer placer,
        out HashSet<string> definitionIds)
    {
        definitionIds = new HashSet<string>(StringComparer.Ordinal);
        if (!(TryGetPropertyValue(placer, "PlacementProcessors") is IEnumerable processors))
            return false;
        foreach (object processor in processors)
        {
            string processorType = processor?.GetType().FullName;
            if (processorType?.IndexOf(
                    "PathAnchorsAndFillingProcessor", StringComparison.Ordinal) < 0 &&
                processorType?.IndexOf(
                    "PathLiftingProcessor", StringComparison.Ordinal) < 0) continue;
            object finder = TryGetFieldValueRecursive(processor, "MatchingDefinitionFinder") ??
                            TryGetPropertyValue(processor, "MatchingDefinitionFinder");
            if (!(TryGetPropertyValue(finder, "Definitions") is IEnumerable definitions)) continue;
            foreach (object item in definitions)
                if (item is IBuildingDefinition definition &&
                    !string.IsNullOrWhiteSpace(definition.Id.Name))
                    definitionIds.Add(definition.Id.Name);
        }
        return definitionIds.Count > 0;
    }

    private static bool IsNativeConveyorDefinition(
        ISet<string> pathDefinitions,
        string definitionId) =>
        pathDefinitions.Contains(definitionId) ||
        string.Equals(
            definitionId,
            "BeltPortSenderInternalVariant",
            StringComparison.Ordinal) ||
        string.Equals(
            definitionId,
            "BeltPortReceiverInternalVariant",
            StringComparison.Ordinal);
}
