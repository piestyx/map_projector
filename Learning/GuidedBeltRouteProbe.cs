using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;

namespace mapproj;

public partial class Main
{
    private const string BeltConnectionTutorialStep = "tutorial.TSExtractorBelts_3_ConnectExtractors";
    private const string HalfDestroyerSplitBeltTutorialStep =
        "tutorial.TSHalfDestroyers_2_ConnectHalfDestroyersToExtractors";
    private const string HalfDestroyerMergeBeltTutorialStep =
        "tutorial.TSFirstMilestoneDelivery_1_CompleteMilestoneDelivery";
    private const int MaxGuidedBeltRouteEntries = 128;

    // The belt tutorial renders its expected buildings from TutorialPendingBuildingsWorldIndicator.
    // Its Entry sequence is the native tutorial-owned, world-space route definition; no HUD or
    // screen-space coordinates are used here.
    private GuidedBeltRouteSurface ProbeGuidedBeltRoute(
        object tutorialManager,
        LearningTutorialSurface tutorial)
    {
        GuidedBeltRouteSurface result = GuidedBeltRouteSurface.AttemptedUnavailable();
        if (tutorial == null ||
            (tutorial.StepId != BeltConnectionTutorialStep &&
             tutorial.StepId != HalfDestroyerSplitBeltTutorialStep &&
             tutorial.StepId != HalfDestroyerMergeBeltTutorialStep))
        {
            result.Limitation = "belt_connection_tutorial_not_active";
            return result;
        }

        result.TutorialStepId = tutorial.StepId;
        result.PlacementInitiatorId = "ConveyorPathPlacementInitiator";
        result.BeltDefinitionId = "BeltDefaultVariant";
        result.CoordinateSpace = "global_tile";

        object currentStep = TryGetPropertyValue(tutorialManager, "CurrentMainStep");
        object executors = TryGetPropertyValue(currentStep, "TutorialStepExecutors");
        if (!(executors is IEnumerable enumerable))
        {
            result.Limitation = "tutorial_step_executors_unavailable";
            return result;
        }

        List<string> inspectedTypes = new List<string>();
        foreach (object executor in enumerable)
        {
            if (executor == null)
            {
                continue;
            }

            string executorType = GetSimpleTypeName(executor.GetType().FullName);
            if (IsPendingBuildingsRouteOwner(executorType))
            {
                inspectedTypes.Add(executorType);
                if (TryReadPendingBeltRoute(executor, executorType, result))
                {
                    return result;
                }
            }
        }

        if (inspectedTypes.Count == 0)
        {
            result.Limitation = "native_pending_buildings_route_owner_not_present";
        }
        else if (result.Limitation == null)
        {
            result.Limitation =
                "native_pending_buildings_route_unavailable:" + string.Join(",", inspectedTypes);
        }
        return result;
    }

    private static bool IsPendingBuildingsRouteOwner(string typeName)
    {
        return typeName == "TSE_PendingBuildingsDrawer" ||
               typeName == "TSE_CheckIfTilesHaveThisBuilding" ||
               typeName == "TSE_CheckIfChunksHaveThisBuilding" ||
               typeName == "TSE_CheckIfRelativeTilesHaveThisBuilding";
    }

    private static bool TryReadPendingBeltRoute(
        object executor,
        string executorType,
        GuidedBeltRouteSurface result)
    {
        // TSE_PendingBuildingsDrawer retains the configured sequence directly. Check executors
        // populate their indicator with the current missing route entries during evaluation.
        if (executorType == "TSE_PendingBuildingsDrawer")
        {
            object configuredEntries = TryGetFieldValueRecursive(executor, "Entries");
            if (TryReadPendingBeltRouteEntries(
                    configuredEntries,
                    "TutorialStep.TSE_PendingBuildingsDrawer.Entries",
                    result,
                    out string configuredReason))
            {
                return true;
            }
            result.Limitation = "configured_entries_" + configuredReason;
        }

        object indicator = TryGetFieldValueRecursive(executor, "Indicator");
        object indicatorEntries = TryGetFieldValueRecursive(indicator, "Entries");
        bool read = TryReadPendingBeltRouteEntries(
            indicatorEntries,
            "TutorialStep." + executorType +
            ".TutorialPendingBuildingsWorldIndicator.Entries",
            result,
            out string indicatorReason);
        if (!read)
        {
            result.Limitation = (result.Limitation == null ? "" : result.Limitation + ";") +
                                "indicator_entries_" + indicatorReason;
        }
        return read;
    }

    private static bool TryReadPendingBeltRouteEntries(
        object entries,
        string sourceSignal,
        GuidedBeltRouteSurface result,
        out string reason)
    {
        reason = null;
        if (!(entries is IEnumerable enumerable))
        {
            reason = "unavailable";
            return false;
        }

        List<HighlightTargetCell> expectedCells = new List<HighlightTargetCell>();
        List<GuidedBeltExpectedBuilding> expectedBuildings = new List<GuidedBeltExpectedBuilding>();
        List<string> definitions = new List<string>();
        StringBuilder nativeEntries = new StringBuilder();
        int entryCount = 0;
        foreach (object entry in enumerable)
        {
            if (++entryCount > MaxGuidedBeltRouteEntries)
            {
                reason = "too_many";
                return false;
            }

            object definition = TryGetFieldValueRecursive(entry, "Definition") ??
                                TryGetPropertyValue(entry, "Definition");
            string currentDefinition = TryReadStableId(definition);
            if (!IsConveyorRouteDefinition(currentDefinition))
            {
                reason = "non_conveyor_definition_at_" + entryCount + ":" +
                         (string.IsNullOrWhiteSpace(currentDefinition)
                             ? "unresolved"
                             : currentDefinition);
                return false;
            }

            object transform = TryGetFieldValueRecursive(entry, "Transform") ??
                               TryGetPropertyValue(entry, "Transform");
            if (!TryReadTransformCoordinate(transform, sourceSignal, out HighlightTargetCell cell) ||
                cell.Z == null || cell.CoordinateSpace != "global_tile")
            {
                reason = "transform_unavailable";
                return false;
            }
            object rotation = TryGetFieldValueRecursive(transform, "Rotation") ??
                              TryGetPropertyValue(transform, "Rotation");
            if (nativeEntries.Length < 1800)
            {
                if (nativeEntries.Length > 0) nativeEntries.Append('|');
                nativeEntries.Append(currentDefinition)
                    .Append('@').Append(cell.X).Append(',').Append(cell.Y).Append(',')
                    .Append(cell.Z.Value).Append(':').Append(rotation?.ToString() ?? "rotation_unavailable");
            }
            if (expectedCells.Count == 0 ||
                RouteCellKey(expectedCells[expectedCells.Count - 1]) != RouteCellKey(cell))
            {
                string rotationName = rotation?.ToString();
                if (string.IsNullOrWhiteSpace(rotationName))
                {
                    reason = "rotation_unavailable";
                    return false;
                }
                expectedCells.Add(cell);
                definitions.Add(currentDefinition);
                expectedBuildings.Add(new GuidedBeltExpectedBuilding
                {
                    DefinitionId = currentDefinition,
                    Coordinate = cell,
                    Rotation = rotationName,
                    NativeInputDirection = ReadSingleInputDirection(definition, transform),
                    NativeOutputDirection = ReadSingleOutputDirection(definition, transform)
                });
            }
        }

        if (entryCount == 0)
        {
            reason = "empty";
            return false;
        }
        if (expectedCells.Count < 2)
        {
            reason = "fewer_than_two_points";
            return false;
        }
        // This tutorial stores the merge previews from the final merger back to the source belt.
        // Native path placement consumes the opposite traversal: the endpoint with one input is
        // the drag start and the endpoint with one output is the drag end. Preserve every native
        // transform while orienting only the ordered path controls to that proven lifecycle.
        if (result.TutorialStepId == HalfDestroyerMergeBeltTutorialStep &&
            expectedBuildings[0].NativeInputDirection == null &&
            expectedBuildings[0].NativeOutputDirection != null &&
            expectedBuildings[expectedBuildings.Count - 1].NativeInputDirection != null &&
            expectedBuildings[expectedBuildings.Count - 1].NativeOutputDirection != null)
        {
            expectedCells.Reverse();
            definitions.Reverse();
            expectedBuildings.Reverse();
        }

        // Preserve the exact tutorial-owned final topology even when it cannot be represented
        // as one path input. This lets the caller distinguish a single route from native branches.
        result.ExpectedBuildings = expectedBuildings;
        result.SourceSignal = sourceSignal;
        if (!TryBuildNativePathControls(
                expectedCells,
                definitions,
                out List<HighlightTargetCell> points,
                out List<HighlightTargetCell> anchors))
        {
            reason = "non_contiguous_order:native_entries=" + nativeEntries;
            return false;
        }
        TileDirection? nativeStartInputDirection = expectedBuildings[0].NativeInputDirection;
        TileDirection? nativeEndOutputDirection =
            expectedBuildings[expectedBuildings.Count - 1].NativeOutputDirection;
        if (nativeStartInputDirection == null)
        {
            reason = "start_input_connector_direction_unavailable:native_entries=" + nativeEntries;
            return false;
        }
        if (nativeEndOutputDirection == null)
        {
            reason = "terminal_route_direction_unavailable:native_entries=" + nativeEntries;
            return false;
        }

        result.Available = true;
        result.Complete = true;
        result.Points = points;
        result.Anchors = anchors;
        result.ExpectedBuildings = expectedBuildings;
        result.NativeStartInputDirection = nativeStartInputDirection;
        result.NativeEndOutputDirection = nativeEndOutputDirection;
        result.SourceSignal = sourceSignal;
        result.Limitation = null;
        return true;
    }

    private static TileDirection? ReadSingleInputDirection(
        object definitionObject,
        object transformObject)
    {
        if (!(definitionObject is IBuildingDefinition definition) ||
            !(transformObject is GlobalTileTransform transform))
            return null;
        IBuildingConnectorData connectorData = definition.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemInput> connectors =
            connectorData?.BuildingConnectorsOfType<BuildingItemInput>();
        if (connectors == null || connectors.Count != 1)
            return null;
        GlobalTilePivot connector = connectors[0].Pivot(transform);
        return BuildingConnectorExtensions.CounterpartConnector(connector).Direction;
    }

    private static TileDirection? TryReadRouteDirection(
        HighlightTargetCell start,
        HighlightTargetCell end)
    {
        int dx = end.X - start.X;
        int dy = end.Y - start.Y;
        int dz = (end.Z ?? 0) - (start.Z ?? 0);
        if (dx > 0 && dy == 0 && dz == 0) return TileDirection.East;
        if (dx < 0 && dy == 0 && dz == 0) return TileDirection.West;
        if (dx == 0 && dy > 0 && dz == 0) return TileDirection.South;
        if (dx == 0 && dy < 0 && dz == 0) return TileDirection.North;
        return null;
    }

    private static TileDirection? ReadSingleOutputDirection(
        object definitionObject,
        object transformObject)
    {
        if (!(definitionObject is IBuildingDefinition definition) ||
            !(transformObject is GlobalTileTransform transform))
            return null;
        IBuildingConnectorData connectorData = definition.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemOutput> connectors =
            connectorData?.BuildingConnectorsOfType<BuildingItemOutput>();
        if (connectors == null || connectors.Count != 1)
            return null;
        return connectors[0].Pivot(transform).Direction;
    }

    private static bool IsConveyorRouteDefinition(string definitionId)
    {
        return !string.IsNullOrWhiteSpace(definitionId) &&
               (definitionId.IndexOf("Belt", StringComparison.OrdinalIgnoreCase) >= 0 ||
                definitionId.IndexOf("Merger", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(
                    definitionId,
                    "Splitter1To2LInternalVariant",
                    StringComparison.Ordinal) ||
                string.Equals(
                    definitionId,
                    "Splitter1To2LInternalVariantMirrored",
                    StringComparison.Ordinal));
    }

    private static bool TryBuildNativePathControls(
        IReadOnlyList<HighlightTargetCell> expectedCells,
        IReadOnlyList<string> definitions,
        out List<HighlightTargetCell> points,
        out List<HighlightTargetCell> anchors)
    {
        points = new List<HighlightTargetCell>();
        anchors = new List<HighlightTargetCell>();
        if (expectedCells == null || definitions == null || expectedCells.Count < 2 ||
            definitions.Count != expectedCells.Count)
        {
            return false;
        }

        points.Add(expectedCells[0]);
        int previousDx = 0;
        int previousDy = 0;
        int previousDz = 0;
        for (int i = 1; i < expectedCells.Count; i++)
        {
            int rawDx = expectedCells[i].X - expectedCells[i - 1].X;
            int rawDy = expectedCells[i].Y - expectedCells[i - 1].Y;
            int rawDz = (expectedCells[i].Z ?? 0) - (expectedCells[i - 1].Z ?? 0);
            if (rawDz != 0 || (rawDx == 0 && rawDy == 0) || (rawDx != 0 && rawDy != 0))
            {
                return false;
            }
            int distance = Math.Abs(rawDx) + Math.Abs(rawDy);
            if (distance > 1 &&
                !(definitions[i - 1].IndexOf("BeltPortSender", StringComparison.OrdinalIgnoreCase) >= 0 &&
                  definitions[i].IndexOf("BeltPortReceiver", StringComparison.OrdinalIgnoreCase) >= 0))
                return false;
            int dx = Math.Sign(rawDx);
            int dy = Math.Sign(rawDy);
            int dz = 0;
            if (i > 1 && (dx != previousDx || dy != previousDy || dz != previousDz))
            {
                anchors.Add(expectedCells[i - 1]);
                points.Add(expectedCells[i - 1]);
            }
            previousDx = dx;
            previousDy = dy;
            previousDz = dz;
        }
        points.Add(expectedCells[expectedCells.Count - 1]);
        return true;
    }

    private static string RouteCellKey(HighlightTargetCell cell)
    {
        return cell.X + ":" + cell.Y + ":" + (cell.Z ?? 0);
    }
}
