using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mapproj;

internal static class OrientationAnalysisJson
{
    public static string Serialize(OrientationAnalysisDiagnostic value)
    {
        StringBuilder json = new StringBuilder();
        json.Append('{');
        String(json, "schema_version", value.SchemaVersion);
        String(json, "capture_id", value.CaptureId);
        String(json, "mode", value.Mode);
        String(json, "recorded_at_utc", value.RecordedAtUtc);
        String(json, "game_version", value.GameVersion);
        String(json, "mod_version", value.ModVersion);
        String(json, "probe_version", value.ProbeVersion);
        String(json, "state_schema_version", value.StateSchemaVersion);
        NullableString(json, "game_instance_id", value.GameInstanceId);
        String(json, "state_revision", value.StateRevision);
        Integer(json, "export_tick", value.ExportTick);
        NullableString(json, "tutorial_step", value.TutorialStep);
        DiagnosticCell(json, "target", value.Target);
        NullableString(json, "target_source", value.TargetSource);
        SourceAnalysis(json, value.SourceAnalysis);
        TargetObservation(json, value.TargetObservation);
        FootprintObservation(json, value.TargetFootprintObservation);
        DiagnosticCells(json, "highlighted_targets", value.HighlightedTargets);
        Strings(json, "orientations_probed", value.OrientationsProbed);
        Boolean(json, "orientation_coverage_complete", value.OrientationCoverageComplete);
        Boolean(json, "placement_lifecycle_started", value.PlacementLifecycleStarted);
        Boolean(json, "placement_processors_run", value.PlacementProcessorsRun);
        NullableString(json, "placement_initiator_id", value.PlacementInitiatorId);
        NullableString(json, "initiator_type", value.InitiatorType);
        NullableBool(json, "can_start_placement", value.CanStartPlacement);
        NullableString(json, "placer_type", value.PlacerType);
        NullableString(json, "placement_data_type", value.PlacementDataType);
        NullableString(json, "placement_input_type", value.PlacementInputType);
        Strings(json, "processor_types", value.ProcessorTypes);
        NullableString(json, "expected_definition_group_id", value.ExpectedDefinitionGroupId);
        NullableString(json, "expected_semantic_identity", value.ExpectedSemanticIdentity);
        NullableString(json, "representing_definition_id", value.RepresentingDefinitionId);
        NullableString(json, "island_surface_query", value.IslandSurfaceQuery);
        NullableString(json, "routing_availability", value.RoutingAvailability);
        ObservedGeometry(json, value.ObservedGeometry);
        CurrentOutputRelationships(json, value.CurrentOutputRelationships);
        Results(json, value.OrientationResults);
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
        Boolean(json, "mutation_performed", value.MutationPerformed);
        String(json, "result", value.Result);
        Strings(json, "rejection_reasons", value.RejectionReasons);
        Strings(json, "limitations", value.Limitations);
        NullableString(json, "exception_type", value.ExceptionType);
        NullableString(json, "exception_message", value.ExceptionMessage, false);
        json.AppendLine("}");
        return json.ToString();
    }

    private static void SourceAnalysis(
        StringBuilder json,
        OrientationSourceAnalysisReference value)
    {
        Name(json, "source_analysis");
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        NullableString(json, "path", value.Path);
        NullableString(json, "sha256", value.Sha256);
        NullableString(json, "schema_version", value.SchemaVersion);
        NullableString(json, "capture_id", value.CaptureId);
        NullableString(json, "recorded_at_utc", value.RecordedAtUtc);
        NullableString(json, "game_instance_id", value.GameInstanceId);
        NullableString(json, "state_revision", value.StateRevision, false);
        json.Append("},");
    }

    private static void FootprintObservation(
        StringBuilder json,
        OrientationFootprintObservation value)
    {
        Name(json, "target_footprint_observation");
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        Integer(json, "occupied_tile_count", value.OccupiedTileCount);
        Name(json, "tiles");
        json.Append('[');
        if (value.Tiles != null)
        {
            for (int i = 0; i < value.Tiles.Count; i++)
            {
                if (i > 0) json.Append(',');
                OrientationFootprintTileObservation tile = value.Tiles[i];
                json.Append('{');
                Coordinate(json, "coordinate", tile?.Coordinate);
                Boolean(json, "occupied", tile?.Occupied ?? false);
                NullableString(json, "definition_id", tile?.DefinitionId);
                NullableString(json, "variant_id", tile?.VariantId);
                NullableString(json, "orientation", tile?.Orientation, false);
                json.Append('}');
            }
        }
        json.Append("]},");
    }

    private static void CurrentOutputRelationships(
        StringBuilder json,
        IReadOnlyList<OrientationCurrentOutputRelationship> values)
    {
        Name(json, "current_output_relationships");
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                OrientationCurrentOutputRelationship value = values[i];
                json.Append('{');
                NullableString(json, "canonical_command_value", value?.CanonicalCommandValue);
                Name(json, "relationship");
                OutputRelationship(json, value?.Relationship);
                json.Append('}');
            }
        }
        json.Append("],");
    }

    private static void TargetObservation(
        StringBuilder json,
        OrientationTargetObservation value)
    {
        Name(json, "target_observation");
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        Coordinate(json, "coordinate", value.Coordinate);
        Boolean(json, "island_building_surface_available", value.IslandBuildingSurfaceAvailable);
        Boolean(json, "occupied", value.Occupied);
        Boolean(json, "highlighted_extractor_target", value.HighlightedExtractorTarget);
        NullableBool(
            json,
            "general_building_placement_available",
            value.GeneralBuildingPlacementAvailable);
        NullableBool(json, "routing_surface_available", value.RoutingSurfaceAvailable, false);
        json.Append("},");
    }

    private static void ObservedGeometry(StringBuilder json, OrientationObservedGeometry value)
    {
        Name(json, "observed_geometry");
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        Integer(json, "sample_radius", value.SampleRadius);
        Name(json, "cells");
        json.Append('[');
        IReadOnlyList<OrientationGeometryCell> cells = value.Cells;
        if (cells != null)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                if (i > 0) json.Append(',');
                OrientationGeometryCell cell = cells[i];
                json.Append('{');
                Coordinate(json, "coordinate", cell?.Coordinate);
                NullableString(json, "direction_from_target", cell?.DirectionFromTarget);
                Integer(json, "distance", cell?.Distance ?? 0);
                Boolean(
                    json,
                    "island_building_surface_available",
                    cell?.IslandBuildingSurfaceAvailable ?? false);
                Boolean(json, "occupied", cell?.Occupied ?? false);
                Boolean(
                    json,
                    "highlighted_extractor_target",
                    cell?.HighlightedExtractorTarget ?? false);
                NullableBool(
                    json,
                    "general_building_placement_available",
                    cell?.GeneralBuildingPlacementAvailable);
                NullableBool(json, "routing_surface_available", cell?.RoutingSurfaceAvailable, false);
                json.Append('}');
            }
        }
        json.Append("]},");
    }

    private static void Results(StringBuilder json, IReadOnlyList<OrientationAnalysisResult> values)
    {
        Name(json, "orientation_results");
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                Result(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void Result(StringBuilder json, OrientationAnalysisResult value)
    {
        json.Append('{');
        String(json, "canonical_command_value", value.CanonicalCommandValue);
        NullableString(
            json,
            "placement_lifecycle_start_rotation",
            value.PlacementLifecycleStartRotation);
        NullableString(json, "input_preferred_rotation", value.InputPreferredRotation);
        String(json, "native_rotation_value", value.NativeRotationValue);
        LinePivot(json, "line_start_pivot", value.LineStartPivot);
        LinePivot(json, "line_end_pivot", value.LineEndPivot);
        Integer(json, "candidate_count", value.CandidateCount);
        Integer(json, "island_count", value.IslandCount);
        NullableString(json, "concrete_definition_id", value.ConcreteDefinitionId);
        Boolean(json, "candidate_belongs_to_expected_group", value.CandidateBelongsToExpectedGroup);
        Coordinate(json, "candidate_position", value.CandidatePosition);
        NullableString(json, "candidate_rotation", value.CandidateRotation);
        NullableString(json, "allowability", value.Allowability);
        NullableInteger(json, "allowability_value", value.AllowabilityValue);
        Boolean(json, "will_be_placed", value.WillBePlaced);
        Boolean(json, "can_afford", value.CanAfford);
        Boolean(json, "can_afford_blueprint_cost", value.CanAffordBlueprintCost);
        Boolean(json, "can_fit_chunk_limit", value.CanFitChunkLimit);
        Integer(json, "building_removal_count", value.BuildingRemovalCount);
        Integer(json, "island_removal_count", value.IslandRemovalCount);
        Strings(json, "processor_errors", value.ProcessorErrors);
        Coordinates(json, "candidate_footprint", value.CandidateFootprint);
        NativeOutputs(json, value.NativeOutputs);
        OutputRelationships(json, value.DerivedOutputRelationships);
        Coordinates(json, "nearby_occupied_tiles", value.NearbyOccupiedTiles);
        DirectionalSummaries(json, value.DirectionalGeometrySummaries);
        Boolean(json, "extractor_placement_valid", value.ExtractorPlacementValid);
        Strings(json, "rejection_reasons", value.RejectionReasons, false);
        json.Append('}');
    }

    private static void LinePivot(
        StringBuilder json,
        string name,
        OrientationLinePivot value)
    {
        Name(json, name);
        if (value == null)
        {
            json.Append("null,");
            return;
        }
        json.Append('{');
        Coordinate(json, "coordinate", value.Coordinate);
        NullableString(json, "direction", value.Direction, false);
        json.Append("},");
    }

    private static void NativeOutputs(StringBuilder json, IReadOnlyList<OrientationNativeOutput> values)
    {
        Name(json, "native_outputs");
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                OrientationNativeOutput value = values[i];
                json.Append('{');
                NullableString(json, "connector_type", value?.ConnectorType);
                Coordinate(json, "pivot_coordinate", value?.PivotCoordinate);
                NullableString(json, "direction", value?.Direction, false);
                json.Append('}');
            }
        }
        json.Append("],");
    }

    private static void OutputRelationships(
        StringBuilder json,
        IReadOnlyList<OrientationOutputRelationship> values)
    {
        Name(json, "derived_output_relationships");
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                OutputRelationship(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void OutputRelationship(
        StringBuilder json,
        OrientationOutputRelationship value)
    {
        json.Append('{');
        Coordinate(json, "output_tile", value?.OutputTile);
        Boolean(json, "source_footprint_occupied", value?.SourceFootprintOccupied ?? false);
        Boolean(json, "output_tile_occupied", value?.OutputTileOccupied ?? false);
        Boolean(
            json,
            "output_tile_highlighted_extractor_target",
            value?.OutputTileHighlightedExtractorTarget ?? false);
        Boolean(
            json,
            "output_tile_island_building_surface_available",
            value?.OutputTileIslandBuildingSurfaceAvailable ?? false);
        NullableBool(
            json,
            "general_building_placement_available",
            value?.GeneralBuildingPlacementAvailable);
        NullableBool(json, "routing_surface_available", value?.RoutingSurfaceAvailable, false);
        json.Append('}');
    }

    private static void DirectionalSummaries(
        StringBuilder json,
        IReadOnlyList<OrientationDirectionalGeometrySummary> values)
    {
        Name(json, "directional_geometry_summaries");
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                OrientationDirectionalGeometrySummary value = values[i];
                json.Append('{');
                NullableString(json, "direction", value?.Direction);
                Integer(json, "sampled_tile_count", value?.SampledTileCount ?? 0);
                Integer(
                    json,
                    "island_building_surface_tile_count",
                    value?.IslandBuildingSurfaceTileCount ?? 0);
                Integer(json, "occupied_tile_count", value?.OccupiedTileCount ?? 0);
                Integer(json, "unoccupied_tile_count", value?.UnoccupiedTileCount ?? 0);
                Integer(
                    json,
                    "highlighted_extractor_target_count",
                    value?.HighlightedExtractorTargetCount ?? 0);
                NullableInteger(
                    json,
                    "general_building_placement_available_count",
                    value?.GeneralBuildingPlacementAvailableCount);
                NullableInteger(
                    json,
                    "routing_surface_available_count",
                    value?.RoutingSurfaceAvailableCount,
                    false);
                json.Append('}');
            }
        }
        json.Append("],");
    }

    private static void DiagnosticCells(
        StringBuilder json,
        string name,
        IReadOnlyList<PlacementDiagnosticCell> values)
    {
        Name(json, name);
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                AppendDiagnosticCell(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void DiagnosticCell(StringBuilder json, string name, PlacementDiagnosticCell value)
    {
        Name(json, name);
        if (value == null) json.Append("null"); else AppendDiagnosticCell(json, value);
        json.Append(',');
    }

    private static void AppendDiagnosticCell(StringBuilder json, PlacementDiagnosticCell value)
    {
        json.Append('{');
        NullableString(json, "target_key", value?.TargetKey);
        Integer(json, "x", value?.X ?? 0);
        Integer(json, "y", value?.Y ?? 0);
        NullableInteger(json, "z", value?.Z);
        NullableString(json, "coordinate_space", value?.CoordinateSpace, false);
        json.Append('}');
    }

    private static void Coordinates(
        StringBuilder json,
        string name,
        IReadOnlyList<SemanticCoordinate> values)
    {
        Name(json, name);
        json.Append('[');
        if (values != null)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                AppendCoordinate(json, values[i]);
            }
        }
        json.Append("],");
    }

    private static void Coordinate(StringBuilder json, string name, SemanticCoordinate value)
    {
        Name(json, name);
        if (value == null) json.Append("null"); else AppendCoordinate(json, value);
        json.Append(',');
    }

    private static void AppendCoordinate(StringBuilder json, SemanticCoordinate value)
    {
        json.Append('{');
        Integer(json, "x", value?.X ?? 0);
        Integer(json, "y", value?.Y ?? 0);
        NullableInteger(json, "z", value?.Z, false);
        json.Append('}');
    }

    private static void Strings(
        StringBuilder json,
        string name,
        IReadOnlyList<string> values,
        bool comma = true)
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
        json.Append(']');
        Comma(json, comma);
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
