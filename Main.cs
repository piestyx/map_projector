using System;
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

            string exportDirectory = Path.GetDirectoryName(ExportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }

            string json = HeartbeatJson.Serialize(
                exportTick: ExportTick,
                exportedAtUtc: DateTime.UtcNow,
                runtime: Runtime,
                errors: DiagnosticErrors,
                warnings: BuildHeartbeatWarnings(Runtime));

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

        Type bootstrapperType = ResolveLoadedType("Game.Orchestration.GameBootstrapper", "Game.Orchestration");
        if (bootstrapperType == null)
        {
            return false;
        }

        FieldInfo orchestratorField = bootstrapperType.GetField(
            "GameOrchestrator",
            BindingFlags.NonPublic | BindingFlags.Static);
        if (orchestratorField == null)
        {
            return false;
        }

        object orchestrator = orchestratorField.GetValue(null);
        if (orchestrator == null)
        {
            return false;
        }

        FieldInfo gameField = orchestrator.GetType().GetField(
            "Game",
            BindingFlags.NonPublic | BindingFlags.Instance);
        if (gameField == null)
        {
            return false;
        }

        object game = gameField.GetValue(orchestrator);
        if (game == null)
        {
            return false;
        }

        PropertyInfo currentStateProperty = game.GetType().GetProperty(
            "CurrentState",
            BindingFlags.Public | BindingFlags.Instance);
        if (currentStateProperty == null)
        {
            return false;
        }

        object currentState = currentStateProperty.GetValue(game, null);
        string currentStateName = currentState?.ToString();
        if (string.IsNullOrWhiteSpace(currentStateName))
        {
            return false;
        }

        signal = signalName + "=" + currentStateName;
        return currentStateName == "InGame";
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

    private IReadOnlyList<string> BuildHeartbeatWarnings(RuntimeStatus runtime)
    {
        List<string> warnings = new List<string>(DiagnosticWarnings);
        if (runtime.CurrentMapHandleAvailable && !runtime.GameplaySessionDetected)
        {
            AddDiagnostic(warnings, MapHandleOnlyWarning);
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

internal static class HeartbeatJson
{
    private static readonly string[] UnsupportedFeatures =
    {
        "map_export_not_implemented",
        "command_ingestion_not_implemented"
    };

    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        RuntimeStatus runtime,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        StringBuilder json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"schema_version\": \"0.3\",");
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
        json.AppendLine("  \"diagnostics\": {");
        AppendStringArrayProperty(json, "errors", errors, trailingComma: true);
        AppendStringArrayProperty(json, "warnings", warnings, trailingComma: true);
        AppendStringArrayProperty(json, "unsupported", UnsupportedFeatures, trailingComma: false);
        json.AppendLine("  }");
        json.AppendLine("}");
        return json.ToString();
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
        json.Append("    ");
        AppendJsonString(json, name);
        json.Append(": ");
        AppendJsonBool(json, value);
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
