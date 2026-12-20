using System;
using System.IO;
using System.Reflection;
using Core.Logging;
using ShapezShifter.Flow;
using ShapezShifter.Hijack;

namespace mapproj;

public partial class Main : IMod
{
    private const float SnapshotIntervalSeconds = 2.0f;

    private readonly ILogger Logger;
    private readonly string InterfaceRoot;
    private readonly string SnapshotPath;
    private readonly string ActionRoot;
    private readonly string LegacyBridgeRoot;
    private RewirerHandle TickHandle;
    private bool TickHandleRegistered;
    private bool Disposed;
    private float SecondsUntilSnapshot;
    private int ExportTick;

    private Type GameBootstrapperType;
    private FieldInfo GameBootstrapperOrchestratorField;
    private FieldInfo GameOrchestratorGameField;
    private FieldInfo GameOrchestratorCurrentSubOrchestratorField;
    private PropertyInfo GameCurrentStateProperty;
    private FieldInfo GameSessionPlayerInteractionOrchestratorField;
    private FieldInfo PlayerInteractionToolbarField;
    private FieldInfo PlayerInteractionPlacementInitiatorRegistryField;
    private WeakReference<object> LastMapHandle;
    private int GameInstanceEpoch;
    private string CurrentGameInstanceId;
    private string LastRuntimeAccessFailure;
    private StaticTopologyCache CachedTopology;
    private int StaticTopologyRebuildCount;

    public Main(ILogger logger)
    {
        Logger = logger;
        InterfaceRoot = ResolveInterfaceRoot();
        if (InterfaceRoot == null)
        {
            Logger.Error?.Log("map_projector disabled: persistent data path is unavailable");
            return;
        }
        SnapshotPath = Path.Combine(InterfaceRoot, "state.json");
        ActionRoot = Path.Combine(InterfaceRoot, "actions");
        LegacyBridgeRoot = Path.Combine(InterfaceRoot, "command_bridge");
        RegisterTick();
        WriteSnapshot();
        if (TickHandleRegistered)
            Logger.Info?.Log("map_projector ready: compact snapshots and high-level actions enabled");
    }

    public void Dispose()
    {
        if (Disposed) return;
        Disposed = true;
        if (TickHandleRegistered)
        {
            GameRewirers.RemoveRewirer(TickHandle);
            TickHandleRegistered = false;
        }
        Logger.Info?.Log("map_projector disposed");
    }

    private string ResolveInterfaceRoot()
    {
        string root = Environment.GetEnvironmentVariable("SPZ2_PERSISTENT");
        if (string.IsNullOrWhiteSpace(root))
        {
            try { root = UnityEngine.Application.persistentDataPath; }
            catch (Exception) { return null; }
        }
        return Path.Combine(root, "orielle", "shapez2", "map_projector");
    }

    private void RegisterTick()
    {
        try
        {
            TickHandle = this.OnTick(OnTick);
            TickHandleRegistered = true;
        }
        catch (Exception error)
        {
            Logger.Error?.Log("map_projector tick registration failed: " + error.Message);
        }
    }

    private void OnTick(float deltaTime)
    {
        if (Disposed || InterfaceRoot == null) return;
        ProcessNextAction();
        if (deltaTime > 0) SecondsUntilSnapshot -= deltaTime;
        if (SecondsUntilSnapshot > 0) return;
        SecondsUntilSnapshot = SnapshotIntervalSeconds;
        WriteSnapshot();
    }

    private void WriteSnapshot()
    {
        try
        {
            ExportTick++;
            GameSnapshot snapshot = ReadGameSnapshot(ExportTick, DateTime.UtcNow);
            SnapshotJson.AssignRevision(snapshot);
            SnapshotJson.WriteAtomically(SnapshotPath, snapshot);
        }
        catch (Exception error)
        {
            Logger.Error?.Log(
                "map_projector snapshot failed: " + error.GetType().Name + ": " + error.Message);
        }
    }
}
