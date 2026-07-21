using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace mapproj;

internal static class HeartbeatJson
{
    private static readonly string[] UnsupportedFeatures =
    {
        "full_map_export_not_implemented",
        "entity_export_not_implemented",
        "full_entity_export_not_implemented",
        "strategic_selection_not_implemented"
    };

    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        RuntimeStatus runtime,
        LastOrielleCommandStatus lastOrielleCommand,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface,
        PlacedBuildingsSurface placedBuildings,
        SpatialSubstrateStatus spatialSubstrate,
        CoordinateModelStatus coordinateModel,
        ObservationTraceStatus observationTrace,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        if (reconnaissance == null)
        {
            reconnaissance = ReconnaissanceStatus.NotAttemptedStatus();
        }

        if (learningSurface == null)
        {
            learningSurface = LearningSurfaceStatus.NotAttemptedStatus();
        }

        if (placedBuildings == null)
        {
            placedBuildings = PlacedBuildingsSurface.NotAttempted();
        }

        if (spatialSubstrate == null)
        {
            spatialSubstrate = SpatialSubstrateStatus.NotAttempted();
        }

        if (coordinateModel == null)
        {
            coordinateModel = CoordinateModelStatus.NotAttempted();
        }

        if (observationTrace == null)
        {
            observationTrace = ObservationTraceStatus.NotAvailable(
                tick: exportTick,
                previousTick: null,
                traceEpoch: 1,
                resetReason: "observation_trace_not_attempted",
                current: ObservationSnapshot.Empty(exportTick),
                previous: null,
                notes: new List<string> { "observation_trace_not_attempted" },
                recentEvents: new List<ObservationTraceEvent>());
        }

        StringBuilder json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"schema_version\": \"1.6\",");
        json.AppendLine("  \"source\": \"shapez2_map_projector\",");
        json.AppendLine("  \"mod_loaded\": true,");
        json.Append("  \"export_tick\": ");
        json.Append(exportTick.ToString(CultureInfo.InvariantCulture));
        json.AppendLine(",");
        json.Append("  \"exported_at_utc\": ");
        AppendJsonString(
            json,
            exportedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        json.AppendLine(",");
        json.Append("  \"game_available\": ");
        AppendJsonBool(json, runtime.CoreAvailable);
        json.AppendLine(",");
        json.Append("  \"save_loaded\": ");
        AppendJsonBool(json, runtime.GameplaySessionDetected);
        json.AppendLine(",");
        json.AppendLine("  \"runtime\": {");
        AppendJsonBoolProperty(json, "probe_attempted", runtime.ProbeAttempted, trailingComma: true);
        AppendJsonBoolProperty(json, "core_available", runtime.CoreAvailable, trailingComma: true);
        AppendJsonBoolProperty(json, "local_player_available", runtime.LocalPlayerAvailable, trailingComma: true);
        AppendJsonBoolProperty(json, "current_map_handle_available", runtime.CurrentMapHandleAvailable, trailingComma: true);
        AppendJsonBoolProperty(json, "gameplay_session_detected", runtime.GameplaySessionDetected, trailingComma: true);
        if (!string.IsNullOrWhiteSpace(runtime.GameplaySessionSignal))
        {
            json.Append("    \"gameplay_session_signal\": ");
            AppendJsonString(json, runtime.GameplaySessionSignal);
            json.AppendLine(",");
        }
        if (!string.IsNullOrWhiteSpace(runtime.GameInstanceId))
        {
            json.Append("    \"game_instance_id\": ");
            AppendJsonString(json, runtime.GameInstanceId);
            json.AppendLine(",");
        }

        json.Append("    \"probe_status\": ");
        AppendJsonString(json, runtime.ProbeStatus);
        json.AppendLine();
        json.AppendLine("  },");
        AppendReconnaissance(json, reconnaissance);
        json.AppendLine(",");
        AppendLearningSurface(json, learningSurface);
        json.AppendLine(",");
        AppendPlacedBuildings(json, placedBuildings);
        json.AppendLine(",");
        AppendSpatialSubstrate(json, spatialSubstrate);
        json.AppendLine(",");
        AppendCoordinateModel(json, coordinateModel);
        json.AppendLine(",");
        AppendObservationTrace(json, observationTrace);
        json.AppendLine(",");
        AppendLastOrielleCommand(json, lastOrielleCommand);
        json.AppendLine(",");
        json.AppendLine("  \"diagnostics\": {");
        AppendStringArrayProperty(json, "errors", errors, trailingComma: true);
        AppendStringArrayProperty(json, "warnings", warnings, trailingComma: true);
        AppendStringArrayProperty(json, "unsupported", UnsupportedFeatures, trailingComma: false);
        json.AppendLine("  }");
        json.AppendLine("}");
        return json.ToString();
    }

    private static void AppendReconnaissance(StringBuilder json, ReconnaissanceStatus reconnaissance)
    {
        json.AppendLine("  \"reconnaissance\": {");
        AppendJsonBoolProperty(json, "attempted", reconnaissance.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "gated_by_gameplay_session", reconnaissance.GatedByGameplaySession, trailingComma: true);
        AppendJsonStringProperty(json, "    ", "status", reconnaissance.Status, trailingComma: true);

        json.AppendLine("    \"map_summary\": {");
        AppendJsonBoolProperty(json, "      ", "attempted", reconnaissance.MapSummary.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "available", reconnaissance.MapSummary.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "type_name", reconnaissance.MapSummary.TypeName, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "entity_count", reconnaissance.MapSummary.EntityCount, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "island_count", reconnaissance.MapSummary.IslandCount, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "building_count", reconnaissance.MapSummary.BuildingCount, trailingComma: false);
        json.AppendLine("    },");

        json.AppendLine("    \"tutorial_or_objective\": {");
        AppendJsonBoolProperty(json, "      ", "attempted", reconnaissance.TutorialOrObjective.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "available", reconnaissance.TutorialOrObjective.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text", reconnaissance.TutorialOrObjective.InstructionText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", reconnaissance.TutorialOrObjective.SourceSignal, trailingComma: false);
        json.AppendLine("    },");

        json.AppendLine("    \"highlight_markers\": {");
        AppendJsonBoolProperty(json, "      ", "attempted", reconnaissance.HighlightMarkers.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "available", reconnaissance.HighlightMarkers.Available, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "marker_count", reconnaissance.HighlightMarkers.MarkerCount, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", reconnaissance.HighlightMarkers.SourceSignal, trailingComma: false);
        json.AppendLine("    }");
        json.Append("  }");
    }

    private static void AppendLearningSurface(StringBuilder json, LearningSurfaceStatus learningSurface)
    {
        LearningTutorialSurface tutorial = learningSurface.Tutorial ?? LearningTutorialSurface.Unavailable();
        LearningHighlightTargetsSurface highlightTargets =
            learningSurface.HighlightTargets ?? LearningHighlightTargetsSurface.Unavailable();
        LearningAvailableToolsSurface availableTools =
            learningSurface.AvailableTools ?? LearningAvailableToolsSurface.NotAttempted();
        InteractiveTutorialSurface interactiveTutorial =
            learningSurface.InteractiveTutorial ?? InteractiveTutorialSurface.NotAttempted();

        json.AppendLine("  \"learning_surface\": {");
        AppendJsonBoolProperty(json, "attempted", learningSurface.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "gated_by_gameplay_session", learningSurface.GatedByGameplaySession, trailingComma: true);
        AppendJsonStringProperty(json, "    ", "status", learningSurface.Status, trailingComma: true);

        json.AppendLine("    \"tutorial\": {");
        AppendJsonBoolProperty(json, "      ", "available", tutorial.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "step_id", tutorial.StepId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_lazy_text", tutorial.InstructionLazyText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text", tutorial.InstructionText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text_plain", tutorial.InstructionTextPlain, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text_key", tutorial.InstructionTextKey, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "progress_current", tutorial.ProgressCurrent, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "progress_required", tutorial.ProgressRequired, trailingComma: true);
        AppendLearningProgressProperty(json, "      ", "progress", tutorial.Progress, trailingComma: true);
        AppendInputHintsProperty(json, "      ", "input_hints", tutorial.InputHints, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", tutorial.SourceSignal, trailingComma: false);
        json.AppendLine("    },");

        json.AppendLine("    \"highlight_targets\": {");
        AppendJsonBoolProperty(json, "      ", "available", highlightTargets.Available, trailingComma: true);
        AppendJsonIntProperty(json, "      ", "count", highlightTargets.Count, trailingComma: true);
        AppendHighlightTargetItemsProperty(json, highlightTargets.Items, trailingComma: false);
        json.AppendLine("    },");

        json.AppendLine("    \"available_tools\": {");
        AppendJsonBoolProperty(json, "      ", "attempted", availableTools.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "available", availableTools.Available, trailingComma: true);
        AppendToolItemsProperty(json, availableTools.Items, trailingComma: false);
        json.AppendLine("    },");

        AppendInteractiveTutorial(json, interactiveTutorial);
        json.AppendLine(",");
        AppendGuidedBeltRoute(json, learningSurface.GuidedBeltRoute ?? GuidedBeltRouteSurface.NotAttempted());
        json.AppendLine(",");
        AppendDeliveryObjective(json, learningSurface.DeliveryObjective ?? DeliveryObjectiveSurface.NotAttempted());
        json.AppendLine(",");
        AppendShapeResources(json, learningSurface.ShapeResources ?? ShapeResourceSurface.NotAttempted());
        json.AppendLine(",");
        AppendSquareExtraction(
            json,
            learningSurface.SquareExtraction ?? SquareExtractionSurface.NotAttempted());
        json.Append("  }");
    }

    private static void AppendDeliveryObjective(StringBuilder json, DeliveryObjectiveSurface value)
    {
        json.AppendLine("    \"delivery_objective\": {");
        AppendJsonBoolProperty(json, "      ", "available", value.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "goal_id", value.GoalId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "shape_code", value.ShapeCode, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "current", value.Current, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "required", value.Required, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "destination_id", value.DestinationId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", value.SourceSignal, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "limitation", value.Limitation, trailingComma: false);
        json.Append("    }");
    }

    private static void AppendShapeResources(StringBuilder json, ShapeResourceSurface value)
    {
        json.AppendLine("    \"shape_resources\": {");
        AppendJsonBoolProperty(json, "      ", "available", value.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "shape_code", value.ShapeCode, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "coordinate_space", value.CoordinateSpace, trailingComma: true);
        json.AppendLine("      \"chunks\": [");
        int count = value.Chunks?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            ShapeResourceChunk chunk = value.Chunks[i];
            json.Append("        {\"x\": ").Append(chunk.X).Append(", \"y\": ").Append(chunk.Y).Append(", \"z\": ").Append(chunk.Z).Append("}");
            if (i < count - 1) json.Append(',');
            json.AppendLine();
        }
        json.AppendLine("      ],");
        AppendNullableStringProperty(json, "      ", "source_signal", value.SourceSignal, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "limitation", value.Limitation, trailingComma: false);
        json.Append("    }");
    }

    private static void AppendSquareExtraction(StringBuilder json, SquareExtractionSurface value)
    {
        json.AppendLine("    \"square_extraction\": {");
        AppendJsonBoolProperty(json, "      ", "available", value.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "shape_code", value.ShapeCode, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "coordinate_space", value.CoordinateSpace, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "placement_initiator_id", value.PlacementInitiatorId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "definition_group_id", value.DefinitionGroupId, trailingComma: true);
        json.AppendLine("      \"candidates\": [");
        int candidateCount = value.Candidates?.Count ?? 0;
        for (int i = 0; i < candidateCount; i++)
        {
            SquareExtractionCandidate candidate = value.Candidates[i];
            json.AppendLine("        {");
            AppendJsonIntProperty(json, "          ", "x", candidate.X, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "y", candidate.Y, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "z", candidate.Z, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "orientation", candidate.Orientation, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "output_direction", candidate.OutputDirection, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "output_x", candidate.OutputX, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "output_y", candidate.OutputY, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "output_z", candidate.OutputZ, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "resource_chunk", candidate.ResourceChunk, trailingComma: true);
            AppendJsonBoolProperty(json, "          ", "resource_requirement_valid", candidate.ResourceRequirementValid, trailingComma: true);
            AppendJsonBoolProperty(json, "          ", "placement_requirements_valid", candidate.PlacementRequirementsValid, trailingComma: true);
            AppendJsonBoolProperty(json, "          ", "target_occupied", candidate.TargetOccupied, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "observed_definition_id", candidate.ObservedDefinitionId, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "observed_orientation", candidate.ObservedOrientation, trailingComma: false);
            json.Append("        }");
            if (i < candidateCount - 1) json.Append(',');
            json.AppendLine();
        }
        json.AppendLine("      ],");
        json.AppendLine("      \"vortex_inputs\": [");
        int inputCount = value.VortexInputs?.Count ?? 0;
        for (int i = 0; i < inputCount; i++)
        {
            VortexBeltInput input = value.VortexInputs[i];
            json.AppendLine("        {");
            AppendNullableStringProperty(json, "          ", "definition_id", input.DefinitionId, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "x", input.X, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "y", input.Y, trailingComma: true);
            AppendJsonIntProperty(json, "          ", "z", input.Z, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "input_direction", input.InputDirection, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "hub_definition_id", input.HubDefinitionId, trailingComma: false);
            json.Append("        }");
            if (i < inputCount - 1) json.Append(',');
            json.AppendLine();
        }
        json.AppendLine("      ],");
        AppendNullableStringProperty(json, "      ", "source_signal", value.SourceSignal, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "limitation", value.Limitation, trailingComma: false);
        json.Append("    }");
    }

    private static void AppendInteractiveTutorial(
        StringBuilder json,
        InteractiveTutorialSurface tutorial)
    {
        json.AppendLine("    \"interactive_tutorial\": {");
        AppendJsonBoolProperty(json, "      ", "available", tutorial.Available, trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "visible", tutorial.Visible, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "dialog_type", tutorial.DialogType, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "dialog_identity", tutorial.DialogIdentity, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "title_text", tutorial.TitleText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "title_text_key", tutorial.TitleTextKey, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "tutorial_kind", tutorial.TutorialKind, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "phase_id", tutorial.PhaseId, trailingComma: true);
        AppendNullableIntProperty(json, "      ", "phase_index", tutorial.PhaseIndex, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_lazy_text", tutorial.InstructionLazyText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text", tutorial.InstructionText, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text_plain", tutorial.InstructionTextPlain, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "instruction_text_key", tutorial.InstructionTextKey, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "expected_interaction", tutorial.ExpectedInteraction, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "expected_control", tutorial.ExpectedControl, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "tool", tutorial.Tool, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", tutorial.SourceSignal, trailingComma: false);
        json.AppendLine("    }");
    }

    private static void AppendGuidedBeltRoute(StringBuilder json, GuidedBeltRouteSurface route)
    {
        json.AppendLine("    \"guided_belt_route\": {");
        AppendJsonBoolProperty(json, "      ", "available", route.Available, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "tutorial_step_id", route.TutorialStepId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "placement_initiator_id", route.PlacementInitiatorId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "belt_definition_id", route.BeltDefinitionId, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "coordinate_space", route.CoordinateSpace, trailingComma: true);
        AppendGuidedRouteCells(json, "      ", "points", route.Points, trailingComma: true);
        AppendGuidedRouteCells(json, "      ", "anchors", route.Anchors, trailingComma: true);
        AppendGuidedRouteExpectedBuildings(
            json,
            "      ",
            "expected_buildings",
            route.ExpectedBuildings,
            trailingComma: true);
        AppendJsonBoolProperty(json, "      ", "complete", route.Complete, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "source_signal", route.SourceSignal, trailingComma: true);
        AppendNullableStringProperty(json, "      ", "limitation", route.Limitation, trailingComma: false);
        json.AppendLine("    }");
    }

    private static void AppendGuidedRouteExpectedBuildings(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<GuidedBeltExpectedBuilding> buildings,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        json.AppendLine("[");
        int count = buildings == null ? 0 : buildings.Count;
        for (int i = 0; i < count; i++)
        {
            GuidedBeltExpectedBuilding building = buildings[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(
                json,
                indent + "    ",
                "definition_id",
                building?.DefinitionId,
                trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "x", building?.Coordinate?.X ?? 0, trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "y", building?.Coordinate?.Y ?? 0, trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "z", building?.Coordinate?.Z ?? 0, trailingComma: true);
            AppendNullableStringProperty(
                json,
                indent + "    ",
                "rotation",
                building?.Rotation,
                trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < count - 1) json.Append(",");
            json.AppendLine();
        }
        json.Append(indent);
        json.Append("]");
        if (trailingComma) json.Append(",");
        json.AppendLine();
    }

    private static void AppendGuidedRouteCells(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<HighlightTargetCell> cells,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        json.AppendLine("[");
        int count = cells == null ? 0 : cells.Count;
        for (int i = 0; i < count; i++)
        {
            HighlightTargetCell cell = cells[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendJsonIntProperty(json, indent + "    ", "x", cell.X, trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "y", cell.Y, trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "z", cell.Z ?? 0, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < count - 1) json.Append(",");
            json.AppendLine();
        }
        json.Append(indent);
        json.Append("]");
        if (trailingComma) json.Append(",");
        json.AppendLine();
    }

    private static void AppendPlacedBuildings(StringBuilder json, PlacedBuildingsSurface placedBuildings)
    {
        if (placedBuildings == null)
        {
            placedBuildings = PlacedBuildingsSurface.NotAttempted();
        }

        json.AppendLine("  \"placed_buildings\": {");
        AppendJsonBoolProperty(json, "    ", "attempted", placedBuildings.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "    ", "gated_by_gameplay_session", placedBuildings.GatedByGameplaySession, trailingComma: true);
        AppendJsonBoolProperty(json, "    ", "available", placedBuildings.Available, trailingComma: true);
        AppendJsonStringProperty(json, "    ", "status", placedBuildings.Status, trailingComma: true);
        AppendNullableIntProperty(json, "    ", "count", placedBuildings.Count, trailingComma: true);
        AppendJsonIntProperty(json, "    ", "max_items", placedBuildings.MaxItems, trailingComma: true);
        AppendPlacedBuildingItemsProperty(json, placedBuildings.Items, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "source_signal", placedBuildings.SourceSignal, trailingComma: false);
        json.Append("  }");
    }

    private static void AppendLastOrielleCommand(
        StringBuilder json,
        LastOrielleCommandStatus command)
    {
        if (command == null)
        {
            json.Append("  \"last_orielle_command\": null");
            return;
        }

        json.AppendLine("  \"last_orielle_command\": {");
        AppendNullableStringProperty(json, "    ", "schema_version", command.SchemaVersion, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "game_instance_id", command.GameInstanceId, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "command_id", command.CommandId, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "correlation_id", command.CorrelationId, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "command_type", command.CommandType, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "lifecycle_state", command.LifecycleState, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "terminal_disposition", command.TerminalDisposition, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "terminal_reason", command.TerminalReason, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "processed_at_utc", command.ProcessedAtUtc, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "current_revision", command.CurrentRevision, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "accepted_revision", command.AcceptedRevision, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "orientation", command.Orientation, trailingComma: true);
        json.AppendLine("    \"coordinate\": {");
        AppendJsonIntProperty(json, "      ", "x", command.Coordinate?.X ?? 0, trailingComma: true);
        AppendJsonIntProperty(json, "      ", "y", command.Coordinate?.Y ?? 0, trailingComma: true);
        AppendJsonIntProperty(json, "      ", "z", command.Coordinate?.Z ?? 0, trailingComma: false);
        json.AppendLine("    }");
        json.Append("  }");
    }

    private static void AppendPlacedBuildingItemsProperty(
        StringBuilder json,
        IReadOnlyList<PlacedBuildingItem> items,
        bool trailingComma)
    {
        json.Append("    \"items\": ");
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
            PlacedBuildingItem item = items[i];
            json.AppendLine("      {");
            AppendJsonIntProperty(json, "        ", "index", item.Index, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "type_name", item.TypeName, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "definition_id", item.DefinitionId, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "variant_id", item.VariantId, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "label", item.Label, trailingComma: true);
            AppendPlacedBuildingPositionProperty(json, "        ", "transform_position", item.TransformPosition, trailingComma: true);
            AppendPlacedBuildingOrientationProperty(json, "        ", "orientation", item.Orientation, trailingComma: true);
            AppendJsonBoolProperty(json, "        ", "matches_current_tutorial_tool", item.MatchesCurrentTutorialTool, trailingComma: true);
            AppendNullableIntProperty(json, "        ", "matching_tool_index", item.MatchingToolIndex, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "matching_tool_key", item.MatchingToolKey, trailingComma: true);
            AppendNullableStringProperty(json, "        ", "source_signal", item.SourceSignal, trailingComma: false);
            json.Append("      }");
            if (i < items.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append("    ]");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendPlacedBuildingPositionProperty(
        StringBuilder json,
        string indent,
        string name,
        PlacedBuildingPosition position,
        bool trailingComma)
    {
        if (position == null)
        {
            position = PlacedBuildingPosition.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", position.Available, trailingComma: true);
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

    private static void AppendPlacedBuildingOrientationProperty(
        StringBuilder json,
        string indent,
        string name,
        PlacedBuildingOrientation orientation,
        bool trailingComma)
    {
        if (orientation == null)
        {
            orientation = PlacedBuildingOrientation.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", orientation.Available, trailingComma: true);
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

    private static void AppendSpatialSubstrate(StringBuilder json, SpatialSubstrateStatus spatialSubstrate)
    {
        if (spatialSubstrate == null)
        {
            spatialSubstrate = SpatialSubstrateStatus.NotAttempted();
        }

        json.AppendLine("  \"spatial_substrate\": {");
        AppendJsonBoolProperty(json, "    ", "attempted", spatialSubstrate.Attempted, trailingComma: true);
        AppendJsonBoolProperty(
            json,
            "    ",
            "gated_by_gameplay_session",
            spatialSubstrate.GatedByGameplaySession,
            trailingComma: true);
        AppendJsonBoolProperty(json, "    ", "available", spatialSubstrate.Available, trailingComma: true);
        AppendJsonStringProperty(json, "    ", "status", spatialSubstrate.Status, trailingComma: true);
        AppendNullableStringProperty(
            json,
            "    ",
            "coordinate_space",
            spatialSubstrate.CoordinateSpace,
            trailingComma: true);
        AppendSpatialSubstrateIslandsProperty(json, "    ", "islands", spatialSubstrate.Islands, trailingComma: true);
        AppendSpatialSubstrateExternalFileProperty(
            json,
            "    ",
            "external_file",
            spatialSubstrate.ExternalFile,
            trailingComma: true);
        AppendStringArrayProperty(json, "    ", "limitations", spatialSubstrate.Limitations, trailingComma: false);
        json.Append("  }");
    }

    private static void AppendSpatialSubstrateIslandsProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateIslandsSurface islands,
        bool trailingComma)
    {
        if (islands == null)
        {
            islands = SpatialSubstrateIslandsSurface.NotAttempted();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "attempted", islands.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "available", islands.Available, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "count", islands.Count, trailingComma: true);
        AppendJsonIntProperty(json, indent + "  ", "max_items", islands.MaxItems, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "items_inlined", islands.ItemsInlined, trailingComma: true);
        AppendSpatialSubstrateIslandItemsProperty(
            json,
            indent + "  ",
            "items",
            new List<SpatialSubstrateIslandItem>(),
            trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendSpatialSubstrateExternalFileProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateExternalFileReference externalFile,
        bool trailingComma)
    {
        if (externalFile == null)
        {
            externalFile = SpatialSubstrateExternalFileReference.CreateUnavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", externalFile.Available, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "path", externalFile.Path, trailingComma: true);
        AppendNullableStringProperty(
            json,
            indent + "  ",
            "schema_version",
            externalFile.SchemaVersion,
            trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "export_tick", externalFile.ExportTick, trailingComma: true);
        AppendNullableStringProperty(
            json,
            indent + "  ",
            "exported_at_utc",
            externalFile.ExportedAtUtc,
            trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendCoordinateModel(StringBuilder json, CoordinateModelStatus coordinateModel)
    {
        if (coordinateModel == null)
        {
            coordinateModel = CoordinateModelStatus.NotAttempted();
        }

        json.AppendLine("  \"coordinate_model\": {");
        AppendJsonBoolProperty(json, "    ", "attempted", coordinateModel.Attempted, trailingComma: true);
        AppendJsonBoolProperty(json, "    ", "available", coordinateModel.Available, trailingComma: true);
        AppendJsonStringProperty(json, "    ", "status", coordinateModel.Status, trailingComma: true);
        AppendCoordinateObservedSpacesProperty(
            json,
            "    ",
            "observed_spaces",
            coordinateModel.ObservedSpaces,
            trailingComma: true);
        AppendCoordinateRelationshipsProperty(
            json,
            "    ",
            "relationships",
            coordinateModel.Relationships,
            trailingComma: true);
        AppendCoordinateConversionApisProperty(
            json,
            "    ",
            "conversion_apis",
            coordinateModel.ConversionApis,
            trailingComma: true);
        AppendCoordinateConversionExamplesProperty(
            json,
            "    ",
            "conversion_examples",
            coordinateModel.ConversionExamples,
            trailingComma: true);
        AppendStringArrayProperty(json, "    ", "notes", coordinateModel.Notes, trailingComma: true);
        AppendStringArrayProperty(json, "    ", "limitations", coordinateModel.Limitations, trailingComma: false);
        json.Append("  }");
    }

    private static void AppendCoordinateObservedSpacesProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<CoordinateObservedSpace> spaces,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (spaces == null || spaces.Count == 0)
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
        for (int i = 0; i < spaces.Count; i++)
        {
            CoordinateObservedSpace space = spaces[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(json, indent + "    ", "name", space?.Name, trailingComma: true);
            AppendJsonBoolProperty(json, indent + "    ", "available", space?.Available == true, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source", space?.Source, trailingComma: true);
            AppendStringArrayProperty(json, indent + "    ", "source_types", space?.SourceTypes, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < spaces.Count - 1)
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

    private static void AppendCoordinateRelationshipsProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<CoordinateRelationship> relationships,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (relationships == null || relationships.Count == 0)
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
        for (int i = 0; i < relationships.Count; i++)
        {
            CoordinateRelationship relationship = relationships[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(json, indent + "    ", "from", relationship?.From, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "to", relationship?.To, trailingComma: true);
            AppendJsonBoolProperty(json, indent + "    ", "available", relationship?.Available == true, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "kind", relationship?.Kind, trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "x_multiplier", relationship?.XMultiplier, trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "y_multiplier", relationship?.YMultiplier, trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "z_multiplier", relationship?.ZMultiplier, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_signal", relationship?.SourceSignal, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "confidence", relationship?.Confidence, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < relationships.Count - 1)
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

    private static void AppendCoordinateConversionApisProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<CoordinateConversionApi> conversionApis,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (conversionApis == null || conversionApis.Count == 0)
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
        for (int i = 0; i < conversionApis.Count; i++)
        {
            CoordinateConversionApi conversionApi = conversionApis[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(json, indent + "    ", "from", conversionApi?.From, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "to", conversionApi?.To, trailingComma: true);
            AppendJsonBoolProperty(json, indent + "    ", "available", conversionApi?.Available == true, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_signal", conversionApi?.SourceSignal, trailingComma: true);
            AppendStringArrayProperty(json, indent + "    ", "notes", conversionApi?.Notes, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < conversionApis.Count - 1)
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

    private static void AppendCoordinateConversionExamplesProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<CoordinateConversionExample> examples,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (examples == null || examples.Count == 0)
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
        for (int i = 0; i < examples.Count; i++)
        {
            CoordinateConversionExample example = examples[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(json, indent + "    ", "kind", example?.Kind, trailingComma: true);
            AppendJsonBoolProperty(json, indent + "    ", "available", example?.Available == true, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_space", example?.SourceSpace, trailingComma: true);
            AppendCoordinateExampleCoordinateProperty(
                json,
                indent + "    ",
                "source",
                example?.Source,
                trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "target_space", example?.TargetSpace, trailingComma: true);
            AppendCoordinateExampleCoordinateProperty(
                json,
                indent + "    ",
                "target",
                example?.Target,
                trailingComma: true);
            AppendCoordinateExampleBoundsProperty(
                json,
                indent + "    ",
                "target_bounds",
                example?.TargetBounds,
                trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source_signal", example?.SourceSignal, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "confidence", example?.Confidence, trailingComma: true);
            AppendStringArrayProperty(json, indent + "    ", "notes", example?.Notes, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < examples.Count - 1)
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

    private static void AppendCoordinateExampleCoordinateProperty(
        StringBuilder json,
        string indent,
        string name,
        CoordinateExampleCoordinate coordinate,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (coordinate == null)
        {
            json.Append("null");
            if (trailingComma)
            {
                json.Append(",");
            }

            json.AppendLine();
            return;
        }

        json.AppendLine("{");
        bool hasChunkFields = coordinate.ChunkX.HasValue || coordinate.ChunkY.HasValue ||
                              coordinate.LocalX.HasValue || coordinate.LocalY.HasValue;
        if (hasChunkFields)
        {
            AppendNullableIntProperty(json, indent + "  ", "chunk_x", coordinate.ChunkX, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "chunk_y", coordinate.ChunkY, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "local_x", coordinate.LocalX, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "local_y", coordinate.LocalY, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "z", coordinate.Z, trailingComma: false);
        }
        else
        {
            AppendNullableIntProperty(json, indent + "  ", "x", coordinate.X, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "y", coordinate.Y, trailingComma: true);
            AppendNullableIntProperty(json, indent + "  ", "z", coordinate.Z, trailingComma: false);
        }

        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendCoordinateExampleBoundsProperty(
        StringBuilder json,
        string indent,
        string name,
        CoordinateExampleBounds bounds,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (bounds == null)
        {
            json.Append("null");
            if (trailingComma)
            {
                json.Append(",");
            }

            json.AppendLine();
            return;
        }

        json.AppendLine("{");
        AppendJsonBoolProperty(json, indent + "  ", "available", bounds.Available, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_x", bounds.MinX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_y", bounds.MinY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_z", bounds.MinZ, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_x", bounds.MaxX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_y", bounds.MaxY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_z", bounds.MaxZ, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "bounds_semantics", bounds.BoundsSemantics, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendSpatialSubstrateIslandItemsProperty(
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
            AppendJsonIntProperty(json, indent + "    ", "index", item.Index, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "type_name", item.TypeName, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "definition_id", item.DefinitionId, trailingComma: true);
            AppendJsonBoolProperty(
                json,
                indent + "    ",
                "transform_available",
                item.TransformAvailable,
                trailingComma: true);
            AppendPlacedBuildingPositionProperty(
                json,
                indent + "    ",
                "position",
                item.Position,
                trailingComma: true);
            AppendPlacedBuildingOrientationProperty(
                json,
                indent + "    ",
                "orientation",
                item.Orientation,
                trailingComma: true);
            AppendSpatialSubstrateBoundsProperty(
                json,
                indent + "    ",
                "bounds",
                item.Bounds,
                trailingComma: true);
            AppendSpatialSubstrateFootprintProperty(
                json,
                indent + "    ",
                "footprint",
                item.Footprint,
                trailingComma: true);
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

    private static void AppendSpatialSubstrateBoundsProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateBounds bounds,
        bool trailingComma)
    {
        if (bounds == null)
        {
            bounds = SpatialSubstrateBounds.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", bounds.Available, trailingComma: true);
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

    private static void AppendSpatialSubstrateFootprintProperty(
        StringBuilder json,
        string indent,
        string name,
        SpatialSubstrateFootprint footprint,
        bool trailingComma)
    {
        if (footprint == null)
        {
            footprint = SpatialSubstrateFootprint.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", footprint.Available, trailingComma: true);
        AppendNullableStringProperty(
            json,
            indent + "  ",
            "coordinate_space",
            footprint.CoordinateSpace,
            trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "cell_count", footprint.CellCount, trailingComma: true);
        AppendJsonIntProperty(json, indent + "  ", "max_cells", footprint.MaxCells, trailingComma: true);
        AppendHighlightTargetCellsProperty(json, indent + "  ", "cells", footprint.Cells, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", footprint.SourceSignal, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendObservationTrace(StringBuilder json, ObservationTraceStatus trace)
    {
        json.AppendLine("  \"observation_trace\": {");
        AppendJsonBoolProperty(json, "    ", "available", trace.Available, trailingComma: true);
        AppendJsonIntProperty(json, "    ", "tick", trace.Tick, trailingComma: true);
        AppendNullableIntProperty(json, "    ", "previous_tick", trace.PreviousTick, trailingComma: true);
        AppendJsonIntProperty(json, "    ", "trace_epoch", trace.TraceEpoch, trailingComma: true);
        AppendNullableStringProperty(json, "    ", "reset_reason", trace.ResetReason, trailingComma: true);
        AppendObservationSnapshotProperty(json, "    ", "current", trace.Current, trailingComma: true);
        AppendObservationSnapshotProperty(json, "    ", "previous", trace.Previous, trailingComma: true);
        AppendObservationDeltaProperty(json, "    ", "delta", trace.Delta, trailingComma: true);
        AppendObservationOutcomeProperty(json, "    ", "outcome", trace.Outcome, trailingComma: true);
        AppendObservationEventsProperty(json, "    ", "recent_events", trace.RecentEvents, trailingComma: false);
        json.Append("  }");
    }

    private static void AppendObservationSnapshotProperty(
        StringBuilder json,
        string indent,
        string name,
        ObservationSnapshot snapshot,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (snapshot == null)
        {
            json.Append("null");
            if (trailingComma)
            {
                json.Append(",");
            }

            json.AppendLine();
            return;
        }

        json.AppendLine("{");
        AppendNullableStringProperty(json, indent + "  ", "tutorial_step_id", snapshot.TutorialStepId, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "progress_current", snapshot.ProgressCurrent, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "progress_required", snapshot.ProgressRequired, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "building_count", snapshot.BuildingCount, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "highlight_target_count", snapshot.HighlightTargetCount, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendObservationDeltaProperty(
        StringBuilder json,
        string indent,
        string name,
        ObservationTraceDelta delta,
        bool trailingComma)
    {
        if (delta == null)
        {
            delta = ObservationTraceDelta.Empty();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "tutorial_step_changed", delta.TutorialStepChanged, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "previous_tutorial_step_id", delta.PreviousTutorialStepId, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "current_tutorial_step_id", delta.CurrentTutorialStepId, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "progress_changed", delta.ProgressChanged, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "progress_delta", delta.ProgressDelta, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "building_count_changed", delta.BuildingCountChanged, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "building_count_delta", delta.BuildingCountDelta, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "highlight_target_count_changed", delta.HighlightTargetCountChanged, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "highlight_target_count_delta", delta.HighlightTargetCountDelta, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendObservationOutcomeProperty(
        StringBuilder json,
        string indent,
        string name,
        ObservationTraceOutcome outcome,
        bool trailingComma)
    {
        if (outcome == null)
        {
            outcome = ObservationTraceOutcome.Unclassified(
                kind: ObservationOutcomeKinds.None,
                confidence: "not_available",
                notes: new List<string>());
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "classified", outcome.Classified, trailingComma: true);
        AppendJsonStringProperty(json, indent + "  ", "kind", outcome.Kind, trailingComma: true);
        AppendJsonStringProperty(json, indent + "  ", "confidence", outcome.Confidence, trailingComma: true);
        AppendStringArrayProperty(json, indent + "  ", "notes", outcome.Notes, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendObservationEventsProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<ObservationTraceEvent> events,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (events == null || events.Count == 0)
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
        for (int i = 0; i < events.Count; i++)
        {
            ObservationTraceEvent traceEvent = events[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendJsonIntProperty(json, indent + "    ", "tick", traceEvent.Tick, trailingComma: true);
            AppendJsonStringProperty(json, indent + "    ", "kind", traceEvent.Kind, trailingComma: true);
            AppendObservationTraceValueProperty(
                json,
                indent + "    ",
                "from",
                traceEvent.FromInt,
                traceEvent.FromString,
                trailingComma: true);
            AppendObservationTraceValueProperty(
                json,
                indent + "    ",
                "to",
                traceEvent.ToInt,
                traceEvent.ToStringValue,
                trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "delta", traceEvent.Delta, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "outcome_kind", traceEvent.OutcomeKind, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "confidence", traceEvent.Confidence, trailingComma: true);
            AppendNullableStringProperty(
                json,
                indent + "    ",
                "previous_tutorial_step_id",
                traceEvent.PreviousTutorialStepId,
                trailingComma: true);
            AppendNullableStringProperty(
                json,
                indent + "    ",
                "current_tutorial_step_id",
                traceEvent.CurrentTutorialStepId,
                trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "progress_delta", traceEvent.ProgressDelta, trailingComma: true);
            AppendNullableIntProperty(
                json,
                indent + "    ",
                "building_count_delta",
                traceEvent.BuildingCountDelta,
                trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "reset_reason", traceEvent.ResetReason, trailingComma: true);
            AppendNullableIntProperty(json, indent + "    ", "trace_epoch", traceEvent.TraceEpoch, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < events.Count - 1)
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

    private static void AppendObservationTraceValueProperty(
        StringBuilder json,
        string indent,
        string name,
        int? intValue,
        string stringValue,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (intValue.HasValue)
        {
            json.Append(intValue.Value.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            AppendNullableJsonString(json, stringValue);
        }

        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendHighlightTargetItemsProperty(
        StringBuilder json,
        IReadOnlyList<LearningHighlightTargetItem> items,
        bool trailingComma)
    {
        json.Append("      \"items\": ");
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
            LearningHighlightTargetItem item = items[i];
            json.AppendLine("        {");
            AppendNullableStringProperty(json, "          ", "type_name", item.TypeName, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "target_key", item.TargetKey, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "target_label", item.TargetLabel, trailingComma: true);
            AppendNullableBoolProperty(json, "          ", "matches_available_tool", item.MatchesAvailableTool, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "matching_tool_index", item.MatchingToolIndex, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "matching_tool_key", item.MatchingToolKey, trailingComma: true);
            AppendJsonBoolProperty(json, "          ", "placement_geometry_available", item.PlacementGeometryAvailable, trailingComma: true);
            AppendJsonStringProperty(json, "          ", "placement_geometry_status", item.PlacementGeometryStatus, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "coordinate_space", item.CoordinateSpace, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "cell_count", item.CellCount, trailingComma: true);
            AppendHighlightTargetBoundsProperty(json, "          ", "bounds", item.Bounds, trailingComma: true);
            AppendHighlightTargetCellsProperty(json, "          ", "cells", item.Cells, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "placement_geometry_source_signal", item.PlacementGeometrySourceSignal, trailingComma: true);
            AppendStringArrayProperty(json, "          ", "warnings", item.Warnings, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "source_signal", item.SourceSignal, trailingComma: false);
            json.Append("        }");
            if (i < items.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append("      ]");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendToolItemsProperty(
        StringBuilder json,
        IReadOnlyList<LearningToolItem> items,
        bool trailingComma)
    {
        json.Append("      \"items\": ");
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
            LearningToolItem item = items[i];
            json.AppendLine("        {");
            AppendNullableIntProperty(json, "          ", "slot", item.Slot, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "key", item.Key, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "inferred_hotbar_slot", item.InferredHotbarSlot, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "inferred_hotbar_key", item.InferredHotbarKey, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "hotbar_inference_source", item.HotbarInferenceSource, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "hotbar_inference_confidence", item.HotbarInferenceConfidence, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "label", item.Label, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "label_key", item.LabelKey, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "title_lazy_text", item.TitleLazyText, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "definition_id", item.DefinitionId, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "placement_initiator_id", item.PlacementInitiatorId, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "building_or_tool_key", item.BuildingOrToolKey, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "content_key", item.ContentKey, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "toolbar_index", item.ToolbarIndex, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "toolbar_path", item.ToolbarPath, trailingComma: true);
            AppendNullableIntArrayProperty(json, "          ", "toolbar_path_indices", item.ToolbarPathIndices, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "toolbar_category_index", item.ToolbarCategoryIndex, trailingComma: true);
            AppendNullableIntProperty(json, "          ", "toolbar_child_index", item.ToolbarChildIndex, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "type_name", item.TypeName, trailingComma: true);
            AppendNullableStringProperty(json, "          ", "source_signal", item.SourceSignal, trailingComma: false);
            json.Append("        }");
            if (i < items.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append("      ]");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendStringArrayProperty(
        StringBuilder json,
        string name,
        IReadOnlyList<string> values,
        bool trailingComma)
    {
        AppendStringArrayProperty(json, "    ", name, values, trailingComma);
    }

    private static void AppendSemanticCoordinateArray(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<SemanticCoordinate> values,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": [");
        int count = values?.Count ?? 0;
        for (int i = 0; i < count; i++)
        {
            SemanticCoordinate coordinate = values[i];
            if (i > 0) json.Append(',');
            json.Append("{\"x\":");
            json.Append(coordinate.X.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"y\":");
            json.Append(coordinate.Y.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"z\":");
            json.Append((coordinate.Z ?? 0).ToString(CultureInfo.InvariantCulture));
            json.Append('}');
        }
        json.Append(']');
        if (trailingComma) json.Append(',');
        json.AppendLine();
    }

    private static void AppendNullableSemanticCoordinate(
        StringBuilder json,
        string indent,
        string name,
        SemanticCoordinate value,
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
            json.Append("{\"x\":");
            json.Append(value.X.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"y\":");
            json.Append(value.Y.ToString(CultureInfo.InvariantCulture));
            json.Append(",\"z\":");
            json.Append((value.Z ?? 0).ToString(CultureInfo.InvariantCulture));
            json.Append('}');
        }
        if (trailingComma) json.Append(',');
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

    private static void AppendHighlightTargetBoundsProperty(
        StringBuilder json,
        string indent,
        string name,
        HighlightTargetBounds bounds,
        bool trailingComma)
    {
        if (bounds == null)
        {
            bounds = HighlightTargetBounds.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", bounds.Available, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "coordinate_space", bounds.CoordinateSpace, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "bounds_source", bounds.BoundsSource, trailingComma: true);
        AppendNullableStringProperty(json, indent + "  ", "source_signal", bounds.SourceSignal, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_x", bounds.MinX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_y", bounds.MinY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "min_z", bounds.MinZ, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_x", bounds.MaxX, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_y", bounds.MaxY, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "max_z", bounds.MaxZ, trailingComma: false);
        json.Append(indent);
        json.Append("}");
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendInputHintsProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<InputHintSurface> hints,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (hints == null || hints.Count == 0)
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
        for (int i = 0; i < hints.Count; i++)
        {
            InputHintSurface hint = hints[i];
            json.Append(indent);
            json.AppendLine("  {");
            AppendNullableStringProperty(json, indent + "    ", "kind", hint.Kind, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "name", hint.Name, trailingComma: true);
            AppendNullableStringProperty(json, indent + "    ", "source", hint.Source, trailingComma: false);
            json.Append(indent);
            json.Append("  }");
            if (i < hints.Count - 1)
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

    private static void AppendHighlightTargetCellsProperty(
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
            AppendJsonIntProperty(json, indent + "    ", "x", cell.X, trailingComma: true);
            AppendJsonIntProperty(json, indent + "    ", "y", cell.Y, trailingComma: true);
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

    private static void AppendJsonBoolProperty(
        StringBuilder json,
        string name,
        bool value,
        bool trailingComma)
    {
        AppendJsonBoolProperty(json, "    ", name, value, trailingComma);
    }

    private static void AppendJsonBoolProperty(
        StringBuilder json,
        string indent,
        string name,
        bool value,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        AppendJsonBool(json, value);
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendJsonIntProperty(
        StringBuilder json,
        string indent,
        string name,
        int value,
        bool trailingComma)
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

    private static void AppendJsonStringProperty(
        StringBuilder json,
        string indent,
        string name,
        string value,
        bool trailingComma)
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
        AppendNullableJsonString(json, value);
        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendLearningProgressProperty(
        StringBuilder json,
        string indent,
        string name,
        LearningProgressSurface progress,
        bool trailingComma)
    {
        if (progress == null)
        {
            progress = LearningProgressSurface.Unavailable();
        }

        json.Append(indent);
        AppendJsonString(json, name);
        json.AppendLine(": {");
        AppendJsonBoolProperty(json, indent + "  ", "available", progress.Available, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "current", progress.Current, trailingComma: true);
        AppendNullableIntProperty(json, indent + "  ", "required", progress.Required, trailingComma: true);
        AppendJsonBoolProperty(json, indent + "  ", "complete", progress.Complete, trailingComma: true);
        AppendNullableDoubleProperty(json, indent + "  ", "ratio", progress.Ratio, trailingComma: false);
        json.Append(indent);
        json.Append("}");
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

        json.AppendLine();
    }

    private static void AppendNullableIntArrayProperty(
        StringBuilder json,
        string indent,
        string name,
        IReadOnlyList<int> values,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (values == null)
        {
            json.Append("null");
        }
        else
        {
            json.Append("[");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0)
                {
                    json.Append(", ");
                }

                json.Append(values[i].ToString(CultureInfo.InvariantCulture));
            }

            json.Append("]");
        }

        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendNullableDoubleProperty(
        StringBuilder json,
        string indent,
        string name,
        double? value,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (value.HasValue)
        {
            json.Append(value.Value.ToString("0.0################", CultureInfo.InvariantCulture));
        }
        else
        {
            json.Append("null");
        }

        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendNullableBoolProperty(
        StringBuilder json,
        string indent,
        string name,
        bool? value,
        bool trailingComma)
    {
        json.Append(indent);
        AppendJsonString(json, name);
        json.Append(": ");
        if (value.HasValue)
        {
            AppendJsonBool(json, value.Value);
        }
        else
        {
            json.Append("null");
        }

        if (trailingComma)
        {
            json.Append(",");
        }

        json.AppendLine();
    }

    private static void AppendJsonBool(StringBuilder json, bool value)
    {
        json.Append(value ? "true" : "false");
    }

    private static void AppendNullableJsonString(StringBuilder json, string value)
    {
        if (value == null)
        {
            json.Append("null");
            return;
        }

        AppendJsonString(json, value);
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
