using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using ShapezShifter.Kit;

namespace mapproj;

public partial class Main
{
    private const int MaximumSnapshotTiles = 4096;
    // Shapez 2's PathAtNotchesUpgradeToPortsProcessor checks the paired notch
    // exactly five tiles along the notch direction.
    private const int NativeNotchConnectionSpan = 5;

    private GameSnapshot ReadGameSnapshot(int exportTick, DateTime exportedAt)
    {
        RuntimeState runtime = ReadRuntimeState();
        GameSnapshot snapshot = new GameSnapshot
        {
            ExportTick = exportTick,
            ExportedAt = exportedAt.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
            GameAvailable = runtime.GameAvailable,
            GameInstanceId = runtime.GameInstanceId
        };
        if (!runtime.GameAvailable || !(TryGetCurrentMapHandle() is IMapModel map))
            return snapshot;

        object liveSession = TryGetCurrentSubOrchestrator();
        snapshot.SaveId = TryGetPropertyValue(TryGetFieldValueRecursive(liveSession, "Savegame"), "InternalUuid") as string;
        snapshot.SimulationSeconds = ReadSimulationSeconds(liveSession);
        string trainingPath = Path.Combine(InterfaceRoot, "training.json");
        if (File.Exists(trainingPath)) return ReadTrainingSnapshot(snapshot, map, trainingPath);
        snapshot.Objectives = ReadObjectives();
        if (snapshot.Objectives.Count == 0)
        {
            Logger.Warning?.Log(
                "map_projector snapshot unavailable: active delivery objective could not be read");
            return UnavailableSnapshot(snapshot);
        }
        // The legacy singular field is factual only when exactly one objective is active.
        // Python receives the complete list and owns any choice between simultaneous lines.
        snapshot.Objective = snapshot.Objectives.Count == 1 ? snapshot.Objectives[0] : null;
        if (!TryGetIntProperty(map, "MaxBuildingLayer", out int maxBuildingLayer))
        {
            Logger.Warning?.Log(
                "map_projector snapshot unavailable: map building-layer limit could not be read");
            return UnavailableSnapshot(snapshot);
        }
        snapshot.RelevantMachines = ReadRelevantMachines();
        // Reuse the instance scan for the export bounds and the dynamic connector facts.
        var placedMachines = new List<(string Kind, BuildingModel Building)>();
        foreach (BuildingModel building in map.Buildings)
        {
            string kind = RelevantMachineKind(building.Definition?.Id.Name);
            if (kind != null) placedMachines.Add((kind, building));
        }
        string topologyKey = StaticTopologyKey(
            runtime.GameInstanceId,
            snapshot.Objectives,
            maxBuildingLayer,
            map,
            snapshot.RelevantMachines,
            placedMachines);
        if (CachedTopology == null || CachedTopology.Key != topologyKey)
        {
            CachedTopology = BuildStaticTopology(
                topologyKey,
                map,
                snapshot.Objectives,
                maxBuildingLayer);
            StaticTopologyRebuildCount++;
            Logger.Info?.Log(
                "map_projector static topology rebuilt #" + StaticTopologyRebuildCount +
                ": " + CachedTopology.Tiles.Count + " tiles");
        }
        snapshot.VortexInputs = CachedTopology.VortexInputs;
        snapshot.IslandTransitions = CachedTopology.Transitions;
        Dictionary<string, BuildingModel> occupants = ReadOccupancy(
            map, CachedTopology.RelevantIslands);
        snapshot.Tiles = OverlayDynamicTileFacts(CachedTopology.Tiles, occupants);
        ReadBuildings(
            map,
            CachedTopology.RelevantIslands,
            snapshot.PlacedBuildings,
            snapshot.BeltPaths);
        PopulateMachineInstances(snapshot.RelevantMachines, placedMachines, occupants);
        snapshot.AvailableActions = ReadAvailableActions(map, snapshot.RelevantMachines);
        if (snapshot.Tiles.Count == 0 || snapshot.VortexInputs.Count == 0)
        {
            Logger.Warning?.Log(
                "map_projector snapshot unavailable: objective region has " +
                snapshot.Tiles.Count + " tiles and " + snapshot.VortexInputs.Count +
                " Vortex inputs");
            return UnavailableSnapshot(snapshot);
        }
        return snapshot;
    }

    private static GameSnapshot UnavailableSnapshot(GameSnapshot source) =>
        new GameSnapshot
        {
            ExportTick = source.ExportTick,
            ExportedAt = source.ExportedAt,
            GameAvailable = false
        };

    private StaticTopologyCache BuildStaticTopology(
        string key,
        IMapModel map,
        IReadOnlyList<ObjectiveSnapshot> objectives,
        int maxBuildingLayer)
    {
        List<VortexInputSnapshot> vortexInputs = ReadVortexInputs(
            map, out HashSet<string> vortexIslandIds);
        List<ResourceTile> resourceTiles = new List<ResourceTile>();
        HashSet<string> resourceIslandIds = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> sourceShapes = new HashSet<string>(StringComparer.Ordinal);
        for (int objectiveIndex = 0; objectiveIndex < objectives.Count; objectiveIndex++)
        {
            string[] layers = ObjectiveLayerShapes(objectives[objectiveIndex].TargetShape);
            for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
                sourceShapes.Add(layers[layerIndex]);
        }
        foreach (string sourceShape in sourceShapes)
            resourceTiles.AddRange(ReadResourceTiles(
                map, sourceShape, resourceIslandIds));
        HashSet<string> resourceCoordinates = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, string> resourceShapes = new Dictionary<string, string>(
            StringComparer.Ordinal);
        for (int index = 0; index < resourceTiles.Count; index++)
        {
            resourceCoordinates.Add(resourceTiles[index].Coordinate.Key);
            resourceShapes[resourceTiles[index].Coordinate.Key] = resourceTiles[index].Shape;
        }
        HashSet<string> relevantIslands = SelectRelevantIslands(
            map,
            resourceCoordinates,
            resourceIslandIds,
            vortexIslandIds);
        List<NativeNotch> nativeNotches = ReadNativeNotches(map, relevantIslands);
        List<IslandTransitionSnapshot> nativeTransitions = ReadNativeNotchTransitions(
            nativeNotches);
        Dictionary<string, TileBounds> exportBounds = BuildExportBounds(
            map,
            resourceTiles,
            vortexInputs,
            nativeTransitions,
            relevantIslands,
            vortexIslandIds);
        Dictionary<string, TileSnapshot> tiles = ReadStaticTiles(
            map,
            maxBuildingLayer,
            relevantIslands,
            exportBounds,
            resourceCoordinates,
            resourceShapes);
        List<TileSnapshot> orderedTiles = new List<TileSnapshot>(tiles.Values);
        orderedTiles.Sort(CompareTiles);
        return new StaticTopologyCache
        {
            Key = key,
            RelevantIslands = relevantIslands,
            Tiles = orderedTiles,
            Transitions = ReadTransitions(tiles, nativeTransitions),
            VortexInputs = vortexInputs
        };
    }

    private static string StaticTopologyKey(
        string gameInstanceId,
        IReadOnlyList<ObjectiveSnapshot> objectives,
        int maxBuildingLayer,
        IMapModel map,
        IReadOnlyList<MachineSnapshot> machines,
        IReadOnlyList<(string Kind, BuildingModel Building)> placedMachines)
    {
        StringBuilder result = new StringBuilder();
        result.Append(gameInstanceId).Append('|').Append(maxBuildingLayer);
        result.Append("|vortex:").Append(GameHelper.Core?.HubObserver?.HubSlots?.InputSlots?.Count);
        for (int index = 0; index < objectives.Count; index++)
            result.Append("|objective:").Append(objectives[index].Identifier).Append(':')
                .Append(objectives[index].TargetShape);
        List<string> islands = new List<string>();
        foreach (IslandModel island in map.Islands) islands.Add(StableIslandId(island));
        islands.Sort(StringComparer.Ordinal);
        for (int index = 0; index < islands.Count; index++)
            result.Append("|island:").Append(islands[index]);
        for (int index = 0; index < machines.Count; index++)
            result.Append("|machine:").Append(machines[index].Kind).Append(':')
                .Append(machines[index].Available).Append(':').Append(machines[index].Definition);
        List<string> placements = new List<string>();
        foreach (var (kind, building) in placedMachines)
        {
            GlobalTileTransform transform = building.Transform;
            GlobalTileCoordinate position = transform.Position;
            string key = ObjectiveRegionPolicy.MachinePlacementKey(
                kind, building.Definition.Id.Name, StableIslandId(building.Island),
                position.x, position.y, position.z, transform.Rotation.ToString());
            if (key != null) placements.Add(key);
        }
        placements.Sort(StringComparer.Ordinal);
        foreach (string placement in placements) result.Append("|placed:").Append(placement);
        return result.ToString();
    }

    private static Dictionary<string, TileSnapshot> ReadStaticTiles(
        IMapModel map,
        int maxBuildingLayer,
        ISet<string> relevantIslands,
        IReadOnlyDictionary<string, TileBounds> exportBounds,
        ISet<string> resourceCoordinates,
        IReadOnlyDictionary<string, string> resourceShapes)
    {
        Dictionary<string, TileSnapshot> result = new Dictionary<string, TileSnapshot>(
            StringComparer.Ordinal);
        foreach (IslandModel island in map.Islands)
        {
            string islandId = StableIslandId(island);
            if (!relevantIslands.Contains(islandId)) continue;
            IslandLayoutQuery query = new IslandLayoutQuery(island.ToDescriptor(), maxBuildingLayer);
            GlobalTileBounds islandBounds = island.Bounds.ToTileBounds();
            for (int z = islandBounds.Min.z; z <= islandBounds.Max.z; z++)
            {
                if (!exportBounds.TryGetValue(FloorBoundsKey(islandId, z), out TileBounds export))
                    continue;
                for (int y = Math.Max(islandBounds.Min.y, export.MinY);
                     y <= Math.Min(islandBounds.Max.y, export.MaxY);
                     y++)
                for (int x = Math.Max(islandBounds.Min.x, export.MinX);
                     x <= Math.Min(islandBounds.Max.x, export.MaxX);
                     x++)
                {
                    GlobalTileCoordinate native = new GlobalTileCoordinate(x, y, checked((short)z));
                    string coordinateKey = CoordinateKey(x, y, z);
                    bool buildable = query.IsValidAndFilledTile_G(native);
                    bool resource = resourceCoordinates.Contains(coordinateKey);
                    string notch = z == 0 ? query.GetNotchFlag_G(native)?.ToString() : null;
                    if (!buildable && !resource && notch == null) continue;
                    result[coordinateKey] = new TileSnapshot
                    {
                        Coordinate = Coordinate.At(x, y, z),
                        IslandId = islandId,
                        Buildable = buildable,
                        ResourceShape = resource &&
                            resourceShapes.TryGetValue(coordinateKey, out string shape)
                                ? shape
                                : null,
                        ExtractorPlaceable = resource,
                        ConveyorPlaceable = buildable,
                        Notch = notch
                    };
                    if (result.Count > MaximumSnapshotTiles)
                        throw new InvalidOperationException("objective topology exceeds tile limit");
                }
            }
        }
        return result;
    }

    private static List<TileSnapshot> OverlayDynamicTileFacts(
        IReadOnlyList<TileSnapshot> staticTiles,
        IReadOnlyDictionary<string, BuildingModel> occupants)
    {
        List<TileSnapshot> result = new List<TileSnapshot>(staticTiles.Count);
        for (int index = 0; index < staticTiles.Count; index++)
        {
            TileSnapshot source = staticTiles[index];
            bool occupied = occupants.TryGetValue(source.Coordinate.Key, out BuildingModel building);
            string definition = occupied ? building.Definition?.Id.Name : null;
            string kind = ClassifyBuilding(definition);
            result.Add(new TileSnapshot
            {
                Coordinate = source.Coordinate,
                IslandId = source.IslandId,
                Buildable = source.Buildable,
                ResourceShape = source.ResourceShape,
                BuildingKind = occupied ? kind : null,
                BuildingDefinition = definition,
                BuildingOrientation = occupied ? building.Transform.Rotation.ToString() : null,
                BeltDirection = kind == "conveyor"
                    ? ReadSingleOutputDirection(building.Definition, building.Transform)?.ToString()
                    : null,
                ExtractorPlaceable = TileSnapshot.IsExtractorPlaceable(
                    source.ResourceShape, occupied),
                ConveyorPlaceable = source.Buildable && !occupied,
                Notch = source.Notch
            });
        }
        return result;
    }

    private List<ObjectiveSnapshot> ReadObjectives()
    {
        List<ObjectiveSnapshot> result = new List<ObjectiveSnapshot>();
        object research = TryGetResearchManager();
        object levelManager = TryGetFieldValueRecursive(research, "LevelManager") ??
                              TryGetPropertyValue(research, "LevelManager");
        object currentLevel = TryGetFieldValueRecursive(levelManager, "CurrentLevel") ??
                              TryGetPropertyValue(levelManager, "CurrentLevel");
        if (currentLevel == null ||
            !((TryGetFieldValueRecursive(currentLevel, "Lines") ??
               TryGetPropertyValue(currentLevel, "Lines")) is IEnumerable lines))
        {
            Logger.Warning?.Log(
                "map_projector objective read failed: current milestone or lines unavailable");
            return result;
        }
        MethodInfo indicesMethod = levelManager.GetType().GetMethod(
            "ComputeLevelLineCostIndices",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (!(indicesMethod?.Invoke(levelManager, new[] { currentLevel }) is IEnumerable active))
        {
            Logger.Warning?.Log(
                "map_projector objective read failed: active cost indices unavailable");
            return result;
        }
        List<object> levelLines = new List<object>();
        foreach (object line in lines) levelLines.Add(line);
        List<int> indices = new List<int>();
        foreach (object index in active) indices.Add(Convert.ToInt32(index));
        if (levelLines.Count != indices.Count)
        {
            Logger.Warning?.Log(
                "map_projector objective read failed: milestone lines=" + levelLines.Count +
                ", active cost indices=" + indices.Count);
            return result;
        }
        string levelId = (TryGetFieldValueRecursive(currentLevel, "Id") ??
                          TryGetPropertyValue(currentLevel, "Id"))?.ToString() ??
                         "shape-delivery";
        object shapeIdManager = TryGetFieldValueRecursive(research, "ShapeIdManager") ??
                                TryGetPropertyValue(research, "ShapeIdManager");
        object shapeStorage = TryGetFieldValueRecursive(research, "ShapeStorage") ??
                              TryGetPropertyValue(research, "ShapeStorage");
        for (int index = 0; index < levelLines.Count; index++)
        {
            int costIndex = indices[index];
            object costsValue = TryGetFieldValueRecursive(levelLines[index], "Costs") ??
                                TryGetPropertyValue(levelLines[index], "Costs");
            if (costIndex < 0 || !(costsValue is IList costs) || costIndex >= costs.Count)
                continue;
            object candidate = costs[costIndex];
            if (candidate?.GetType().Name != "ResearchCostShapes") continue;
            string shape = (TryGetFieldValueRecursive(candidate, "ShapeHash") ??
                            TryGetPropertyValue(candidate, "ShapeHash")) as string;
            if (string.IsNullOrWhiteSpace(shape) ||
                !(ObjectiveSnapshot.ReadCount(TryGetFieldValueRecursive(candidate, "Amount") ??
                                              TryGetPropertyValue(candidate, "Amount")) is int required))
            {
                Logger.Warning?.Log(
                    "map_projector objective read skipped an unreadable active shape cost");
                continue;
            }
            MethodInfo resolve = shapeIdManager?.GetType().GetMethod(
                "Resolve", new[] { typeof(string) });
            object shapeId = resolve?.Invoke(shapeIdManager, new object[] { shape });
            MethodInfo amountMethod = FindSingleArgumentMethod(
                shapeStorage, "GetAmount", shapeId?.GetType());
            object amount = shapeId == null
                ? null
                : amountMethod?.Invoke(shapeStorage, new[] { shapeId });
            // Native shape costs have no identifier of their own. Bind each factual cost to
            // its milestone and stable native line index without choosing between lines.
            result.Add(new ObjectiveSnapshot
            {
                Identifier = levelId + ":line:" + index + ":cost:" + costIndex,
                TargetShape = shape,
                Current = ObjectiveSnapshot.ReadCount(amount),
                Required = required,
                Destination = "Vortex"
            });
        }
        return result;
    }

    private static string[] ObjectiveLayerShapes(string targetShape)
    {
        if (string.IsNullOrWhiteSpace(targetShape)) return Array.Empty<string>();
        string[] layers = targetShape.Split(':');
        List<string> result = new List<string>();
        for (int index = 0; index < layers.Length; index++)
            if (!string.IsNullOrWhiteSpace(layers[index]) && !result.Contains(layers[index]))
                result.Add(layers[index]);
        return result.ToArray();
    }

    private List<ResourceTile> ReadResourceTiles(
        IMapModel map,
        string shape,
        ISet<string> resourceIslandIds)
    {
        List<ResourceTile> result = new List<ResourceTile>();
        HashSet<string> observed = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, string> resources = ReadShapeResources();
        foreach (IslandModel island in map.Islands)
        {
            if (!island.Definition.CustomData.TryGet<IExtractionIslandConfiguration>(
                    out IExtractionIslandConfiguration extraction)) continue;
            GlobalChunkCoordinate resourceChunk = extraction.ExtractionChunk.ToGlobal(island.Transform);
            string resourceKey = resourceChunk.x + "," + resourceChunk.y + "," + resourceChunk.z;
            if (!resources.TryGetValue(resourceKey, out string resourceShape) ||
                (shape != null && resourceShape != shape)) continue;
            resourceIslandIds.Add(StableIslandId(island));
            GlobalChunkTransform transform = new GlobalChunkTransform(resourceChunk, island.Rotation);
            IReadOnlyList<IPatchPattern> patterns = extraction.ExtractionPatchPatterns;
            for (int patternIndex = 0; patternIndex < patterns.Count; patternIndex++)
            for (int tileIndex = 0; tileIndex < patterns[patternIndex].AllPatchTiles_L.Count; tileIndex++)
            {
                GlobalTileCoordinate tile = patterns[patternIndex].AllPatchTiles_L[tileIndex]
                    .ToGlobal(transform);
                Coordinate coordinate = Coordinate.At(tile.x, tile.y, tile.z);
                if (observed.Add(coordinate.Key))
                    result.Add(new ResourceTile { Coordinate = coordinate, Shape = resourceShape });
            }
        }
        result.Sort((left, right) => CompareCoordinates(left.Coordinate, right.Coordinate));
        return result;
    }

    private Dictionary<string, string> ReadShapeResources()
    {
        Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
        object session = TryGetCurrentSubOrchestrator();
        object resourcesMap = TryGetFieldValueRecursive(session, "ResourcesMap") ??
                              TryGetPropertyValue(session, "ResourcesMap");
        if (!(TryGetPropertyValue(resourcesMap, "SuperChunks") is IEnumerable chunks))
            return result;
        foreach (object superChunk in chunks)
        {
            if (!(TryGetFieldValueRecursive(superChunk, "AllResources") is IEnumerable sources))
                continue;
            foreach (object source in sources)
            {
                if (source?.GetType().Name != "ShapeMapResourceSource" ||
                    !(TryGetPropertyValue(source, "DefinitionAtChunks_G") is IEnumerable entries))
                    continue;
                foreach (object entry in entries)
                {
                    object definition = TryGetFieldValueRecursive(entry, "Item1") ??
                                        TryGetPropertyValue(entry, "Item1");
                    string hash = TryGetFieldValueRecursive(definition, "Hash") as string ??
                                  TryGetPropertyValue(definition, "Hash") as string;
                    if (string.IsNullOrWhiteSpace(hash)) continue;
                    object coordinate = TryGetFieldValueRecursive(entry, "Item2") ??
                                        TryGetPropertyValue(entry, "Item2");
                    if (!TryReadCoordinateComponent(coordinate, "x", "X", out int x) ||
                        !TryReadCoordinateComponent(coordinate, "y", "Y", out int y)) continue;
                    TryReadCoordinateComponent(coordinate, "z", "Z", out int z);
                    result[x + "," + y + "," + z] = hash;
                }
            }
        }
        return result;
    }

    private List<VortexInputSnapshot> ReadVortexInputs(
        IMapModel map,
        out HashSet<string> vortexIslandIds)
    {
        List<VortexInputSnapshot> result = new List<VortexInputSnapshot>();
        vortexIslandIds = new HashSet<string>(StringComparer.Ordinal);
        // A fresh factory has Vortex slots before the first belt port is built.
        // Use the same sender definition as the native placement tool.
        var core = GameHelper.Core;
        var observer = core?.HubObserver;
        var hub = observer?.HubIsland;
        var slots = observer?.HubSlots?.InputSlots;
        var senderDefinition = core?.Mode?.Buildings?.BeltPortSender;
        if (hub == null || slots == null || senderDefinition == null) return result;
        vortexIslandIds.Add(StableIslandId(hub.Value));

        IBuildingConnectorData connectorData =
            senderDefinition.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemInput> inputs =
            connectorData?.BuildingConnectorsOfType<BuildingItemInput>();
        if (inputs == null) return result;
        foreach (GlobalTileTransform slot in slots)
        {
            for (int inputIndex = 0; inputIndex < inputs.Count; inputIndex++)
            {
                GlobalTilePivot connector = inputs[inputIndex].Pivot(slot);
                GlobalTilePivot routeApproach =
                    BuildingConnectorExtensions.CounterpartConnector(connector);
                AddVortexInput(
                    result,
                    senderDefinition.Id.Name,
                    connector.Position,
                    routeApproach.Direction.ToString());
            }
        }
        result.Sort((left, right) => string.CompareOrdinal(left.Identifier, right.Identifier));
        return result;
    }

    private static void AddVortexInput(
        ICollection<VortexInputSnapshot> result,
        string definition,
        GlobalTileCoordinate coordinate,
        string approachDirection)
    {
        string identifier = "vortex:" + definition + ":" +
                            coordinate.x + ":" + coordinate.y + ":" + coordinate.z;
        foreach (VortexInputSnapshot existing in result)
            if (existing.Identifier == identifier) return;
        result.Add(new VortexInputSnapshot
        {
            Identifier = identifier,
            // The native path must include the Vortex notch itself. The counterpart is the
            // final ordinary belt tile, not the drag endpoint that completes the connection.
            Coordinate = Coordinate.At(coordinate.x, coordinate.y, coordinate.z),
            InputDirection = approachDirection
        });
    }

    private static Dictionary<string, BuildingModel> ReadOccupancy(
        IMapModel map,
        ISet<string> relevantIslands)
    {
        Dictionary<string, BuildingModel> occupants = new Dictionary<string, BuildingModel>(
            StringComparer.Ordinal);
        foreach (BuildingModel building in map.Buildings)
        {
            if (!relevantIslands.Contains(StableIslandId(building.Island))) continue;
            foreach (GlobalTileCoordinate tile in building.Tiles_G)
            {
                string key = CoordinateKey(tile.x, tile.y, tile.z);
                if (!occupants.TryGetValue(key, out BuildingModel existing) ||
                    CompareOccupants(building, existing) < 0) occupants[key] = building;
            }
        }
        return occupants;
    }

    private static int CompareOccupants(BuildingModel left, BuildingModel right)
    {
        int result = BuildingKindRank(ClassifyBuilding(left.Definition?.Id.Name)).CompareTo(
            BuildingKindRank(ClassifyBuilding(right.Definition?.Id.Name)));
        if (result != 0) return result;
        result = string.CompareOrdinal(left.Definition?.Id.Name, right.Definition?.Id.Name);
        if (result != 0) return result;
        GlobalTileCoordinate leftPosition = left.Transform.Position;
        GlobalTileCoordinate rightPosition = right.Transform.Position;
        result = leftPosition.z.CompareTo(rightPosition.z);
        if (result != 0) return result;
        result = leftPosition.y.CompareTo(rightPosition.y);
        return result != 0 ? result : leftPosition.x.CompareTo(rightPosition.x);
    }

    private static int BuildingKindRank(string kind) =>
        kind == "mini_miner" ? 0 : kind == "conveyor" ? 1 : 2;

    private static void ReadBuildings(
        IMapModel map,
        ISet<string> relevantIslands,
        List<BuildingSnapshot> buildings,
        List<BeltSnapshot> belts)
    {
        foreach (BuildingModel building in map.Buildings)
        {
            if (!relevantIslands.Contains(StableIslandId(building.Island))) continue;
            List<Coordinate> occupied = new List<Coordinate>();
            foreach (GlobalTileCoordinate tile in building.Tiles_G)
                occupied.Add(Coordinate.At(tile.x, tile.y, tile.z));
            occupied.Sort(CompareCoordinates);
            string definition = building.Definition?.Id.Name ?? "unknown";
            string kind = ClassifyBuilding(definition);
            Coordinate outputCoordinate = null;
            string outputDirection = null;
            if (TryReadSingleOutput(building.Definition, building.Transform, out GlobalTilePivot output))
            {
                GlobalTilePivot counterpart = BuildingConnectorExtensions.CounterpartConnector(output);
                outputCoordinate = Coordinate.At(
                    counterpart.Position.x, counterpart.Position.y, counterpart.Position.z);
                outputDirection = output.Direction.ToString();
            }
            GlobalTileCoordinate position = building.Transform.Position;
            buildings.Add(new BuildingSnapshot
            {
                Identifier = definition + ":" + position.x + ":" + position.y + ":" + position.z,
                Definition = definition,
                Kind = kind,
                Coordinate = Coordinate.At(position.x, position.y, position.z),
                Orientation = building.Transform.Rotation.ToString(),
                OccupiedTiles = occupied,
                OutputCoordinate = outputCoordinate,
                OutputDirection = outputDirection
            });
            if (kind == "conveyor")
                belts.Add(new BeltSnapshot
                {
                    Coordinate = Coordinate.At(position.x, position.y, position.z),
                    Definition = definition,
                    Orientation = building.Transform.Rotation.ToString(),
                    OutputDirection = outputDirection
                });
        }
        buildings.Sort((left, right) => string.CompareOrdinal(left.Identifier, right.Identifier));
        belts.Sort((left, right) => CompareCoordinates(left.Coordinate, right.Coordinate));
    }

    private static List<NativeNotch> ReadNativeNotches(
        IMapModel map,
        ISet<string> relevantIslands)
    {
        List<NativeNotch> result = new List<NativeNotch>();
        foreach (IslandModel island in map.Islands)
        {
            string islandId = StableIslandId(island);
            if (!relevantIslands.Contains(islandId)) continue;
            GlobalChunkTransform islandTransform = island.Transform;
            IReadOnlyList<IslandChunkData> chunks =
                island.Definition.Layout.GetChunkInformation();
            for (int chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
            {
                IslandChunkData chunkData = chunks[chunkIndex];
                GlobalChunkCoordinate globalChunk = chunkData.Chunk_L.ToGlobal(
                    islandTransform);
                GlobalChunkTransform globalChunkTransform = new GlobalChunkTransform(
                    globalChunk, GridRotation.NoRotate);
                for (int directionIndex = 0;
                     directionIndex < chunkData.NotchDirections_L.Length;
                     directionIndex++)
                {
                    ChunkDirection direction = chunkData.NotchDirections_L[directionIndex]
                        .Rotate(islandTransform.Rotation);
                    for (int lane = 0; lane < NotchDefinition.NotchTileCount; lane++)
                    {
                        ChunkTileCoordinate local =
                            NotchDefinition.GetNotchLocationOnChunk_L(direction, lane, 0);
                        GlobalTileCoordinate coordinate = local.ToGlobal(globalChunkTransform);
                        result.Add(new NativeNotch
                        {
                            Coordinate = Coordinate.At(
                                coordinate.x, coordinate.y, coordinate.z),
                            IslandId = islandId,
                            Direction = direction.ToString()
                        });
                    }
                }
            }
        }
        result.Sort((left, right) =>
        {
            int comparison = CompareCoordinates(left.Coordinate, right.Coordinate);
            if (comparison != 0) return comparison;
            comparison = string.CompareOrdinal(left.IslandId, right.IslandId);
            return comparison != 0
                ? comparison
                : string.CompareOrdinal(left.Direction, right.Direction);
        });
        return result;
    }

    private static List<IslandTransitionSnapshot> ReadNativeNotchTransitions(
        IReadOnlyList<NativeNotch> notches)
    {
        Dictionary<string, NativeNotch> byCoordinate = new Dictionary<string, NativeNotch>(
            StringComparer.Ordinal);
        for (int index = 0; index < notches.Count; index++)
            byCoordinate[notches[index].Coordinate.Key] = notches[index];
        List<IslandTransitionSnapshot> result = new List<IslandTransitionSnapshot>();
        for (int index = 0; index < notches.Count; index++)
        {
            NativeNotch start = notches[index];
            if (!TryDirectionDelta(start.Direction, out int dx, out int dy) ||
                !TryOppositeDirection(start.Direction, out string opposite)) continue;
            Coordinate endCoordinate = Coordinate.At(
                start.Coordinate.X + dx * NativeNotchConnectionSpan,
                start.Coordinate.Y + dy * NativeNotchConnectionSpan,
                start.Coordinate.Z);
            if (!byCoordinate.TryGetValue(endCoordinate.Key, out NativeNotch end) ||
                end.IslandId == start.IslandId || end.Direction != opposite) continue;
            result.Add(new IslandTransitionSnapshot
            {
                Identifier = "notch:" + start.Coordinate.Key + ":" + end.Coordinate.Key,
                Start = start.Coordinate,
                End = end.Coordinate,
                Kind = "native_space_belt_notch_gap",
                SourceIsland = start.IslandId,
                DestinationIsland = end.IslandId,
                Direction = start.Direction
            });
        }
        result.Sort((left, right) => string.CompareOrdinal(left.Identifier, right.Identifier));
        return result;
    }

    private static HashSet<string> SelectRelevantIslands(
        IMapModel map,
        ISet<string> resourceCoordinates,
        ISet<string> resourceIslandIds,
        ISet<string> vortexIslandIds)
    {
        HashSet<string> sources = new HashSet<string>(
            resourceIslandIds, StringComparer.Ordinal);
        HashSet<string> machineIslands = new HashSet<string>(StringComparer.Ordinal);
        foreach (BuildingModel building in map.Buildings)
        {
            string kind = ClassifyBuilding(building.Definition?.Id.Name);
            if (ObjectiveRegionPolicy.IncludesExistingMachine(kind))
            {
                machineIslands.Add(StableIslandId(building.Island));
                continue;
            }
            if (kind != "mini_miner") continue;
            bool matches = false;
            foreach (GlobalTileCoordinate occupied in building.Tiles_G)
                if (resourceCoordinates.Contains(
                        CoordinateKey(occupied.x, occupied.y, occupied.z)))
                {
                    matches = true;
                    break;
                }
            if (matches) sources.Add(StableIslandId(building.Island));
        }
        HashSet<string> destinations = new HashSet<string>(
            vortexIslandIds, StringComparer.Ordinal);

        HashSet<string> result = new HashSet<string>(sources, StringComparer.Ordinal);
        result.UnionWith(destinations);
        result.UnionWith(machineIslands);
        return result;
    }

    private static Dictionary<string, TileBounds> BuildExportBounds(
        IMapModel map,
        IReadOnlyList<ResourceTile> resourceTiles,
        IReadOnlyList<VortexInputSnapshot> vortexInputs,
        IReadOnlyList<IslandTransitionSnapshot> transitions,
        ISet<string> relevantIslands,
        ISet<string> vortexIslandIds)
    {
        Dictionary<string, TileBounds> result = new Dictionary<string, TileBounds>(
            StringComparer.Ordinal);
        for (int index = 0; index < resourceTiles.Count; index++)
            IncludeCoordinateForContainingIslands(
                map, resourceTiles[index].Coordinate, relevantIslands, result);
        for (int index = 0; index < vortexInputs.Count; index++)
        {
            if (vortexInputs[index].Coordinate.Z != 0) continue;
            IncludeCoordinateForContainingIslands(
                map, vortexInputs[index].Coordinate, relevantIslands, result);
        }
        for (int index = 0; index < transitions.Count; index++)
        {
            IslandTransitionSnapshot transition = transitions[index];
            if (!relevantIslands.Contains(transition.SourceIsland) ||
                !relevantIslands.Contains(transition.DestinationIsland)) continue;
            IncludeCoordinate(result, transition.SourceIsland, transition.Start);
            IncludeCoordinate(result, transition.DestinationIsland, transition.End);
        }
        IncludeRelevantMachineGeometry(map, relevantIslands, result);
        foreach (string islandId in vortexIslandIds)
            if (result.TryGetValue(FloorBoundsKey(islandId, 0), out TileBounds ground))
                foreach (int floor in ObjectiveRegionPolicy.AdditionalVortexFloors)
                    result[FloorBoundsKey(islandId, floor)] = new TileBounds(ground, floor);
        return result;
    }

    private static void IncludeRelevantMachineGeometry(
        IMapModel map,
        ISet<string> relevantIslands,
        IDictionary<string, TileBounds> bounds)
    {
        foreach (BuildingModel building in map.Buildings)
        {
            string islandId = StableIslandId(building.Island);
            if (!relevantIslands.Contains(islandId) ||
                !ObjectiveRegionPolicy.IncludesExistingMachine(
                    ClassifyBuilding(building.Definition?.Id.Name))) continue;
            foreach (GlobalTileCoordinate tile in building.Tiles_G)
                IncludeCoordinate(
                    bounds, islandId, Coordinate.At(tile.x, tile.y, tile.z));
            IBuildingConnectorData data = building.Definition.CustomData
                .Get<IBuildingConnectorData>();
            IReadOnlyList<BuildingItemInput> inputs =
                data?.BuildingConnectorsOfType<BuildingItemInput>();
            for (int index = 0; inputs != null && index < inputs.Count; index++)
                IncludeCounterpart(bounds, islandId, inputs[index].Pivot(building.Transform));
            IReadOnlyList<BuildingItemOutput> outputs =
                data?.BuildingConnectorsOfType<BuildingItemOutput>();
            for (int index = 0; outputs != null && index < outputs.Count; index++)
                IncludeCounterpart(bounds, islandId, outputs[index].Pivot(building.Transform));
        }
    }

    private static void IncludeCounterpart(
        IDictionary<string, TileBounds> bounds,
        string islandId,
        GlobalTilePivot connector)
    {
        GlobalTileCoordinate position = BuildingConnectorExtensions
            .CounterpartConnector(connector).Position;
        IncludeCoordinate(
            bounds, islandId, Coordinate.At(position.x, position.y, position.z));
    }

    private static void IncludeCoordinateForContainingIslands(
        IMapModel map,
        Coordinate coordinate,
        ISet<string> relevantIslands,
        IDictionary<string, TileBounds> bounds)
    {
        GlobalTileCoordinate native = new GlobalTileCoordinate(
            coordinate.X, coordinate.Y, checked((short)coordinate.Z));
        foreach (IslandModel island in map.Islands)
        {
            string islandId = StableIslandId(island);
            if (relevantIslands.Contains(islandId) &&
                island.Bounds.ToTileBounds().Includes(native))
                IncludeCoordinate(bounds, islandId, coordinate);
        }
    }

    private static void IncludeCoordinate(
        IDictionary<string, TileBounds> bounds,
        string islandId,
        Coordinate coordinate)
    {
        string key = FloorBoundsKey(islandId, coordinate.Z);
        if (!bounds.TryGetValue(key, out TileBounds region))
        {
            region = new TileBounds(coordinate);
            bounds.Add(key, region);
            return;
        }
        region.Include(coordinate);
    }

    private static string FloorBoundsKey(string islandId, int floor) =>
        islandId + "|floor:" + floor;

    private static List<IslandTransitionSnapshot> ReadTransitions(
        IReadOnlyDictionary<string, TileSnapshot> tiles,
        IReadOnlyList<IslandTransitionSnapshot> nativeTransitions)
    {
        List<IslandTransitionSnapshot> result = new List<IslandTransitionSnapshot>();
        for (int index = 0; index < nativeTransitions.Count; index++)
        {
            IslandTransitionSnapshot transition = nativeTransitions[index];
            if (!tiles.TryGetValue(transition.Start.Key, out TileSnapshot start) ||
                !tiles.TryGetValue(transition.End.Key, out TileSnapshot end) ||
                start.IslandId != transition.SourceIsland ||
                end.IslandId != transition.DestinationIsland ||
                start.Notch != transition.Direction ||
                !TryOppositeDirection(transition.Direction, out string opposite) ||
                end.Notch != opposite) continue;
            result.Add(transition);
        }
        return result;
    }

    private List<MachineSnapshot> ReadRelevantMachines()
    {
        Dictionary<string, MachineSnapshot> result = new Dictionary<string, MachineSnapshot>(
            StringComparer.Ordinal)
        {
            ["stacker"] = UnobservedMachine("stacker", "stack_layers"),
            ["cutter"] = UnobservedMachine("cutter", "cut_into_halves"),
            ["half_destroyer"] = UnobservedMachine(
                "half_destroyer", "remove_west_half")
        };
        object playerInteraction = TryGetPlayerInteractionOrchestrator();
        object registry = TryGetPlacementInitiatorRegistry(playerInteraction);
        object root = TryGetPropertyValue(TryGetToolbarModel(playerInteraction), "RootElement");
        List<ToolbarElementFact> elements = new List<ToolbarElementFact>();
        if (!TryCollectToolbarElements(root, elements, new List<int>(), 256))
            return OrderedMachines(result);
        for (int index = 0; index < elements.Count; index++)
        {
            ToolbarElementFact fact = elements[index];
            object initiator = TryGetPropertyValue(fact.Element, "PlacementInitiator") ??
                               TryGetFieldValueRecursive(
                                   fact.Element, "<PlacementInitiator>k__BackingField");
            object definitionValue = TryReadToolbarDefinition(initiator);
            string definition = TryReadDefinitionId(definitionValue);
            string initiatorId = TryResolvePlacementInitiatorId(registry, initiator);
            string kind = RelevantMachineKind(
                definition,
                initiatorId,
                definitionValue?.GetType().Name,
                TryGetPropertyValue(
                    TryGetPropertyValue(fact.Element, "PresentationData"), "Title")?.ToString());
            if (kind == null) continue;
            IBuildingDefinition nativeDefinition = FindBuildingDefinition(definitionValue, 0);
            MachineSnapshot observed = new MachineSnapshot
            {
                Kind = kind,
                Available = IsAvailableToolbarElement(fact.Element),
                Definition = definition,
                PlacementInitiator = initiatorId,
                ToolbarSlot = fact.Path.Count >= 2 ? fact.Path[1] + 1 : null,
                ToolbarPath = new List<int>(fact.Path),
                Operation = result[kind].Operation,
                Connectors = ReadMachineConnectors(nativeDefinition, kind),
                Footprint = ReadMachineFootprint(nativeDefinition)
            };
            MachineSnapshot existing = result[kind];
            if (existing.Definition == null || observed.Available && !existing.Available)
                result[kind] = observed;
        }
        return OrderedMachines(result);
    }

    private static MachineSnapshot UnobservedMachine(string kind, string operation) =>
        new MachineSnapshot { Kind = kind, Available = false, Operation = operation };

    private static List<MachineSnapshot> OrderedMachines(
        IReadOnlyDictionary<string, MachineSnapshot> machines) =>
        new List<MachineSnapshot>
        {
            machines["stacker"],
            machines["cutter"],
            machines["half_destroyer"]
        };

    private static bool TryCollectToolbarElements(
        object element,
        ICollection<ToolbarElementFact> result,
        List<int> path,
        int maximum)
    {
        if (element == null) return true;
        if (result.Count >= maximum) return false;
        result.Add(new ToolbarElementFact
        {
            Element = element,
            Path = new List<int>(path)
        });
        object children = TryInvokeMethod(element, "GetChildren") ??
                          TryGetPropertyValue(element, "Children");
        if (!(children is IEnumerable enumerable)) return true;
        int childIndex = 0;
        foreach (object child in enumerable)
        {
            path.Add(childIndex++);
            if (!TryCollectToolbarElements(child, result, path, maximum)) return false;
            path.RemoveAt(path.Count - 1);
        }
        return true;
    }

    private static bool IsAvailableToolbarElement(object element)
    {
        if (TryGetBoolProperty(element, "Shown", out bool shown) && !shown) return false;
        if (TryGetBoolProperty(element, "IsUnlocked", out bool unlocked) && !unlocked)
            return false;
        return TryGetPropertyValue(element, "PresentationData") != null;
    }

    private static object TryReadToolbarDefinition(object placementInitiator)
    {
        object placer = TryGetFieldValueRecursive(placementInitiator, "Placer") ??
                        TryGetPropertyValue(placementInitiator, "Placer");
        object placerData = TryGetPropertyValue(placer, "PlacerData") ??
                            TryGetFieldValueRecursive(placer, "<PlacerData>k__BackingField");
        return TryGetFieldValueRecursive(placerData, "Definition") ??
               TryGetPropertyValue(placerData, "Definition");
    }

    private static string TryReadDefinitionId(object definition)
    {
        object id = TryGetPropertyValue(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "<Id>k__BackingField") ??
                    TryGetFieldValueRecursive(definition, "Id");
        return id?.ToString();
    }

    private static string RelevantMachineKind(params string[] signals)
    {
        string text = string.Join(" ", signals ?? Array.Empty<string>());
        if (text.IndexOf("HalfDestroyer", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("CutterHalf", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("HalfCutter", StringComparison.OrdinalIgnoreCase) >= 0)
            return "half_destroyer";
        if (text.IndexOf("FullCutter", StringComparison.OrdinalIgnoreCase) >= 0 ||
            text.IndexOf("CutterDefault", StringComparison.OrdinalIgnoreCase) >= 0)
            return "cutter";
        return text.IndexOf("Stacker", StringComparison.OrdinalIgnoreCase) >= 0
            ? "stacker"
            : null;
    }

    private static IBuildingDefinition FindBuildingDefinition(object value, int depth)
    {
        if (value is IBuildingDefinition definition) return definition;
        if (value == null || depth >= 2) return null;
        string[] members = { "DefaultVariant", "InternalVariant", "InternalVariants", "Variants" };
        for (int index = 0; index < members.Length; index++)
        {
            object nested = TryGetPropertyValue(value, members[index]) ??
                            TryGetFieldValueRecursive(value, members[index]);
            if (nested is IEnumerable enumerable && !(nested is string))
            {
                foreach (object item in enumerable)
                {
                    IBuildingDefinition found = FindBuildingDefinition(item, depth + 1);
                    if (found != null) return found;
                }
            }
            else
            {
                IBuildingDefinition found = FindBuildingDefinition(nested, depth + 1);
                if (found != null) return found;
            }
        }
        return null;
    }

    private static List<MachineConnectorSnapshot> ReadMachineConnectors(
        IBuildingDefinition definition,
        string machineKind)
    {
        List<MachineConnectorSnapshot> result = new List<MachineConnectorSnapshot>();
        IBuildingConnectorData data = definition?.CustomData.Get<IBuildingConnectorData>();
        GlobalTileTransform identity = new GlobalTileTransform(
            new GlobalTileCoordinate(0, 0, 0), GridRotation.NoRotate);
        IReadOnlyList<BuildingItemInput> inputs =
            data?.BuildingConnectorsOfType<BuildingItemInput>();
        for (int index = 0; inputs != null && index < inputs.Count; index++)
        {
            GlobalTilePivot pivot = inputs[index].Pivot(identity);
            result.Add(MachineConnector(
                "input", index, pivot, MachineConnectorRole(machineKind, "input", index, pivot)));
        }
        IReadOnlyList<BuildingItemOutput> outputs =
            data?.BuildingConnectorsOfType<BuildingItemOutput>();
        for (int index = 0; outputs != null && index < outputs.Count; index++)
        {
            GlobalTilePivot pivot = outputs[index].Pivot(identity);
            result.Add(MachineConnector(
                "output", index, pivot, MachineConnectorRole(machineKind, "output", index, pivot)));
        }
        return result;
    }

    private static List<Coordinate> ReadMachineFootprint(IBuildingDefinition definition)
    {
        List<Coordinate> result = new List<Coordinate>();
        IBuildingConnectorData data = definition?.CustomData.Get<IBuildingConnectorData>();
        if (data == null) return result;
        LocalTileBounds bounds = data.TileBounds;
        for (int z = bounds.Min.z; z <= bounds.Max.z; z++)
        for (int y = bounds.Min.y; y <= bounds.Max.y; y++)
        for (int x = bounds.Min.x; x <= bounds.Max.x; x++)
            result.Add(Coordinate.At(x, y, z));
        result.Sort(CompareCoordinates);
        return result;
    }

    private static MachineConnectorSnapshot MachineConnector(
        string kind,
        int index,
        GlobalTilePivot pivot,
        string role) =>
        new MachineConnectorSnapshot
        {
            Kind = kind,
            Index = index,
            Coordinate = Coordinate.At(pivot.Position.x, pivot.Position.y, pivot.Position.z),
            Direction = pivot.Direction.ToString(),
            Role = role,
            Floor = pivot.Position.z
        };

    private static string MachineConnectorRole(
        string machineKind,
        string connectorKind,
        int index,
        GlobalTilePivot pivot)
    {
        if (connectorKind == "output") return "output";
        if (machineKind != "stacker") return "input";
        // Native StackerSimulation.GetItemReceiver maps receiver 0 to LowerInputLane and
        // receiver 1 to UpperInputLane. The connector floors independently confirm that
        // mapping for the straight Stacker definition; fail closed if either fact changes.
        if (index == 0 && pivot.Position.z == 0) return "lower_input";
        if (index == 1 && pivot.Position.z == 1) return "upper_input";
        return null;
    }

    private static void PopulateMachineInstances(
        IReadOnlyList<MachineSnapshot> machines,
        IReadOnlyList<(string Kind, BuildingModel Building)> placedMachines,
        IReadOnlyDictionary<string, BuildingModel> occupants)
    {
        Dictionary<string, MachineSnapshot> byKind = new Dictionary<string, MachineSnapshot>(
            StringComparer.Ordinal);
        for (int index = 0; index < machines.Count; index++)
            byKind[machines[index].Kind] = machines[index];
        foreach (var (kind, building) in placedMachines)
        {
            if (!byKind.TryGetValue(kind, out MachineSnapshot machine)) continue;
            GlobalTileCoordinate position = building.Transform.Position;
            List<Coordinate> footprint = new List<Coordinate>();
            foreach (GlobalTileCoordinate tile in building.Tiles_G)
                footprint.Add(Coordinate.At(tile.x, tile.y, tile.z));
            footprint.Sort(CompareCoordinates);
            MachineInstanceSnapshot instance = new MachineInstanceSnapshot
            {
                Identifier = building.Definition.Id.Name + ":" + position.x + ":" +
                             position.y + ":" + position.z,
                Coordinate = Coordinate.At(position.x, position.y, position.z),
                Orientation = building.Transform.Rotation.ToString(),
                Footprint = footprint,
                Connectors = ReadWorldMachineConnectors(building, occupants, kind)
            };
            machine.Instances.Add(instance);
        }
        for (int index = 0; index < machines.Count; index++)
            machines[index].Instances.Sort(
                (left, right) => string.CompareOrdinal(left.Identifier, right.Identifier));
    }

    private static List<MachineConnectorSnapshot> ReadWorldMachineConnectors(
        BuildingModel building,
        IReadOnlyDictionary<string, BuildingModel> occupants,
        string machineKind)
    {
        List<MachineConnectorSnapshot> result = new List<MachineConnectorSnapshot>();
        IBuildingConnectorData data = building.Definition.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemInput> inputs =
            data?.BuildingConnectorsOfType<BuildingItemInput>();
        for (int index = 0; inputs != null && index < inputs.Count; index++)
        {
            GlobalTilePivot native = inputs[index].Pivot(building.Transform);
            GlobalTilePivot route = BuildingConnectorExtensions.CounterpartConnector(native);
            AddWorldMachineConnector(
                result,
                building,
                occupants,
                "input",
                index,
                route,
                route.Direction.ToString(),
                MachineConnectorRole(machineKind, "input", index, native));
        }
        IReadOnlyList<BuildingItemOutput> outputs =
            data?.BuildingConnectorsOfType<BuildingItemOutput>();
        for (int index = 0; outputs != null && index < outputs.Count; index++)
        {
            GlobalTilePivot native = outputs[index].Pivot(building.Transform);
            AddWorldMachineConnector(
                result,
                building,
                occupants,
                "output",
                index,
                BuildingConnectorExtensions.CounterpartConnector(native),
                native.Direction.ToString(),
                MachineConnectorRole(machineKind, "output", index, native));
        }
        return result;
    }

    private static void AddWorldMachineConnector(
        ICollection<MachineConnectorSnapshot> result,
        BuildingModel machine,
        IReadOnlyDictionary<string, BuildingModel> occupants,
        string kind,
        int index,
        GlobalTilePivot routePivot,
        string routeDirection,
        string role)
    {
        string key = CoordinateKey(
            routePivot.Position.x, routePivot.Position.y, routePivot.Position.z);
        bool occupied = occupants.TryGetValue(key, out BuildingModel connectorOccupant) &&
                        !ReferenceEquals(machine, connectorOccupant);
        result.Add(new MachineConnectorSnapshot
        {
            Kind = kind,
            Index = index,
            Coordinate = Coordinate.At(
                routePivot.Position.x, routePivot.Position.y, routePivot.Position.z),
            Direction = routeDirection,
            CoordinateSpace = "world_route_tile",
            Role = role,
            Floor = routePivot.Position.z,
            Occupied = occupied
        });
    }

    private List<string> ReadAvailableActions(
        IMapModel map,
        IReadOnlyList<MachineSnapshot> machines)
    {
        List<string> result = new List<string>();
        object registry = TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator());
        if (TryResolvePlacementInitiator(registry, MiniMinerInitiatorId) is IPlacementInitiator)
            result.Add("place_mini_miner");
        if (TryResolvePlacementInitiator(registry, ConveyorInitiatorId) is IPlacementInitiator)
        {
            result.Add("place_conveyor_route");
            result.Add("place_conveyor_route_elevated");
        }
        MachineSnapshot halfDestroyer = null;
        for (int index = 0; index < machines.Count; index++)
            if (machines[index].Kind == "half_destroyer") halfDestroyer = machines[index];
        if (halfDestroyer?.Available == true &&
            TryResolvePlacementInitiator(
                registry, HalfDestroyerInitiatorId) is IPlacementInitiator)
            result.Add("place_half_destroyer");
        if (map.Buildings != null) result.Add("delete_building");
        result.Sort(StringComparer.Ordinal);
        return result;
    }

    private static string ClassifyBuilding(string definition)
    {
        if (definition?.IndexOf("ExtractorDefault", StringComparison.OrdinalIgnoreCase) >= 0)
            return "mini_miner";
        if (definition?.IndexOf("Stacker", StringComparison.OrdinalIgnoreCase) >= 0)
            return "stacker";
        if (RelevantMachineKind(definition) == "half_destroyer")
            return "half_destroyer";
        if (definition?.IndexOf("Belt", StringComparison.OrdinalIgnoreCase) >= 0 ||
            definition?.IndexOf("Merger", StringComparison.OrdinalIgnoreCase) >= 0 ||
            definition?.IndexOf("Splitter", StringComparison.OrdinalIgnoreCase) >= 0)
            return "conveyor";
        return "building";
    }

    private static string StableIslandId(IslandModel island)
    {
        GlobalChunkCoordinate position = island.Position;
        return island.DefinitionId + ":" + position.x + ":" + position.y + ":" +
               position.z + ":" + island.Rotation;
    }

    private static bool TryReadSingleOutput(
        IBuildingDefinition definition,
        GlobalTileTransform transform,
        out GlobalTilePivot output)
    {
        output = default;
        IBuildingConnectorData data = definition?.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemOutput> outputs =
            data?.BuildingConnectorsOfType<BuildingItemOutput>();
        if (outputs == null || outputs.Count != 1) return false;
        output = outputs[0].Pivot(transform);
        return true;
    }

    private static TileDirection? ReadSingleOutputDirection(
        IBuildingDefinition definition,
        GlobalTileTransform transform) =>
        TryReadSingleOutput(definition, transform, out GlobalTilePivot output)
            ? output.Direction
            : null;

    private static MethodInfo FindSingleArgumentMethod(object target, string name, Type parameter)
    {
        if (target == null || parameter == null) return null;
        foreach (MethodInfo method in target.GetType().GetMethods(
                     BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (method.Name == name && parameters.Length == 1 &&
                parameters[0].ParameterType == parameter) return method;
        }
        return null;
    }

    private static bool TryDirectionDelta(string direction, out int dx, out int dy)
    {
        dx = 0;
        dy = 0;
        if (direction == "North") dy = -1;
        else if (direction == "East") dx = 1;
        else if (direction == "South") dy = 1;
        else if (direction == "West") dx = -1;
        else return false;
        return true;
    }

    private static bool TryOppositeDirection(string direction, out string opposite)
    {
        opposite = null;
        if (direction == "North") opposite = "South";
        else if (direction == "East") opposite = "West";
        else if (direction == "South") opposite = "North";
        else if (direction == "West") opposite = "East";
        return opposite != null;
    }

    private static string CoordinateKey(int x, int y, int z) => x + ":" + y + ":" + z;

    private static int CompareCoordinates(Coordinate left, Coordinate right)
    {
        int result = left.Z.CompareTo(right.Z);
        if (result != 0) return result;
        result = left.Y.CompareTo(right.Y);
        return result != 0 ? result : left.X.CompareTo(right.X);
    }

    private static int CompareTiles(TileSnapshot left, TileSnapshot right) =>
        CompareCoordinates(left.Coordinate, right.Coordinate);

    private sealed class TileBounds
    {
        public int MinX;
        public int MaxX;
        public int MinY;
        public int MaxY;
        public int MinZ;
        public int MaxZ;

        public TileBounds(Coordinate coordinate)
        {
            MinX = MaxX = coordinate.X;
            MinY = MaxY = coordinate.Y;
            MinZ = MaxZ = coordinate.Z;
        }

        public TileBounds(TileBounds source, int floor)
        {
            MinX = source.MinX;
            MaxX = source.MaxX;
            MinY = source.MinY;
            MaxY = source.MaxY;
            MinZ = MaxZ = floor;
        }

        public void Include(Coordinate coordinate)
        {
            MinX = Math.Min(MinX, coordinate.X);
            MaxX = Math.Max(MaxX, coordinate.X);
            MinY = Math.Min(MinY, coordinate.Y);
            MaxY = Math.Max(MaxY, coordinate.Y);
            MinZ = Math.Min(MinZ, coordinate.Z);
            MaxZ = Math.Max(MaxZ, coordinate.Z);
        }
    }

    private sealed class NativeNotch
    {
        public Coordinate Coordinate;
        public string IslandId;
        public string Direction;
    }

    private sealed class ResourceTile
    {
        public Coordinate Coordinate;
        public string Shape;
    }

    private sealed class ToolbarElementFact
    {
        public object Element;
        public List<int> Path;
    }

    private sealed class StaticTopologyCache
    {
        public string Key;
        public HashSet<string> RelevantIslands;
        public List<TileSnapshot> Tiles;
        public List<IslandTransitionSnapshot> Transitions;
        public List<VortexInputSnapshot> VortexInputs;
    }
}
