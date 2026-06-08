using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Core.Logging;
using ShapezShifter.Flow;
using ShapezShifter.Hijack;
using ShapezShifter.Kit;

namespace mapproj;

public class Main : IMod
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
    private const string HighlightProviderGeometryNotFoundWarning = "highlight_provider_geometry_not_found";
    private const string HighlightGeometryProbeFailedWarning = "highlight_geometry_probe_failed";
    private const string HighlightCellsTruncatedWarning = "highlight_cells_truncated";
    private const string HighlightCoordinateSpaceUnknownWarning = "highlight_coordinate_space_unknown";
    private const string HighlightGeometrySingleTargetInferredWarning = "highlight_geometry_single_target_inferred";
    private const string PreviousObservationUnavailableWarning = "previous_observation_unavailable";
    private const string TraceResetOnNonGameplayWarning = "trace_reset_on_non_gameplay";
    private const string TraceResetOnDataUnavailableWarning = "trace_reset_on_observation_data_unavailable";
    private const string SpriteInputHintExtractedWarning = "sprite_input_hint_extracted";
    private const int MaxTutorialExecutors = 32;
    private const int MaxNestedStringBinders = 8;
    private const int MaxHighlightTargetItems = 16;
    private const int MaxHighlightTargetCountProbe = 1000;
    private const int MaxHighlightGeometryProbeItems = 128;
    private const int MaxHighlightGeometryCells = 32;
    private const int MaxRecentObservationEvents = 10;
    private const int MaxToolbarElements = 200;
    private const int MaxAvailableToolItems = 32;
    private const int MaxPlacedBuildingItems = 32;

    private readonly ILogger Logger;
    private readonly List<string> DiagnosticErrors = new List<string>();
    private readonly List<string> DiagnosticWarnings = new List<string>();
    private readonly string ExportPath;
    private RewirerHandle TickHandle;
    private bool TickHandleRegistered;
    private bool Disposed;
    private bool FirstSuccessfulWriteLogged;
    private bool FirstProbeSuccessLogged;
    private bool FirstProbeFailureLogged;
    private bool FirstReconnaissanceSuccessLogged;
    private bool FirstReconnaissanceFailureLogged;
    private bool FirstLearningSurfaceSuccessLogged;
    private bool FirstLearningSurfaceFailureLogged;
    private Type GameBootstrapperType;
    private FieldInfo GameBootstrapperOrchestratorField;
    private FieldInfo GameOrchestratorGameField;
    private FieldInfo GameOrchestratorCurrentSubOrchestratorField;
    private PropertyInfo GameCurrentStateProperty;
    private FieldInfo GameSessionTutorialField;
    private FieldInfo GameSessionPlayerInteractionOrchestratorField;
    private FieldInfo GameSessionLocalizationManagerField;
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

    private string ResolveExportPath()
    {
        string persistentRoot = ResolvePersistentRoot();
        if (persistentRoot == null)
        {
            return null;
        }

        return Path.Combine(
            persistentRoot,
            "orielle",
            "shapez2",
            "map_projector",
            "state.json");
    }

    private string ResolvePersistentRoot()
    {
        string environmentRoot = Environment.GetEnvironmentVariable("SPZ2_PERSISTENT");
        if (!string.IsNullOrWhiteSpace(environmentRoot))
        {
            Logger.Info?.Log($"map_projector export root selected from SPZ2_PERSISTENT: {environmentRoot}");
            return environmentRoot;
        }

        string unityRoot = ResolveUnityPersistentDataPath();
        if (!string.IsNullOrWhiteSpace(unityRoot))
        {
            Logger.Info?.Log($"map_projector export root selected from Unity persistentDataPath: {unityRoot}");
            return unityRoot;
        }

        Logger.Error?.Log("map_projector heartbeat export disabled: no persistent export root available");
        return null;
    }

    private string ResolveUnityPersistentDataPath()
    {
        try
        {
            return UnityEngine.Application.persistentDataPath;
        }
        catch (Exception ex)
        {
            Logger.Error?.Log($"map_projector Unity persistentDataPath unavailable: {ex}");
            return null;
        }
    }

    private void RegisterHeartbeatTick()
    {
        try
        {
            TickHandle = this.OnTick(OnTick);
            TickHandleRegistered = true;
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"heartbeat_tick_registration_failed:{ex.GetType().Name}:{ex.Message}");
            Logger.Error?.Log($"map_projector failed to register heartbeat tick hook: {ex}");
        }
    }

    private void OnTick(float deltaTime)
    {
        if (Disposed || ExportPath == null)
        {
            return;
        }

        if (deltaTime > 0)
        {
            SecondsUntilNextHeartbeat -= deltaTime;
        }

        if (SecondsUntilNextHeartbeat > 0)
        {
            return;
        }

        SecondsUntilNextHeartbeat = HeartbeatIntervalSeconds;
        ExportTick++;
        WriteHeartbeat();
    }

    private void WriteHeartbeat()
    {
        if (ExportPath == null)
        {
            return;
        }

        try
        {
            DateTime exportedAtUtc = DateTime.UtcNow;
            Runtime = ProbeRuntimeStatus();
            LogRuntimeStatusTransition(Runtime);
            ReconnaissanceStatus reconnaissance = ProbeReconnaissance(Runtime);
            LogReconnaissanceStatus(reconnaissance);
            LearningSurfaceStatus learningSurface = ProbeLearningSurface(Runtime);
            LogLearningSurfaceStatus(learningSurface);
            PlacedBuildingsSurface placedBuildings = ProbePlacedBuildings(Runtime, learningSurface);
            ObservationTraceStatus observationTrace = ProbeObservationTrace(Runtime, reconnaissance, learningSurface);

            string exportDirectory = Path.GetDirectoryName(ExportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }

            string json = HeartbeatJson.Serialize(
                exportTick: ExportTick,
                exportedAtUtc: exportedAtUtc,
                runtime: Runtime,
                reconnaissance: reconnaissance,
                learningSurface: learningSurface,
                placedBuildings: placedBuildings,
                observationTrace: observationTrace,
                errors: DiagnosticErrors,
                warnings: BuildHeartbeatWarnings(Runtime, reconnaissance, learningSurface, observationTrace));

            File.WriteAllText(ExportPath, json, Encoding.UTF8);

            if (!FirstSuccessfulWriteLogged)
            {
                FirstSuccessfulWriteLogged = true;
                Logger.Info?.Log("map_projector first heartbeat write succeeded");
            }
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"heartbeat_write_failed:{ex.GetType().Name}:{ex.Message}");
            LogWriteFailure(ex);
        }
    }

    private void LogWriteFailure(Exception ex)
    {
        DateTime now = DateTime.UtcNow;
        if ((now - LastFailureLogUtc).TotalSeconds < 30)
        {
            return;
        }

        LastFailureLogUtc = now;
        Logger.Error?.Log($"map_projector heartbeat write failed: {ex}");
    }

    private void AddDiagnosticError(string error)
    {
        AddDiagnostic(DiagnosticErrors, error);
    }

    private RuntimeStatus ProbeRuntimeStatus()
    {
        RuntimeStatus status = RuntimeStatus.NotChecked();
        status.ProbeAttempted = true;

        try
        {
            var core = GameHelper.Core;
            status.CoreAvailable = core != null;
            if (!status.CoreAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeUnavailable;
                return status;
            }

            var localPlayer = core.LocalPlayer;
            status.LocalPlayerAvailable = localPlayer != null;
            if (!status.LocalPlayerAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeAvailableNoPlayer;
                return status;
            }

            status.CurrentMapHandleAvailable = localPlayer.CurrentMap != null;
            if (!status.CurrentMapHandleAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeAvailableNoMapHandle;
                return status;
            }

            status.GameplaySessionDetected = TryDetectGameplaySession(out string gameplaySessionSignal);
            status.GameplaySessionSignal = gameplaySessionSignal;
            status.ProbeStatus = status.GameplaySessionDetected
                ? RuntimeProbeStatus.GameplaySessionDetected
                : RuntimeProbeStatus.RuntimeAvailableMapHandleOnly;
            return status;
        }
        catch (Exception ex)
        {
            status.ProbeStatus = RuntimeProbeStatus.ProbeFailed;
            AddDiagnosticError($"runtime_probe_failed:{ex.GetType().Name}:{ex.Message}");
            LogProbeFailure(ex);
            return status;
        }
    }

    private bool TryDetectGameplaySession(out string signal)
    {
        const string signalName = "Game.Orchestration.Game.CurrentState";
        signal = signalName + "=unavailable";

        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null)
        {
            return false;
        }

        if (GameOrchestratorGameField == null)
        {
            GameOrchestratorGameField = orchestrator.GetType().GetField(
                "Game",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameOrchestratorGameField == null)
            {
                return false;
            }
        }

        object game = GameOrchestratorGameField.GetValue(orchestrator);
        if (game == null)
        {
            return false;
        }

        if (GameCurrentStateProperty == null)
        {
            GameCurrentStateProperty = game.GetType().GetProperty(
                "CurrentState",
                BindingFlags.Public | BindingFlags.Instance);
            if (GameCurrentStateProperty == null)
            {
                return false;
            }
        }

        object currentState = GameCurrentStateProperty.GetValue(game, null);
        string currentStateName = currentState?.ToString();
        if (string.IsNullOrWhiteSpace(currentStateName))
        {
            return false;
        }

        signal = signalName + "=" + currentStateName;
        return currentStateName == "InGame";
    }

    private object TryGetGameOrchestrator()
    {
        if (GameBootstrapperType == null)
        {
            GameBootstrapperType = ResolveLoadedType("Game.Orchestration.GameBootstrapper", "Game.Orchestration");
            if (GameBootstrapperType == null)
            {
                return null;
            }
        }

        if (GameBootstrapperOrchestratorField == null)
        {
            GameBootstrapperOrchestratorField = GameBootstrapperType.GetField(
                "GameOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (GameBootstrapperOrchestratorField == null)
            {
                return null;
            }
        }

        return GameBootstrapperOrchestratorField.GetValue(null);
    }

    private object TryGetCurrentSubOrchestrator()
    {
        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null)
        {
            return null;
        }

        if (GameOrchestratorCurrentSubOrchestratorField == null)
        {
            GameOrchestratorCurrentSubOrchestratorField = orchestrator.GetType().GetField(
                "CurrentSubOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameOrchestratorCurrentSubOrchestratorField == null)
            {
                return null;
            }
        }

        return GameOrchestratorCurrentSubOrchestratorField.GetValue(orchestrator);
    }

    private ReconnaissanceStatus ProbeReconnaissance(RuntimeStatus runtime)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return ReconnaissanceStatus.SkippedNotInGameplay();
        }

        ReconnaissanceStatus reconnaissance = ReconnaissanceStatus.AttemptedStatus();
        try
        {
            object map = TryGetCurrentMapHandle();
            reconnaissance.MapSummary = ProbeMapSummary(map);

            object tutorialManager = TryGetTutorialManager();
            reconnaissance.TutorialOrObjective = ProbeTutorialOrObjective(tutorialManager);
            reconnaissance.HighlightMarkers = ProbeHighlightMarkers(tutorialManager);
            reconnaissance.Status = DetermineReconnaissanceStatus(reconnaissance);
            return reconnaissance;
        }
        catch (Exception ex)
        {
            reconnaissance.Status = ReconnaissanceStatusValues.Failed;
            AddDiagnosticError($"reconnaissance_failed:{ex.GetType().Name}:{ex.Message}");
            LogReconnaissanceFailure(ex);
            return reconnaissance;
        }
    }

    private object TryGetCurrentMapHandle()
    {
        var core = GameHelper.Core;
        if (core == null)
        {
            return null;
        }

        var localPlayer = core.LocalPlayer;
        if (localPlayer == null)
        {
            return null;
        }

        return localPlayer.CurrentMap;
    }

    private object TryGetTutorialManager()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionTutorialField == null)
        {
            GameSessionTutorialField = currentSubOrchestrator.GetType().GetField(
                "Tutorial",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionTutorialField == null)
            {
                return null;
            }
        }

        return GameSessionTutorialField.GetValue(currentSubOrchestrator);
    }

    private static MapSummaryRecon ProbeMapSummary(object map)
    {
        MapSummaryRecon summary = MapSummaryRecon.AttemptedStatus();
        if (map == null)
        {
            return summary;
        }

        summary.TypeName = map.GetType().FullName;
        if (TryGetIntProperty(map, "EntityCount", out int entityCount))
        {
            summary.EntityCount = entityCount;
        }

        if (TryGetIntProperty(map, "IslandCount", out int islandCount))
        {
            summary.IslandCount = islandCount;
        }

        if (TryGetIntProperty(map, "BuildingCount", out int buildingCount))
        {
            summary.BuildingCount = buildingCount;
        }

        summary.Available = !string.IsNullOrWhiteSpace(summary.TypeName);
        return summary;
    }

    private PlacedBuildingsSurface ProbePlacedBuildings(
        RuntimeStatus runtime,
        LearningSurfaceStatus learningSurface)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return PlacedBuildingsSurface.SkippedNotInGameplay();
        }

        PlacedBuildingsSurface placedBuildings = PlacedBuildingsSurface.AttemptedStatus();
        try
        {
            object map = TryGetCurrentMapHandle();
            if (map == null)
            {
                return placedBuildings;
            }

            if (TryGetIntProperty(map, "BuildingCount", out int buildingCount))
            {
                placedBuildings.Count = buildingCount;
            }

            object buildings = TryGetPropertyValue(map, "Buildings");
            if (!(buildings is IEnumerable enumerable))
            {
                placedBuildings.Available = placedBuildings.Count.HasValue;
                placedBuildings.Status = placedBuildings.Count.HasValue
                    ? PlacedBuildingsStatusValues.CountOnly
                    : PlacedBuildingsStatusValues.Unavailable;
                return placedBuildings;
            }

            List<PlacedBuildingItem> items = new List<PlacedBuildingItem>();
            int observedCount = 0;
            bool truncated = false;
            foreach (object building in enumerable)
            {
                observedCount++;
                if (items.Count < MaxPlacedBuildingItems)
                {
                    items.Add(BuildPlacedBuildingItem(building, items.Count, learningSurface));
                    continue;
                }

                truncated = true;
                break;
            }

            if (!placedBuildings.Count.HasValue && !truncated)
            {
                placedBuildings.Count = observedCount;
            }

            if (placedBuildings.Count.HasValue &&
                placedBuildings.Count.Value > MaxPlacedBuildingItems)
            {
                truncated = true;
            }

            placedBuildings.Available = true;
            placedBuildings.Items = items;
            placedBuildings.Status = truncated
                ? PlacedBuildingsStatusValues.Partial
                : PlacedBuildingsStatusValues.Available;
            placedBuildings.SourceSignal = "Game.Core.Map.Model.IMapModel.BuildingCount; IMapModel.Buildings";
            return placedBuildings;
        }
        catch (Exception ex)
        {
            placedBuildings.Status = PlacedBuildingsStatusValues.Failed;
            placedBuildings.Available = false;
            placedBuildings.Items = new List<PlacedBuildingItem>();
            AddDiagnosticError($"placed_buildings_probe_failed:{ex.GetType().Name}:{ex.Message}");
            return placedBuildings;
        }
    }

    private static PlacedBuildingItem BuildPlacedBuildingItem(
        object building,
        int index,
        LearningSurfaceStatus learningSurface)
    {
        object definition = TryGetPropertyValue(building, "Definition") ??
                            TryGetFieldValueRecursive(building, "<Definition>k__BackingField") ??
                            TryGetFieldValueRecursive(building, "Definition");
        string definitionId = TryReadStableId(definition);
        string variantId = TryReadVariantId(definition);
        object transform = TryGetPropertyValue(building, "Transform") ??
                           TryGetFieldValueRecursive(building, "<Transform>k__BackingField") ??
                           TryGetFieldValueRecursive(building, "Transform");
        PlacedBuildingToolMatch toolMatch = MatchPlacedBuildingToCurrentTutorialTool(
            definitionId,
            variantId,
            learningSurface);

        return new PlacedBuildingItem
        {
            Index = index,
            TypeName = building?.GetType().FullName,
            DefinitionId = definitionId,
            VariantId = variantId,
            Label = toolMatch.Label,
            TransformPosition = BuildPlacedBuildingPosition(transform),
            Orientation = BuildPlacedBuildingOrientation(transform),
            MatchesCurrentTutorialTool = toolMatch.Matched,
            MatchingToolIndex = toolMatch.MatchingToolIndex,
            MatchingToolKey = toolMatch.MatchingToolKey,
            SourceSignal = "Game.Core.Map.Model.IMapModel.Buildings -> BuildingModel.Definition/Transform"
        };
    }

    private static string TryReadStableId(object value)
    {
        object id = TryGetPropertyValue(value, "Id") ??
                    TryGetFieldValueRecursive(value, "Id") ??
                    TryGetFieldValueRecursive(value, "<Id>k__BackingField");
        if (TryGetNonEmptyString(id, out string idText))
        {
            return idText;
        }

        return TryGetNonEmptyString(value, out string valueText) ? valueText : null;
    }

    private static string TryReadVariantId(object definition)
    {
        object variant = TryGetPropertyValue(definition, "VariantId") ??
                         TryGetFieldValueRecursive(definition, "VariantId") ??
                         TryGetFieldValueRecursive(definition, "<VariantId>k__BackingField") ??
                         TryGetPropertyValue(definition, "Variant") ??
                         TryGetFieldValueRecursive(definition, "Variant");
        return TryReadStableId(variant);
    }

    private static PlacedBuildingPosition BuildPlacedBuildingPosition(object transform)
    {
        if (!TryReadTransformCell(
                transform,
                "Game.Core.Map.Model.BuildingModel.Transform.Position",
                out HighlightTargetCell cell))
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

    private static PlacedBuildingOrientation BuildPlacedBuildingOrientation(object transform)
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
            SourceSignal = "Game.Core.Map.Model.BuildingModel.Transform.Rotation"
        };
    }

    private static PlacedBuildingToolMatch MatchPlacedBuildingToCurrentTutorialTool(
        string definitionId,
        string variantId,
        LearningSurfaceStatus learningSurface)
    {
        if (learningSurface?.HighlightTargets?.Items == null ||
            learningSurface.AvailableTools?.Items == null)
        {
            return PlacedBuildingToolMatch.None();
        }

        IReadOnlyList<LearningToolItem> tools = learningSurface.AvailableTools.Items;
        IReadOnlyList<LearningHighlightTargetItem> targets = learningSurface.HighlightTargets.Items;
        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target == null ||
                target.MatchesAvailableTool != true ||
                !target.MatchingToolIndex.HasValue ||
                target.MatchingToolIndex.Value < 0 ||
                target.MatchingToolIndex.Value >= tools.Count)
            {
                continue;
            }

            int toolIndex = target.MatchingToolIndex.Value;
            LearningToolItem tool = tools[toolIndex];
            if (!DoesPlacedBuildingMatchTool(definitionId, variantId, tool, out string matchingToolKey))
            {
                continue;
            }

            return new PlacedBuildingToolMatch
            {
                Matched = true,
                MatchingToolIndex = toolIndex,
                MatchingToolKey = matchingToolKey,
                Label = tool.Label
            };
        }

        return PlacedBuildingToolMatch.None();
    }

    private static bool DoesPlacedBuildingMatchTool(
        string definitionId,
        string variantId,
        LearningToolItem tool,
        out string matchingToolKey)
    {
        matchingToolKey = null;
        if (tool == null)
        {
            return false;
        }

        string[] buildingSignals =
        {
            definitionId,
            variantId
        };
        string[] toolSignals =
        {
            tool.DefinitionId,
            tool.PlacementInitiatorId,
            tool.BuildingOrToolKey,
            tool.ContentKey
        };

        for (int i = 0; i < buildingSignals.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(buildingSignals[i]))
            {
                continue;
            }

            for (int j = 0; j < toolSignals.Length; j++)
            {
                if (string.IsNullOrWhiteSpace(toolSignals[j]) ||
                    !ArePlacementKeysRelated(buildingSignals[i], toolSignals[j]))
                {
                    continue;
                }

                matchingToolKey = toolSignals[j];
                return true;
            }
        }

        return false;
    }

    private static TutorialOrObjectiveRecon ProbeTutorialOrObjective(object tutorialManager)
    {
        TutorialOrObjectiveRecon tutorial = TutorialOrObjectiveRecon.AttemptedStatus();
        if (tutorialManager == null)
        {
            return tutorial;
        }

        object currentStep = TryGetPropertyValue(tutorialManager, "CurrentMainStep");
        if (currentStep == null)
        {
            return tutorial;
        }

        object builtText = TryInvokeParameterlessMethod(currentStep, "BuildText");
        if (TryGetNonEmptyString(builtText, out string instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.BuildText().ToString()";
            return tutorial;
        }

        object baseText = TryGetPropertyValue(currentStep, "BaseText");
        if (TryGetNonEmptyString(baseText, out instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.BaseText.ToString()";
            return tutorial;
        }

        object stepId = TryGetPropertyValue(currentStep, "Id");
        if (TryGetNonEmptyString(stepId, out instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.Id";
        }

        return tutorial;
    }

    private static HighlightMarkersRecon ProbeHighlightMarkers(object tutorialManager)
    {
        const int MaxMarkerCountProbe = 1000;

        HighlightMarkersRecon markers = HighlightMarkersRecon.AttemptedStatus();
        if (tutorialManager == null)
        {
            return markers;
        }

        object highlightedPlacers = TryGetPropertyValue(tutorialManager, "HighlightedPlacers") ??
                                    TryInvokeParameterlessMethod(tutorialManager, "GetHighlightedPlacers");
        if (highlightedPlacers is IEnumerable enumerable &&
            TryCountEnumerableBounded(enumerable, MaxMarkerCountProbe, out int markerCount))
        {
            markers.Available = true;
            markers.MarkerCount = markerCount;
            markers.SourceSignal = "Game.Tutorial.TutorialManager.HighlightedPlacers";
        }

        return markers;
    }

    private static string DetermineReconnaissanceStatus(ReconnaissanceStatus reconnaissance)
    {
        if (reconnaissance == null || !reconnaissance.Attempted)
        {
            return ReconnaissanceStatusValues.NotAttempted;
        }

        int availableSections = 0;
        if (reconnaissance.MapSummary != null && reconnaissance.MapSummary.Available)
        {
            availableSections++;
        }

        if (reconnaissance.TutorialOrObjective != null && reconnaissance.TutorialOrObjective.Available)
        {
            availableSections++;
        }

        if (reconnaissance.HighlightMarkers != null && reconnaissance.HighlightMarkers.Available)
        {
            availableSections++;
        }

        if (availableSections == 0)
        {
            return ReconnaissanceStatusValues.Unavailable;
        }

        return availableSections == 3
            ? ReconnaissanceStatusValues.Available
            : ReconnaissanceStatusValues.Partial;
    }

    private LearningSurfaceStatus ProbeLearningSurface(RuntimeStatus runtime)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return LearningSurfaceStatus.SkippedNotInGameplay();
        }

        LearningSurfaceStatus learningSurface = LearningSurfaceStatus.AttemptedStatus();
        try
        {
            object tutorialManager = TryGetTutorialManager();
            object currentStep = TryGetPropertyValue(tutorialManager, "CurrentMainStep");
            object localizationResolver = TryGetLocalizationResolver();
            object playerInteraction = TryGetPlayerInteractionOrchestrator();
            object placementInitiatorRegistry = TryGetPlacementInitiatorRegistry(playerInteraction);
            learningSurface.Tutorial = ProbeLearningTutorial(currentStep, localizationResolver);
            learningSurface.HighlightTargets = ProbeLearningHighlightTargets(tutorialManager);
            learningSurface.AvailableTools = ProbeAvailableTools(
                playerInteraction,
                placementInitiatorRegistry,
                localizationResolver);
            ConnectHighlightTargetsToAvailableTools(learningSurface.HighlightTargets, learningSurface.AvailableTools);
            ProbeLearningHighlightTargetPlacementGeometry(currentStep, learningSurface.HighlightTargets);
            learningSurface.Status = DetermineLearningSurfaceStatus(learningSurface);
            return learningSurface;
        }
        catch (Exception ex)
        {
            learningSurface.Status = LearningSurfaceStatusValues.Failed;
            AddDiagnosticError($"learning_surface_failed:{ex.GetType().Name}:{ex.Message}");
            LogLearningSurfaceFailure(ex);
            return learningSurface;
        }
    }

    private static LearningTutorialSurface ProbeLearningTutorial(object currentStep, object localizationResolver)
    {
        LearningTutorialSurface tutorial = LearningTutorialSurface.Unavailable();
        if (currentStep == null)
        {
            return tutorial;
        }

        List<string> sourceSignals = new List<string>();
        string rawStepId = null;
        object stepId = TryGetPropertyValue(currentStep, "Id");
        if (TryGetNonEmptyString(stepId, out rawStepId))
        {
            tutorial.StepId = NormalizeTutorialStepId(rawStepId);
            sourceSignals.Add("Game.Tutorial.TutorialManager.CurrentMainStep.Id");
        }

        object builtText = TryInvokeParameterlessMethod(currentStep, "BuildText");
        if (TryGetNonEmptyString(builtText, out string instructionLazyText))
        {
            tutorial.InstructionLazyText = instructionLazyText;
            tutorial.InstructionTextKey = TryGetLazyTextKey(instructionLazyText);
            sourceSignals.Add("Game.Tutorial.TutorialManager.CurrentMainStep.BuildText().ToString()");
        }

        if (tutorial.StepId == null &&
            TryParseLazyTextKey(tutorial.InstructionLazyText, out string parsedStepId))
        {
            tutorial.StepId = parsedStepId;
            sourceSignals.Add("LazyText[...] fallback");
        }

        if (tutorial.InstructionTextKey == null)
        {
            tutorial.InstructionTextKey = tutorial.StepId;
        }

        if (TryResolveLocalizedText(builtText, localizationResolver, out string resolvedInstructionText))
        {
            tutorial.InstructionText = resolvedInstructionText;
            tutorial.InstructionTextPlain = NormalizeRichTextPlain(
                resolvedInstructionText,
                out IReadOnlyList<InputHintSurface> inputHints);
            tutorial.InputHints = inputHints;
            sourceSignals.Add("Core.Localization.IText.Build(StringBuilder, GlobalLocalizationManager.Resolver, DefaultTextStyleProvider.Instance)");
        }

        if (TryExtractTutorialProgress(
                currentStep,
                out int progressCurrent,
                out int progressRequired,
                out string progressSourceSignal))
        {
            tutorial.ProgressCurrent = progressCurrent;
            tutorial.ProgressRequired = progressRequired;
            tutorial.Progress = LearningProgressSurface.From(progressCurrent, progressRequired);
            sourceSignals.Add(progressSourceSignal);
        }

        tutorial.Available =
            tutorial.StepId != null ||
            tutorial.InstructionLazyText != null ||
            tutorial.InstructionTextKey != null ||
            tutorial.InstructionText != null ||
            tutorial.ProgressCurrent.HasValue ||
            tutorial.ProgressRequired.HasValue;
        tutorial.SourceSignal = sourceSignals.Count == 0 ? null : string.Join("; ", sourceSignals);
        return tutorial;
    }

    private static bool TryExtractTutorialProgress(
        object currentStep,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;

        object executors = TryGetPropertyValue(currentStep, "TutorialStepExecutors");
        if (!(executors is IEnumerable enumerable))
        {
            return false;
        }

        int executorCount = 0;
        foreach (object executor in enumerable)
        {
            executorCount++;
            if (executorCount > MaxTutorialExecutors)
            {
                return false;
            }

            if (TryExtractTutorialProgressFromExecutor(
                    executor,
                    out progressCurrent,
                    out progressRequired,
                    out sourceSignal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryExtractTutorialProgressFromExecutor(
        object executor,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;
        if (executor == null)
        {
            return false;
        }

        Type type = executor.GetType();
        while (type != null)
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                if (!IsPotentialTutorialProgressField(fields[i]))
                {
                    continue;
                }

                object fieldValue;
                try
                {
                    fieldValue = fields[i].GetValue(executor);
                }
                catch
                {
                    continue;
                }

                if (TryExtractTutorialProgressFromValue(
                        fieldValue,
                        out progressCurrent,
                        out progressRequired,
                        out sourceSignal))
                {
                    return true;
                }
            }

            type = type.BaseType;
        }

        return false;
    }

    private static bool IsPotentialTutorialProgressField(FieldInfo field)
    {
        if (field == null)
        {
            return false;
        }

        string fieldName = field.Name ?? string.Empty;
        string fieldTypeName = field.FieldType?.Name ?? string.Empty;
        string fieldFullTypeName = field.FieldType?.FullName ?? string.Empty;
        return fieldName.IndexOf("Binder", StringComparison.OrdinalIgnoreCase) >= 0 ||
               fieldTypeName.IndexOf("Binder", StringComparison.OrdinalIgnoreCase) >= 0 ||
               fieldFullTypeName.IndexOf("StringBinders", StringComparison.Ordinal) >= 0;
    }

    private static bool TryExtractTutorialProgressFromValue(
        object value,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;
        if (value == null)
        {
            return false;
        }

        if (IsTutorialProgressBinder(value) &&
            TryReadTutorialProgressBinder(value, out progressCurrent, out progressRequired))
        {
            sourceSignal = "TutorialStepExecutors.*.TutorialStepPlacementCountStringBinder";
            return true;
        }

        if (!(value is IEnumerable enumerable) || value is string)
        {
            return false;
        }

        int binderCount = 0;
        foreach (object item in enumerable)
        {
            binderCount++;
            if (binderCount > MaxNestedStringBinders)
            {
                return false;
            }

            if (IsTutorialProgressBinder(item) &&
                TryReadTutorialProgressBinder(item, out progressCurrent, out progressRequired))
            {
                sourceSignal = "TutorialStepExecutors.*.StringBinders.*.TutorialStepPlacementCountStringBinder";
                return true;
            }
        }

        return false;
    }

    private static bool IsTutorialProgressBinder(object value)
    {
        if (value == null)
        {
            return false;
        }

        Type type = value.GetType();
        return type.Name == "TutorialStepPlacementCountStringBinder" ||
               type.FullName == "Game.Core.Tutorial.StringBinders.TutorialStepPlacementCountStringBinder";
    }

    private static bool TryReadTutorialProgressBinder(
        object binder,
        out int progressCurrent,
        out int progressRequired)
    {
        progressCurrent = 0;
        progressRequired = 0;
        if (!TryGetIntFieldValueRecursive(binder, "Current", out progressCurrent) ||
            !TryGetIntFieldValueRecursive(binder, "Required", out progressRequired))
        {
            return false;
        }

        return progressRequired > 0;
    }

    private static LearningHighlightTargetsSurface ProbeLearningHighlightTargets(object tutorialManager)
    {
        LearningHighlightTargetsSurface targets = LearningHighlightTargetsSurface.Unavailable();
        if (tutorialManager == null)
        {
            return targets;
        }

        object highlightedPlacers = TryGetPropertyValue(tutorialManager, "HighlightedPlacers") ??
                                    TryInvokeParameterlessMethod(tutorialManager, "GetHighlightedPlacers");
        if (!(highlightedPlacers is IEnumerable enumerable))
        {
            return targets;
        }

        try
        {
            List<LearningHighlightTargetItem> items = new List<LearningHighlightTargetItem>();
            int count = 0;
            foreach (object item in enumerable)
            {
                count++;
                if (count > MaxHighlightTargetCountProbe)
                {
                    return LearningHighlightTargetsSurface.Unavailable();
                }

                if (items.Count < MaxHighlightTargetItems)
                {
                    items.Add(BuildHighlightTargetItem(item));
                }
            }

            targets.Available = true;
            targets.Count = count;
            targets.Items = items;
            return targets;
        }
        catch
        {
            return LearningHighlightTargetsSurface.Unavailable();
        }
    }

    private static LearningHighlightTargetItem BuildHighlightTargetItem(object target)
    {
        return new LearningHighlightTargetItem
        {
            TypeName = target?.GetType().FullName,
            TargetKey = TryReadHighlightTargetKey(target),
            PlacementGeometryAvailable = false,
            PlacementGeometryStatus = PlacementGeometryStatusValues.Unavailable,
            CellCount = null,
            Bounds = HighlightTargetBounds.Unavailable(),
            Cells = new List<HighlightTargetCell>(),
            PlacementGeometrySourceSignal = null,
            Warnings = new List<string>(),
            SourceSignal = "Game.Tutorial.TutorialManager.HighlightedPlacers"
        };
    }

    private static string TryReadHighlightTargetKey(object target)
    {
        if (target == null)
        {
            return null;
        }

        object id = TryGetFieldValueRecursive(target, "Id") ?? TryGetPropertyValue(target, "Id");
        if (TryGetNonEmptyString(id, out string idText))
        {
            return idText;
        }

        return TryGetNonEmptyString(target, out string targetText) ? targetText : null;
    }

    private LearningAvailableToolsSurface ProbeAvailableTools(
        object playerInteraction,
        object placementInitiatorRegistry,
        object localizationResolver)
    {
        LearningAvailableToolsSurface tools = LearningAvailableToolsSurface.AttemptedUnavailable();
        if (playerInteraction == null)
        {
            return tools;
        }

        object toolbar = TryGetToolbarModel(playerInteraction);
        object rootElement = TryGetPropertyValue(toolbar, "RootElement");
        if (rootElement == null)
        {
            return tools;
        }

        List<ToolbarElementSnapshot> elements = new List<ToolbarElementSnapshot>();
        if (!TryCollectToolbarElements(rootElement, elements, new List<int>(), MaxToolbarElements))
        {
            return tools;
        }

        List<LearningToolItem> items = new List<LearningToolItem>();
        for (int i = 0; i < elements.Count && items.Count < MaxAvailableToolItems; i++)
        {
            object element = elements[i].Element;
            if (!IsAvailableToolbarCandidate(element))
            {
                continue;
            }

            items.Add(BuildAvailableToolItem(
                element,
                toolbarIndex: items.Count,
                toolbarPath: FormatToolbarPath(elements[i].Path),
                placementInitiatorRegistry: placementInitiatorRegistry,
                localizationResolver: localizationResolver));
        }

        tools.Available = items.Count > 0;
        tools.Items = items;
        return tools;
    }

    private object TryGetPlayerInteractionOrchestrator()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionPlayerInteractionOrchestratorField == null)
        {
            GameSessionPlayerInteractionOrchestratorField = currentSubOrchestrator.GetType().GetField(
                "PlayerInteractionOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionPlayerInteractionOrchestratorField == null)
            {
                return null;
            }
        }

        return GameSessionPlayerInteractionOrchestratorField.GetValue(currentSubOrchestrator);
    }

    private object TryGetLocalizationResolver()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionLocalizationManagerField == null)
        {
            GameSessionLocalizationManagerField = currentSubOrchestrator.GetType().GetField(
                "LocalizationManager",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionLocalizationManagerField == null)
            {
                return null;
            }
        }

        object localizationManager = GameSessionLocalizationManagerField.GetValue(currentSubOrchestrator);
        return TryGetPropertyValue(localizationManager, "Resolver");
    }

    private object TryGetToolbarModel(object playerInteraction)
    {
        if (playerInteraction == null)
        {
            return null;
        }

        if (PlayerInteractionToolbarField == null)
        {
            PlayerInteractionToolbarField = playerInteraction.GetType().GetField(
                "Toolbar",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (PlayerInteractionToolbarField == null)
            {
                return null;
            }
        }

        return PlayerInteractionToolbarField.GetValue(playerInteraction);
    }

    private object TryGetPlacementInitiatorRegistry(object playerInteraction)
    {
        if (playerInteraction == null)
        {
            return null;
        }

        if (PlayerInteractionPlacementInitiatorRegistryField == null)
        {
            PlayerInteractionPlacementInitiatorRegistryField = playerInteraction.GetType().GetField(
                "PlacementInitiatorRegistry",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (PlayerInteractionPlacementInitiatorRegistryField == null)
            {
                return null;
            }
        }

        return PlayerInteractionPlacementInitiatorRegistryField.GetValue(playerInteraction);
    }

    private static bool TryCollectToolbarElements(
        object element,
        List<ToolbarElementSnapshot> elements,
        List<int> path,
        int maxElements)
    {
        if (element == null)
        {
            return true;
        }

        if (elements.Count >= maxElements)
        {
            return false;
        }

        elements.Add(new ToolbarElementSnapshot
        {
            Element = element,
            Path = path.ToArray()
        });

        object children = TryInvokeParameterlessMethod(element, "GetChildren") ??
                          TryGetPropertyValue(element, "Children");
        if (!(children is IEnumerable enumerable))
        {
            return true;
        }

        int childIndex = 0;
        foreach (object child in enumerable)
        {
            path.Add(childIndex);
            if (!TryCollectToolbarElements(child, elements, path, maxElements))
            {
                return false;
            }

            path.RemoveAt(path.Count - 1);
            childIndex++;
        }

        return true;
    }

    private static bool IsAvailableToolbarCandidate(object element)
    {
        if (element == null)
        {
            return false;
        }

        if (TryGetBoolProperty(element, "Shown", out bool shown) && !shown)
        {
            return false;
        }

        if (TryGetBoolProperty(element, "IsUnlocked", out bool unlocked) && !unlocked)
        {
            return false;
        }

        object presentationData = TryGetPropertyValue(element, "PresentationData");
        if (presentationData == null)
        {
            return false;
        }

        string typeName = element.GetType().Name;
        return typeName != "RootToolbarElement";
    }

    private static LearningToolItem BuildAvailableToolItem(
        object element,
        int toolbarIndex,
        string toolbarPath,
        object placementInitiatorRegistry,
        object localizationResolver)
    {
        string typeName = element?.GetType().FullName;
        string titleLazyText = TryReadToolbarTitleLazyText(element);
        string labelKey = TryGetLazyTextKey(titleLazyText);
        string contentKey = TryExtractContentKeyFromLabelKey(labelKey);
        string definitionId = TryReadToolbarDefinitionId(element, labelKey);
        object placementInitiator = TryGetPropertyValue(element, "PlacementInitiator") ??
                                    TryGetFieldValueRecursive(element, "<PlacementInitiator>k__BackingField");
        string placementInitiatorId = TryResolvePlacementInitiatorId(placementInitiatorRegistry, placementInitiator);
        string label = TryResolveToolbarLabel(element, localizationResolver);
        int[] parsedToolbarPathIndices = TryParseToolbarPathIndices(toolbarPath);
        int? toolbarCategoryIndex = parsedToolbarPathIndices != null && parsedToolbarPathIndices.Length >= 1
            ? parsedToolbarPathIndices[0]
            : null;
        int? toolbarChildIndex = parsedToolbarPathIndices != null && parsedToolbarPathIndices.Length >= 2
            ? parsedToolbarPathIndices[1]
            : null;
        bool hasHotbarInference = TryInferHotbarFromToolbarPath(
            typeName,
            parsedToolbarPathIndices,
            out int inferredHotbarSlot,
            out string inferredHotbarKey);

        return new LearningToolItem
        {
            Slot = null,
            Key = null,
            InferredHotbarSlot = hasHotbarInference ? inferredHotbarSlot : null,
            InferredHotbarKey = hasHotbarInference ? inferredHotbarKey : null,
            HotbarInferenceSource = hasHotbarInference ? "toolbar_path_child_index_plus_one" : null,
            HotbarInferenceConfidence = hasHotbarInference ? "derived_not_runtime_keybinding" : null,
            Label = label,
            LabelKey = labelKey,
            TitleLazyText = titleLazyText,
            DefinitionId = definitionId,
            PlacementInitiatorId = placementInitiatorId,
            BuildingOrToolKey = placementInitiatorId,
            ContentKey = contentKey,
            ToolbarIndex = toolbarIndex,
            ToolbarPath = toolbarPath,
            ToolbarPathIndices = parsedToolbarPathIndices,
            ToolbarCategoryIndex = toolbarCategoryIndex,
            ToolbarChildIndex = toolbarChildIndex,
            TypeName = typeName,
            SourceSignal = "Game.Orchestration.PlayerInteractionOrchestrator.Toolbar.RootElement.GetChildren().PresentationData; " +
                           "PlayerInteractionOrchestrator.PlacementInitiatorRegistry.Serial(PlacementInitiatorId)"
        };
    }

    private static string TryReadToolbarTitleLazyText(object element)
    {
        object presentationData = TryGetPropertyValue(element, "PresentationData");
        object title = TryGetPropertyValue(presentationData, "Title");
        return TryGetNonEmptyString(title, out string titleText) ? titleText : null;
    }

    private static string TryReadToolbarDefinitionId(object element, string labelKey)
    {
        string definitionFromLabel = TryExtractDefinitionIdFromLabelKey(labelKey);
        if (!string.IsNullOrWhiteSpace(definitionFromLabel))
        {
            return definitionFromLabel;
        }

        object placementInitiator = TryGetPropertyValue(element, "PlacementInitiator") ??
                                    TryGetFieldValueRecursive(element, "<PlacementInitiator>k__BackingField");
        if (TryReadDefinitionIdFromPlacementInitiator(placementInitiator, out string definitionId))
        {
            return definitionId;
        }

        object blueprintEntry = TryGetFieldValueRecursive(element, "BlueprintEntry");
        if (TryGetNonEmptyString(blueprintEntry, out string blueprintEntryText))
        {
            return blueprintEntryText;
        }

        object entityType = TryGetPropertyValue(element, "EntityType") ??
                            TryGetFieldValueRecursive(element, "<EntityType>k__BackingField");
        return TryGetNonEmptyString(entityType, out string entityTypeText) ? entityTypeText : null;
    }

    private static string TryResolveToolbarLabel(object element, object localizationResolver)
    {
        object presentationData = TryGetPropertyValue(element, "PresentationData");
        object title = TryGetPropertyValue(presentationData, "Title");
        return TryResolveLocalizedText(title, localizationResolver, out string label) ? label : null;
    }

    private static string TryResolvePlacementInitiatorId(object registry, object placementInitiator)
    {
        if (registry == null || placementInitiator == null)
        {
            return null;
        }

        try
        {
            object placementInitiatorIds = TryGetFieldValueRecursive(registry, "PlacementInitiatorIds");
            if (!(placementInitiatorIds is IDictionary idMap) ||
                !idMap.Contains(placementInitiator))
            {
                return null;
            }

            object runtimeId = idMap[placementInitiator];
            object serial = TryInvokeMethod(registry, "Serial", runtimeId);
            if (TryReadSerializedPlacerId(serial, out string serializedId))
            {
                return serializedId;
            }

            return TryGetNonEmptyString(serial, out string serialText) ? serialText : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryReadDefinitionIdFromPlacementInitiator(object placementInitiator, out string definitionId)
    {
        definitionId = null;
        object placer = TryGetFieldValueRecursive(placementInitiator, "Placer");
        object placerData = TryGetPropertyValue(placer, "PlacerData") ??
                            TryGetFieldValueRecursive(placer, "<PlacerData>k__BackingField");
        object definition = TryGetFieldValueRecursive(placerData, "Definition") ??
                            TryGetPropertyValue(placerData, "Definition");
        object id = TryGetPropertyValue(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "<Id>k__BackingField") ??
                    TryGetFieldValueRecursive(definition, "Id");
        if (TryGetNonEmptyString(id, out definitionId))
        {
            return true;
        }

        return false;
    }

    private static string FormatToolbarPath(IReadOnlyList<int> path)
    {
        if (path == null || path.Count == 0)
        {
            return "root";
        }

        StringBuilder builder = new StringBuilder("root");
        for (int i = 0; i < path.Count; i++)
        {
            builder.Append("/");
            builder.Append(path[i].ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static int[] TryParseToolbarPathIndices(string toolbarPath)
    {
        if (string.IsNullOrWhiteSpace(toolbarPath))
        {
            return null;
        }

        string[] segments = toolbarPath.Split('/');
        if (segments.Length == 0 || segments[0] != "root")
        {
            return null;
        }

        int[] indices = new int[segments.Length - 1];
        for (int i = 1; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return null;
            }

            indices[i - 1] = index;
        }

        return indices;
    }

    private static bool TryInferHotbarFromToolbarPath(
        string typeName,
        IReadOnlyList<int> toolbarPathIndices,
        out int inferredHotbarSlot,
        out string inferredHotbarKey)
    {
        inferredHotbarSlot = 0;
        inferredHotbarKey = null;
        if (toolbarPathIndices == null ||
            toolbarPathIndices.Count != 2 ||
            !IsHotbarInferrableToolbarElementType(typeName))
        {
            return false;
        }

        int childIndex = toolbarPathIndices[1];
        if (childIndex < 0)
        {
            return false;
        }

        inferredHotbarSlot = childIndex + 1;
        inferredHotbarKey = inferredHotbarSlot.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private static bool IsHotbarInferrableToolbarElementType(string typeName)
    {
        string simpleName = GetSimpleTypeName(typeName);
        return simpleName == "EmphasizablePlacementToolbarElement" ||
               simpleName == "PlacementToolbarElement";
    }

    private static string GetSimpleTypeName(string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }

        int lastDot = typeName.LastIndexOf('.');
        return lastDot >= 0 && lastDot < typeName.Length - 1
            ? typeName.Substring(lastDot + 1)
            : typeName;
    }

    private static string TryGetLazyTextKey(string lazyText)
    {
        return TryParseLazyTextKey(lazyText, out string key) ? key : null;
    }

    private static string TryExtractContentKeyFromLabelKey(string labelKey)
    {
        if (string.IsNullOrWhiteSpace(labelKey))
        {
            return null;
        }

        const string titleSuffix = ".title";
        const string descriptionSuffix = ".description";
        if (labelKey.EndsWith(titleSuffix, StringComparison.Ordinal))
        {
            return labelKey.Substring(0, labelKey.Length - titleSuffix.Length);
        }

        if (labelKey.EndsWith(descriptionSuffix, StringComparison.Ordinal))
        {
            return labelKey.Substring(0, labelKey.Length - descriptionSuffix.Length);
        }

        return labelKey;
    }

    private static string TryExtractDefinitionIdFromLabelKey(string labelKey)
    {
        string contentKey = TryExtractContentKeyFromLabelKey(labelKey);
        if (string.IsNullOrWhiteSpace(contentKey))
        {
            return null;
        }

        int separatorIndex = contentKey.LastIndexOf('.');
        if (separatorIndex < 0 || separatorIndex >= contentKey.Length - 1)
        {
            return contentKey;
        }

        return contentKey.Substring(separatorIndex + 1);
    }

    private static void ConnectHighlightTargetsToAvailableTools(
        LearningHighlightTargetsSurface highlightTargets,
        LearningAvailableToolsSurface availableTools)
    {
        if (highlightTargets == null || highlightTargets.Items == null ||
            availableTools == null || availableTools.Items == null)
        {
            return;
        }

        for (int i = 0; i < highlightTargets.Items.Count; i++)
        {
            LearningHighlightTargetItem target = highlightTargets.Items[i];
            if (string.IsNullOrWhiteSpace(target.TargetKey))
            {
                continue;
            }

            bool matched = false;
            for (int j = 0; j < availableTools.Items.Count; j++)
            {
                LearningToolItem tool = availableTools.Items[j];
                if (target.TargetKey != tool.BuildingOrToolKey &&
                    target.TargetKey != tool.PlacementInitiatorId)
                {
                    continue;
                }

                target.MatchesAvailableTool = true;
                target.MatchingToolIndex = j;
                target.MatchingToolKey = ResolveMatchingToolKey(target.TargetKey, tool);
                target.TargetLabel = tool.Label;
                matched = true;
                break;
            }

            if (!matched)
            {
                target.MatchesAvailableTool = false;
            }
        }
    }

    private static string ResolveMatchingToolKey(string targetKey, LearningToolItem tool)
    {
        if (tool == null || string.IsNullOrWhiteSpace(targetKey))
        {
            return null;
        }

        if (targetKey == tool.PlacementInitiatorId)
        {
            return tool.PlacementInitiatorId;
        }

        if (targetKey == tool.BuildingOrToolKey)
        {
            return tool.BuildingOrToolKey;
        }

        return null;
    }

    private static void ProbeLearningHighlightTargetPlacementGeometry(
        object currentStep,
        LearningHighlightTargetsSurface highlightTargets)
    {
        if (highlightTargets == null || highlightTargets.Items == null)
        {
            return;
        }

        IReadOnlyList<LearningHighlightTargetItem> targets = highlightTargets.Items;
        if (targets.Count == 0)
        {
            return;
        }

        List<HighlightGeometryCandidate> candidates = CollectHighlightGeometryCandidates(currentStep);
        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target == null)
            {
                continue;
            }

            try
            {
                bool associatedBySingleTargetInference;
                List<HighlightGeometryCandidate> selected = SelectGeometryCandidatesForTarget(
                    target,
                    candidates,
                    targets.Count,
                    out associatedBySingleTargetInference);

                if (selected.Count == 0)
                {
                    MarkHighlightGeometryUnavailable(target);
                    continue;
                }

                ApplyHighlightGeometryCandidates(target, selected, associatedBySingleTargetInference);
            }
            catch
            {
                target.PlacementGeometryAvailable = false;
                target.PlacementGeometryStatus = PlacementGeometryStatusValues.Failed;
                target.CellCount = null;
                target.Bounds = HighlightTargetBounds.Unavailable();
                target.Cells = new List<HighlightTargetCell>();
                AddWarning(target, HighlightGeometryProbeFailedWarning);
            }
        }
    }

    private static List<HighlightGeometryCandidate> CollectHighlightGeometryCandidates(object currentStep)
    {
        List<HighlightGeometryCandidate> candidates = new List<HighlightGeometryCandidate>();
        object executors = TryGetPropertyValue(currentStep, "TutorialStepExecutors");
        if (!(executors is IEnumerable enumerable))
        {
            return candidates;
        }

        int executorCount = 0;
        foreach (object executor in enumerable)
        {
            executorCount++;
            if (executorCount > MaxTutorialExecutors ||
                candidates.Count >= MaxHighlightGeometryProbeItems)
            {
                break;
            }

            TryCollectPendingBuildingGeometryCandidates(executor, candidates);
        }

        return candidates;
    }

    private static void TryCollectPendingBuildingGeometryCandidates(
        object executor,
        List<HighlightGeometryCandidate> candidates)
    {
        if (executor == null ||
            GetSimpleTypeName(executor.GetType().FullName) != "TSE_PendingBuildingsDrawer")
        {
            return;
        }

        object entries = TryGetFieldValueRecursive(executor, "Entries");
        if (!(entries is IEnumerable enumerable))
        {
            return;
        }

        int entryCount = 0;
        foreach (object entry in enumerable)
        {
            entryCount++;
            if (entryCount > MaxHighlightGeometryProbeItems ||
                candidates.Count >= MaxHighlightGeometryProbeItems)
            {
                break;
            }

            object transform = TryGetFieldValueRecursive(entry, "Transform");
            if (!TryReadTransformCell(
                    transform,
                    "Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries.Transform.Position",
                    out HighlightTargetCell cell))
            {
                continue;
            }

            object definition = TryGetFieldValueRecursive(entry, "Definition");
            List<HighlightTargetCell> cells = new List<HighlightTargetCell> { cell };
            candidates.Add(new HighlightGeometryCandidate
            {
                KeySignals = BuildDefinitionKeySignals(definition),
                Cells = cells,
                CellCount = cells.Count,
                Bounds = BuildBoundsFromCells(cells),
                SourceSignal = "Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries"
            });
        }
    }

    private static bool TryReadTransformCell(
        object transform,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        object position = TryGetFieldValueRecursive(transform, "Position") ??
                          TryGetPropertyValue(transform, "Position");
        return TryReadCoordinate(position, sourceSignal, out cell);
    }

    private static bool TryReadCoordinate(
        object coordinate,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        if (coordinate == null ||
            !TryReadIntLikeFieldValueRecursive(coordinate, "x", out int x) ||
            !TryReadIntLikeFieldValueRecursive(coordinate, "y", out int y))
        {
            return false;
        }

        int zValue;
        int? z = TryReadIntLikeFieldValueRecursive(coordinate, "z", out zValue) ? zValue : null;
        string coordinateSpace = ResolveCoordinateSpace(coordinate.GetType());
        cell = new HighlightTargetCell
        {
            X = x,
            Y = y,
            Z = z,
            CoordinateSpace = coordinateSpace,
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static string ResolveCoordinateSpace(Type type)
    {
        if (type == null)
        {
            return "unknown";
        }

        string typeName = type.FullName ?? type.Name ?? string.Empty;
        if (typeName.IndexOf("GlobalTile", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "global_tile";
        }

        if (typeName.IndexOf("LocalTile", StringComparison.OrdinalIgnoreCase) >= 0 ||
            typeName.EndsWith(".TileVector", StringComparison.Ordinal))
        {
            return "local_tile";
        }

        if (typeName.IndexOf("GlobalChunk", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "global_chunk";
        }

        if (typeName.IndexOf("LocalChunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
            typeName.EndsWith(".ChunkVector", StringComparison.Ordinal))
        {
            return "local_chunk";
        }

        return "unknown";
    }

    private static List<HighlightGeometryCandidate> SelectGeometryCandidatesForTarget(
        LearningHighlightTargetItem target,
        IReadOnlyList<HighlightGeometryCandidate> candidates,
        int targetCount,
        out bool associatedBySingleTargetInference)
    {
        associatedBySingleTargetInference = false;
        List<HighlightGeometryCandidate> selected = new List<HighlightGeometryCandidate>();
        if (candidates == null || candidates.Count == 0)
        {
            return selected;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (DoesGeometryCandidateMatchTarget(target, candidates[i]))
            {
                selected.Add(candidates[i]);
            }
        }

        if (selected.Count > 0)
        {
            return selected;
        }

        if (targetCount == 1 && candidates.Count == 1)
        {
            associatedBySingleTargetInference = true;
            selected.Add(candidates[0]);
        }

        return selected;
    }

    private static bool DoesGeometryCandidateMatchTarget(
        LearningHighlightTargetItem target,
        HighlightGeometryCandidate candidate)
    {
        if (target == null || candidate == null || candidate.KeySignals == null)
        {
            return false;
        }

        List<string> targetSignals = BuildTargetKeySignals(target);
        for (int i = 0; i < targetSignals.Count; i++)
        {
            for (int j = 0; j < candidate.KeySignals.Count; j++)
            {
                if (ArePlacementKeysRelated(targetSignals[i], candidate.KeySignals[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<string> BuildTargetKeySignals(LearningHighlightTargetItem target)
    {
        List<string> signals = new List<string>();
        AddKeySignal(signals, target.TargetKey);
        AddKeySignal(signals, target.MatchingToolKey);
        AddKeySignal(signals, target.TargetLabel);
        return signals;
    }

    private static List<string> BuildDefinitionKeySignals(object definition)
    {
        List<string> signals = new List<string>();
        AddKeySignal(signals, definition);

        object id = TryGetPropertyValue(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "<Id>k__BackingField");
        AddKeySignal(signals, id);
        AddNestedKeySignals(signals, id);

        object groupId = TryGetPropertyValue(definition, "GroupId") ??
                         TryGetFieldValueRecursive(definition, "GroupId") ??
                         TryGetFieldValueRecursive(definition, "<GroupId>k__BackingField");
        AddKeySignal(signals, groupId);
        AddNestedKeySignals(signals, groupId);

        object name = TryGetPropertyValue(definition, "Name") ??
                      TryGetFieldValueRecursive(definition, "Name") ??
                      TryGetFieldValueRecursive(definition, "<Name>k__BackingField");
        AddKeySignal(signals, name);

        return signals;
    }

    private static void AddNestedKeySignals(List<string> signals, object value)
    {
        if (value == null)
        {
            return;
        }

        AddKeySignal(signals, TryGetPropertyValue(value, "Name") ?? TryGetFieldValueRecursive(value, "Name"));
        AddKeySignal(signals, TryGetPropertyValue(value, "Id") ?? TryGetFieldValueRecursive(value, "Id"));
    }

    private static void AddKeySignal(List<string> signals, object value)
    {
        if (signals == null ||
            !TryGetNonEmptyString(value, out string text) ||
            signals.Contains(text))
        {
            return;
        }

        signals.Add(text);
    }

    private static bool ArePlacementKeysRelated(string left, string right)
    {
        string normalizedLeft = NormalizePlacementMatchKey(left);
        string normalizedRight = NormalizePlacementMatchKey(right);
        if (normalizedLeft.Length < 3 || normalizedRight.Length < 3)
        {
            return false;
        }

        return normalizedLeft == normalizedRight ||
               normalizedLeft.IndexOf(normalizedRight, StringComparison.Ordinal) >= 0 ||
               normalizedRight.IndexOf(normalizedLeft, StringComparison.Ordinal) >= 0;
    }

    private static string NormalizePlacementMatchKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string lower = value.ToLowerInvariant();
        string[] removableTokens =
        {
            "initiator",
            "placement",
            "placer",
            "building",
            "definition",
            "default",
            "variant",
            "group",
            "tool"
        };

        for (int i = 0; i < removableTokens.Length; i++)
        {
            lower = lower.Replace(removableTokens[i], string.Empty);
        }

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < lower.Length; i++)
        {
            char c = lower[i];
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static void MarkHighlightGeometryUnavailable(LearningHighlightTargetItem target)
    {
        target.PlacementGeometryAvailable = false;
        target.PlacementGeometryStatus = PlacementGeometryStatusValues.Unavailable;
        target.CellCount = null;
        target.Bounds = HighlightTargetBounds.Unavailable();
        target.Cells = new List<HighlightTargetCell>();
        AddWarning(target, HighlightProviderGeometryNotFoundWarning);
    }

    private static void ApplyHighlightGeometryCandidates(
        LearningHighlightTargetItem target,
        IReadOnlyList<HighlightGeometryCandidate> candidates,
        bool associatedBySingleTargetInference)
    {
        List<HighlightTargetCell> cells = new List<HighlightTargetCell>();
        int cellCount = 0;
        bool cellsTruncated = false;
        bool coordinateSpaceUnknown = false;
        HighlightTargetBounds bounds = HighlightTargetBounds.Unavailable();
        string sourceSignal = null;

        for (int i = 0; i < candidates.Count; i++)
        {
            HighlightGeometryCandidate candidate = candidates[i];
            if (candidate == null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(sourceSignal))
            {
                sourceSignal = candidate.SourceSignal;
            }

            int candidateCellCount = candidate.CellCount ?? 0;
            if (candidate.Cells != null && candidate.Cells.Count > candidateCellCount)
            {
                candidateCellCount = candidate.Cells.Count;
            }

            cellCount += candidateCellCount;
            bounds = CombineBounds(bounds, candidate.Bounds);

            if (candidate.Cells == null)
            {
                continue;
            }

            for (int j = 0; j < candidate.Cells.Count; j++)
            {
                HighlightTargetCell cell = candidate.Cells[j];
                if (cell == null)
                {
                    continue;
                }

                bounds = IncludeCellInBounds(bounds, cell);
                coordinateSpaceUnknown =
                    coordinateSpaceUnknown ||
                    string.Equals(cell.CoordinateSpace, "unknown", StringComparison.Ordinal);

                if (cells.Count < MaxHighlightGeometryCells)
                {
                    cells.Add(cell);
                }
                else
                {
                    cellsTruncated = true;
                }
            }
        }

        target.CellCount = cellCount > 0 ? cellCount : null;
        target.Bounds = bounds;
        target.Cells = cells;
        target.PlacementGeometrySourceSignal = sourceSignal;

        if (cells.Count > 0 && bounds.Available)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.Available;
        }
        else if (cells.Count > 0)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.CellsAvailable;
        }
        else if (bounds.Available)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.BoundsOnly;
        }
        else if (target.CellCount.HasValue)
        {
            target.PlacementGeometryAvailable = false;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.CountOnly;
        }
        else
        {
            MarkHighlightGeometryUnavailable(target);
        }

        if (cellsTruncated)
        {
            AddWarning(target, HighlightCellsTruncatedWarning);
        }

        if (coordinateSpaceUnknown)
        {
            AddWarning(target, HighlightCoordinateSpaceUnknownWarning);
        }

        if (associatedBySingleTargetInference)
        {
            AddWarning(target, HighlightGeometrySingleTargetInferredWarning);
        }
    }

    private static HighlightTargetBounds BuildBoundsFromCells(IReadOnlyList<HighlightTargetCell> cells)
    {
        HighlightTargetBounds bounds = HighlightTargetBounds.Unavailable();
        if (cells == null)
        {
            return bounds;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            bounds = IncludeCellInBounds(bounds, cells[i]);
        }

        return bounds;
    }

    private static HighlightTargetBounds IncludeCellInBounds(
        HighlightTargetBounds bounds,
        HighlightTargetCell cell)
    {
        if (cell == null)
        {
            return bounds ?? HighlightTargetBounds.Unavailable();
        }

        if (bounds == null || !bounds.Available)
        {
            return new HighlightTargetBounds
            {
                Available = true,
                CoordinateSpace = cell.CoordinateSpace,
                MinX = cell.X,
                MinY = cell.Y,
                MinZ = cell.Z,
                MaxX = cell.X,
                MaxY = cell.Y,
                MaxZ = cell.Z
            };
        }

        bounds.MinX = Math.Min(bounds.MinX.Value, cell.X);
        bounds.MinY = Math.Min(bounds.MinY.Value, cell.Y);
        bounds.MaxX = Math.Max(bounds.MaxX.Value, cell.X);
        bounds.MaxY = Math.Max(bounds.MaxY.Value, cell.Y);
        bounds.MinZ = CombineNullableMinimum(bounds.MinZ, cell.Z);
        bounds.MaxZ = CombineNullableMaximum(bounds.MaxZ, cell.Z);
        if (!string.Equals(bounds.CoordinateSpace, cell.CoordinateSpace, StringComparison.Ordinal))
        {
            bounds.CoordinateSpace = "mixed";
        }

        return bounds;
    }

    private static HighlightTargetBounds CombineBounds(
        HighlightTargetBounds left,
        HighlightTargetBounds right)
    {
        if (right == null || !right.Available)
        {
            return left ?? HighlightTargetBounds.Unavailable();
        }

        if (left == null || !left.Available)
        {
            return new HighlightTargetBounds
            {
                Available = true,
                CoordinateSpace = right.CoordinateSpace,
                MinX = right.MinX,
                MinY = right.MinY,
                MinZ = right.MinZ,
                MaxX = right.MaxX,
                MaxY = right.MaxY,
                MaxZ = right.MaxZ
            };
        }

        left.MinX = CombineNullableMinimum(left.MinX, right.MinX);
        left.MinY = CombineNullableMinimum(left.MinY, right.MinY);
        left.MinZ = CombineNullableMinimum(left.MinZ, right.MinZ);
        left.MaxX = CombineNullableMaximum(left.MaxX, right.MaxX);
        left.MaxY = CombineNullableMaximum(left.MaxY, right.MaxY);
        left.MaxZ = CombineNullableMaximum(left.MaxZ, right.MaxZ);
        if (!string.Equals(left.CoordinateSpace, right.CoordinateSpace, StringComparison.Ordinal))
        {
            left.CoordinateSpace = "mixed";
        }

        return left;
    }

    private static int? CombineNullableMinimum(int? left, int? right)
    {
        if (!left.HasValue)
        {
            return right;
        }

        if (!right.HasValue)
        {
            return left;
        }

        return Math.Min(left.Value, right.Value);
    }

    private static int? CombineNullableMaximum(int? left, int? right)
    {
        if (!left.HasValue)
        {
            return right;
        }

        if (!right.HasValue)
        {
            return left;
        }

        return Math.Max(left.Value, right.Value);
    }

    private static void AddWarning(LearningHighlightTargetItem target, string warning)
    {
        if (target == null)
        {
            return;
        }

        List<string> warnings = target.Warnings as List<string>;
        if (warnings == null)
        {
            warnings = target.Warnings == null
                ? new List<string>()
                : new List<string>(target.Warnings);
            target.Warnings = warnings;
        }

        if (!warnings.Contains(warning))
        {
            warnings.Add(warning);
        }
    }

    private static string DetermineLearningSurfaceStatus(LearningSurfaceStatus learningSurface)
    {
        if (learningSurface == null || !learningSurface.Attempted)
        {
            return LearningSurfaceStatusValues.NotAttempted;
        }

        int availableSections = 0;
        if (learningSurface.Tutorial != null && learningSurface.Tutorial.Available)
        {
            availableSections++;
        }

        if (learningSurface.HighlightTargets != null && learningSurface.HighlightTargets.Available)
        {
            availableSections++;
        }

        if (learningSurface.AvailableTools != null && learningSurface.AvailableTools.Available)
        {
            availableSections++;
        }

        if (availableSections == 0)
        {
            return LearningSurfaceStatusValues.Unavailable;
        }

        return availableSections == 3
            ? LearningSurfaceStatusValues.Available
            : LearningSurfaceStatusValues.Partial;
    }

    private ObservationTraceStatus ProbeObservationTrace(
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface)
    {
        try
        {
            if (runtime == null || !runtime.GameplaySessionDetected)
            {
                List<string> notes = new List<string>();
                if (PreviousObservation != null)
                {
                    return ResetObservationTrace(
                        reason: "gameplay_session_ended",
                        current: ObservationSnapshot.Empty(ExportTick),
                        previous: PreviousObservation,
                        notes: new List<string> { TraceResetOnNonGameplayWarning });
                }

                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: null,
                    current: ObservationSnapshot.Empty(ExportTick),
                    previous: null,
                    notes: notes,
                    recentEvents: RecentObservationEvents);
            }

            ObservationSnapshot current = BuildObservationSnapshot(
                tick: ExportTick,
                reconnaissance: reconnaissance,
                learningSurface: learningSurface);
            ObservationSnapshot previous = PreviousObservation;
            if (IsObservationSnapshotUnavailable(current))
            {
                string resetReason = "observation_data_unavailable";
                if (previous != null)
                {
                    return ResetObservationTrace(
                        reason: resetReason,
                        current: current,
                        previous: previous,
                        notes: new List<string> { TraceResetOnDataUnavailableWarning });
                }

                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: resetReason,
                    current: current,
                    previous: null,
                    notes: new List<string> { TraceResetOnDataUnavailableWarning },
                    recentEvents: RecentObservationEvents);
            }

            if (previous == null)
            {
                PreviousObservation = current;
                string resetReason = ObservationTraceStarted ? "first_observation_after_reset" : "mod_started";
                ObservationTraceStarted = true;
                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: resetReason,
                    current: current,
                    previous: null,
                    notes: new List<string> { PreviousObservationUnavailableWarning },
                    recentEvents: RecentObservationEvents);
            }

            if (DidObservationSessionReset(previous, current, out string sessionResetReason))
            {
                return ResetObservationTrace(
                    reason: sessionResetReason,
                    current: current,
                    previous: previous,
                    notes: new List<string> { TraceResetOnDataUnavailableWarning });
            }

            ObservationTraceDelta delta = BuildObservationTraceDelta(previous, current);
            ObservationTraceOutcome outcome = ClassifyObservationOutcome(delta, previous, current);
            List<ObservationTraceEvent> newEvents = BuildObservationTraceEvents(ExportTick, delta, previous, current, outcome);
            for (int i = 0; i < newEvents.Count; i++)
            {
                AddRecentObservationEvent(newEvents[i]);
            }

            PreviousObservation = current;
            return new ObservationTraceStatus
            {
                Available = true,
                Tick = ExportTick,
                PreviousTick = previous.Tick,
                TraceEpoch = ObservationTraceEpoch,
                ResetReason = null,
                Current = current,
                Previous = previous,
                Delta = delta,
                Outcome = outcome,
                RecentEvents = new List<ObservationTraceEvent>(RecentObservationEvents)
            };
        }
        catch
        {
            return ObservationTraceStatus.NotAvailable(
                tick: ExportTick,
                previousTick: PreviousObservation?.Tick,
                traceEpoch: ObservationTraceEpoch,
                resetReason: "observation_trace_failed",
                current: ObservationSnapshot.Empty(ExportTick),
                previous: PreviousObservation,
                notes: new List<string> { "observation_trace_failed" },
                recentEvents: RecentObservationEvents);
        }
    }

    private ObservationTraceStatus ResetObservationTrace(
        string reason,
        ObservationSnapshot current,
        ObservationSnapshot previous,
        IReadOnlyList<string> notes)
    {
        ObservationTraceEpoch++;
        PreviousObservation = null;
        RecentObservationEvents.Clear();
        AddRecentObservationEvent(ObservationTraceEvent.ResetEvent(ExportTick, reason, ObservationTraceEpoch));
        return ObservationTraceStatus.NotAvailable(
            tick: ExportTick,
            previousTick: previous?.Tick,
            traceEpoch: ObservationTraceEpoch,
            resetReason: reason,
            current: current,
            previous: previous,
            notes: notes,
            recentEvents: RecentObservationEvents);
    }

    private static bool IsObservationSnapshotUnavailable(ObservationSnapshot snapshot)
    {
        return snapshot == null || !snapshot.BuildingCount.HasValue;
    }

    private static bool DidObservationSessionReset(
        ObservationSnapshot previous,
        ObservationSnapshot current,
        out string resetReason)
    {
        resetReason = null;
        if (previous == null || current == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(previous.TutorialStepId) &&
            string.IsNullOrWhiteSpace(current.TutorialStepId))
        {
            resetReason = "tutorial_step_unavailable_after_available";
            return true;
        }

        if (previous.BuildingCount.HasValue && !current.BuildingCount.HasValue)
        {
            resetReason = "map_building_count_unavailable_after_available";
            return true;
        }

        bool buildingCountDropped =
            previous.BuildingCount.HasValue &&
            current.BuildingCount.HasValue &&
            current.BuildingCount.Value < previous.BuildingCount.Value;
        bool progressMovedBackward =
            previous.ProgressCurrent.HasValue &&
            current.ProgressCurrent.HasValue &&
            current.ProgressCurrent.Value < previous.ProgressCurrent.Value;
        if (buildingCountDropped &&
            (progressMovedBackward || !StringEquals(previous.TutorialStepId, current.TutorialStepId)))
        {
            resetReason = "possible_save_or_session_transition";
            return true;
        }

        return false;
    }

    private static ObservationSnapshot BuildObservationSnapshot(
        int tick,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface)
    {
        LearningTutorialSurface tutorial = learningSurface?.Tutorial;
        LearningHighlightTargetsSurface highlightTargets = learningSurface?.HighlightTargets;
        MapSummaryRecon mapSummary = reconnaissance?.MapSummary;
        return new ObservationSnapshot
        {
            Tick = tick,
            TutorialStepId = tutorial?.StepId,
            ProgressCurrent = tutorial?.ProgressCurrent,
            ProgressRequired = tutorial?.ProgressRequired,
            ProgressComplete = tutorial?.Progress?.Complete == true,
            BuildingCount = mapSummary?.BuildingCount,
            HighlightTargetCount = highlightTargets != null && highlightTargets.Available
                ? highlightTargets.Count
                : null
        };
    }

    private static ObservationTraceDelta BuildObservationTraceDelta(
        ObservationSnapshot previous,
        ObservationSnapshot current)
    {
        int? progressDelta = ComputeNullableDelta(previous.ProgressCurrent, current.ProgressCurrent);
        int? buildingCountDelta = ComputeNullableDelta(previous.BuildingCount, current.BuildingCount);
        int? highlightTargetCountDelta = ComputeNullableDelta(previous.HighlightTargetCount, current.HighlightTargetCount);
        return new ObservationTraceDelta
        {
            TutorialStepChanged = !StringEquals(previous.TutorialStepId, current.TutorialStepId),
            PreviousTutorialStepId = previous.TutorialStepId,
            CurrentTutorialStepId = current.TutorialStepId,
            ProgressChanged = !NullableIntEquals(previous.ProgressCurrent, current.ProgressCurrent) ||
                              !NullableIntEquals(previous.ProgressRequired, current.ProgressRequired),
            ProgressDelta = progressDelta,
            BuildingCountChanged = !NullableIntEquals(previous.BuildingCount, current.BuildingCount),
            BuildingCountDelta = buildingCountDelta,
            HighlightTargetCountChanged = !NullableIntEquals(previous.HighlightTargetCount, current.HighlightTargetCount),
            HighlightTargetCountDelta = highlightTargetCountDelta
        };
    }

    private static ObservationTraceOutcome ClassifyObservationOutcome(
        ObservationTraceDelta delta,
        ObservationSnapshot previous,
        ObservationSnapshot current)
    {
        List<string> notes = new List<string>();
        int progressDelta = delta.ProgressDelta ?? 0;
        bool progressRequiredUnchanged = NullableIntEquals(previous.ProgressRequired, current.ProgressRequired);
        if (delta.TutorialStepChanged &&
            IsRecoveryLikeTutorialStep(current.TutorialStepId))
        {
            notes.Add("tutorial_step_changed_to_recovery_like_instruction");
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.PossibleFailureOrRecovery,
                confidence: "tutorial_recovery_step",
                notes: notes);
        }

        if ((progressDelta > 0 &&
             current.ProgressRequired.HasValue &&
             current.ProgressCurrent.HasValue &&
             current.ProgressCurrent.Value >= current.ProgressRequired.Value) ||
            (!previous.ProgressComplete && current.ProgressComplete))
        {
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.TaskComplete,
                confidence: "observed_progress_complete",
                notes: notes);
        }

        if (progressDelta > 0 &&
            progressRequiredUnchanged &&
            current.ProgressCurrent.HasValue &&
            current.ProgressRequired.HasValue &&
            current.ProgressCurrent.Value < current.ProgressRequired.Value)
        {
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.PartialSuccess,
                confidence: "observed_progress_delta",
                notes: notes);
        }

        if (delta.BuildingCountChanged &&
            !delta.ProgressChanged &&
            !delta.TutorialStepChanged)
        {
            notes.Add("building_count_changed_without_progress_or_step_change");
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.ManualStateChangeObserved,
                confidence: "observed_building_count_delta",
                notes: notes);
        }

        if (HasRelevantObservationChange(delta))
        {
            if (delta.ProgressChanged && !progressRequiredUnchanged)
            {
                notes.Add("progress_required_changed");
            }

            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.UnknownChange,
                confidence: "relevant_fields_changed",
                notes: notes);
        }

        return ObservationTraceOutcome.Unclassified(
            kind: ObservationOutcomeKinds.None,
            confidence: "no_relevant_delta",
            notes: notes);
    }

    private static bool IsRecoveryLikeTutorialStep(string stepId)
    {
        if (string.IsNullOrWhiteSpace(stepId))
        {
            return false;
        }

        string[] recoveryTokens =
        {
            "DeleteWrong",
            "Wrong",
            "Misaligned",
            "Invalid",
            "Delete",
            "Fix"
        };

        for (int i = 0; i < recoveryTokens.Length; i++)
        {
            if (stepId.IndexOf(recoveryTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasRelevantObservationChange(ObservationTraceDelta delta)
    {
        return delta != null &&
               (delta.TutorialStepChanged ||
                delta.ProgressChanged ||
                delta.BuildingCountChanged ||
                delta.HighlightTargetCountChanged);
    }

    private static List<ObservationTraceEvent> BuildObservationTraceEvents(
        int tick,
        ObservationTraceDelta delta,
        ObservationSnapshot previous,
        ObservationSnapshot current,
        ObservationTraceOutcome outcome)
    {
        List<ObservationTraceEvent> events = new List<ObservationTraceEvent>();
        if (delta == null)
        {
            return events;
        }

        if (delta.TutorialStepChanged)
        {
            events.Add(ObservationTraceEvent.StringEvent(
                tick,
                "tutorial_step_changed",
                previous.TutorialStepId,
                current.TutorialStepId));
        }

        if (delta.ProgressChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "progress_changed",
                previous.ProgressCurrent,
                current.ProgressCurrent,
                delta.ProgressDelta));
        }

        if (delta.BuildingCountChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "building_count_changed",
                previous.BuildingCount,
                current.BuildingCount,
                delta.BuildingCountDelta));
        }

        if (delta.HighlightTargetCountChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "highlight_target_count_changed",
                previous.HighlightTargetCount,
                current.HighlightTargetCount,
                delta.HighlightTargetCountDelta));
        }

        if (outcome != null &&
            outcome.Classified &&
            !string.Equals(outcome.Kind, ObservationOutcomeKinds.None, StringComparison.Ordinal))
        {
            events.Add(ObservationTraceEvent.OutcomeEvent(
                tick,
                outcome,
                previous,
                current,
                delta));
        }

        return events;
    }

    private void AddRecentObservationEvent(ObservationTraceEvent traceEvent)
    {
        if (traceEvent == null)
        {
            return;
        }

        RecentObservationEvents.Add(traceEvent);
        while (RecentObservationEvents.Count > MaxRecentObservationEvents)
        {
            RecentObservationEvents.RemoveAt(0);
        }
    }

    private static int? ComputeNullableDelta(int? previous, int? current)
    {
        if (!previous.HasValue || !current.HasValue)
        {
            return null;
        }

        return current.Value - previous.Value;
    }

    private static bool NullableIntEquals(int? left, int? right)
    {
        return left.HasValue == right.HasValue &&
               (!left.HasValue || left.Value == right.Value);
    }

    private static bool StringEquals(string left, string right)
    {
        return string.Equals(left, right, StringComparison.Ordinal);
    }

    private static string NormalizeTutorialStepId(string rawStepId)
    {
        if (string.IsNullOrWhiteSpace(rawStepId))
        {
            return null;
        }

        string trimmedStepId = rawStepId.Trim();
        if (TryParseLazyTextKey(trimmedStepId, out string parsedStepId))
        {
            return parsedStepId;
        }

        return trimmedStepId.StartsWith("tutorial.", StringComparison.Ordinal)
            ? trimmedStepId
            : "tutorial." + trimmedStepId;
    }

    private static bool TryParseLazyTextKey(string lazyText, out string key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(lazyText))
        {
            return false;
        }

        const string prefix = "LazyText[";
        const string suffix = "]";
        string trimmed = lazyText.Trim();
        if (!trimmed.StartsWith(prefix, StringComparison.Ordinal) ||
            !trimmed.EndsWith(suffix, StringComparison.Ordinal) ||
            trimmed.Length <= prefix.Length + suffix.Length)
        {
            return false;
        }

        key = trimmed.Substring(prefix.Length, trimmed.Length - prefix.Length - suffix.Length);
        return !string.IsNullOrWhiteSpace(key);
    }

    private static bool TryGetIntProperty(object target, string propertyName, out int value)
    {
        value = 0;
        object propertyValue = TryGetPropertyValue(target, propertyName);
        if (propertyValue == null)
        {
            return false;
        }

        try
        {
            if (propertyValue is int intValue)
            {
                value = intValue;
                return true;
            }

            if (propertyValue is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                value = (int)longValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryGetBoolProperty(object target, string propertyName, out bool value)
    {
        value = false;
        object propertyValue = TryGetPropertyValue(target, propertyName);
        if (propertyValue == null)
        {
            return false;
        }

        try
        {
            if (propertyValue is bool boolValue)
            {
                value = boolValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static object TryGetPropertyValue(object target, string propertyName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            PropertyInfo property = target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.Instance);
            return property == null ? null : property.GetValue(target, null);
        }
        catch
        {
            return null;
        }
    }

    private static object TryGetFieldValueRecursive(object target, string fieldName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(
                    fieldName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field != null)
                {
                    return field.GetValue(target);
                }

                type = type.BaseType;
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool TryGetIntFieldValueRecursive(object target, string fieldName, out int value)
    {
        value = 0;
        object fieldValue = TryGetFieldValueRecursive(target, fieldName);
        if (fieldValue == null)
        {
            return false;
        }

        try
        {
            if (fieldValue is int intValue)
            {
                value = intValue;
                return true;
            }

            if (fieldValue is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                value = (int)longValue;
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static bool TryReadIntLikeFieldValueRecursive(object target, string fieldName, out int value)
    {
        value = 0;
        object fieldValue = TryGetFieldValueRecursive(target, fieldName);
        return TryConvertToInt(fieldValue, out value);
    }

    private static bool TryConvertToInt(object value, out int intValue)
    {
        intValue = 0;
        try
        {
            if (value is int directInt)
            {
                intValue = directInt;
                return true;
            }

            if (value is short shortValue)
            {
                intValue = shortValue;
                return true;
            }

            if (value is long longValue &&
                longValue >= int.MinValue &&
                longValue <= int.MaxValue)
            {
                intValue = (int)longValue;
                return true;
            }

            if (value is byte byteValue)
            {
                intValue = byteValue;
                return true;
            }
        }
        catch
        {
            intValue = 0;
            return false;
        }

        return false;
    }

    private static object TryInvokeParameterlessMethod(object target, string methodName)
    {
        if (target == null)
        {
            return null;
        }

        try
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
            return method == null ? null : method.Invoke(target, null);
        }
        catch
        {
            return null;
        }
    }

    private static object TryInvokeMethod(object target, string methodName, params object[] args)
    {
        if (target == null)
        {
            return null;
        }

        if (args == null)
        {
            args = new object[0];
        }

        try
        {
            MethodInfo[] methods = target.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != methodName)
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != args.Length ||
                    !AreMethodArgumentsCompatible(parameters, args))
                {
                    continue;
                }

                return method.Invoke(target, args);
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool AreMethodArgumentsCompatible(ParameterInfo[] parameters, object[] args)
    {
        for (int i = 0; i < parameters.Length; i++)
        {
            object arg = args[i];
            Type parameterType = parameters[i].ParameterType;
            if (arg == null)
            {
                if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null)
                {
                    return false;
                }

                continue;
            }

            if (!parameterType.IsInstanceOfType(arg))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryResolveLocalizedText(object text, object localizationResolver, out string resolvedText)
    {
        resolvedText = null;
        if (text == null || localizationResolver == null)
        {
            return false;
        }

        object styleProvider = TryGetDefaultTextStyleProvider();
        if (styleProvider == null)
        {
            return false;
        }

        try
        {
            StringBuilder builder = new StringBuilder();
            MethodInfo[] methods = text.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != "Build")
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 3 ||
                    !parameters[0].ParameterType.IsAssignableFrom(typeof(StringBuilder)) ||
                    !parameters[1].ParameterType.IsInstanceOfType(localizationResolver) ||
                    !parameters[2].ParameterType.IsInstanceOfType(styleProvider))
                {
                    continue;
                }

                object result = method.Invoke(text, new[] { builder, localizationResolver, styleProvider });
                if (TryGetNonEmptyString(builder, out resolvedText))
                {
                    return true;
                }

                if (TryGetNonEmptyString(result, out resolvedText))
                {
                    return true;
                }
            }
        }
        catch
        {
            resolvedText = null;
            return false;
        }

        return false;
    }

    private static object TryGetDefaultTextStyleProvider()
    {
        try
        {
            Type type = ResolveLoadedType(
                "Core.Localization.DefaultTextStyleProvider",
                "Core.Localization");
            if (type == null)
            {
                return null;
            }

            FieldInfo instanceField = type.GetField(
                "Instance",
                BindingFlags.Public | BindingFlags.Static);
            if (instanceField != null)
            {
                return instanceField.GetValue(null);
            }

            PropertyInfo instanceProperty = type.GetProperty(
                "Instance",
                BindingFlags.Public | BindingFlags.Static);
            return instanceProperty == null ? null : instanceProperty.GetValue(null, null);
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeRichTextPlain(
        string richText,
        out IReadOnlyList<InputHintSurface> inputHints)
    {
        inputHints = new List<InputHintSurface>();
        if (string.IsNullOrWhiteSpace(richText))
        {
            return null;
        }

        string textWithoutMarkup = StripRichTextMarkup(richText, out inputHints);
        string normalized = NormalizeWhitespace(textWithoutMarkup);
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }

    private static string StripRichTextMarkup(
        string richText,
        out IReadOnlyList<InputHintSurface> inputHints)
    {
        StringBuilder builder = new StringBuilder();
        List<InputHintSurface> hints = new List<InputHintSurface>();
        int transparentColorDepth = 0;
        int i = 0;
        while (i < richText.Length)
        {
            char c = richText[i];
            if (c == '<')
            {
                int tagEnd = richText.IndexOf('>', i + 1);
                if (tagEnd < 0)
                {
                    if (transparentColorDepth == 0)
                    {
                        builder.Append(c);
                    }

                    i++;
                    continue;
                }

                string tag = richText.Substring(i + 1, tagEnd - i - 1);
                if (IsSpriteTag(tag) &&
                    transparentColorDepth == 0 &&
                    TryExtractTagAttribute(tag, "name", out string spriteName))
                {
                    builder.Append(spriteName);
                    hints.Add(new InputHintSurface
                    {
                        Kind = ClassifyInputHintKind(spriteName),
                        Name = spriteName,
                        Source = "sprite_tag"
                    });
                }
                else if (IsTransparentColorStartTag(tag))
                {
                    transparentColorDepth++;
                }
                else if (IsColorEndTag(tag) && transparentColorDepth > 0)
                {
                    transparentColorDepth--;
                }

                i = tagEnd + 1;
                continue;
            }

            if (transparentColorDepth == 0)
            {
                builder.Append(c);
            }

            i++;
        }

        inputHints = hints;
        return builder.ToString();
    }

    private static bool IsSpriteTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string trimmed = tag.Trim();
        return trimmed.Equals("sprite", StringComparison.OrdinalIgnoreCase) ||
               trimmed.StartsWith("sprite ", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryExtractTagAttribute(string tag, string attributeName, out string value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(tag) || string.IsNullOrWhiteSpace(attributeName))
        {
            return false;
        }

        int searchIndex = 0;
        while (searchIndex < tag.Length)
        {
            int attributeIndex = tag.IndexOf(attributeName, searchIndex, StringComparison.OrdinalIgnoreCase);
            if (attributeIndex < 0)
            {
                return false;
            }

            bool hasValidPrefix = attributeIndex == 0 ||
                                  char.IsWhiteSpace(tag[attributeIndex - 1]);
            int afterName = attributeIndex + attributeName.Length;
            if (!hasValidPrefix || afterName >= tag.Length)
            {
                searchIndex = afterName;
                continue;
            }

            while (afterName < tag.Length && char.IsWhiteSpace(tag[afterName]))
            {
                afterName++;
            }

            if (afterName >= tag.Length || tag[afterName] != '=')
            {
                searchIndex = afterName;
                continue;
            }

            int valueStart = afterName + 1;
            while (valueStart < tag.Length && char.IsWhiteSpace(tag[valueStart]))
            {
                valueStart++;
            }

            if (valueStart >= tag.Length)
            {
                return false;
            }

            char quote = tag[valueStart];
            if (quote == '"' || quote == '\'')
            {
                int valueEnd = tag.IndexOf(quote, valueStart + 1);
                if (valueEnd <= valueStart)
                {
                    return false;
                }

                value = tag.Substring(valueStart + 1, valueEnd - valueStart - 1).Trim();
                return !string.IsNullOrWhiteSpace(value);
            }

            int unquotedEnd = valueStart;
            while (unquotedEnd < tag.Length && !char.IsWhiteSpace(tag[unquotedEnd]))
            {
                unquotedEnd++;
            }

            value = tag.Substring(valueStart, unquotedEnd - valueStart).Trim();
            return !string.IsNullOrWhiteSpace(value);
        }

        return false;
    }

    private static string ClassifyInputHintKind(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "unknown";
        }

        string normalized = name.ToLowerInvariant();
        if (normalized.IndexOf("click", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("mouse", StringComparison.Ordinal) >= 0 ||
            normalized.IndexOf("wheel", StringComparison.Ordinal) >= 0)
        {
            return "mouse";
        }

        if (normalized.IndexOf("key", StringComparison.Ordinal) >= 0 ||
            normalized == "space" ||
            normalized == "enter" ||
            normalized == "return" ||
            normalized == "esc" ||
            normalized == "escape" ||
            normalized == "shift" ||
            normalized == "ctrl" ||
            normalized == "control" ||
            normalized == "alt" ||
            normalized == "tab" ||
            normalized == "delete" ||
            normalized == "backspace" ||
            normalized.Length == 1)
        {
            return "keyboard";
        }

        return "unknown";
    }

    private static bool IsTransparentColorStartTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        string trimmed = tag.Trim();
        const string prefix = "color=";
        if (!trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string color = trimmed.Substring(prefix.Length).Trim().Trim('"', '\'');
        return color.Length == 9 &&
               color[0] == '#' &&
               color.EndsWith("00", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsColorEndTag(string tag)
    {
        return string.Equals(tag?.Trim(), "/color", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeWhitespace(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        StringBuilder builder = new StringBuilder();
        bool pendingSpace = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return builder.ToString().Trim();
    }

    private static bool TryReadSerializedPlacerId(object serial, out string id)
    {
        id = null;
        if (serial == null)
        {
            return false;
        }

        object value = TryGetPropertyValue(serial, "Id") ??
                       TryGetFieldValueRecursive(serial, "Id") ??
                       TryGetFieldValueRecursive(serial, "<Id>k__BackingField");
        if (TryGetNonEmptyString(value, out id))
        {
            return true;
        }

        return TryGetNonEmptyString(serial, out id);
    }

    private static bool TryGetNonEmptyString(object value, out string text)
    {
        text = null;
        if (value == null)
        {
            return false;
        }

        try
        {
            text = value.ToString();
        }
        catch
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = null;
            return false;
        }

        Type valueType = value.GetType();
        if (text == valueType.FullName || text == valueType.Name)
        {
            text = null;
            return false;
        }

        return true;
    }

    private static bool TryCountEnumerableBounded(IEnumerable enumerable, int maxItems, out int count)
    {
        count = 0;
        if (enumerable == null)
        {
            return false;
        }

        try
        {
            foreach (object unused in enumerable)
            {
                count++;
                if (count > maxItems)
                {
                    count = 0;
                    return false;
                }
            }

            return true;
        }
        catch
        {
            count = 0;
            return false;
        }
    }

    private static Type ResolveLoadedType(string typeName, string assemblyName)
    {
        Type type = Type.GetType(typeName + ", " + assemblyName);
        if (type != null)
        {
            return type;
        }

        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length; i++)
        {
            AssemblyName loadedAssemblyName = assemblies[i].GetName();
            if (loadedAssemblyName.Name != assemblyName)
            {
                continue;
            }

            type = assemblies[i].GetType(typeName, throwOnError: false);
            if (type != null)
            {
                return type;
            }
        }

        return null;
    }

    private void LogRuntimeStatusTransition(RuntimeStatus status)
    {
        if (status.ProbeStatus != RuntimeProbeStatus.ProbeFailed && !FirstProbeSuccessLogged)
        {
            FirstProbeSuccessLogged = true;
            Logger.Info?.Log(
                "map_projector availability probe succeeded: " +
                $"status={status.ProbeStatus}, " +
                $"core={status.CoreAvailable}, " +
                $"local_player={status.LocalPlayerAvailable}, " +
                $"current_map_handle={status.CurrentMapHandleAvailable}, " +
                $"gameplay_session={status.GameplaySessionDetected}, " +
                $"signal={status.GameplaySessionSignal ?? "none"}");
        }

        if (LastProbeStatus != RuntimeProbeStatus.RuntimeAvailableMapHandleOnly &&
            status.ProbeStatus == RuntimeProbeStatus.RuntimeAvailableMapHandleOnly)
        {
            Logger.Info?.Log("map_projector runtime transition: map handle available, gameplay session not proven");
        }
        else if (LastProbeStatus != RuntimeProbeStatus.GameplaySessionDetected &&
                 status.ProbeStatus == RuntimeProbeStatus.GameplaySessionDetected)
        {
            Logger.Info?.Log($"map_projector runtime transition: gameplay session detected ({status.GameplaySessionSignal})");
        }
        else if (LastProbeStatus == RuntimeProbeStatus.GameplaySessionDetected &&
                 status.ProbeStatus != RuntimeProbeStatus.GameplaySessionDetected)
        {
            Logger.Info?.Log($"map_projector runtime transition: gameplay session no longer detected ({status.ProbeStatus})");
        }

        LastProbeStatus = status.ProbeStatus;
    }

    private void LogProbeFailure(Exception ex)
    {
        if (FirstProbeFailureLogged)
        {
            return;
        }

        FirstProbeFailureLogged = true;
        Logger.Error?.Log($"map_projector availability probe failed: {ex}");
    }

    private void LogReconnaissanceStatus(ReconnaissanceStatus reconnaissance)
    {
        if (reconnaissance == null ||
            !reconnaissance.Attempted ||
            reconnaissance.Status == ReconnaissanceStatusValues.Failed ||
            FirstReconnaissanceSuccessLogged)
        {
            return;
        }

        FirstReconnaissanceSuccessLogged = true;
        Logger.Info?.Log(
            "map_projector reconnaissance completed: " +
            $"status={reconnaissance.Status}, " +
            $"map_summary={reconnaissance.MapSummary?.Available}, " +
            $"tutorial_or_objective={reconnaissance.TutorialOrObjective?.Available}, " +
            $"highlight_markers={reconnaissance.HighlightMarkers?.Available}");
    }

    private void LogReconnaissanceFailure(Exception ex)
    {
        if (FirstReconnaissanceFailureLogged)
        {
            return;
        }

        FirstReconnaissanceFailureLogged = true;
        Logger.Error?.Log($"map_projector reconnaissance failed: {ex}");
    }

    private void LogLearningSurfaceStatus(LearningSurfaceStatus learningSurface)
    {
        if (learningSurface == null ||
            !learningSurface.Attempted ||
            learningSurface.Status == LearningSurfaceStatusValues.Failed ||
            FirstLearningSurfaceSuccessLogged)
        {
            return;
        }

        FirstLearningSurfaceSuccessLogged = true;
        Logger.Info?.Log(
            "map_projector learning surface completed: " +
            $"status={learningSurface.Status}, " +
            $"tutorial={learningSurface.Tutorial?.Available}, " +
            $"highlight_targets={learningSurface.HighlightTargets?.Available}, " +
            $"available_tools={learningSurface.AvailableTools?.Available}");
    }

    private void LogLearningSurfaceFailure(Exception ex)
    {
        if (FirstLearningSurfaceFailureLogged)
        {
            return;
        }

        FirstLearningSurfaceFailureLogged = true;
        Logger.Error?.Log($"map_projector learning surface failed: {ex}");
    }

    private IReadOnlyList<string> BuildHeartbeatWarnings(
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface,
        ObservationTraceStatus observationTrace)
    {
        List<string> warnings = new List<string>(DiagnosticWarnings);
        if (runtime.CurrentMapHandleAvailable && !runtime.GameplaySessionDetected)
        {
            AddDiagnostic(warnings, MapHandleOnlyWarning);
        }

        AddObservationTraceWarnings(warnings, observationTrace);

        if (reconnaissance == null || !reconnaissance.Attempted)
        {
            return warnings;
        }

        if (reconnaissance.MapSummary == null || !reconnaissance.MapSummary.Available)
        {
            AddDiagnostic(warnings, MapSummaryUnavailableWarning);
        }
        else if (reconnaissance.MapSummary.EntityCount == null &&
                 reconnaissance.MapSummary.IslandCount == null &&
                 reconnaissance.MapSummary.BuildingCount == null)
        {
            AddDiagnostic(warnings, MapSummaryCountsUnavailableWarning);
        }

        if (reconnaissance.TutorialOrObjective == null || !reconnaissance.TutorialOrObjective.Available)
        {
            AddDiagnostic(warnings, TutorialInstructionUnavailableWarning);
        }

        if (reconnaissance.HighlightMarkers == null || !reconnaissance.HighlightMarkers.Available)
        {
            AddDiagnostic(warnings, HighlightMarkersUnavailableWarning);
        }

        if (learningSurface == null || !learningSurface.Attempted)
        {
            return warnings;
        }

        if (learningSurface.Tutorial == null || !learningSurface.Tutorial.Available)
        {
            AddDiagnostic(warnings, LearningSurfaceTutorialUnavailableWarning);
        }
        else
        {
            if (learningSurface.Tutorial.ProgressCurrent == null ||
                learningSurface.Tutorial.ProgressRequired == null)
            {
                AddDiagnostic(warnings, TutorialProgressUnavailableWarning);
            }

            if (!string.IsNullOrWhiteSpace(learningSurface.Tutorial.InstructionTextKey) &&
                string.IsNullOrWhiteSpace(learningSurface.Tutorial.InstructionText))
            {
                AddDiagnostic(warnings, LocalizationResolutionUnavailableWarning);
            }

            if (learningSurface.Tutorial.InputHints != null &&
                learningSurface.Tutorial.InputHints.Count > 0)
            {
                AddDiagnostic(warnings, SpriteInputHintExtractedWarning);
            }
        }

        if (learningSurface.HighlightTargets == null || !learningSurface.HighlightTargets.Available)
        {
            AddDiagnostic(warnings, LearningSurfaceHighlightTargetsUnavailableWarning);
        }

        if (learningSurface.AvailableTools == null || !learningSurface.AvailableTools.Available)
        {
            AddDiagnostic(warnings, AvailableToolsUnavailableWarning);
        }
        else
        {
            IReadOnlyList<LearningToolItem> toolItems = learningSurface.AvailableTools.Items;
            if (toolItems != null)
            {
                for (int i = 0; i < toolItems.Count; i++)
                {
                    LearningToolItem tool = toolItems[i];
                    if (tool == null)
                    {
                        continue;
                    }

                    if (tool.Slot == null || string.IsNullOrWhiteSpace(tool.Key))
                    {
                        AddDiagnostic(warnings, HotbarRuntimeKeybindingUnavailableWarning);
                    }

                    if (tool.InferredHotbarSlot != null ||
                        !string.IsNullOrWhiteSpace(tool.InferredHotbarKey))
                    {
                        AddDiagnostic(warnings, HotbarKeyInferredWarning);
                    }

                    if (string.IsNullOrWhiteSpace(tool.DefinitionId) ||
                        tool.DefinitionId == "Building")
                    {
                        AddDiagnostic(warnings, ToolDefinitionIdGenericWarning);
                    }

                    if (!string.IsNullOrWhiteSpace(tool.LabelKey) &&
                        string.IsNullOrWhiteSpace(tool.Label))
                    {
                        AddDiagnostic(warnings, LocalizationResolutionUnavailableWarning);
                    }
                }
            }
        }

        if (learningSurface.HighlightTargets != null &&
            learningSurface.HighlightTargets.Available &&
            learningSurface.AvailableTools != null &&
            learningSurface.AvailableTools.Available)
        {
            IReadOnlyList<LearningHighlightTargetItem> targetItems = learningSurface.HighlightTargets.Items;
            if (targetItems != null)
            {
                for (int i = 0; i < targetItems.Count; i++)
                {
                    LearningHighlightTargetItem target = targetItems[i];
                    if (target == null)
                    {
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(target.TargetKey) &&
                        target.MatchesAvailableTool != true)
                    {
                        AddDiagnostic(warnings, HighlightToolMatchUnavailableWarning);
                    }

                    if (target.PlacementGeometryStatus == PlacementGeometryStatusValues.Unavailable)
                    {
                        AddDiagnostic(warnings, HighlightProviderGeometryNotFoundWarning);
                    }
                    else if (target.PlacementGeometryStatus == PlacementGeometryStatusValues.Failed)
                    {
                        AddDiagnostic(warnings, HighlightGeometryProbeFailedWarning);
                    }

                    if (target.Warnings == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < target.Warnings.Count; j++)
                    {
                        AddDiagnostic(warnings, target.Warnings[j]);
                    }
                }
            }
        }

        return warnings;
    }

    private static void AddObservationTraceWarnings(
        List<string> warnings,
        ObservationTraceStatus observationTrace)
    {
        if (observationTrace == null ||
            observationTrace.Outcome == null ||
            observationTrace.Outcome.Notes == null)
        {
            return;
        }

        for (int i = 0; i < observationTrace.Outcome.Notes.Count; i++)
        {
            string note = observationTrace.Outcome.Notes[i];
            if (note == PreviousObservationUnavailableWarning ||
                note == TraceResetOnNonGameplayWarning ||
                note == TraceResetOnDataUnavailableWarning)
            {
                AddDiagnostic(warnings, note);
            }
        }
    }

    private static void AddDiagnostic(List<string> diagnostics, string value)
    {
        if (diagnostics.Contains(value))
        {
            return;
        }

        if (diagnostics.Count >= MaxDiagnostics)
        {
            diagnostics.RemoveAt(0);
        }

        diagnostics.Add(value);
    }
}

internal static class RuntimeProbeStatus
{
    public const string NotChecked = "not_checked";
    public const string RuntimeUnavailable = "runtime_unavailable";
    public const string RuntimeAvailableNoPlayer = "runtime_available_no_player";
    public const string RuntimeAvailableNoMapHandle = "runtime_available_no_map_handle";
    public const string RuntimeAvailableMapHandleOnly = "runtime_available_map_handle_only";
    public const string GameplaySessionDetected = "gameplay_session_detected";
    public const string ProbeFailed = "probe_failed";
}

internal sealed class RuntimeStatus
{
    public bool ProbeAttempted;
    public bool CoreAvailable;
    public bool LocalPlayerAvailable;
    public bool CurrentMapHandleAvailable;
    public bool GameplaySessionDetected;
    public string GameplaySessionSignal;
    public string ProbeStatus;

    public static RuntimeStatus NotChecked()
    {
        return new RuntimeStatus
        {
            ProbeAttempted = false,
            CoreAvailable = false,
            LocalPlayerAvailable = false,
            CurrentMapHandleAvailable = false,
            GameplaySessionDetected = false,
            GameplaySessionSignal = null,
            ProbeStatus = RuntimeProbeStatus.NotChecked
        };
    }
}

internal static class ReconnaissanceStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class ReconnaissanceStatus
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public string Status;
    public MapSummaryRecon MapSummary;
    public TutorialOrObjectiveRecon TutorialOrObjective;
    public HighlightMarkersRecon HighlightMarkers;

    public static ReconnaissanceStatus NotAttemptedStatus()
    {
        return new ReconnaissanceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.NotAttempted,
            MapSummary = MapSummaryRecon.NotAttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.NotAttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.NotAttemptedStatus()
        };
    }

    public static ReconnaissanceStatus SkippedNotInGameplay()
    {
        return new ReconnaissanceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.SkippedNotInGameplay,
            MapSummary = MapSummaryRecon.NotAttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.NotAttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.NotAttemptedStatus()
        };
    }

    public static ReconnaissanceStatus AttemptedStatus()
    {
        return new ReconnaissanceStatus
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.Unavailable,
            MapSummary = MapSummaryRecon.AttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.AttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.AttemptedStatus()
        };
    }
}

internal sealed class MapSummaryRecon
{
    public bool Attempted;
    public bool Available;
    public string TypeName;
    public int? EntityCount;
    public int? IslandCount;
    public int? BuildingCount;

    public static MapSummaryRecon NotAttemptedStatus()
    {
        return new MapSummaryRecon
        {
            Attempted = false,
            Available = false,
            TypeName = null,
            EntityCount = null,
            IslandCount = null,
            BuildingCount = null
        };
    }

    public static MapSummaryRecon AttemptedStatus()
    {
        return new MapSummaryRecon
        {
            Attempted = true,
            Available = false,
            TypeName = null,
            EntityCount = null,
            IslandCount = null,
            BuildingCount = null
        };
    }
}

internal sealed class TutorialOrObjectiveRecon
{
    public bool Attempted;
    public bool Available;
    public string InstructionText;
    public string SourceSignal;

    public static TutorialOrObjectiveRecon NotAttemptedStatus()
    {
        return new TutorialOrObjectiveRecon
        {
            Attempted = false,
            Available = false,
            InstructionText = null,
            SourceSignal = null
        };
    }

    public static TutorialOrObjectiveRecon AttemptedStatus()
    {
        return new TutorialOrObjectiveRecon
        {
            Attempted = true,
            Available = false,
            InstructionText = null,
            SourceSignal = null
        };
    }
}

internal sealed class HighlightMarkersRecon
{
    public bool Attempted;
    public bool Available;
    public int? MarkerCount;
    public string SourceSignal;

    public static HighlightMarkersRecon NotAttemptedStatus()
    {
        return new HighlightMarkersRecon
        {
            Attempted = false,
            Available = false,
            MarkerCount = null,
            SourceSignal = null
        };
    }

    public static HighlightMarkersRecon AttemptedStatus()
    {
        return new HighlightMarkersRecon
        {
            Attempted = true,
            Available = false,
            MarkerCount = null,
            SourceSignal = null
        };
    }
}

internal static class LearningSurfaceStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class LearningSurfaceStatus
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public string Status;
    public LearningTutorialSurface Tutorial;
    public LearningHighlightTargetsSurface HighlightTargets;
    public LearningAvailableToolsSurface AvailableTools;

    public static LearningSurfaceStatus NotAttemptedStatus()
    {
        return new LearningSurfaceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.NotAttempted,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.NotAttempted()
        };
    }

    public static LearningSurfaceStatus SkippedNotInGameplay()
    {
        return new LearningSurfaceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.SkippedNotInGameplay,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.NotAttempted()
        };
    }

    public static LearningSurfaceStatus AttemptedStatus()
    {
        return new LearningSurfaceStatus
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.Unavailable,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.AttemptedUnavailable()
        };
    }
}

internal sealed class LearningTutorialSurface
{
    public bool Available;
    public string StepId;
    public string InstructionLazyText;
    public string InstructionText;
    public string InstructionTextPlain;
    public string InstructionTextKey;
    public int? ProgressCurrent;
    public int? ProgressRequired;
    public LearningProgressSurface Progress;
    public IReadOnlyList<InputHintSurface> InputHints;
    public string SourceSignal;

    public static LearningTutorialSurface Unavailable()
    {
        return new LearningTutorialSurface
        {
            Available = false,
            StepId = null,
            InstructionLazyText = null,
            InstructionText = null,
            InstructionTextPlain = null,
            InstructionTextKey = null,
            ProgressCurrent = null,
            ProgressRequired = null,
            Progress = LearningProgressSurface.Unavailable(),
            InputHints = new List<InputHintSurface>(),
            SourceSignal = null
        };
    }
}

internal sealed class InputHintSurface
{
    public string Kind;
    public string Name;
    public string Source;
}

internal sealed class LearningProgressSurface
{
    public bool Available;
    public int? Current;
    public int? Required;
    public bool Complete;
    public double? Ratio;

    public static LearningProgressSurface Unavailable()
    {
        return new LearningProgressSurface
        {
            Available = false,
            Current = null,
            Required = null,
            Complete = false,
            Ratio = null
        };
    }

    public static LearningProgressSurface From(int current, int required)
    {
        return new LearningProgressSurface
        {
            Available = true,
            Current = current,
            Required = required,
            Complete = required > 0 && current >= required,
            Ratio = required > 0 ? (double)current / required : null
        };
    }
}

internal sealed class LearningHighlightTargetsSurface
{
    public bool Available;
    public int Count;
    public IReadOnlyList<LearningHighlightTargetItem> Items;

    public static LearningHighlightTargetsSurface Unavailable()
    {
        return new LearningHighlightTargetsSurface
        {
            Available = false,
            Count = 0,
            Items = new List<LearningHighlightTargetItem>()
        };
    }
}

internal sealed class LearningHighlightTargetItem
{
    public string TypeName;
    public string TargetKey;
    public string TargetLabel;
    public bool? MatchesAvailableTool;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public bool PlacementGeometryAvailable;
    public string PlacementGeometryStatus;
    public int? CellCount;
    public HighlightTargetBounds Bounds;
    public IReadOnlyList<HighlightTargetCell> Cells;
    public string PlacementGeometrySourceSignal;
    public IReadOnlyList<string> Warnings;
    public string SourceSignal;
}

internal static class PlacementGeometryStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string Unavailable = "unavailable";
    public const string CountOnly = "count_only";
    public const string BoundsOnly = "bounds_only";
    public const string CellsAvailable = "cells_available";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class HighlightTargetBounds
{
    public bool Available;
    public string CoordinateSpace;
    public int? MinX;
    public int? MinY;
    public int? MinZ;
    public int? MaxX;
    public int? MaxY;
    public int? MaxZ;

    public static HighlightTargetBounds Unavailable()
    {
        return new HighlightTargetBounds
        {
            Available = false,
            CoordinateSpace = null,
            MinX = null,
            MinY = null,
            MinZ = null,
            MaxX = null,
            MaxY = null,
            MaxZ = null
        };
    }
}

internal sealed class HighlightTargetCell
{
    public int X;
    public int Y;
    public int? Z;
    public string CoordinateSpace;
    public string SourceSignal;
}

internal sealed class HighlightGeometryCandidate
{
    public IReadOnlyList<string> KeySignals;
    public IReadOnlyList<HighlightTargetCell> Cells;
    public int? CellCount;
    public HighlightTargetBounds Bounds;
    public string SourceSignal;
}

internal static class ObservationOutcomeKinds
{
    public const string None = "none";
    public const string PartialSuccess = "partial_success";
    public const string TaskComplete = "task_complete";
    public const string PossibleFailureOrRecovery = "possible_failure_or_recovery";
    public const string ManualStateChangeObserved = "manual_state_change_observed";
    public const string UnknownChange = "unknown_change";
}

internal sealed class ObservationTraceStatus
{
    public bool Available;
    public int Tick;
    public int? PreviousTick;
    public int TraceEpoch;
    public string ResetReason;
    public ObservationSnapshot Current;
    public ObservationSnapshot Previous;
    public ObservationTraceDelta Delta;
    public ObservationTraceOutcome Outcome;
    public IReadOnlyList<ObservationTraceEvent> RecentEvents;

    public static ObservationTraceStatus NotAvailable(
        int tick,
        int? previousTick,
        int traceEpoch,
        string resetReason,
        ObservationSnapshot current,
        ObservationSnapshot previous,
        IReadOnlyList<string> notes,
        IReadOnlyList<ObservationTraceEvent> recentEvents)
    {
        return new ObservationTraceStatus
        {
            Available = false,
            Tick = tick,
            PreviousTick = previousTick,
            TraceEpoch = traceEpoch,
            ResetReason = resetReason,
            Current = current ?? ObservationSnapshot.Empty(tick),
            Previous = previous,
            Delta = ObservationTraceDelta.Empty(),
            Outcome = ObservationTraceOutcome.Unclassified(
                kind: ObservationOutcomeKinds.None,
                confidence: "not_available",
                notes: notes),
            RecentEvents = recentEvents == null
                ? new List<ObservationTraceEvent>()
                : new List<ObservationTraceEvent>(recentEvents)
        };
    }
}

internal sealed class ObservationSnapshot
{
    public int Tick;
    public string TutorialStepId;
    public int? ProgressCurrent;
    public int? ProgressRequired;
    public bool ProgressComplete;
    public int? BuildingCount;
    public int? HighlightTargetCount;

    public static ObservationSnapshot Empty(int tick)
    {
        return new ObservationSnapshot
        {
            Tick = tick,
            TutorialStepId = null,
            ProgressCurrent = null,
            ProgressRequired = null,
            ProgressComplete = false,
            BuildingCount = null,
            HighlightTargetCount = null
        };
    }
}

internal sealed class ObservationTraceDelta
{
    public bool TutorialStepChanged;
    public string PreviousTutorialStepId;
    public string CurrentTutorialStepId;
    public bool ProgressChanged;
    public int? ProgressDelta;
    public bool BuildingCountChanged;
    public int? BuildingCountDelta;
    public bool HighlightTargetCountChanged;
    public int? HighlightTargetCountDelta;

    public static ObservationTraceDelta Empty()
    {
        return new ObservationTraceDelta
        {
            TutorialStepChanged = false,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressChanged = false,
            ProgressDelta = null,
            BuildingCountChanged = false,
            BuildingCountDelta = null,
            HighlightTargetCountChanged = false,
            HighlightTargetCountDelta = null
        };
    }
}

internal sealed class ObservationTraceOutcome
{
    public bool Classified;
    public string Kind;
    public string Confidence;
    public IReadOnlyList<string> Notes;

    public static ObservationTraceOutcome CreateClassified(
        string kind,
        string confidence,
        IReadOnlyList<string> notes)
    {
        return new ObservationTraceOutcome
        {
            Classified = true,
            Kind = kind,
            Confidence = confidence,
            Notes = notes ?? new List<string>()
        };
    }

    public static ObservationTraceOutcome Unclassified(
        string kind,
        string confidence,
        IReadOnlyList<string> notes)
    {
        return new ObservationTraceOutcome
        {
            Classified = false,
            Kind = kind,
            Confidence = confidence,
            Notes = notes ?? new List<string>()
        };
    }
}

internal sealed class ObservationTraceEvent
{
    public int Tick;
    public string Kind;
    public int? FromInt;
    public int? ToInt;
    public string FromString;
    public string ToStringValue;
    public int? Delta;
    public string OutcomeKind;
    public string Confidence;
    public string PreviousTutorialStepId;
    public string CurrentTutorialStepId;
    public int? ProgressDelta;
    public int? BuildingCountDelta;
    public string ResetReason;
    public int? TraceEpoch;

    public static ObservationTraceEvent IntEvent(
        int tick,
        string kind,
        int? from,
        int? to,
        int? delta)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = kind,
            FromInt = from,
            ToInt = to,
            FromString = null,
            ToStringValue = null,
            Delta = delta,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent StringEvent(
        int tick,
        string kind,
        string from,
        string to)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = kind,
            FromInt = null,
            ToInt = null,
            FromString = from,
            ToStringValue = to,
            Delta = null,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent OutcomeEvent(
        int tick,
        ObservationTraceOutcome outcome,
        ObservationSnapshot previous,
        ObservationSnapshot current,
        ObservationTraceDelta delta)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = "outcome_classified",
            FromInt = null,
            ToInt = null,
            FromString = null,
            ToStringValue = null,
            Delta = null,
            OutcomeKind = outcome?.Kind,
            Confidence = outcome?.Confidence,
            PreviousTutorialStepId = previous?.TutorialStepId,
            CurrentTutorialStepId = current?.TutorialStepId,
            ProgressDelta = delta?.ProgressDelta,
            BuildingCountDelta = delta?.BuildingCountDelta,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent ResetEvent(
        int tick,
        string reason,
        int traceEpoch)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = "trace_reset",
            FromInt = null,
            ToInt = null,
            FromString = null,
            ToStringValue = null,
            Delta = null,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = reason,
            TraceEpoch = traceEpoch
        };
    }
}

internal sealed class LearningAvailableToolsSurface
{
    public bool Attempted;
    public bool Available;
    public IReadOnlyList<LearningToolItem> Items;

    public static LearningAvailableToolsSurface NotAttempted()
    {
        return new LearningAvailableToolsSurface
        {
            Attempted = false,
            Available = false,
            Items = new List<LearningToolItem>()
        };
    }

    public static LearningAvailableToolsSurface AttemptedUnavailable()
    {
        return new LearningAvailableToolsSurface
        {
            Attempted = true,
            Available = false,
            Items = new List<LearningToolItem>()
        };
    }
}

internal sealed class LearningToolItem
{
    public int? Slot;
    public string Key;
    public int? InferredHotbarSlot;
    public string InferredHotbarKey;
    public string HotbarInferenceSource;
    public string HotbarInferenceConfidence;
    public string Label;
    public string LabelKey;
    public string TitleLazyText;
    public string DefinitionId;
    public string PlacementInitiatorId;
    public string BuildingOrToolKey;
    public string ContentKey;
    public int? ToolbarIndex;
    public string ToolbarPath;
    public int[] ToolbarPathIndices;
    public int? ToolbarCategoryIndex;
    public int? ToolbarChildIndex;
    public string TypeName;
    public string SourceSignal;
}

internal static class PlacedBuildingsStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string CountOnly = "count_only";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class PlacedBuildingsSurface
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public bool Available;
    public string Status;
    public int? Count;
    public int MaxItems;
    public IReadOnlyList<PlacedBuildingItem> Items;
    public string SourceSignal;

    public static PlacedBuildingsSurface NotAttempted()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.NotAttempted,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }

    public static PlacedBuildingsSurface SkippedNotInGameplay()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.SkippedNotInGameplay,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }

    public static PlacedBuildingsSurface AttemptedStatus()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.Unavailable,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingItem
{
    public int Index;
    public string TypeName;
    public string DefinitionId;
    public string VariantId;
    public string Label;
    public PlacedBuildingPosition TransformPosition;
    public PlacedBuildingOrientation Orientation;
    public bool MatchesCurrentTutorialTool;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public string SourceSignal;
}

internal sealed class PlacedBuildingPosition
{
    public bool Available;
    public int? X;
    public int? Y;
    public int? Z;
    public string CoordinateSpace;
    public string SourceSignal;

    public static PlacedBuildingPosition Unavailable()
    {
        return new PlacedBuildingPosition
        {
            Available = false,
            X = null,
            Y = null,
            Z = null,
            CoordinateSpace = null,
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingOrientation
{
    public bool Available;
    public string Value;
    public string Raw;
    public string SourceSignal;

    public static PlacedBuildingOrientation Unavailable()
    {
        return new PlacedBuildingOrientation
        {
            Available = false,
            Value = null,
            Raw = null,
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingToolMatch
{
    public bool Matched;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public string Label;

    public static PlacedBuildingToolMatch None()
    {
        return new PlacedBuildingToolMatch
        {
            Matched = false,
            MatchingToolIndex = null,
            MatchingToolKey = null,
            Label = null
        };
    }
}

internal sealed class ToolbarElementSnapshot
{
    public object Element;
    public int[] Path;
}

internal static class HeartbeatJson
{
    private static readonly string[] UnsupportedFeatures =
    {
        "full_map_export_not_implemented",
        "entity_export_not_implemented",
        "full_entity_export_not_implemented",
        "command_ingestion_not_implemented"
    };

    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface,
        PlacedBuildingsSurface placedBuildings,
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
        json.AppendLine("  \"schema_version\": \"1.0\",");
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
        AppendObservationTrace(json, observationTrace);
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
        json.AppendLine("    }");
        json.Append("  }");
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
