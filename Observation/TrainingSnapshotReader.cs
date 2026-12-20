using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Game.Core.Map.Simulation;
using Game.Core.Coordinates;

namespace mapproj;

public partial class Main
{
    private bool TrainingFootprintAllowed(IBuildingDefinition definition, GlobalTileTransform transform)
    {
        string path = Path.Combine(InterfaceRoot, "training.json");
        if (!File.Exists(path)) return true;
        TrainingRegion region = TrainingBoundary.ReadConfig(path).Region;
        List<Coordinate> local = ReadMachineFootprint(definition);
        if (local.Count == 0) return false;
        foreach (Coordinate tile in local)
        {
            GlobalTileCoordinate global = new TileVector(tile.X, tile.Y, checked((short)tile.Z)).ToGlobal(transform);
            if (!region.Contains(Coordinate.At(global.x, global.y, global.z))) return false;
        }
        return true;
    }

    private GameSnapshot ReadTrainingSnapshot(GameSnapshot snapshot, IMapModel map, string configPath)
    {
        // Invalid configuration produces an unavailable snapshot, never the legacy projection.
        snapshot.SchemaVersion = "orielle.shapez2.snapshot.2";
        try
        {
            TrainingConfig config = TrainingBoundary.ReadConfig(configPath);
            snapshot.TrainingConfigId = config.Digest;
            object session = TryGetCurrentSubOrchestrator();
            object save = TryGetFieldValueRecursive(session, "Savegame");
            snapshot.SaveId = TryGetPropertyValue(save, "InternalUuid") as string;
            snapshot.SimulationSeconds = ReadSimulationSeconds(session);
            if (snapshot.SaveId != config.SaveId || snapshot.SimulationSeconds == null)
                throw new InvalidOperationException("training save or simulation clock unavailable");
            string bindingPath = Path.Combine(InterfaceRoot, "episode.json");
            if (File.Exists(bindingPath))
            {
                EpisodeBinding binding = TrainingBoundary.Read<EpisodeBinding>(bindingPath);
                if (binding.GameInstanceId == snapshot.GameInstanceId &&
                    binding.SaveId == snapshot.SaveId && binding.TrainingConfigId == config.Digest)
                    snapshot.EpisodeId = binding.EpisodeId;
            }
            snapshot.Objectives = ReadObjectives();
            ObjectiveSnapshot active = snapshot.Objectives.Find(item =>
                item.Identifier == config.ObjectiveIdentifier);
            if (active != null && (active.TargetShape != config.TargetShape || active.Required != config.Required))
                throw new InvalidOperationException("native objective differs from declared task");
            int? count = ReadStoredShapeCount(config.TargetShape);
            snapshot.Objective = new ObjectiveSnapshot {
                Identifier = config.ObjectiveIdentifier, TargetShape = config.TargetShape,
                Required = config.Required, Current = count, Destination = "Vortex",
                // Evidence is the native stored count meeting the verified native quota.
                Completed = count.HasValue ? count.Value >= config.Required : (bool?)null
            };
            HashSet<string> islands = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, TileBounds> bounds = new Dictionary<string, TileBounds>(StringComparer.Ordinal);
            foreach (IslandModel island in map.Islands)
            {
                var native = island.Bounds.ToTileBounds();
                if (native.Max.x < config.Region.MinX || native.Min.x > config.Region.MaxX ||
                    native.Max.y < config.Region.MinY || native.Min.y > config.Region.MaxY) continue;
                string id = StableIslandId(island);
                islands.Add(id);
                TileBounds b = new TileBounds(Coordinate.At(config.Region.MinX, config.Region.MinY, 0));
                b.Include(Coordinate.At(config.Region.MaxX, config.Region.MaxY, 0));
                bounds[FloorBoundsKey(id, 0)] = b;
            }
            HashSet<string> resourceIslands = new HashSet<string>(StringComparer.Ordinal);
            List<ResourceTile> resources = ReadResourceTiles(map, null, resourceIslands);
            HashSet<string> positions = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, string> shapes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (ResourceTile tile in resources)
                if (config.Region.Contains(tile.Coordinate)) {
                    positions.Add(tile.Coordinate.Key); shapes[tile.Coordinate.Key] = tile.Shape;
                }
            if (!TryGetIntProperty(map, "MaxBuildingLayer", out int maxLayer))
                throw new InvalidOperationException("native layer limit unavailable");
            Dictionary<string, TileSnapshot> tiles = ReadStaticTiles(map, maxLayer, islands, bounds, positions, shapes);
            List<TileSnapshot> ordered = new List<TileSnapshot>(tiles.Values);
            ordered.Sort(CompareTiles);
            snapshot.Tiles = OverlayDynamicTileFacts(ordered, ReadOccupancy(map, islands));
            snapshot.VortexInputs = ReadVortexInputs(map, out _);
            snapshot.VortexInputs.RemoveAll(item => !config.Region.Contains(item.Coordinate));
            List<NativeNotch> notches = ReadNativeNotches(map, islands);
            snapshot.IslandTransitions = ReadTransitions(tiles, ReadNativeNotchTransitions(notches));
            snapshot.IslandTransitions.RemoveAll(item => !config.Region.Contains(item.Start) ||
                !config.Region.Contains(item.End));
            ReadBuildings(map, islands, snapshot.PlacedBuildings, snapshot.BeltPaths);
            snapshot.PlacedBuildings.RemoveAll(item => !config.Region.Contains(item.Coordinate));
            snapshot.BeltPaths.RemoveAll(item => !config.Region.Contains(item.Coordinate));
            int worldCount = 0, factoryCount = 0;
            foreach (BuildingModel building in map.Buildings)
            {
                worldCount++;
                // Only native Vortex receiving ports are exempt from an empty starting factory.
                bool hubPort = (building.Island.DefinitionId.ToString()?.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0 &&
                    (building.Definition?.Id.Name?.IndexOf("BeltPortSender", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0;
                if (!hubPort) factoryCount++;
            }
            snapshot.WorldBuildingCount = worldCount;
            snapshot.WorldFactoryBuildingCount = factoryCount;
            snapshot.AvailableActions = ReadAvailableActions(map, ReadRelevantMachines());
            snapshot.AvailableActions.RemoveAll(item => item != "place_mini_miner" &&
                item != "place_conveyor_route" && item != "delete_building");
        }
        catch (Exception error)
        {
            snapshot.GameAvailable = false;
            Logger.Warning?.Log("map_projector training snapshot unavailable: " + error.Message);
        }
        return snapshot;
    }

    private int? ReadStoredShapeCount(string shape)
    {
        object research = TryGetResearchManager();
        object ids = TryGetFieldValueRecursive(research, "ShapeIdManager") ?? TryGetPropertyValue(research, "ShapeIdManager");
        object storage = TryGetFieldValueRecursive(research, "ShapeStorage") ?? TryGetPropertyValue(research, "ShapeStorage");
        MethodInfo resolve = ids?.GetType().GetMethod("Resolve", new[] { typeof(string) });
        object id = resolve?.Invoke(ids, new object[] { shape });
        object amount = id == null ? null : FindSingleArgumentMethod(storage, "GetAmount", id.GetType())?.Invoke(storage, new[] { id });
        return ObjectiveSnapshot.ReadCount(amount);
    }

    private static double? ReadSimulationSeconds(object session)
    {
        object simulator = TryGetFieldValueRecursive(session, "Simulator");
        object ticks = TryGetPropertyValue(simulator, "SimulationTime");
        object value = TryGetFieldValueRecursive(ticks, "Value");
        object rate = ticks?.GetType().GetField("TicksPerSecond", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        if (value == null || rate == null) return null;
        double seconds = Convert.ToDouble(value) / Convert.ToDouble(rate);
        return double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0 ? (double?)null : seconds;
    }
}
