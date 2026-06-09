using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mapproj;

internal static class SpatialSubstrateJson
{
    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        SpatialSubstrateStatus spatialSubstrate,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        if (spatialSubstrate == null)
        {
            spatialSubstrate = SpatialSubstrateStatus.NotAttempted();
        }

        SpatialSubstrateIslandsSurface islands = spatialSubstrate.Islands ?? SpatialSubstrateIslandsSurface.NotAttempted();

        StringBuilder json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"schema_version\": \"spatial_substrate.0.1\",");
        json.AppendLine("  \"source\": \"shapez2_map_projector\",");
        AppendIntProperty(json, "  ", "export_tick", exportTick, trailingComma: true);
        AppendStringProperty(
            json,
            "  ",
            "exported_at_utc",
            exportedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            trailingComma: true);
        AppendBoolProperty(
            json,
            "  ",
            "gated_by_gameplay_session",
            spatialSubstrate.GatedByGameplaySession,
            trailingComma: true);
        AppendBoolProperty(json, "  ", "available", spatialSubstrate.Available, trailingComma: true);
        AppendStringProperty(json, "  ", "status", spatialSubstrate.Status, trailingComma: true);
        AppendNullableStringProperty(
            json,
            "  ",
            "coordinate_space",
            spatialSubstrate.CoordinateSpace,
            trailingComma: true);
        AppendIslandsProperty(json, "  ", "islands", islands, trailingComma: true);
        AppendStringArrayProperty(json, "  ", "limitations", spatialSubstrate.Limitations, trailingComma: true);
        AppendDiagnosticsProperty(json, errors, warnings);
        json.AppendLine("}");
        return json.ToString();
    }

    private static void AppendIslandsProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateIslandsSurface islands,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendBoolProperty(json, indent + "  ", "attempted", islands.Attempted, trailingComma: true);
        AppendBoolProperty(json, indent + "  ", "available", islands.Available, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "count", islands.Count, trailingComma: true);
        AppendIntProperty(json, indent + "  ", "max_items", islands.MaxItems, trailingComma: true);
        AppendIslandItemsProperty(json, indent + "  ", "items", islands.Items, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendIslandItemsProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<SpatialSubstrateIslandItem> items,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (items == null || items.Count == 0)
        {
            json.Append("[]");
            if (trailingComma)
            {
                json.Append(",");
            }

            json.AppendLine();
            return;
        }

        json.AppendLine("[");
        for (int i = 0; i < items.Count; i++)
        {
            SpatialSubstrateIslandItem item = items[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendIntProperty(json, indent + "    ", "index", item.Index, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "type_name", item.TypeName, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "definition_id", item.DefinitionId, trailingComma: true);
            AppendBoolProperty(json, indent + "    ", "transform_available", item.TransformAvailable, trailingComma: true);
            AppendPositionProperty(json, indent + "    ", "position", item.Position, trailingComma: true);
            AppendOrientationProperty(json, indent + "    ", "orientation", item.Orientation, trailingComma: true);
            AppendBoundsProperty(json, indent + "    ", "bounds", item.Bounds, trailingComma: true);
            AppendFootprintProperty(json, indent + "    ", "footprint", item.Footprint, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_signal", item.SourceSignal, trailingComma: true);
            AppendStringArrayProperty(json, indent + "    ", "warnings", item.Warnings, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < items.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append(indent);
        json.Append("]");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendPositionProperty(
        StringBuilder json,
        string indent,
        string name,
        PlacedBuildingPosition position,
        bool trailingComma)
    {
        position = position ?? PlacedBuildingPosition.Unavailable();
        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendBoolProperty(json, indent + "  ", "available", position.Available, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "x", position.X, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "y", position.Y, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "z", position.Z, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "coordinate_space", position.CoordinateSpace, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", position.SourceSignal, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendOrientationProperty(
        StringBuilder json,
        string indent,
        string name,
        PlacedBuildingOrientation orientation,
        bool trailingComma)
    {
        orientation = orientation ?? PlacedBuildingOrientation.Unavailable();
        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendBoolProperty(json, indent + "  ", "available", orientation.Available, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "value", orientation.Value, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "raw", orientation.Raw, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", orientation.SourceSignal, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendBoundsProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateBounds bounds,
        bool trailingComma)
    {
        bounds = bounds ?? SpatialSubstrateBounds.Unavailable();
        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendBoolProperty(json, indent + "  ", "available", bounds.Available, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "coordinate_space", bounds.CoordinateSpace, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_x", bounds.MinX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_y", bounds.MinY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_z", bounds.MinZ, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_x", bounds.MaxX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_y", bounds.MaxY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_z", bounds.MaxZ, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", bounds.SourceSignal, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendFootprintProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateFootprint footprint,
        bool trailingComma)
    {
        footprint = footprint ?? SpatialSubstrateFootprint.Unavailable();
        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendBoolProperty(json, indent + "  ", "available", footprint.Available, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "coordinate_space", footprint.CoordinateSpace, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "cell_count", footprint.CellCount, trailingComma: true);
        AppendIntProperty(json, indent + "  ", "max_cells", footprint.MaxCells, trailingComma: true);
        AppendCellsProperty(json, indent + "  ", "cells", footprint.Cells, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", footprint.SourceSignal, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendCellsProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<HighlightTargetCell> cells,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (cells == null || cells.Count == 0)
        {
            json.Append("[]");
            if (trailingComma)
            {
                json.Append(",");
            }

            json.AppendLine();
            return;
        }

        json.AppendLine("[");
        for (int i = 0; i < cells.Count; i++)
        {
            HighlightTargetCell cell = cells[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendIntProperty(json, indent + "    ", "x", cell.X, trailingComma: true);
            AppendIntProperty(json, indent + "    ", "y", cell.Y, trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "z", cell.Z, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "coordinate_space", cell.CoordinateSpace, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_signal", cell.SourceSignal, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < cells.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append(indent);
        json.Append("]");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendDiagnosticsProperty(
        StringBuilder json,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        json.AppendLine("  \"diagnostics\": {");
        AppendStringArrayProperty(json, "    ", "warnings", warnings, trailingComma: true);
        AppendStringArrayProperty(json, "    ", "errors", errors, trailingComma: false);
        json.AppendLine("  }");
    }

    private static void AppendBoolProperty(StringBuilder json, string indent, string name, bool value, bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        json.Append(value ? "true" : "false");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendIntProperty(StringBuilder json, string indent, string name, int value, bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        json.Append(value.ToString(CultureInfo.InvariantCulture));
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendStringProperty(StringBuilder json, string indent, string name, string value, bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        AppendJsonString(json, value);
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendNullableStringProperty(
        StringBuilder json,
        string indent,
        string name,
        string value,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (value == null)
        {
            json.Append("null");
        }
        else
        {
            AppendJsonString(json, value);
        }

        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendNullableIntProperty(
        StringBuilder json,
        string indent,
        string name,
        int? value,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        json.Append(value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "null");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendStringArrayProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<string> values,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        AppendStringArray(json, values ?? new List<string>(), indent + "  ", indent);
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendStringArray(
        StringBuilder json,
        IReadOnlyList<string> values,
        string itemIndent,
        string closingIndent)
    {
        if (values == null || values.Count == 0)
        {
            json.Append("[]");
            return;
        }

        json.AppendLine("[");
        for (int i = 0; i < values.Count; i++)
        {
            json.Append(itemIndent);
            AppendJsonString(json, values[i]);
            if (i < values.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append(closingIndent);
        json.Append("]");
    }

    private static void AppendJsonString(StringBuilder json, string value)
    {
        json.Append('"');
        foreach (char c in value)
        {
            switch (c)
            {
                case '"':
                    json.Append("\\\"");
                    break;
                case '\\':
                    json.Append("\\\\");
                    break;
                case '\b':
                    json.Append("\\b");
                    break;
                case '\f':
                    json.Append("\\f");
                    break;
                case '\n':
                    json.Append("\\n");
                    break;
                case '\r':
                    json.Append("\\r");
                    break;
                case '\t':
                    json.Append("\\t");
                    break;
                default:
                    if (char.IsControl(c))
                    {
                        json.Append("\\u");
                        json.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        json.Append(c);
                    }

                    break;
            }
        }

        json.Append('"');
    }
}
