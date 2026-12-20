using System.Collections.Generic;
using System.Runtime.Serialization;

namespace mapproj;

[DataContract]
internal sealed class GameSnapshot
{
    [DataMember(Name = "schema_version", Order = 1)] public string SchemaVersion = "orielle.shapez2.snapshot.1";
    [DataMember(Name = "revision", Order = 2)] public string Revision;
    [DataMember(Name = "export_tick", Order = 3)] public int ExportTick;
    [DataMember(Name = "exported_at", Order = 4)] public string ExportedAt;
    [DataMember(Name = "game_available", Order = 5)] public bool GameAvailable;
    [DataMember(Name = "game_instance_id", Order = 6, EmitDefaultValue = false)] public string GameInstanceId;
    [DataMember(Name = "objective", Order = 7, EmitDefaultValue = false)] public ObjectiveSnapshot Objective;
    [DataMember(Name = "tiles", Order = 8)] public List<TileSnapshot> Tiles = new List<TileSnapshot>();
    [DataMember(Name = "placed_buildings", Order = 9)] public List<BuildingSnapshot> PlacedBuildings = new List<BuildingSnapshot>();
    [DataMember(Name = "belt_paths", Order = 10)] public List<BeltSnapshot> BeltPaths = new List<BeltSnapshot>();
    [DataMember(Name = "vortex_inputs", Order = 11)] public List<VortexInputSnapshot> VortexInputs = new List<VortexInputSnapshot>();
    [DataMember(Name = "extractor_options", Order = 12)] public List<ExtractorOptionSnapshot> ExtractorOptions = new List<ExtractorOptionSnapshot>();
    [DataMember(Name = "island_transitions", Order = 13)] public List<IslandTransitionSnapshot> IslandTransitions = new List<IslandTransitionSnapshot>();
    [DataMember(Name = "available_actions", Order = 14)] public List<string> AvailableActions = new List<string>();
    [DataMember(Name = "relevant_machines", Order = 15)] public List<MachineSnapshot> RelevantMachines = new List<MachineSnapshot>();
    [DataMember(Name = "tutorial", Order = 16, EmitDefaultValue = false)] public TutorialSnapshot Tutorial;
    [DataMember(Name = "objectives", Order = 17)] public List<ObjectiveSnapshot> Objectives = new List<ObjectiveSnapshot>();
    [DataMember(Name = "save_id", Order = 18, EmitDefaultValue = false)] public string SaveId;
    [DataMember(Name = "episode_id", Order = 19, EmitDefaultValue = false)] public string EpisodeId;
    [DataMember(Name = "training_config_id", Order = 20, EmitDefaultValue = false)] public string TrainingConfigId;
    [DataMember(Name = "simulation_seconds", Order = 21)] public double? SimulationSeconds;
    [DataMember(Name = "world_building_count", Order = 22)] public int? WorldBuildingCount;
    [DataMember(Name = "world_factory_building_count", Order = 23)] public int? WorldFactoryBuildingCount;
}

[DataContract]
internal sealed class ObjectiveSnapshot
{
    // Shapez 1.3 uses UInt64 for both research costs and stored quantities.
    // Keep the existing integer contract and leave unrepresentable counts unknown.
    internal static int? ReadCount(object amount) => amount switch
    {
        ulong n when n <= int.MaxValue => (int)n,
        long n when n >= 0 && n <= int.MaxValue => (int)n,
        uint n when n <= int.MaxValue => (int)n,
        int n when n >= 0 => n,
        _ => null
    };

    [DataMember(Name = "identifier", Order = 1)] public string Identifier;
    [DataMember(Name = "target_shape", Order = 2)] public string TargetShape;
    [DataMember(Name = "current", Order = 3)] public int? Current;
    [DataMember(Name = "required", Order = 4)] public int Required;
    [DataMember(Name = "destination", Order = 5)] public string Destination;
    [DataMember(Name = "completed", Order = 6)] public bool? Completed;
}

[DataContract]
internal sealed class Coordinate
{
    [DataMember(Name = "x", Order = 1, IsRequired = true)] public int X;
    [DataMember(Name = "y", Order = 2, IsRequired = true)] public int Y;
    [DataMember(Name = "z", Order = 3, IsRequired = true)] public int Z;

    public string Key => X + ":" + Y + ":" + Z;

    public static Coordinate At(int x, int y, int z) => new Coordinate { X = x, Y = y, Z = z };
}

[DataContract]
internal sealed class TileSnapshot
{
    [DataMember(Name = "coordinate", Order = 1)] public Coordinate Coordinate;
    [DataMember(Name = "island_id", Order = 2, EmitDefaultValue = false)] public string IslandId;
    [DataMember(Name = "buildable", Order = 3)] public bool Buildable;
    [DataMember(Name = "resource_shape", Order = 4, EmitDefaultValue = false)] public string ResourceShape;
    [DataMember(Name = "building_kind", Order = 5, EmitDefaultValue = false)] public string BuildingKind;
    [DataMember(Name = "building_definition", Order = 6, EmitDefaultValue = false)] public string BuildingDefinition;
    [DataMember(Name = "building_orientation", Order = 7, EmitDefaultValue = false)] public string BuildingOrientation;
    [DataMember(Name = "belt_direction", Order = 8, EmitDefaultValue = false)] public string BeltDirection;
    [DataMember(Name = "extractor_placeable", Order = 9)] public bool ExtractorPlaceable;
    [DataMember(Name = "conveyor_placeable", Order = 10)] public bool ConveyorPlaceable;
    [DataMember(Name = "notch", Order = 11, EmitDefaultValue = false)] public string Notch;

    public static bool IsExtractorPlaceable(string resourceShape, bool occupied) =>
        !string.IsNullOrWhiteSpace(resourceShape) && !occupied;

    internal bool IsPlaceableExtractorAt(Coordinate coordinate) =>
        coordinate != null && Coordinate != null && Coordinate.Key == coordinate.Key &&
        ExtractorPlaceable && !string.IsNullOrWhiteSpace(ResourceShape) &&
        string.IsNullOrWhiteSpace(BuildingKind);
}

[DataContract]
internal sealed class BuildingSnapshot
{
    [DataMember(Name = "identifier", Order = 1)] public string Identifier;
    [DataMember(Name = "definition", Order = 2)] public string Definition;
    [DataMember(Name = "kind", Order = 3)] public string Kind;
    [DataMember(Name = "coordinate", Order = 4)] public Coordinate Coordinate;
    [DataMember(Name = "orientation", Order = 5)] public string Orientation;
    [DataMember(Name = "occupied_tiles", Order = 6)] public List<Coordinate> OccupiedTiles = new List<Coordinate>();
    [DataMember(Name = "output_coordinate", Order = 7, EmitDefaultValue = false)] public Coordinate OutputCoordinate;
    [DataMember(Name = "output_direction", Order = 8, EmitDefaultValue = false)] public string OutputDirection;
}

[DataContract]
internal sealed class BeltSnapshot
{
    [DataMember(Name = "coordinate", Order = 1)] public Coordinate Coordinate;
    [DataMember(Name = "definition", Order = 2)] public string Definition;
    [DataMember(Name = "orientation", Order = 3)] public string Orientation;
    [DataMember(Name = "output_direction", Order = 4, EmitDefaultValue = false)] public string OutputDirection;
}

[DataContract]
internal sealed class VortexInputSnapshot
{
    [DataMember(Name = "identifier", Order = 1)] public string Identifier;
    [DataMember(Name = "coordinate", Order = 2)] public Coordinate Coordinate;
    [DataMember(Name = "input_direction", Order = 3)] public string InputDirection;
}

[DataContract]
internal sealed class ExtractorOptionSnapshot
{
    [DataMember(Name = "coordinate", Order = 1)] public Coordinate Coordinate;
    [DataMember(Name = "orientation", Order = 2)] public string Orientation;
    [DataMember(Name = "output_coordinate", Order = 3)] public Coordinate OutputCoordinate;
    [DataMember(Name = "output_direction", Order = 4)] public string OutputDirection;
    [DataMember(Name = "resource_shape", Order = 5)] public string ResourceShape;
    [DataMember(Name = "resource_valid", Order = 6)] public bool ResourceValid;
    [DataMember(Name = "placement_valid", Order = 7)] public bool PlacementValid;
    [DataMember(Name = "occupied", Order = 8)] public bool Occupied;
}

[DataContract]
internal sealed class IslandTransitionSnapshot
{
    [DataMember(Name = "identifier", Order = 1)] public string Identifier;
    [DataMember(Name = "start", Order = 2)] public Coordinate Start;
    [DataMember(Name = "end", Order = 3)] public Coordinate End;
    [DataMember(Name = "kind", Order = 4)] public string Kind;
    [DataMember(Name = "source_island", Order = 5)] public string SourceIsland;
    [DataMember(Name = "destination_island", Order = 6)] public string DestinationIsland;
    [DataMember(Name = "direction", Order = 7)] public string Direction;
}

[DataContract]
internal sealed class MachineSnapshot
{
    [DataMember(Name = "kind", Order = 1)] public string Kind;
    [DataMember(Name = "available", Order = 2)] public bool Available;
    [DataMember(Name = "definition", Order = 3, EmitDefaultValue = false)] public string Definition;
    [DataMember(Name = "placement_initiator", Order = 4, EmitDefaultValue = false)] public string PlacementInitiator;
    [DataMember(Name = "toolbar_slot", Order = 5, EmitDefaultValue = false)] public int? ToolbarSlot;
    [DataMember(Name = "toolbar_path", Order = 6)] public List<int> ToolbarPath = new List<int>();
    [DataMember(Name = "operation", Order = 7)] public string Operation;
    [DataMember(Name = "connectors", Order = 8)] public List<MachineConnectorSnapshot> Connectors = new List<MachineConnectorSnapshot>();
    [DataMember(Name = "instances", Order = 9)] public List<MachineInstanceSnapshot> Instances = new List<MachineInstanceSnapshot>();
    [DataMember(Name = "footprint", Order = 10)] public List<Coordinate> Footprint = new List<Coordinate>();
}

[DataContract]
internal sealed class MachineConnectorSnapshot
{
    [DataMember(Name = "kind", Order = 1)] public string Kind;
    [DataMember(Name = "index", Order = 2)] public int Index;
    [DataMember(Name = "coordinate", Order = 3)] public Coordinate Coordinate;
    [DataMember(Name = "direction", Order = 4)] public string Direction;
    [DataMember(Name = "coordinate_space", Order = 5)] public string CoordinateSpace = "building_local_tile";
    [DataMember(Name = "role", Order = 6, EmitDefaultValue = false)] public string Role;
    [DataMember(Name = "floor", Order = 7)] public int Floor;
    [DataMember(Name = "occupied", Order = 8, EmitDefaultValue = false)] public bool? Occupied;
}

[DataContract]
internal sealed class MachineInstanceSnapshot
{
    [DataMember(Name = "identifier", Order = 1)] public string Identifier;
    [DataMember(Name = "coordinate", Order = 2)] public Coordinate Coordinate;
    [DataMember(Name = "orientation", Order = 3)] public string Orientation;
    [DataMember(Name = "footprint", Order = 4)] public List<Coordinate> Footprint = new List<Coordinate>();
    [DataMember(Name = "connectors", Order = 5)] public List<MachineConnectorSnapshot> Connectors = new List<MachineConnectorSnapshot>();
}

internal static class ObjectiveRegionPolicy
{
    // The current Stacker needs one elevated input route. Floor 2 Vortex slots remain factual
    // connector facts, but do not justify exporting the entire hub's third-floor tile plane.
    internal static readonly int[] AdditionalVortexFloors = { 1 };

    internal static bool IncludesExistingMachine(string kind) =>
        kind == "stacker" || kind == "half_destroyer";

    // A move or rotation can change the island, footprint or connector tiles to export.
    internal static string MachinePlacementKey(
        string kind, string definition, string island, int x, int y, int z, string rotation) =>
        IncludesExistingMachine(kind)
            ? island + ":" + definition + ":" + x + ":" + y + ":" + z + ":" + rotation
            : null;
}

[DataContract]
internal sealed class TutorialSnapshot
{
    [DataMember(Name = "step_identifier", Order = 1, EmitDefaultValue = false)] public string StepIdentifier;
    [DataMember(Name = "instruction", Order = 2, EmitDefaultValue = false)] public string Instruction;
}
