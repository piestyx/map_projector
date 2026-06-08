using System;
using System.Collections;
using System.Collections.Generic;

namespace mapproj;

public partial class Main
{
    private SpatialSubstrateStatus ProbeSpatialSubstrate(RuntimeStatus runtime)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return SpatialSubstrateStatus.SkippedNotInGameplay();
        }

        SpatialSubstrateStatus substrate = SpatialSubstrateStatus.AttemptedStatus();
        try
        {
            object map = TryGetCurrentMapHandle();
            if (map == null)
            {
                return substrate;
            }

            substrate.Islands = ProbeSpatialSubstrateIslands(map);
            substrate.Available = substrate.Islands != null && substrate.Islands.Available;
            substrate.CoordinateSpace = DetermineSpatialSubstrateCoordinateSpace(substrate.Islands);
            substrate.Status = DetermineSpatialSubstrateStatus(substrate);
            return substrate;
        }
        catch (Exception ex)
        {
            substrate.Available = false;
            substrate.Status = SpatialSubstrateStatusValues.Failed;
            AddDiagnosticError($"spatial_substrate_probe_failed:{ex.GetType().Name}:{ex.Message}");
            LogSpatialSubstrateFailure(ex);
            return substrate;
        }
    }

    private SpatialSubstrateIslandsSurface ProbeSpatialSubstrateIslands(object map)
    {
        SpatialSubstrateIslandsSurface islands = SpatialSubstrateIslandsSurface.AttemptedStatus();
        if (map == null)
        {
            return islands;
        }

        if (TryGetIntProperty(map, "IslandCount", out int islandCount))
        {
            islands.Count = islandCount;
        }

        object enumerableValue = TryGetPropertyValue(map, "Islands");
        if (!(enumerableValue is IEnumerable enumerable))
        {
            islands.Available = islands.Count.HasValue;
            return islands;
        }

        List<SpatialSubstrateIslandItem> items = new List<SpatialSubstrateIslandItem>();
        int observedCount = 0;
        bool truncated = false;
        foreach (object island in enumerable)
        {
            observedCount++;
            if (items.Count < MaxSpatialSubstrateItems)
            {
                items.Add(BuildSpatialSubstrateIslandItem(island, items.Count));
                continue;
            }

            truncated = true;
            break;
        }

        if (!islands.Count.HasValue && !truncated)
        {
            islands.Count = observedCount;
        }

        if (islands.Count.HasValue && islands.Count.Value > MaxSpatialSubstrateItems)
        {
            truncated = true;
        }

        islands.Available = islands.Count.HasValue || items.Count > 0;
        islands.Items = items;
        if (!islands.Count.HasValue && items.Count == 0)
        {
            islands.Available = false;
        }

        if (truncated && !islands.Count.HasValue)
        {
            islands.Count = observedCount;
        }

        return islands;
    }

    private SpatialSubstrateIslandItem BuildSpatialSubstrateIslandItem(object island, int index)
    {
        List<string> warnings = new List<string>();
        object instance = TryGetPropertyValue(island, "Instance") ??
                          TryGetFieldValueRecursive(island, "<Instance>k__BackingField") ??
                          TryGetFieldValueRecursive(island, "Instance");
        object transform = TryGetPropertyValue(island, "Transform") ??
                           TryGetFieldValueRecursive(island, "<Transform>k__BackingField") ??
                           TryGetFieldValueRecursive(island, "Transform") ??
                           TryGetPropertyValue(instance, "Transform");
        object definition = TryGetPropertyValue(island, "Definition") ??
                            TryGetFieldValueRecursive(island, "<Definition>k__BackingField") ??
                            TryGetFieldValueRecursive(island, "Definition") ??
                            TryGetPropertyValue(instance, "Definition") ??
                            TryGetFieldValueRecursive(instance, "<Definition>k__BackingField") ??
                            TryGetFieldValueRecursive(instance, "Definition");
        object boundsValue = TryGetPropertyValue(island, "Bounds") ??
                             TryGetFieldValueRecursive(island, "<Bounds>k__BackingField") ??
                             TryGetFieldValueRecursive(island, "Bounds") ??
                             TryGetPropertyValue(instance, "Bounds");

        PlacedBuildingPosition position = BuildSpatialSubstratePosition(
            transform,
            "Game.Core.Map.Model.IslandModel.Transform.Position");
        if (!position.Available && transform != null)
        {
            warnings.Add(SpatialSubstrateCoordinateSpaceUnknownWarning);
        }

        SpatialSubstrateBounds bounds = BuildSpatialSubstrateBounds(
            boundsValue,
            "Game.Core.Map.Model.IslandModel.Bounds",
            warnings);
        SpatialSubstrateFootprint footprint = BuildSpatialSubstrateFootprint(
            island,
            instance,
            warnings);

        return new SpatialSubstrateIslandItem
        {
            Index = index,
            TypeName = island?.GetType().FullName,
            DefinitionId = TryReadStableId(definition),
            TransformAvailable = transform != null,
            Position = position,
            Orientation = BuildSpatialSubstrateOrientation(
                transform,
                "Game.Core.Map.Model.IslandModel.Transform.Rotation"),
            Bounds = bounds,
            Footprint = footprint,
            SourceSignal =
                "Game.Core.Map.Model.IMapModel.Islands -> IslandModel.Transform/Bounds/Definition/Instance",
            Warnings = warnings
        };
    }

    private static PlacedBuildingPosition BuildSpatialSubstratePosition(
        object transform,
        string sourceSignal)
    {
        if (!TryReadTransformCoordinate(transform, sourceSignal, out HighlightTargetCell cell))
        {
            return PlacedBuildingPosition.Unavailable();
        }

        return new PlacedBuildingPosition
        {
            Available = true,
            X = cell.X,
            Y = cell.Y,
            Z = cell.Z,
            CoordinateSpace = cell.CoordinateSpace,
            SourceSignal = cell.SourceSignal
        };
    }

    private static PlacedBuildingOrientation BuildSpatialSubstrateOrientation(
        object transform,
        string sourceSignal)
    {
        object rotation = TryGetFieldValueRecursive(transform, "Rotation") ??
                          TryGetPropertyValue(transform, "Rotation");
        if (rotation == null)
        {
            return PlacedBuildingOrientation.Unavailable();
        }

        string raw = TryGetNonEmptyString(rotation, out string rawText) ? rawText : null;
        object value = TryGetPropertyValue(rotation, "Value") ??
                       TryGetFieldValueRecursive(rotation, "Value") ??
                       TryGetFieldValueRecursive(rotation, "<Value>k__BackingField");
        string normalized = TryGetNonEmptyString(value, out string valueText) ? valueText : raw;
        return new PlacedBuildingOrientation
        {
            Available = !string.IsNullOrWhiteSpace(raw) || !string.IsNullOrWhiteSpace(normalized),
            Value = normalized,
            Raw = raw,
            SourceSignal = sourceSignal
        };
    }

    private static SpatialSubstrateBounds BuildSpatialSubstrateBounds(
        object boundsValue,
        string sourceSignal,
        List<string> warnings)
    {
        if (!TryReadBounds(boundsValue, sourceSignal, out SpatialSubstrateBounds bounds))
        {
            warnings?.Add(SpatialSubstrateBoundsNotFoundWarning);
            return SpatialSubstrateBounds.Unavailable();
        }

        if (string.IsNullOrWhiteSpace(bounds.CoordinateSpace) || bounds.CoordinateSpace == "unknown")
        {
            warnings?.Add(SpatialSubstrateCoordinateSpaceUnknownWarning);
        }

        return bounds;
    }

    private SpatialSubstrateFootprint BuildSpatialSubstrateFootprint(
        object island,
        object instance,
        List<string> warnings)
    {
        object footprintValue = TryGetPropertyValue(island, "Chunks") ??
                                TryGetPropertyValue(instance, "Tiles");
        string sourceSignal = TryGetPropertyValue(island, "Chunks") != null
            ? "Game.Core.Map.Model.IslandModel.Chunks"
            : "Game.Core.Map.Layout.Model.IslandInstanceModel.Tiles";

        if (!(footprintValue is IEnumerable enumerable))
        {
            warnings?.Add(SpatialSubstrateFootprintNotFoundWarning);
            return SpatialSubstrateFootprint.Unavailable();
        }

        List<HighlightTargetCell> cells = new List<HighlightTargetCell>();
        bool parseFailed = false;
        int observedCount = 0;
        bool exceededCellLimit = false;
        foreach (object entry in enumerable)
        {
            if (!TryReadCoordinateLike(entry, sourceSignal, out HighlightTargetCell cell))
            {
                parseFailed = true;
                break;
            }

            observedCount++;
            if (cells.Count < MaxSpatialSubstrateFootprintCells)
            {
                cells.Add(cell);
                continue;
            }

            exceededCellLimit = true;
            break;
        }

        if (parseFailed)
        {
            warnings?.Add(SpatialSubstrateCoordinateSpaceUnknownWarning);
            return SpatialSubstrateFootprint.Unavailable();
        }

        if (exceededCellLimit)
        {
            if (TryCountEnumerableBounded(enumerable, MaxSpatialSubstrateFootprintCountProbe, out int exactCount))
            {
                warnings?.Add(SpatialSubstrateCellsNotExportedUnboundedWarning);
                return new SpatialSubstrateFootprint
                {
                    Available = true,
                    CoordinateSpace = cells.Count > 0 ? cells[0].CoordinateSpace : ResolveCoordinateSpace(
                        footprintValue.GetType()),
                    CellCount = exactCount,
                    MaxCells = MaxSpatialSubstrateFootprintCells,
                    Cells = new List<HighlightTargetCell>(),
                    SourceSignal = sourceSignal
                };
            }

            warnings?.Add(SpatialSubstrateCellsTruncatedWarning);
        }

        if (cells.Count == 0)
        {
            warnings?.Add(SpatialSubstrateFootprintNotFoundWarning);
            return SpatialSubstrateFootprint.Unavailable();
        }

        string coordinateSpace = cells[0].CoordinateSpace;
        if (string.IsNullOrWhiteSpace(coordinateSpace) || coordinateSpace == "unknown")
        {
            warnings?.Add(SpatialSubstrateCoordinateSpaceUnknownWarning);
        }

        return new SpatialSubstrateFootprint
        {
            Available = true,
            CoordinateSpace = coordinateSpace,
            CellCount = exceededCellLimit ? null : observedCount,
            MaxCells = MaxSpatialSubstrateFootprintCells,
            Cells = exceededCellLimit ? new List<HighlightTargetCell>(cells) : cells,
            SourceSignal = sourceSignal
        };
    }

    private static bool TryReadTransformCoordinate(
        object transform,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        object position = TryGetFieldValueRecursive(transform, "Position") ??
                          TryGetPropertyValue(transform, "Position");
        return TryReadCoordinateLike(position, sourceSignal, out cell);
    }

    private static bool TryReadCoordinateLike(
        object coordinate,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        if (coordinate == null ||
            !TryReadCoordinateComponent(coordinate, "x", "X", out int x) ||
            !TryReadCoordinateComponent(coordinate, "y", "Y", out int y))
        {
            return false;
        }

        int zValue;
        int? z = TryReadCoordinateComponent(coordinate, "z", "Z", out zValue) ? zValue : null;
        cell = new HighlightTargetCell
        {
            X = x,
            Y = y,
            Z = z,
            CoordinateSpace = ResolveCoordinateSpace(coordinate.GetType()),
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static bool TryReadCoordinateComponent(
        object coordinate,
        string fieldName,
        string propertyName,
        out int value)
    {
        value = 0;
        return TryReadIntLikeFieldValueRecursive(coordinate, fieldName, out value) ||
               TryReadIntLikeFieldValueRecursive(coordinate, propertyName, out value) ||
               TryConvertToInt(TryGetPropertyValue(coordinate, fieldName), out value) ||
               TryConvertToInt(TryGetPropertyValue(coordinate, propertyName), out value) ||
               TryConvertToInt(TryGetFieldValueRecursive(coordinate, propertyName), out value);
    }

    private static bool TryReadBounds(
        object boundsValue,
        string sourceSignal,
        out SpatialSubstrateBounds bounds)
    {
        bounds = null;
        if (boundsValue == null)
        {
            return false;
        }

        object min = TryGetPropertyValue(boundsValue, "Min") ??
                     TryGetFieldValueRecursive(boundsValue, "<Min>k__BackingField") ??
                     TryGetFieldValueRecursive(boundsValue, "Min") ??
                     TryGetPropertyValue(boundsValue, "Start") ??
                     TryGetPropertyValue(boundsValue, "Lower");
        object max = TryGetPropertyValue(boundsValue, "Max") ??
                     TryGetFieldValueRecursive(boundsValue, "<Max>k__BackingField") ??
                     TryGetFieldValueRecursive(boundsValue, "Max") ??
                     TryGetPropertyValue(boundsValue, "End") ??
                     TryGetPropertyValue(boundsValue, "Upper");

        if (TryReadCoordinateLike(min, sourceSignal, out HighlightTargetCell minCell) &&
            TryReadCoordinateLike(max, sourceSignal, out HighlightTargetCell maxCell))
        {
            bounds = new SpatialSubstrateBounds
            {
                Available = true,
                CoordinateSpace = FirstNonEmptyCoordinateSpace(
                    minCell.CoordinateSpace,
                    maxCell.CoordinateSpace),
                MinX = minCell.X,
                MinY = minCell.Y,
                MinZ = minCell.Z,
                MaxX = maxCell.X,
                MaxY = maxCell.Y,
                MaxZ = maxCell.Z,
                SourceSignal = sourceSignal
            };
            return true;
        }

        if (!TryReadCoordinateComponent(boundsValue, "min_x", "MinX", out int minX) ||
            !TryReadCoordinateComponent(boundsValue, "min_y", "MinY", out int minY) ||
            !TryReadCoordinateComponent(boundsValue, "max_x", "MaxX", out int maxX) ||
            !TryReadCoordinateComponent(boundsValue, "max_y", "MaxY", out int maxY))
        {
            return false;
        }

        int minZValue;
        int maxZValue;
        bounds = new SpatialSubstrateBounds
        {
            Available = true,
            CoordinateSpace = ResolveCoordinateSpace(boundsValue.GetType()),
            MinX = minX,
            MinY = minY,
            MinZ = TryReadCoordinateComponent(boundsValue, "min_z", "MinZ", out minZValue) ? minZValue : null,
            MaxX = maxX,
            MaxY = maxY,
            MaxZ = TryReadCoordinateComponent(boundsValue, "max_z", "MaxZ", out maxZValue) ? maxZValue : null,
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static string DetermineSpatialSubstrateCoordinateSpace(
        SpatialSubstrateIslandsSurface islands)
    {
        if (islands?.Items == null)
        {
            return null;
        }

        string coordinateSpace = null;
        for (int i = 0; i < islands.Items.Count; i++)
        {
            SpatialSubstrateIslandItem item = islands.Items[i];
            string[] candidates =
            {
                item?.Position?.CoordinateSpace,
                item?.Bounds?.CoordinateSpace,
                item?.Footprint?.CoordinateSpace
            };

            for (int j = 0; j < candidates.Length; j++)
            {
                string candidate = candidates[j];
                if (string.IsNullOrWhiteSpace(candidate) || candidate == "unknown")
                {
                    continue;
                }

                if (coordinateSpace == null)
                {
                    coordinateSpace = candidate;
                    continue;
                }

                if (!string.Equals(coordinateSpace, candidate, StringComparison.Ordinal))
                {
                    return null;
                }
            }
        }

        return coordinateSpace;
    }

    private static string DetermineSpatialSubstrateStatus(SpatialSubstrateStatus substrate)
    {
        if (substrate == null || !substrate.Attempted)
        {
            return SpatialSubstrateStatusValues.NotAttempted;
        }

        if (substrate.Status == SpatialSubstrateStatusValues.Failed)
        {
            return SpatialSubstrateStatusValues.Failed;
        }

        SpatialSubstrateIslandsSurface islands = substrate.Islands;
        if (islands == null || (!islands.Available && !islands.Count.HasValue))
        {
            return SpatialSubstrateStatusValues.Unavailable;
        }

        bool hasItems = islands.Items != null && islands.Items.Count > 0;
        if (!hasItems)
        {
            return islands.Count.HasValue
                ? SpatialSubstrateStatusValues.CountOnly
                : SpatialSubstrateStatusValues.Unavailable;
        }

        bool anyBounds = false;
        bool anyFootprint = false;
        bool anyWarnings = false;
        for (int i = 0; i < islands.Items.Count; i++)
        {
            SpatialSubstrateIslandItem item = islands.Items[i];
            anyBounds |= item?.Bounds?.Available == true;
            anyFootprint |= item?.Footprint?.Available == true;
            anyWarnings |= item?.Warnings != null && item.Warnings.Count > 0;
        }

        if (!anyBounds && !anyFootprint)
        {
            return SpatialSubstrateStatusValues.Partial;
        }

        return anyWarnings
            ? SpatialSubstrateStatusValues.Partial
            : SpatialSubstrateStatusValues.Available;
    }

    private static string FirstNonEmptyCoordinateSpace(string first, string second)
    {
        if (!string.IsNullOrWhiteSpace(first) && first != "unknown")
        {
            return first;
        }

        return string.IsNullOrWhiteSpace(second) ? null : second;
    }
}
