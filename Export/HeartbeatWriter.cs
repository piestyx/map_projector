using System;
using System.IO;
using System.Text;
using ShapezShifter.Flow;
using ShapezShifter.Kit;

namespace mapproj;

public partial class Main
{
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

    private static string ResolveSiblingExportPath(string existingPath, string fileName)
    {
        if (string.IsNullOrWhiteSpace(existingPath) || string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        string directory = Path.GetDirectoryName(existingPath);
        return string.IsNullOrWhiteSpace(directory)
            ? null
            : Path.Combine(directory, fileName);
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
            SpatialSubstrateStatus spatialSubstrate = ProbeSpatialSubstrate(Runtime);
            LogSpatialSubstrateStatus(spatialSubstrate);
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
                spatialSubstrate: spatialSubstrate,
                observationTrace: observationTrace,
                errors: DiagnosticErrors,
                warnings: BuildHeartbeatWarnings(
                    Runtime,
                    reconnaissance,
                    learningSurface,
                    spatialSubstrate,
                    observationTrace));

            File.WriteAllText(ExportPath, json, Encoding.UTF8);
            TryAppendMeaningfulObservationEvent(
                exportedAtUtc: exportedAtUtc,
                observationTrace: observationTrace,
                learningSurface: learningSurface,
                placedBuildings: placedBuildings);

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
}
