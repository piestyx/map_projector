using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

    private readonly ILogger Logger;
    private readonly List<string> DiagnosticErrors = new List<string>();
    private readonly List<string> DiagnosticWarnings = new List<string>();
    private readonly string ExportPath;
    private RewirerHandle TickHandle;
    private bool TickHandleRegistered;
    private bool Disposed;
    private bool FirstSuccessfulWriteLogged;
    private DateTime LastFailureLogUtc = DateTime.MinValue;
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
            string exportDirectory = Path.GetDirectoryName(ExportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }

            string json = HeartbeatJson.Serialize(
                exportTick: ExportTick,
                exportedAtUtc: DateTime.UtcNow,
                errors: DiagnosticErrors,
                warnings: DiagnosticWarnings);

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

internal static class HeartbeatJson
{
    private static readonly string[] UnsupportedFeatures =
    {
        "game_state_export_not_implemented",
        "map_export_not_implemented",
        "command_ingestion_not_implemented"
    };

    public static string Serialize(
        int exportTick,
        DateTime exportedAtUtc,
        IReadOnlyList<string> errors,
        IReadOnlyList<string> warnings)
    {
        StringBuilder json = new StringBuilder();
        json.AppendLine("{");
        json.AppendLine("  \"schema_version\": \"0.1\",");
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
        json.AppendLine("  \"game_available\": false,");
        json.AppendLine("  \"save_loaded\": false,");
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
