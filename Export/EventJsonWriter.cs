using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mapproj;

internal static class MeaningfulEventJson
{
    public static string Serialize(MeaningfulEventRecord record)
    {
        if (record == null)
        {
            throw new ArgumentNullException(nameof(record));
        }

        MeaningfulEventTutorial tutorial = record.Tutorial ?? new MeaningfulEventTutorial();
        MeaningfulEventTool tool = record.Tool ?? new MeaningfulEventTool();
        MeaningfulEventDelta delta = record.Delta ?? new MeaningfulEventDelta();
        MeaningfulEventPlacedBuilding placedBuilding =
            record.PlacedBuilding ?? MeaningfulEventPlacedBuilding.Unavailable();
        IReadOnlyList<string> notes = record.Notes ?? new List<string>();

        StringBuilder json = new StringBuilder();
        json.Append("{");
        AppendStringProperty(json, "schema_version", record.SchemaVersion, trailingComma: true);
        AppendIntProperty(json, "export_tick", record.ExportTick, trailingComma: true);
        AppendStringProperty(json, "exported_at_utc", record.ExportedAtUtc, trailingComma: true);
        AppendStringProperty(json, "event_kind", record.EventKind, trailingComma: true);
        AppendStringProperty(json, "confidence", record.Confidence, trailingComma: true);
        AppendIntProperty(json, "trace_epoch", record.TraceEpoch, trailingComma: true);
        AppendTutorialProperty(json, tutorial, trailingComma: true);
        AppendToolProperty(json, tool, trailingComma: true);
        AppendDeltaProperty(json, delta, trailingComma: true);
        AppendPlacedBuildingProperty(json, placedBuilding, trailingComma: true);
        AppendStringArrayProperty(json, "notes", notes, trailingComma: false);
        json.Append("}");
        return json.ToString();
    }

    private static void AppendTutorialProperty(
        StringBuilder json,
        MeaningfulEventTutorial tutorial,
        bool trailingComma)
    {
        json.Append("\"tutorial\":{");
        AppendNullableStringProperty(json, "step_id", tutorial.StepId, trailingComma: true);
        AppendNullableStringProperty(json, "previous_step_id", tutorial.PreviousStepId, trailingComma: true);
        AppendNullableStringProperty(json, "instruction_text_plain", tutorial.InstructionTextPlain, trailingComma: true);
        AppendStringArrayProperty(json, "input_hints", tutorial.InputHints, trailingComma: true);
        AppendNullableIntProperty(json, "progress_before", tutorial.ProgressBefore, trailingComma: true);
        AppendNullableIntProperty(json, "progress_after", tutorial.ProgressAfter, trailingComma: true);
        AppendNullableIntProperty(json, "progress_required", tutorial.ProgressRequired, trailingComma: false);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendToolProperty(
        StringBuilder json,
        MeaningfulEventTool tool,
        bool trailingComma)
    {
        json.Append("\"tool\":{");
        AppendNullableStringProperty(json, "label", tool.Label, trailingComma: true);
        AppendNullableStringProperty(json, "definition_id", tool.DefinitionId, trailingComma: true);
        AppendNullableStringProperty(json, "placement_initiator_id", tool.PlacementInitiatorId, trailingComma: true);
        AppendNullableStringProperty(json, "inferred_hotbar_key", tool.InferredHotbarKey, trailingComma: false);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendDeltaProperty(
        StringBuilder json,
        MeaningfulEventDelta delta,
        bool trailingComma)
    {
        json.Append("\"delta\":{");
        AppendNullableIntProperty(json, "progress_delta", delta.ProgressDelta, trailingComma: true);
        AppendNullableIntProperty(json, "building_count_delta", delta.BuildingCountDelta, trailingComma: false);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendPlacedBuildingProperty(
        StringBuilder json,
        MeaningfulEventPlacedBuilding placedBuilding,
        bool trailingComma)
    {
        MeaningfulEventPlacedBuildingPosition position =
            placedBuilding.Position ?? MeaningfulEventPlacedBuildingPosition.Unavailable();
        json.Append("\"placed_building\":{");
        AppendBoolProperty(json, "available", placedBuilding.Available, trailingComma: true);
        AppendNullableStringProperty(json, "definition_id", placedBuilding.DefinitionId, trailingComma: true);
        AppendNullableStringProperty(json, "variant_id", placedBuilding.VariantId, trailingComma: true);
        AppendNullableStringProperty(json, "label", placedBuilding.Label, trailingComma: true);
        json.Append("\"position\":{");
        AppendNullableIntProperty(json, "x", position.X, trailingComma: true);
        AppendNullableIntProperty(json, "y", position.Y, trailingComma: true);
        AppendNullableIntProperty(json, "z", position.Z, trailingComma: true);
        AppendNullableStringProperty(json, "coordinate_space", position.CoordinateSpace, trailingComma: false);
        json.Append("},");
        AppendNullableStringProperty(json, "orientation", placedBuilding.Orientation, trailingComma: false);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendStringArrayProperty(
        StringBuilder json,
        string name,
        IReadOnlyList<string> values,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
        if (values == null || values.Count == 0)
        {
            json.Append("[]");
        }
        else
        {
            json.Append("[");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0)
                {
                    json.Append(",");
                }

                AppendJsonString(json, values[i]);
            }

            json.Append("]");
        }

        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendStringProperty(
        StringBuilder json,
        string name,
        string value,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
        AppendJsonString(json, value ?? string.Empty);
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendNullableStringProperty(
        StringBuilder json,
        string name,
        string value,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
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
    }

    private static void AppendIntProperty(
        StringBuilder json,
        string name,
        int value,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
        json.Append(value.ToString(CultureInfo.InvariantCulture));
        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendNullableIntProperty(
        StringBuilder json,
        string name,
        int? value,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
        if (value.HasValue)
        {
            json.Append(value.Value.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            json.Append("null");
        }

        if (trailingComma)
        {
            json.Append(",");
        }
    }

    private static void AppendBoolProperty(
        StringBuilder json,
        string name,
        bool value,
        bool trailingComma)
    {
        AppendJsonString(json, name);
        json.Append(":");
        json.Append(value ? "true" : "false");
        if (trailingComma)
        {
            json.Append(",");
        }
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
