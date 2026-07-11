using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mapproj;

internal sealed class PlacementCallPathDiagnostic
{
    public string SchemaVersion;
    public string RecordedAtUtc;
    public string GameVersion;
    public string ModVersion;
    public string StateSchemaVersion;
    public string Trigger;
    public int ThreadId;
    public string ThreadContext;
    public bool GameplaySessionDetected;
    public string TutorialStep;
    public int? ProgressCurrent;
    public int? ProgressRequired;
    public string PostTutorialStep;
    public int? PostProgressCurrent;
    public int? PostProgressRequired;
    public string PlacementInitiatorId;
    public IReadOnlyList<PlacementDiagnosticCell> HighlightedCells;
    public IReadOnlyList<PlacementDiagnosticCell> PostHighlightedCells;
    public IReadOnlyList<PlacementRuntimeObjectDiagnostic> RuntimeObjects;
    public IReadOnlyList<string> UnresolvedReferences;
    public int PreExportTick;
    public int PostExportTick;
    public int? PreBuildingCount;
    public int? PostBuildingCount;
    public bool GameplayStateEquivalent;
    public bool MutationAttempted;
    public string Result;
    public string Reason;
    public string ExceptionType;
    public string ExceptionMessage;
}

internal sealed class PlacementDiagnosticCell
{
    public string TargetKey;
    public int X;
    public int Y;
    public int? Z;
    public string CoordinateSpace;
}

internal sealed class PlacementRuntimeObjectDiagnostic
{
    public string Role;
    public bool Resolved;
    public string TypeName;
    public IReadOnlyList<string> Interfaces;
    public IReadOnlyList<string> Members;
}

internal static class PlacementDiagnosticsJson
{
    public static string Serialize(PlacementCallPathDiagnostic diagnostic)
    {
        StringBuilder json = new StringBuilder();
        json.Append('{');
        AppendString(json, "schema_version", diagnostic.SchemaVersion, true);
        AppendString(json, "recorded_at_utc", diagnostic.RecordedAtUtc, true);
        AppendString(json, "game_version", diagnostic.GameVersion, true);
        AppendString(json, "mod_version", diagnostic.ModVersion, true);
        AppendString(json, "state_schema_version", diagnostic.StateSchemaVersion, true);
        AppendString(json, "trigger", diagnostic.Trigger, true);
        AppendInt(json, "thread_id", diagnostic.ThreadId, true);
        AppendString(json, "thread_context", diagnostic.ThreadContext, true);
        AppendBool(json, "gameplay_session_detected", diagnostic.GameplaySessionDetected, true);
        AppendNullableString(json, "tutorial_step", diagnostic.TutorialStep, true);
        AppendNullableInt(json, "progress_current", diagnostic.ProgressCurrent, true);
        AppendNullableInt(json, "progress_required", diagnostic.ProgressRequired, true);
        AppendNullableString(json, "post_tutorial_step", diagnostic.PostTutorialStep, true);
        AppendNullableInt(json, "post_progress_current", diagnostic.PostProgressCurrent, true);
        AppendNullableInt(json, "post_progress_required", diagnostic.PostProgressRequired, true);
        AppendNullableString(json, "placement_initiator_id", diagnostic.PlacementInitiatorId, true);
        AppendCells(json, "highlighted_cells", diagnostic.HighlightedCells, true);
        AppendCells(json, "post_highlighted_cells", diagnostic.PostHighlightedCells, true);
        AppendRuntimeObjects(json, diagnostic.RuntimeObjects, true);
        AppendStringArray(json, "unresolved_references", diagnostic.UnresolvedReferences, true);
        AppendInt(json, "pre_export_tick", diagnostic.PreExportTick, true);
        AppendInt(json, "post_export_tick", diagnostic.PostExportTick, true);
        AppendNullableInt(json, "pre_building_count", diagnostic.PreBuildingCount, true);
        AppendNullableInt(json, "post_building_count", diagnostic.PostBuildingCount, true);
        AppendBool(json, "gameplay_state_equivalent", diagnostic.GameplayStateEquivalent, true);
        AppendBool(json, "mutation_attempted", diagnostic.MutationAttempted, true);
        AppendString(json, "result", diagnostic.Result, true);
        AppendNullableString(json, "reason", diagnostic.Reason, true);
        AppendNullableString(json, "exception_type", diagnostic.ExceptionType, true);
        AppendNullableString(json, "exception_message", diagnostic.ExceptionMessage, false);
        json.AppendLine("}");
        return json.ToString();
    }

    private static void AppendCells(
        StringBuilder json,
        string name,
        IReadOnlyList<PlacementDiagnosticCell> cells,
        bool trailingComma)
    {
        AppendName(json, name);
        json.Append('[');
        if (cells != null)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                if (i > 0)
                {
                    json.Append(',');
                }

                PlacementDiagnosticCell cell = cells[i];
                json.Append('{');
                AppendNullableString(json, "target_key", cell?.TargetKey, true);
                AppendInt(json, "x", cell?.X ?? 0, true);
                AppendInt(json, "y", cell?.Y ?? 0, true);
                AppendNullableInt(json, "z", cell?.Z, true);
                AppendNullableString(json, "coordinate_space", cell?.CoordinateSpace, false);
                json.Append('}');
            }
        }

        json.Append(']');
        AppendComma(json, trailingComma);
    }

    private static void AppendRuntimeObjects(
        StringBuilder json,
        IReadOnlyList<PlacementRuntimeObjectDiagnostic> objects,
        bool trailingComma)
    {
        AppendName(json, "runtime_objects");
        json.Append('[');
        if (objects != null)
        {
            for (int i = 0; i < objects.Count; i++)
            {
                if (i > 0)
                {
                    json.Append(',');
                }

                PlacementRuntimeObjectDiagnostic item = objects[i];
                json.Append('{');
                AppendString(json, "role", item?.Role, true);
                AppendBool(json, "resolved", item?.Resolved ?? false, true);
                AppendNullableString(json, "type_name", item?.TypeName, true);
                AppendStringArray(json, "interfaces", item?.Interfaces, true);
                AppendStringArray(json, "members", item?.Members, false);
                json.Append('}');
            }
        }

        json.Append(']');
        AppendComma(json, trailingComma);
    }

    private static void AppendStringArray(
        StringBuilder json,
        string name,
        IReadOnlyList<string> values,
        bool trailingComma)
    {
        AppendName(json, name);
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0)
                {
                    json.Append(',');
                }

                AppendJsonString(json, values[i]);
            }
        }

        json.Append(']');
        AppendComma(json, trailingComma);
    }

    private static void AppendString(StringBuilder json, string name, string value, bool trailingComma)
    {
        AppendName(json, name);
        AppendJsonString(json, value ?? string.Empty);
        AppendComma(json, trailingComma);
    }

    private static void AppendNullableString(
        StringBuilder json,
        string name,
        string value,
        bool trailingComma)
    {
        AppendName(json, name);
        if (value == null)
        {
            json.Append("null");
        }
        else
        {
            AppendJsonString(json, value);
        }

        AppendComma(json, trailingComma);
    }

    private static void AppendBool(StringBuilder json, string name, bool value, bool trailingComma)
    {
        AppendName(json, name);
        json.Append(value ? "true" : "false");
        AppendComma(json, trailingComma);
    }

    private static void AppendInt(StringBuilder json, string name, int value, bool trailingComma)
    {
        AppendName(json, name);
        json.Append(value.ToString(CultureInfo.InvariantCulture));
        AppendComma(json, trailingComma);
    }

    private static void AppendNullableInt(
        StringBuilder json,
        string name,
        int? value,
        bool trailingComma)
    {
        AppendName(json, name);
        json.Append(value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "null");
        AppendComma(json, trailingComma);
    }

    private static void AppendName(StringBuilder json, string name)
    {
        AppendJsonString(json, name);
        json.Append(':');
    }

    private static void AppendComma(StringBuilder json, bool trailingComma)
    {
        if (trailingComma)
        {
            json.Append(',');
        }
    }

    private static void AppendJsonString(StringBuilder json, string value)
    {
        json.Append('"');
        string text = value ?? string.Empty;
        for (int i = 0; i < text.Length; i++)
        {
            char current = text[i];
            switch (current)
            {
                case '\\':
                    json.Append("\\\\");
                    break;
                case '"':
                    json.Append("\\\"");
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
                    if (char.IsControl(current))
                    {
                        json.Append("\\u");
                        json.Append(((int)current).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        json.Append(current);
                    }

                    break;
            }
        }

        json.Append('"');
    }
}
