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

        TryHandlePlacementCallPathTrigger();
        TryProcessNativePlacementCommand();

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
            CoordinateModelStatus coordinateModel = ProbeCoordinateModel(placedBuildings, spatialSubstrate);
            ObservationTraceStatus observationTrace = ProbeObservationTrace(Runtime, reconnaissance, learningSurface);

            string exportDirectory = Path.GetDirectoryName(ExportPath);
            if (!string.IsNullOrWhiteSpace(exportDirectory))
            {
                Directory.CreateDirectory(exportDirectory);
            }

            ApplySpatialSubstrateExportMetadata(
                spatialSubstrate,
                exportTick: ExportTick,
                exportedAtUtc: exportedAtUtc,
                available: false);
            TryWriteSpatialSubstrateExport(
                exportTick: ExportTick,
                exportedAtUtc: exportedAtUtc,
                spatialSubstrate: spatialSubstrate);

            string json = HeartbeatJson.Serialize(
                exportTick: ExportTick,
                exportedAtUtc: exportedAtUtc,
                runtime: Runtime,
                lastOrielleCommand: ReadLatestOrielleCommandStatus(),
                reconnaissance: reconnaissance,
                learningSurface: learningSurface,
                placedBuildings: placedBuildings,
                spatialSubstrate: spatialSubstrate,
                coordinateModel: coordinateModel,
                observationTrace: observationTrace,
                errors: DiagnosticErrors,
                warnings: BuildHeartbeatWarnings(
                    Runtime,
                    reconnaissance,
                    learningSurface,
                    spatialSubstrate,
                    coordinateModel,
                    observationTrace));

            WriteTextFileAtomically(ExportPath, json);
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

    private void TryWriteSpatialSubstrateExport(
        int exportTick,
        DateTime exportedAtUtc,
        SpatialSubstrateStatus spatialSubstrate)
    {
        if (SpatialSubstrateExportPath == null)
        {
            AddDiagnosticWarning(SpatialSubstrateExportFailedWarning);
            AddDiagnosticWarning(SpatialSubstrateExternalFileUnavailableWarning);
            ApplySpatialSubstrateExportMetadata(spatialSubstrate, exportTick, exportedAtUtc, available: false);
            return;
        }

        try
        {
            string json = SpatialSubstrateJson.Serialize(
                exportTick: exportTick,
                exportedAtUtc: exportedAtUtc,
                spatialSubstrate: spatialSubstrate,
                errors: DiagnosticErrors,
                warnings: BuildSpatialSubstrateWarnings(spatialSubstrate));
            WriteTextFileAtomically(SpatialSubstrateExportPath, json);
            ApplySpatialSubstrateExportMetadata(spatialSubstrate, exportTick, exportedAtUtc, available: true);
        }
        catch (Exception ex)
        {
            AddDiagnosticWarning(SpatialSubstrateExportFailedWarning);
            AddDiagnosticWarning(SpatialSubstrateExternalFileUnavailableWarning);
            AddDiagnosticError($"spatial_substrate_export_failed:{ex.GetType().Name}:{ex.Message}");
            ApplySpatialSubstrateExportMetadata(spatialSubstrate, exportTick, exportedAtUtc, available: false);
            Logger.Error?.Log($"map_projector spatial substrate export failed: {ex}");
        }
    }

    private void ApplySpatialSubstrateExportMetadata(
        SpatialSubstrateStatus spatialSubstrate,
        int exportTick,
        DateTime exportedAtUtc,
        bool available)
    {
        if (spatialSubstrate == null)
        {
            return;
        }

        if (spatialSubstrate.ExternalFile == null)
        {
            spatialSubstrate.ExternalFile = SpatialSubstrateExternalFileReference.CreateUnavailable();
        }

        spatialSubstrate.ExternalFile.Available = available;
        spatialSubstrate.ExternalFile.Path = "spatial_substrate.json";
        spatialSubstrate.ExternalFile.SchemaVersion = "spatial_substrate.0.1";
        spatialSubstrate.ExternalFile.ExportTick = exportTick;
        spatialSubstrate.ExternalFile.ExportedAtUtc =
            exportedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
    }

    private static void WriteTextFileAtomically(string path, string contents)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = path + ".tmp";
        File.WriteAllText(tempPath, contents, Encoding.UTF8);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        File.Move(tempPath, path);
    }
}
