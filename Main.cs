using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Core.Logging;
using ShapezShifter.Flow;
using ShapezShifter.Hijack;

namespace mapproj;

public partial class Main : IMod
{
    private const float HeartbeatIntervalSeconds = 1.0f;
    private const int MaxDiagnostics = 20;
    private const string MapHandleOnlyWarning = "current_map_handle_available_does_not_imply_save_loaded";
    private const string MapSummaryUnavailableWarning = "map_summary_unavailable";
    private const string MapSummaryCountsUnavailableWarning = "map_summary_counts_unavailable";
    private const string TutorialInstructionUnavailableWarning = "tutorial_or_objective_instruction_unavailable";
    private const string HighlightMarkersUnavailableWarning = "highlight_marker_signal_unavailable";
    private const string LearningSurfaceTutorialUnavailableWarning = "learning_surface_tutorial_unavailable";
    private const string TutorialProgressUnavailableWarning = "tutorial_progress_not_found";
    private const string LearningSurfaceHighlightTargetsUnavailableWarning = "learning_surface_highlight_targets_unavailable";
    private const string AvailableToolsUnavailableWarning = "available_tools_unavailable";
    private const string LocalizationResolutionUnavailableWarning = "localization_resolution_unavailable";
    private const string HotbarRuntimeKeybindingUnavailableWarning = "hotbar_runtime_keybinding_unavailable";
    private const string HotbarKeyInferredWarning = "hotbar_key_inferred_from_toolbar_path_not_runtime_binding";
    private const string ToolDefinitionIdGenericWarning = "tool_definition_id_generic";
    private const string HighlightToolMatchUnavailableWarning = "highlight_tool_match_unavailable";
    private const string HighlightGeometryProviderNotFoundWarning = "highlight_geometry_provider_not_found";
    private const string HighlightGeometryCellsNotFoundWarning = "highlight_geometry_cells_not_found";
    private const string HighlightGeometryBoundsNotFoundWarning = "highlight_geometry_bounds_not_found";
    private const string HighlightGeometryProbeFailedWarning = "highlight_geometry_probe_failed";
    private const string HighlightGeometryCellsTruncatedWarning = "highlight_geometry_cells_truncated";
    private const string HighlightGeometryCoordinateSpaceUnknownWarning = "highlight_geometry_coordinate_space_unknown";
    private const string HighlightGeometrySingleTargetInferredWarning = "highlight_geometry_single_target_inferred";
    private const string PreviousObservationUnavailableWarning = "previous_observation_unavailable";
    private const string TraceResetOnNonGameplayWarning = "trace_reset_on_non_gameplay";
    private const string TraceResetOnDataUnavailableWarning = "trace_reset_on_observation_data_unavailable";
    private const string SpriteInputHintExtractedWarning = "sprite_input_hint_extracted";
    private const string SpatialSubstrateIslandsNotFoundWarning = "spatial_substrate_islands_not_found";
    private const string SpatialSubstrateBoundsNotFoundWarning = "spatial_substrate_bounds_not_found";
    private const string SpatialSubstrateFootprintNotFoundWarning = "spatial_substrate_footprint_not_found";
    private const string SpatialSubstrateCoordinateSpaceUnknownWarning = "spatial_substrate_coordinate_space_unknown";
    private const string SpatialSubstrateCellsTruncatedWarning = "spatial_substrate_cells_truncated";
    private const string SpatialSubstrateCellsNotExportedUnboundedWarning =
        "spatial_substrate_cells_not_exported_unbounded";
    private const string SpatialSubstrateProbeFailedWarning = "spatial_substrate_probe_failed";
    private const string SpatialSubstrateExportFailedWarning = "spatial_substrate_export_failed";
    private const string SpatialSubstrateExternalFileUnavailableWarning = "spatial_substrate_external_file_unavailable";
    private const string CoordinateModelConstantsNotFoundWarning = "coordinate_model_constants_not_found";
    private const string CoordinateModelConversionApiNotFoundWarning = "coordinate_model_conversion_api_not_found";
    private const string CoordinateModelProbeFailedWarning = "coordinate_model_probe_failed";
    private const string CoordinateModelRelationshipUnverifiedWarning = "coordinate_model_relationship_unverified";
    private const string CoordinateModelConversionExampleUnavailableWarning =
        "coordinate_model_conversion_example_unavailable";
    private const string CoordinateModelBoundsSemanticsUnknownWarning =
        "coordinate_model_bounds_semantics_unknown";
    private const string CoordinateModelConversionExampleFailedWarning =
        "coordinate_model_conversion_example_failed";
    private const string CoordinateModelDevlogRuntimeScaleMismatchNotedWarning =
        "coordinate_model_devlog_runtime_scale_mismatch_noted";
    private const string EventAppendFailedWarning = "event_append_failed";
    private const string EventDuplicateSuppressedWarning = "event_duplicate_suppressed";
    private const string EventExportUnavailableWarning = "event_export_unavailable";
    private const int MaxTutorialExecutors = 32;
    private const int MaxNestedStringBinders = 8;
    private const int MaxHighlightTargetItems = 16;
    private const int MaxHighlightTargetCountProbe = 1000;
    private const int MaxHighlightGeometryProbeItems = 128;
    private const int MaxHighlightGeometryCells = 64;
    private const int MaxRecentObservationEvents = 10;
    private const int MaxToolbarElements = 200;
    private const int MaxAvailableToolItems = 32;
    private const int MaxPlacedBuildingItems = 32;
    private const int MaxSpatialSubstrateItems = 32;
    private const int MaxSpatialSubstrateFootprintCells = 64;
    private const int MaxSpatialSubstrateFootprintCountProbe = 512;
    private const int MaxPlacementDiagnosticMembers = 64;

    private readonly ILogger Logger;
    private readonly List<string> DiagnosticErrors = new List<string>();
    private readonly List<string> DiagnosticWarnings = new List<string>();
    private readonly string ExportPath;
    private readonly string SpatialSubstrateExportPath;
    private readonly string EventLogPath;
    private readonly string PlacementDiagnosticsPath;
    private readonly string SemanticPlacementValidationPath;
    private readonly string OrientationAnalysisPath;
    private readonly string LatestFullOrientationAnalysisPath;
    private readonly string LatestFullOrientationAnalysisReferencePath;
    private readonly string CommandBridgePath;
    private RewirerHandle TickHandle;
    private bool TickHandleRegistered;
    private bool Disposed;
    private bool PlacementInvestigationTriggerLatched;
    private bool FirstSuccessfulWriteLogged;
    private bool FirstProbeSuccessLogged;
    private bool FirstProbeFailureLogged;
    private bool FirstReconnaissanceSuccessLogged;
    private bool FirstReconnaissanceFailureLogged;
    private bool FirstLearningSurfaceSuccessLogged;
    private bool FirstLearningSurfaceFailureLogged;
    private bool FirstSpatialSubstrateSuccessLogged;
    private bool FirstSpatialSubstrateFailureLogged;
    private Type GameBootstrapperType;
    private FieldInfo GameBootstrapperOrchestratorField;
    private FieldInfo GameOrchestratorGameField;
    private FieldInfo GameOrchestratorCurrentSubOrchestratorField;
    private PropertyInfo GameCurrentStateProperty;
    private FieldInfo GameSessionTutorialField;
    private FieldInfo GameSessionPlayerInteractionOrchestratorField;
    private FieldInfo GameSessionLocalizationManagerField;
    private FieldInfo GameSessionDialogStackField;
    private FieldInfo HudDialogStackOpenDialogsField;
    private FieldInfo PlayerInteractionToolbarField;
    private FieldInfo PlayerInteractionPlacementInitiatorRegistryField;
    private DateTime LastFailureLogUtc = DateTime.MinValue;
    private RuntimeStatus Runtime = RuntimeStatus.NotChecked();
    private string LastProbeStatus = RuntimeProbeStatus.NotChecked;
    private ObservationSnapshot PreviousObservation;
    private readonly List<ObservationTraceEvent> RecentObservationEvents = new List<ObservationTraceEvent>();
    private int ObservationTraceEpoch = 1;
    private bool ObservationTraceStarted;
    private float SecondsUntilNextHeartbeat = HeartbeatIntervalSeconds;
    private int ExportTick;
    private string LastWrittenMeaningfulEventIdentity;
    private object LastObservedGameInstanceHandle;
    private int GameInstanceEpoch;
    private string CurrentGameInstanceId;

    public Main(ILogger logger)
    {
        Logger = logger;
        Logger.Info?.Log("map_projector startup");

        ExportPath = ResolveExportPath();
        if (ExportPath == null)
        {
            AddDiagnosticError("persistent_export_root_unavailable");
            return;
        }

        SpatialSubstrateExportPath = ResolveSiblingExportPath(ExportPath, "spatial_substrate.json");
        EventLogPath = ResolveSiblingExportPath(ExportPath, "events.jsonl");
        PlacementDiagnosticsPath = ResolveSiblingExportPath(ExportPath, "placement_call_path.jsonl");
        SemanticPlacementValidationPath = ResolveSiblingExportPath(
            ExportPath,
            "semantic_placement_validation.jsonl");
        OrientationAnalysisPath = ResolveSiblingExportPath(ExportPath, "orientation_analysis.json");
        LatestFullOrientationAnalysisPath = ResolveSiblingExportPath(
            ExportPath,
            "orientation_analysis.latest_full.json");
        LatestFullOrientationAnalysisReferencePath = ResolveSiblingExportPath(
            ExportPath,
            "orientation_analysis.latest_full_reference.json");
        CommandBridgePath = ResolveSiblingExportPath(ExportPath, "command_bridge");
        Logger.Info?.Log($"map_projector heartbeat export path: {ExportPath}");
        RegisterHeartbeatTick();
        WriteHeartbeat();
    }

    public void Dispose()
    {
        if (Disposed)
        {
            Logger.Warning?.Log("map_projector dispose called after cleanup already ran");
            return;
        }

        Disposed = true;

        if (TickHandleRegistered)
        {
            try
            {
                GameRewirers.RemoveRewirer(TickHandle);
                TickHandleRegistered = false;
            }
            catch (Exception ex)
            {
                Logger.Error?.Log($"map_projector failed to remove heartbeat tick hook: {ex}");
            }
        }

        Logger.Info?.Log("map_projector disposed");
    }
}
