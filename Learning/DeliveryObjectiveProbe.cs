using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;

namespace mapproj;

public partial class Main
{
    private void ProbeDeliveryObjectiveAndResources(LearningSurfaceStatus learning)
    {
        learning.DeliveryObjective = ProbeDeliveryObjective();
        learning.ShapeResources = learning.DeliveryObjective.Available
            ? ProbeShapeResources(learning.DeliveryObjective.ShapeCode)
            : ShapeResourceSurface.AttemptedUnavailable();
        learning.SquareExtraction = learning.DeliveryObjective.Available &&
            string.Equals(learning.DeliveryObjective.ShapeCode, "RrRrRrRr", StringComparison.Ordinal)
            ? ProbeSquareExtraction(learning.DeliveryObjective.ShapeCode)
            : SquareExtractionSurface.AttemptedUnavailable();
    }

    private DeliveryObjectiveSurface ProbeDeliveryObjective()
    {
        DeliveryObjectiveSurface result = DeliveryObjectiveSurface.AttemptedUnavailable();
        object session = TryGetCurrentSubOrchestrator();
        object research = TryGetFieldValueRecursive(session, "Research") ?? TryGetPropertyValue(session, "Research");
        object levelManager = TryGetFieldValueRecursive(research, "LevelManager") ??
                              TryGetPropertyValue(research, "LevelManager");
        object currentLevel = TryGetPropertyValue(levelManager, "CurrentLevel");
        if (currentLevel == null || !(TryGetPropertyValue(currentLevel, "Lines") is IEnumerable lines))
            return result;

        MethodInfo indicesMethod = levelManager.GetType().GetMethod(
            "ComputeLevelLineCostIndices",
            BindingFlags.Public | BindingFlags.Instance);
        if (!(indicesMethod?.Invoke(levelManager, new[] { currentLevel }) is IEnumerable activeIndices))
            return result;

        List<object> levelLines = new List<object>();
        foreach (object line in lines) levelLines.Add(line);
        List<int> indices = new List<int>();
        foreach (object index in activeIndices) indices.Add(Convert.ToInt32(index));
        if (levelLines.Count != indices.Count)
        {
            result.Limitation = "milestone_line_progress_count_mismatch";
            return result;
        }

        object shapeCost = null;
        for (int lineIndex = 0; lineIndex < levelLines.Count; lineIndex++)
        {
            int costIndex = indices[lineIndex];
            if (costIndex < 0) continue;
            object costsObject = TryGetFieldValueRecursive(levelLines[lineIndex], "Costs") ??
                                 TryGetPropertyValue(levelLines[lineIndex], "Costs");
            if (!(costsObject is IList costs) || costIndex >= costs.Count) continue;
            object candidate = costs[costIndex];
            if (candidate == null || candidate.GetType().Name != "ResearchCostShapes") continue;
            if (shapeCost != null)
            {
                result.Limitation = "multiple_active_milestone_shape_costs";
                return result;
            }
            shapeCost = candidate;
        }
        if (shapeCost == null)
        {
            result.Limitation = "no_active_milestone_shape_cost";
            return result;
        }
        string shapeHash = TryGetPropertyValue(shapeCost, "ShapeHash") as string;
        if (string.IsNullOrWhiteSpace(shapeHash) ||
            !TryGetIntProperty(shapeCost, "Amount", out int required)) return result;

        object shapeIdManager = TryGetFieldValueRecursive(research, "ShapeIdManager");
        object shapeStorage = TryGetFieldValueRecursive(research, "ShapeStorage") ?? TryGetPropertyValue(research, "ShapeStorage");
        MethodInfo resolve = shapeIdManager?.GetType().GetMethod("Resolve", new[] { typeof(string) });
        object shapeId = resolve?.Invoke(shapeIdManager, new object[] { shapeHash });
        MethodInfo getAmount = FindSingleArgumentMethod(shapeStorage, "GetAmount", shapeId?.GetType());
        object amount = shapeId == null ? null : getAmount?.Invoke(shapeStorage, new[] { shapeId });

        result.Available = true;
        result.GoalId = TryGetPropertyValue(currentLevel, "Id")?.ToString();
        result.ShapeCode = shapeHash;
        result.Current = amount == null ? 0 : Convert.ToInt32(amount);
        result.Required = required;
        result.DestinationId = "Vortex";
        result.SourceSignal =
            "ResearchManager.LevelManager.CurrentLevel + ComputeLevelLineCostIndices -> " +
            "ResearchShapeStorage.GetAmount";
        result.Limitation = null;
        return result;
    }

    private ShapeResourceSurface ProbeShapeResources(string shapeCode)
    {
        ShapeResourceSurface result = ShapeResourceSurface.AttemptedUnavailable();
        object session = TryGetCurrentSubOrchestrator();
        object resourcesMap = TryGetFieldValueRecursive(session, "ResourcesMap") ?? TryGetPropertyValue(session, "ResourcesMap");
        if (!(TryGetPropertyValue(resourcesMap, "SuperChunks") is IEnumerable chunks)) return result;

        List<ShapeResourceChunk> found = new List<ShapeResourceChunk>();
        foreach (object superChunk in chunks)
        {
            if (!(TryGetFieldValueRecursive(superChunk, "AllResources") is IEnumerable sources)) continue;
            foreach (object source in sources)
            {
                if (source == null || source.GetType().Name != "ShapeMapResourceSource") continue;
                if (!(TryGetPropertyValue(source, "DefinitionAtChunks_G") is IEnumerable entries)) continue;
                foreach (object entry in entries)
                {
                    object definition = TryGetFieldValueRecursive(entry, "Item1") ?? TryGetPropertyValue(entry, "Item1");
                    string hash = TryGetFieldValueRecursive(definition, "Hash") as string ?? TryGetPropertyValue(definition, "Hash") as string;
                    if (!string.Equals(hash, shapeCode, StringComparison.Ordinal)) continue;
                    object coordinate = TryGetFieldValueRecursive(entry, "Item2") ?? TryGetPropertyValue(entry, "Item2");
                    if (!TryReadCoordinateComponent(coordinate, "x", "X", out int x) || !TryReadCoordinateComponent(coordinate, "y", "Y", out int y)) continue;
                    TryReadCoordinateComponent(coordinate, "z", "Z", out int z);
                    found.Add(new ShapeResourceChunk { X = x, Y = y, Z = z });
                }
            }
        }
        found.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Z.CompareTo(b.Z));
        if (found.Count == 0) return result;
        result.Available = true;
        result.ShapeCode = shapeCode;
        result.CoordinateSpace = "global_chunk";
        result.Chunks = found;
        result.SourceSignal = "GameSessionOrchestrator.ResourcesMap.SuperChunks.ShapeMapResourceSource.DefinitionAtChunks_G";
        result.Limitation = null;
        return result;
    }

    private static MethodInfo FindSingleArgumentMethod(object target, string name, Type parameterType)
    {
        if (target == null || parameterType == null) return null;
        foreach (MethodInfo method in target.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            ParameterInfo[] parameters = method.GetParameters();
            if (method.Name == name && parameters.Length == 1 && parameters[0].ParameterType == parameterType) return method;
        }
        return null;
    }


    private SquareExtractionSurface ProbeSquareExtraction(string shapeCode)
    {
        SquareExtractionSurface result = SquareExtractionSurface.AttemptedUnavailable();
        if (!(TryGetCurrentMapHandle() is IMapModel map))
        {
            result.Limitation = "square_extraction_map_unavailable";
            return result;
        }

        object initiatorObject = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            ExpectedMiniMinerPlacementInitiator);
        object placerObject = TryGetFieldValueRecursive(initiatorObject, "Placer") ??
                              TryGetPropertyValue(initiatorObject, "Placer");
        if (!(placerObject is IEntityPlacer placer) ||
            !TryResolveExpectedExtractorDefinitionGroup(
                placer,
                out IBuildingDefinitionGroup group,
                out _))
        {
            result.Limitation = "square_extraction_native_placer_unavailable";
            return result;
        }
        object definitionObject = TryGetFieldValueRecursive(placer.PlacerData, "Definition") ??
                                  TryGetPropertyValue(placer.PlacerData, "Definition");
        if (!(definitionObject is IBuildingDefinition representingDefinition))
        {
            result.Limitation = "square_extraction_definition_unavailable";
            return result;
        }

        HashSet<string> resourceChunks = ReadShapeResourceChunkKeys(shapeCode);
        List<SquareExtractionCandidate> candidates = new List<SquareExtractionCandidate>();
        OnlyOnShapeResourcePatchPlacementRequirement resourceRequirement =
            new OnlyOnShapeResourcePatchPlacementRequirement();
        GridRotation[] rotations =
        {
            GridRotation.NoRotate,
            GridRotation.RotateCW,
            GridRotation.Rotate180,
            GridRotation.RotateCCW
        };
        foreach (IslandModel island in map.Islands)
        {
            // Shape resource patch geometry is definition custom data; the island's
            // runtime configuration is unrelated machine state.
            if (!island.Definition.CustomData.TryGet<IExtractionIslandConfiguration>(
                    out IExtractionIslandConfiguration extraction)) continue;
            GlobalChunkCoordinate resourceChunk = extraction.ExtractionChunk.ToGlobal(island.Transform);
            string resourceKey = CoordinateKey(resourceChunk);
            if (!resourceChunks.Contains(resourceKey)) continue;
            GlobalChunkTransform resourceTransform =
                new GlobalChunkTransform(resourceChunk, island.Rotation);
            IReadOnlyList<IPatchPattern> patterns = extraction.ExtractionPatchPatterns;
            for (int patternIndex = 0; patternIndex < patterns.Count; patternIndex++)
            {
                IReadOnlyList<ChunkTileCoordinate> tiles = patterns[patternIndex].AllPatchTiles_L;
                for (int tileIndex = 0; tileIndex < tiles.Count; tileIndex++)
                {
                    GlobalTileCoordinate tile = tiles[tileIndex].ToGlobal(resourceTransform);
                    bool occupied = map.TryGetBuilding(tile, out BuildingModel existingBuilding);
                    for (int rotationIndex = 0; rotationIndex < rotations.Length; rotationIndex++)
                    {
                        GridRotation rotation = rotations[rotationIndex];
                        bool resourceValid = InvokeResourcePlacementRequirement(
                            resourceRequirement,
                            map,
                            island.ToDescriptor(),
                            tile,
                            rotation);
                        GlobalTileTransform transform = new GlobalTileTransform(tile, rotation);
                        bool requirementsValid = resourceValid && !occupied &&
                            AllPlacementRequirementsPass(group, map, representingDefinition, transform, island);
                        if (!TryReadSingleOutput(
                                representingDefinition,
                                transform,
                                out GlobalTilePivot output)) continue;
                        GlobalTilePivot outputTile = BuildingConnectorExtensions.CounterpartConnector(output);
                        candidates.Add(new SquareExtractionCandidate
                        {
                            X = tile.x,
                            Y = tile.y,
                            Z = tile.z,
                            Orientation = rotation.ToString(),
                            OutputDirection = output.Direction.ToString(),
                            OutputX = outputTile.Position.x,
                            OutputY = outputTile.Position.y,
                            OutputZ = outputTile.Position.z,
                            ResourceChunk = resourceKey,
                            ResourceRequirementValid = resourceValid,
                            PlacementRequirementsValid = requirementsValid,
                            TargetOccupied = occupied,
                            ObservedDefinitionId = occupied
                                ? existingBuilding.Definition?.Id.Name
                                : null,
                            ObservedOrientation = occupied
                                ? existingBuilding.Transform.Rotation.ToString()
                                : null
                        });
                    }
                }
            }
        }

        List<VortexBeltInput> vortexInputs = ReadVortexInputs(map);
        candidates.Sort(CompareExtractionCandidates);
        vortexInputs.Sort(CompareVortexInputs);
        if (candidates.Count == 0 || vortexInputs.Count == 0)
        {
            result.Limitation = candidates.Count == 0
                ? "no_native_square_extraction_candidates"
                : "no_native_vortex_belt_inputs";
            return result;
        }
        result.Available = true;
        result.ShapeCode = shapeCode;
        result.CoordinateSpace = "global_tile";
        result.PlacementInitiatorId = ExpectedMiniMinerPlacementInitiator;
        result.DefinitionGroupId = TryGetPropertyValue(group, "Id")?.ToString();
        result.Candidates = candidates;
        result.VortexInputs = vortexInputs;
        result.SourceSignal =
            "IExtractionIslandConfiguration + OnlyOnShapeResourcePatchPlacementRequirement + Hub BeltPortSender BuildingItemInput";
        result.Limitation = null;
        return result;
    }

    private static bool TryDirectionDelta(string direction, out int dx, out int dy)
    {
        dx = 0;
        dy = 0;
        if (string.Equals(direction, "North", StringComparison.Ordinal)) dy = -1;
        else if (string.Equals(direction, "East", StringComparison.Ordinal)) dx = 1;
        else if (string.Equals(direction, "South", StringComparison.Ordinal)) dy = 1;
        else if (string.Equals(direction, "West", StringComparison.Ordinal)) dx = -1;
        else return false;
        return true;
    }

    private HashSet<string> ReadShapeResourceChunkKeys(string shapeCode)
    {
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        ShapeResourceSurface resources = ProbeShapeResources(shapeCode);
        for (int i = 0; i < resources.Chunks.Count; i++)
        {
            ShapeResourceChunk chunk = resources.Chunks[i];
            keys.Add(chunk.X + "," + chunk.Y + "," + chunk.Z);
        }
        return keys;
    }

    private static string CoordinateKey(GlobalChunkCoordinate value) =>
        value.x + "," + value.y + "," + value.z;

    private static bool AllPlacementRequirementsPass(
        IBuildingDefinitionGroup group,
        IMapModel map,
        IBuildingDefinition definition,
        GlobalTileTransform transform,
        IslandModel island)
    {
        IBuildingDefinition configurationOwner = ResolveConfigurationOwningDefinition(group, definition);
        if (configurationOwner == null) return false;
        IBuildingConfiguration configuration = configurationOwner.CreateConfiguration();
        BuildingDescriptor building = new BuildingDescriptor(
            definition,
            transform,
            configuration,
            new SimulationStateContainer());
        IReadOnlyList<IBuildingPlacementRequirement> requirements = group.PlacementRequirements;
        for (int i = 0; i < requirements.Count; i++)
        {
            if (!requirements[i].Check(map, building, island.ToDescriptor())) return false;
        }
        return true;
    }

    private static IBuildingDefinition ResolveConfigurationOwningDefinition(
        IBuildingDefinitionGroup group,
        IBuildingDefinition concreteDefinition)
    {
        if (CanCreateConfiguration(concreteDefinition)) return concreteDefinition;
        IReadOnlyList<IBuildingDefinition> definitions = group?.Definitions;
        if (definitions == null) return null;
        for (int i = 0; i < definitions.Count; i++)
        {
            IBuildingDefinition candidate = definitions[i];
            if (CanCreateConfiguration(candidate)) return candidate;
        }
        return null;
    }

    private static bool CanCreateConfiguration(IBuildingDefinition definition)
    {
        if (definition == null) return false;
        try
        {
            return definition.CreateConfiguration() != null;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static bool InvokeResourcePlacementRequirement(
        OnlyOnShapeResourcePatchPlacementRequirement requirement,
        IMapModel map,
        IslandDescriptor island,
        GlobalTileCoordinate tile,
        GridRotation rotation)
    {
        MethodInfo method = requirement.GetType().GetMethod(
            "IsValidExtractorPlacement",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return method != null &&
               method.Invoke(requirement, new object[] { map, island, tile, rotation }) is bool valid &&
               valid;
    }

    private static bool TryReadSingleOutput(
        IBuildingDefinition definition,
        GlobalTileTransform transform,
        out GlobalTilePivot output)
    {
        output = default;
        IBuildingConnectorData data = definition.CustomData.Get<IBuildingConnectorData>();
        IReadOnlyList<BuildingItemOutput> outputs =
            data?.BuildingConnectorsOfType<BuildingItemOutput>();
        if (outputs == null || outputs.Count != 1) return false;
        output = outputs[0].Pivot(transform);
        return true;
    }

    private static List<VortexBeltInput> ReadVortexInputs(IMapModel map)
    {
        List<VortexBeltInput> inputs = new List<VortexBeltInput>();
        foreach (BuildingModel building in map.Buildings)
        {
            string definitionId = building.Definition?.Id.Name;
            string islandDefinitionId = building.Island.DefinitionId.ToString();
            if (string.IsNullOrWhiteSpace(definitionId) ||
                definitionId.IndexOf("BeltPortSender", StringComparison.OrdinalIgnoreCase) < 0 ||
                islandDefinitionId.IndexOf("Hub", StringComparison.OrdinalIgnoreCase) < 0) continue;
            IBuildingConnectorData data = building.Definition.CustomData.Get<IBuildingConnectorData>();
            IReadOnlyList<BuildingItemInput> connectors =
                data?.BuildingConnectorsOfType<BuildingItemInput>();
            if (connectors == null) continue;
            for (int i = 0; i < connectors.Count; i++)
            {
                GlobalTilePivot pivot = connectors[i].Pivot(building.Transform);
                GlobalTilePivot counterpart = BuildingConnectorExtensions.CounterpartConnector(pivot);
                inputs.Add(new VortexBeltInput
                {
                    DefinitionId = definitionId,
                    X = counterpart.Position.x,
                    Y = counterpart.Position.y,
                    Z = counterpart.Position.z,
                    InputDirection = counterpart.Direction.ToString(),
                    HubDefinitionId = islandDefinitionId
                });
                AddVortexConnectedBeltAttachments(
                    map,
                    counterpart,
                    islandDefinitionId,
                    inputs);
            }
        }
        return inputs;
    }

    private static void AddVortexConnectedBeltAttachments(
        IMapModel map,
        GlobalTilePivot vortexInput,
        string hubDefinitionId,
        List<VortexBeltInput> inputs)
    {
        if (!TryDirectionDelta(
                vortexInput.Direction.ToString(),
                out int outputX,
                out int outputY))
            return;
        GlobalTileCoordinate coordinate = vortexInput.Position;
        for (int distance = 1; distance <= 16; distance++)
        {
            coordinate = new GlobalTileCoordinate(
                coordinate.x - outputX,
                coordinate.y - outputY,
                coordinate.z);
            if (!map.TryGetBuilding(coordinate, out BuildingModel building))
                return;
            string definitionId = building.Definition?.Id.Name;
            if (string.IsNullOrWhiteSpace(definitionId) ||
                definitionId.IndexOf("BeltDefault", StringComparison.OrdinalIgnoreCase) < 0)
                return;
            TileDirection? observedOutput = ReadSingleOutputDirection(
                building.Definition,
                building.Transform);
            if (observedOutput == null || observedOutput.Value != vortexInput.Direction)
                return;
            inputs.Add(new VortexBeltInput
            {
                DefinitionId = definitionId,
                X = coordinate.x,
                Y = coordinate.y,
                Z = coordinate.z,
                InputDirection = vortexInput.Direction.ToString(),
                HubDefinitionId = "vortex_connected_belt:" + hubDefinitionId
            });
        }
    }

    private static int CompareExtractionCandidates(
        SquareExtractionCandidate left,
        SquareExtractionCandidate right)
    {
        int result = left.Z.CompareTo(right.Z);
        if (result != 0) return result;
        result = left.Y.CompareTo(right.Y);
        if (result != 0) return result;
        result = left.X.CompareTo(right.X);
        if (result != 0) return result;
        return string.CompareOrdinal(left.Orientation, right.Orientation);
    }

    private static int CompareVortexInputs(VortexBeltInput left, VortexBeltInput right)
    {
        int result = left.Z.CompareTo(right.Z);
        if (result != 0) return result;
        result = left.Y.CompareTo(right.Y);
        return result != 0 ? result : left.X.CompareTo(right.X);
    }
}
