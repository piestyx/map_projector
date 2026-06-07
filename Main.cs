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
    private Type GameBootstrapperType;
    private FieldInfo GameBootstrapperOrchestratorField;
    private FieldInfo GameOrchestratorGameField;
    private FieldInfo GameOrchestratorCurrentSubOrchestratorField;
    private PropertyInfo GameCurrentStateProperty;
    private FieldInfo GameSessionTutorialField;
    private DateTime LastFailureLogUtc = DateTime.MinValue;
    private RuntimeStatus Runtime = RuntimeStatus.NotChecked();
    private string LastProbeStatus = RuntimeProbeStatus.NotChecked;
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
            Runtime = ProbeRuntimeStatus();
            LogRuntimeStatusTransition(Runtime);
            ReconnaissanceStatus reconnaissance = ProbeReconnaissance(Runtime);
            LogReconnaissanceStatus(reconnaissance);

            string exportDirectory = Path.GetDirectoryName(ExportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }

            string json = HeartbeatJson.Serialize(
                exportTick: ExportTick,
                exportedAtUtc: DateTime.UtcNow,
                runtime: Runtime,
                reconnaissance: reconnaissance,
                errors: DiagnosticErrors,
                warnings: BuildHeartbeatWarnings(Runtime, reconnaissance));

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

    private IReadOnlyList<string> BuildHeartbeatWarnings(
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance)
    {
        List<string> warnings = new List<string>(DiagnosticWarnings);
        if (runtime.CurrentMapHandleAvailable && !runtime.GameplaySessionDetected)
        {
            AddDiagnostic(warnings, MapHandleOnlyWarning);
        }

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

        return warnings;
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

internal static class HeartbeatJson
{
    private static readonly string[] UnsupportedFeatures =
    {
        "full_map_export_not_implemented",
        "entity_export_not_implemented",
        "command_ingestion_not_implemented"
    };

    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        if (reconnaissance == null)
        {
            reconnaissance = ReconnaissanceStatus.NotAttemptedStatus();
        }

        StringBuilder json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"schema_version\": \"0.4\",");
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

    private static void AppendStringArrayProperty(
        StringBuilder json,
        string name,
        IReadOnlyList<string> values,
        bool trailingComma)
    {
        json.Append("    ");
        AppendJsonString(json, name);
        json.Append(": ");
        AppendStringArray(json, values);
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

    private static void AppendStringArray(StringBuilder json, IReadOnlyList<string> values)
    {
        if (values.Count == 0)
        {
            json.Append("[]");
            return;
        }

        json.AppendLine("[");
        for (int i = 0; i < values.Count; i++)
        {
            json.Append("      ");
            AppendJsonString(json, values[i]);
            if (i < values.Count - 1)
            {
                json.Append(",");
            }

            json.AppendLine();
        }

        json.Append("    ]");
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
