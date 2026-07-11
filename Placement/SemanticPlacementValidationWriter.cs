using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace mapproj;

internal static class SemanticPlacementValidationJson
{
    public static string Serialize(SemanticPlacementValidationDiagnostic value)
    {
        StringBuilder json = new StringBuilder();
        json.Append('{');
        String(json, "schema_version", value.SchemaVersion);
        String(json, "recorded_at_utc", value.RecordedAtUtc);
        String(json, "game_version", value.GameVersion);
        String(json, "mod_version", value.ModVersion);
        String(json, "state_schema_version", value.StateSchemaVersion);
        Integer(json, "export_tick", value.ExportTick);
        Integer(json, "thread_id", value.ThreadId);
        String(json, "thread_context", value.ThreadContext);
        NullableString(json, "session_identity", value.SessionIdentity);
        NullableString(json, "tutorial_step", value.TutorialStep);
        Cells(json, "highlighted_targets", value.HighlightedCells);
        Cell(json, "selected_target", value.SelectedTarget);
        NullableString(json, "placement_initiator_id", value.PlacementInitiatorId);
        NullableString(json, "initiator_type", value.InitiatorType);
        NullableBool(json, "can_start_placement", value.CanStartPlacement);
        NullableString(json, "placer_type", value.PlacerType);
        NullableString(json, "placement_data_type", value.PlacementDataType);
        NullableString(json, "placement_input_type", value.PlacementInputType);
        Strings(json, "tracker_types", value.TrackerTypes);
        Strings(json, "processor_types", value.ProcessorTypes);
        NullableString(json, "fixed_rotation", value.FixedRotation);
        Boolean(json, "is_flipped", value.IsFlipped);
        Boolean(json, "use_force", value.UseForce);
        Boolean(json, "confirmed", value.Confirmed);
        Boolean(json, "cancelled", value.Cancelled);
        NullableInteger(json, "building_count", value.BuildingCount);
        NullableInteger(json, "island_count", value.IslandCount);
        NullableString(json, "expected_definition_group_id", value.ExpectedDefinitionGroupId);
        NullableString(json, "expected_semantic_identity", value.ExpectedSemanticIdentity);
        NullableString(json, "representing_definition_id", value.RepresentingDefinitionId);
        NullableString(json, "candidate_definition_id", value.CandidateDefinitionId);
        NullableBool(json, "candidate_belongs_to_expected_group", value.CandidateBelongsToExpectedGroup);
        NullableString(json, "candidate_title", value.CandidateTitle);
        Coordinate(json, "candidate_position", value.CandidatePosition);
        NullableString(json, "candidate_rotation", value.CandidateRotation);
        NullableString(json, "candidate_allowability", value.CandidateAllowability);
        NullableInteger(json, "candidate_allowability_value", value.CandidateAllowabilityValue);
        NullableBool(json, "will_be_placed", value.WillBePlaced);
        NullableBool(json, "can_afford", value.CanAfford);
        NullableBool(json, "can_afford_blueprint_cost", value.CanAffordBlueprintCost);
        NullableBool(json, "can_fit_chunk_limit", value.CanFitChunkLimit);
        NullableInteger(json, "extra_building_removal_count", value.ExtraBuildingRemovalCount);
        NullableInteger(json, "extra_island_removal_count", value.ExtraIslandRemovalCount);
        Strings(json, "processor_errors", value.ProcessorErrors);
        NullableString(json, "pre_state_hash", value.PreStateHash);
        NullableString(json, "post_state_hash", value.PostStateHash);
        NullableInteger(json, "pre_placed_building_count", value.PrePlacedBuildingCount);
        NullableInteger(json, "post_placed_building_count", value.PostPlacedBuildingCount);
        Integer(json, "pre_scheduled_action_count", value.PreScheduledActionCount);
        Integer(json, "post_scheduled_action_count", value.PostScheduledActionCount);
        Boolean(json, "valid_execution_event_observed", value.ValidExecutionEventObserved);
        Boolean(json, "invalid_execution_event_observed", value.InvalidExecutionEventObserved);
        Boolean(json, "failed_execution_event_observed", value.FailedExecutionEventObserved);
        Boolean(json, "runner_action_flag_observed", value.RunnerActionFlagObserved);
        Boolean(json, "action_scheduling_observed", value.ActionSchedulingObserved);
        Boolean(json, "map_state_equivalent", value.MapStateEquivalent);
        Boolean(json, "placement_state_cleaned_up", value.PlacementStateCleanedUp);
        String(json, "result", value.Result);
        Strings(json, "rejection_reasons", value.RejectionReasons);
        NullableString(json, "exception_type", value.ExceptionType);
        NullableString(json, "exception_message", value.ExceptionMessage, false);
        json.AppendLine("}");
        return json.ToString();
    }

    private static void Cells(StringBuilder json, string name, IReadOnlyList<PlacementDiagnosticCell> values)
    {
        Name(json, name);
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                AppendCellValue(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void Cell(StringBuilder json, string name, PlacementDiagnosticCell value)
    {
        Name(json, name);
        if (value == null) json.Append("null"); else AppendCellValue(json, value);
        json.Append(',');
    }

    private static void AppendCellValue(StringBuilder json, PlacementDiagnosticCell value)
    {
        json.Append('{');
        NullableString(json, "target_key", value?.TargetKey);
        Integer(json, "x", value?.X ?? 0);
        Integer(json, "y", value?.Y ?? 0);
        NullableInteger(json, "z", value?.Z);
        NullableString(json, "coordinate_space", value?.CoordinateSpace, false);
        json.Append('}');
    }

    private static void Coordinate(StringBuilder json, string name, SemanticCoordinate value)
    {
        Name(json, name);
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        Integer(json, "x", value.X);
        Integer(json, "y", value.Y);
        NullableInteger(json, "z", value.Z, false);
        json.Append("},");
    }

    private static void Strings(StringBuilder json, string name, IReadOnlyList<string> values)
    {
        Name(json, name);
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                Quote(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void String(StringBuilder json, string name, string value, bool comma = true)
    {
        Name(json, name);
        Quote(json, value ?? string.Empty);
        Comma(json, comma);
    }

    private static void NullableString(StringBuilder json, string name, string value, bool comma = true)
    {
        Name(json, name);
        if (value == null) json.Append("null"); else Quote(json, value);
        Comma(json, comma);
    }

    private static void Boolean(StringBuilder json, string name, bool value, bool comma = true)
    {
        Name(json, name);
        json.Append(value ? "true" : "false");
        Comma(json, comma);
    }

    private static void NullableBool(StringBuilder json, string name, bool? value, bool comma = true)
    {
        Name(json, name);
        json.Append(value.HasValue ? value.Value ? "true" : "false" : "null");
        Comma(json, comma);
    }

    private static void Integer(StringBuilder json, string name, int value, bool comma = true)
    {
        Name(json, name);
        json.Append(value.ToString(CultureInfo.InvariantCulture));
        Comma(json, comma);
    }

    private static void NullableInteger(StringBuilder json, string name, int? value, bool comma = true)
    {
        Name(json, name);
        json.Append(value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "null");
        Comma(json, comma);
    }

    private static void Name(StringBuilder json, string name)
    {
        Quote(json, name);
        json.Append(':');
    }

    private static void Comma(StringBuilder json, bool comma)
    {
        if (comma) json.Append(',');
    }

    private static void Quote(StringBuilder json, string value)
    {
        json.Append('"');
        string text = value ?? string.Empty;
        for (int i = 0; i < text.Length; i++)
        {
            char current = text[i];
            switch (current)
            {
                case '\\': json.Append("\\\\"); break;
                case '"': json.Append("\\\""); break;
                case '\n': json.Append("\\n"); break;
                case '\r': json.Append("\\r"); break;
                case '\t': json.Append("\\t"); break;
                default:
                    if (char.IsControl(current))
                    {
                        json.Append("\\u");
                        json.Append(((int)current).ToString("x4", CultureInfo.InvariantCulture));
                    }
                    else json.Append(current);
                    break;
            }
        }
        json.Append('"');
    }
}

public partial class Main
{
    private void TryAppendSemanticPlacementValidation(SemanticPlacementValidationDiagnostic diagnostic)
    {
        try
        {
            string directory = Path.GetDirectoryName(SemanticPlacementValidationPath);
            if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
            File.AppendAllText(
                SemanticPlacementValidationPath,
                SemanticPlacementValidationJson.Serialize(diagnostic));
            Logger.Info?.Log(
                $"map_projector semantic placement validation written: {SemanticPlacementValidationPath}");
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"semantic_placement_validation_write_failed:{ex.GetType().Name}:{ex.Message}");
            Logger.Error?.Log($"map_projector semantic placement validation write failed: {ex}");
        }
    }
}
