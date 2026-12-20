using System.Text;
using mapproj;

if (args.Length != 1)
{
    Console.Error.WriteLine(
        "usage: CompanionHarness request|snapshot|objective|multiple-objectives|extractor|transition|machine|half-destroyer|half-destroyer-placement|compound-shape|route|notch-route|same-floor-anchor|floor-rise|floor-descent|bounded-snapshot|active-objective-region|training|publication|actions");
    return 2;
}

if (args[0] == "publication" || args[0] == "actions") { FileConformance.Run(args[0]); return 0; }
if (args[0] == "training") { TrainingConformance.Run(); return 0; }

if (args[0] == "request")
{
    ActionRequest valid = new ActionRequest
    {
        SchemaVersion = "orielle.shapez2.action.1",
        RequestId = "action-request-test",
        Action = "place_conveyor_route",
        SourceRevision = "shapez2:test",
        ExpiresAt = "2030-01-01T00:00:00.000000Z",
        Parameters = new ActionParameters
        {
            Route = new List<Coordinate>
            {
                Coordinate.At(1, 2, 0),
                Coordinate.At(4, 2, 0),
                Coordinate.At(4, 0, 0)
            },
            StartDirection = "East",
            EndDirection = "North"
        }
    };
    ActionRequestValidator.Validate(valid);
    if (ActionRequestValidator.ExpandedRouteKeys(valid.Parameters.Route).Count != 6)
    {
        Console.Error.WriteLine("route control points were not expanded safely");
        return 1;
    }
    valid.Parameters.Route.Add(Coordinate.At(1, 0, 0));
    valid.Parameters.Route.Add(Coordinate.At(1, 2, 0));
    try
    {
        ActionRequestValidator.Validate(valid);
        Console.Error.WriteLine("looping route was accepted");
        return 1;
    }
    catch (FormatException) { }
    Console.WriteLine("request parser: passed");
    return 0;
}

if (args[0] == "snapshot")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        ExportTick = 3,
        ExportedAt = "2026-07-21T12:00:00.000000Z",
        GameAvailable = true,
        GameInstanceId = "game-test",
        Objective = new ObjectiveSnapshot
        {
            Identifier = "square-delivery",
            TargetShape = "RrRrRrRr",
            Current = 0,
            Required = 10,
            Destination = "Vortex"
        },
        Tiles = new List<TileSnapshot>
        {
            new TileSnapshot
            {
                Coordinate = Coordinate.At(1, 2, 0),
                IslandId = "source",
                Buildable = true,
                ResourceShape = "RrRrRrRr",
                ExtractorPlaceable = true,
                ConveyorPlaceable = false
            }
        },
        AvailableActions = new List<string> { "place_mini_miner", "place_conveyor_route" }
    };
    SnapshotJson.AssignRevision(snapshot);
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains("\"target_shape\":\"RrRrRrRr\"", StringComparison.Ordinal) ||
        !json.Contains("\"revision\":\"shapez2:", StringComparison.Ordinal) ||
        Encoding.UTF8.GetByteCount(json) >= 4096)
    {
        Console.Error.WriteLine("compact snapshot serialisation failed");
        return 1;
    }
    Console.WriteLine(
        "snapshot serialisation: passed (" + Encoding.UTF8.GetByteCount(json) + " bytes)");
    return 0;
}

if (args[0] == "objective")
{
    if (ObjectiveSnapshot.ReadCount(10UL) != 10 || ObjectiveSnapshot.ReadCount(0UL) != 0 ||
        ObjectiveSnapshot.ReadCount((ulong)int.MaxValue) != int.MaxValue ||
        ObjectiveSnapshot.ReadCount((ulong)int.MaxValue + 1) != null ||
        ObjectiveSnapshot.ReadCount(ulong.MaxValue) != null || ObjectiveSnapshot.ReadCount(null) != null ||
        ObjectiveSnapshot.ReadCount(2L) != 2 || ObjectiveSnapshot.ReadCount(3U) != 3 ||
        ObjectiveSnapshot.ReadCount(4) != 4 || ObjectiveSnapshot.ReadCount(-1L) != null)
        throw new Exception("Unexpected native research quantity");

    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        Objective = new ObjectiveSnapshot
        {
            Identifier = "MS1_ClassicOnboarding",
            TargetShape = "RrRrRrRr",
            Current = 0,
            Required = 10,
            Destination = "Vortex"
        }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains("\"identifier\":\"MS1_ClassicOnboarding\"", StringComparison.Ordinal) ||
        !json.Contains("\"target_shape\":\"RrRrRrRr\"", StringComparison.Ordinal) ||
        !json.Contains("\"current\":0", StringComparison.Ordinal) ||
        !json.Contains("\"required\":10", StringComparison.Ordinal) ||
        !json.Contains("\"destination\":\"Vortex\"", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("ordinary objective serialisation failed");
        return 1;
    }
    Console.WriteLine("ordinary objective serialisation: passed");
    return 0;
}

if (args[0] == "multiple-objectives")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        Objectives = new List<ObjectiveSnapshot>
        {
            new ObjectiveSnapshot
            {
                Identifier = "MS2_ClassicOnboarding:line:0",
                TargetShape = "RuRuRuRu",
                Current = 0,
                Required = 60,
                Destination = "Vortex"
            },
            new ObjectiveSnapshot
            {
                Identifier = "MS2_ClassicOnboarding:line:1",
                TargetShape = "RrRr----:CuCu----",
                Current = 0,
                Required = 120,
                Destination = "Vortex"
            }
        }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (json.Contains("\"objective\":", StringComparison.Ordinal) ||
        !json.Contains("\"objectives\":[", StringComparison.Ordinal) ||
        !json.Contains("\"identifier\":\"MS2_ClassicOnboarding:line:0\"", StringComparison.Ordinal) ||
        !json.Contains("\"identifier\":\"MS2_ClassicOnboarding:line:1\"", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("multiple active objectives were not preserved");
        return 1;
    }
    Console.WriteLine("multiple active objective serialisation: passed");
    return 0;
}

if (args[0] == "extractor")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        Tiles = new List<TileSnapshot>
        {
            new TileSnapshot
            {
                Coordinate = Coordinate.At(2, 3, 0),
                ResourceShape = "RrRrRrRr",
                ExtractorPlaceable = true
            },
            new TileSnapshot
            {
                Coordinate = Coordinate.At(3, 3, 0),
                ResourceShape = "RrRrRrRr",
                BuildingKind = "mini_miner",
                ExtractorPlaceable = false
            }
        }
    };
    if (!TileSnapshot.IsExtractorPlaceable("RrRrRrRr", false) ||
        TileSnapshot.IsExtractorPlaceable("RrRrRrRr", true) ||
        TileSnapshot.IsExtractorPlaceable(null, false) ||
        !snapshot.Tiles.Exists(item =>
            item.IsPlaceableExtractorAt(Coordinate.At(2, 3, 0))) ||
        snapshot.Tiles.Exists(item =>
            item.IsPlaceableExtractorAt(Coordinate.At(3, 3, 0))) ||
        snapshot.Tiles.Exists(item =>
            item.IsPlaceableExtractorAt(Coordinate.At(4, 3, 0))))
    {
        Console.Error.WriteLine("extractor-placeable facts or action authority diverged");
        return 1;
    }
    Console.WriteLine("extractor-placeable facts: passed");
    return 0;
}

if (args[0] == "transition")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        IslandTransitions = new List<IslandTransitionSnapshot>
        {
            new IslandTransitionSnapshot
            {
                Identifier = "notch:3:4:0:3:1:0",
                Start = Coordinate.At(3, 4, 0),
                End = Coordinate.At(3, 1, 0),
                Kind = "native_space_belt_notch_gap",
                SourceIsland = "resource-island",
                DestinationIsland = "hub-island",
                Direction = "North"
            }
        }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains("\"source_island\":\"resource-island\"", StringComparison.Ordinal) ||
        !json.Contains("\"destination_island\":\"hub-island\"", StringComparison.Ordinal) ||
        !json.Contains("\"direction\":\"North\"", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("island transition serialisation failed");
        return 1;
    }
    Console.WriteLine("island transition serialisation: passed");
    return 0;
}

if (args[0] == "machine")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        RelevantMachines = new List<MachineSnapshot>
        {
            new MachineSnapshot
            {
                Kind = "stacker",
                Available = true,
                Definition = "StackerDefaultVariant",
                PlacementInitiator = "StackerPlacementInitiator",
                ToolbarSlot = 3,
                ToolbarPath = new List<int> { 1, 2 },
                Operation = "stack_layers",
                Connectors = new List<MachineConnectorSnapshot>
                {
                    new MachineConnectorSnapshot
                    {
                        Kind = "input",
                        Index = 0,
                        Coordinate = Coordinate.At(0, 0, 0),
                        Direction = "West",
                        Role = "lower_input",
                        Floor = 0
                    },
                    new MachineConnectorSnapshot
                    {
                        Kind = "input",
                        Index = 1,
                        Coordinate = Coordinate.At(0, 0, 1),
                        Direction = "West",
                        Role = "upper_input",
                        Floor = 1
                    },
                    new MachineConnectorSnapshot
                    {
                        Kind = "output",
                        Index = 0,
                        Coordinate = Coordinate.At(1, 0, 0),
                        Direction = "East",
                        Role = "output",
                        Floor = 0
                    }
                },
                Instances = new List<MachineInstanceSnapshot>
                {
                    new MachineInstanceSnapshot
                    {
                        Identifier = "StackerDefaultVariant:7:4:0",
                        Coordinate = Coordinate.At(7, 4, 0),
                        Orientation = "NoRotate",
                        Footprint = new List<Coordinate>
                        {
                            Coordinate.At(7, 4, 0), Coordinate.At(7, 4, 1)
                        },
                        Connectors = new List<MachineConnectorSnapshot>
                        {
                            new MachineConnectorSnapshot
                            {
                                Kind = "input", Index = 0,
                                Coordinate = Coordinate.At(6, 4, 0), Direction = "East",
                                CoordinateSpace = "world_route_tile", Role = "lower_input",
                                Floor = 0, Occupied = false
                            },
                            new MachineConnectorSnapshot
                            {
                                Kind = "input", Index = 1,
                                Coordinate = Coordinate.At(6, 4, 1), Direction = "East",
                                CoordinateSpace = "world_route_tile", Role = "upper_input",
                                Floor = 1, Occupied = false
                            },
                            new MachineConnectorSnapshot
                            {
                                Kind = "output", Index = 0,
                                Coordinate = Coordinate.At(8, 4, 0), Direction = "East",
                                CoordinateSpace = "world_route_tile", Role = "output",
                                Floor = 0, Occupied = false
                            }
                        }
                    }
                }
            }
        }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains("\"kind\":\"stacker\"", StringComparison.Ordinal) ||
        !json.Contains("\"available\":true", StringComparison.Ordinal) ||
        !json.Contains("\"toolbar_slot\":3", StringComparison.Ordinal) ||
        !json.Contains("\"operation\":\"stack_layers\"", StringComparison.Ordinal) ||
        !json.Contains("\"role\":\"lower_input\"", StringComparison.Ordinal) ||
        !json.Contains("\"role\":\"upper_input\"", StringComparison.Ordinal) ||
        !json.Contains("\"coordinate_space\":\"world_route_tile\"", StringComparison.Ordinal) ||
        !json.Contains("\"direction\":\"East\",\"coordinate_space\":\"world_route_tile\",\"role\":\"output\"", StringComparison.Ordinal) ||
        !json.Contains("\"role\":\"output\",\"floor\":0,\"occupied\":false", StringComparison.Ordinal) ||
        !json.Contains("\"occupied\":false", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("unlocked-machine serialisation failed");
        return 1;
    }
    Console.WriteLine("unlocked-machine serialisation: passed");
    return 0;
}

if (args[0] == "compound-shape")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        Objective = new ObjectiveSnapshot
        {
            Identifier = "MS2_ClassicOnboarding",
            TargetShape = "RrRrRrRr:CuCuCuCu",
            Current = 0,
            Required = 60,
            Destination = "Vortex"
        }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains(
            "\"target_shape\":\"RrRrRrRr:CuCuCuCu\"",
            StringComparison.Ordinal) ||
        !json.Contains("\"required\":60", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("compound-shape serialisation failed");
        return 1;
    }
    Console.WriteLine("compound-shape serialisation: passed");
    return 0;
}

if (args[0] == "half-destroyer")
{
    GameSnapshot snapshot = new GameSnapshot
    {
        GameAvailable = true,
        RelevantMachines = new List<MachineSnapshot>
        {
            new MachineSnapshot
            {
                Kind = "half_destroyer",
                Available = true,
                Definition = "CutterHalfVariant",
                PlacementInitiator = "HalfDestroyerPlacementInitiator",
                ToolbarSlot = 5,
                Operation = "remove_west_half",
                Footprint = new List<Coordinate> { Coordinate.At(0, 0, 0) },
                Connectors = new List<MachineConnectorSnapshot>
                {
                    new MachineConnectorSnapshot
                    {
                        Kind = "input", Index = 0, Coordinate = Coordinate.At(0, 0, 0),
                        Direction = "West", Role = "input", Floor = 0
                    },
                    new MachineConnectorSnapshot
                    {
                        Kind = "output", Index = 0, Coordinate = Coordinate.At(0, 0, 0),
                        Direction = "East", Role = "output", Floor = 0
                    }
                }
            }
        },
        AvailableActions = new List<string> { "place_half_destroyer" }
    };
    string json = SnapshotJson.Serialise(snapshot);
    if (!json.Contains("\"operation\":\"remove_west_half\"", StringComparison.Ordinal) ||
        !json.Contains("\"placement_initiator\":\"HalfDestroyerPlacementInitiator\"", StringComparison.Ordinal) ||
        !json.Contains("\"footprint\":[{\"x\":0,\"y\":0,\"z\":0}]", StringComparison.Ordinal) ||
        !json.Contains("\"available_actions\":[\"place_half_destroyer\"]", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("Half Destroyer facts were not serialised");
        return 1;
    }
    Console.WriteLine("Half Destroyer connector and footprint facts: passed");
    return 0;
}

if (args[0] == "half-destroyer-placement")
{
    ActionRequestValidator.Validate(new ActionRequest
    {
        SchemaVersion = "orielle.shapez2.action.1",
        RequestId = "action-half-destroyer-test",
        Action = "place_half_destroyer",
        SourceRevision = "shapez2:test",
        ExpiresAt = "2030-01-01T00:00:00.000000Z",
        Parameters = new ActionParameters
        {
            Coordinate = Coordinate.At(4, 5, 0),
            Orientation = "RotateCW"
        }
    });
    Console.WriteLine("Half Destroyer placement envelope: passed");
    return 0;
}

if (args[0] == "same-floor-anchor")
{
    ActionParameters parameters = new ActionParameters
    {
        Route = new List<Coordinate>
        {
            Coordinate.At(0, 0, 0),
            Coordinate.At(2, 0, 0),
            Coordinate.At(2, 3, 0)
        },
        StartDirection = "East",
        EndDirection = "South",
        RouteControls = new List<RouteControlAction>
        {
            new RouteControlAction
            {
                Coordinate = Coordinate.At(0, 0, 0), Kind = "continue", Direction = "East"
            },
            new RouteControlAction
            {
                Coordinate = Coordinate.At(2, 0, 0), Kind = "turn", Direction = "South"
            },
            new RouteControlAction
            {
                Coordinate = Coordinate.At(2, 3, 0), Kind = "continue", Direction = "South"
            }
        }
    };
    ActionRequestValidator.Validate(new ActionRequest
    {
        SchemaVersion = "orielle.shapez2.action.1",
        RequestId = "action-turn-test",
        Action = "place_conveyor_route",
        SourceRevision = "shapez2:test",
        ExpiresAt = "2030-01-01T00:00:00.000000Z",
        Parameters = parameters
    });
    NativeConveyorRouteEncoding encoding = ConveyorRouteEncoding.Build(
        parameters, Array.Empty<IslandTransitionSnapshot>());
    if (encoding.Segments.Count != 2 ||
        encoding.Segments[0].End.Key != "2:0:0" ||
        encoding.Segments[1].Start.Key != "2:0:0")
    {
        Console.Error.WriteLine("same-floor turn anchor was not encoded in the ordinary path");
        return 1;
    }
    Console.WriteLine("same-floor anchor encoding: passed");
    return 0;
}

if (args[0] == "floor-rise" || args[0] == "floor-descent")
{
    bool rise = args[0] == "floor-rise";
    int startFloor = rise ? 0 : 1;
    int endFloor = rise ? 1 : 0;
    ActionParameters parameters = new ActionParameters
    {
        Route = new List<Coordinate>
        {
            Coordinate.At(0, 0, startFloor),
            Coordinate.At(2, 0, startFloor),
            Coordinate.At(2, 0, endFloor),
            Coordinate.At(4, 0, endFloor)
        },
        StartDirection = "East",
        EndDirection = "East",
        RouteControls = new List<RouteControlAction>
        {
            new RouteControlAction
            {
                Coordinate = Coordinate.At(0, 0, startFloor),
                Kind = "continue",
                Direction = "East"
            },
            new RouteControlAction
            {
                Coordinate = Coordinate.At(2, 0, startFloor),
                Kind = rise ? "floor_up" : "floor_down",
                Direction = "East"
            },
            new RouteControlAction
            {
                Coordinate = Coordinate.At(4, 0, endFloor),
                Kind = "continue",
                Direction = "East"
            }
        }
    };
    ActionRequestValidator.Validate(new ActionRequest
    {
        SchemaVersion = "orielle.shapez2.action.1",
        RequestId = rise ? "action-rise-test" : "action-descent-test",
        Action = "place_conveyor_route_elevated",
        SourceRevision = "shapez2:test",
        ExpiresAt = "2030-01-01T00:00:00.000000Z",
        Parameters = parameters
    });
    NativeConveyorRouteEncoding encoding = ConveyorRouteEncoding.Build(
        parameters, Array.Empty<IslandTransitionSnapshot>());
    if (encoding.Segments.Count != 2 ||
        encoding.Segments[0].Start.Key != $"0:0:{startFloor}" ||
        encoding.Segments[0].End.Key != $"2:0:{startFloor}" ||
        encoding.Segments[1].Start.Key != $"2:0:{endFloor}" ||
        encoding.Segments[1].End.Key != $"4:0:{endFloor}" ||
        encoding.FloorTransitionIdentifiers.Count != 1 ||
        encoding.FloorTransitions.Count != 1 ||
        !encoding.RequestedCoordinateKeys.Contains($"2:0:{startFloor}") ||
        !encoding.RequestedCoordinateKeys.Contains($"2:0:{endFloor}"))
    {
        Console.Error.WriteLine("floor-control route was not encoded as two native floors");
        return 1;
    }
    NativePlacementFact lift = new NativePlacementFact
    {
        Coordinate = Coordinate.At(2, 0, startFloor),
        Definition = "BeltLift1LayerInternalVariant",
        DefinitionType = "Lift1LayerMetaBuildingDefinition"
    };
    NativePlacementFact belt = new NativePlacementFact
    {
        Coordinate = Coordinate.At(2, 0, startFloor),
        Definition = "BeltDefaultForwardInternalVariant",
        DefinitionType = "BeltBuildingDefinition"
    };
    if (!ConveyorLiftRealisation.HasAll(
            new List<NativePlacementFact> { lift }, encoding.FloorTransitions) ||
        ConveyorLiftRealisation.HasAll(
            new List<NativePlacementFact> { belt }, encoding.FloorTransitions))
    {
        Console.Error.WriteLine("native lift realisation guard did not distinguish a lift");
        return 1;
    }
    Console.WriteLine(
        rise
            ? "floor-rise encoding and lift realisation: passed"
            : "floor-descent encoding and lift realisation: passed");
    return 0;
}

if (args[0] == "bounded-snapshot")
{
    if (ObjectiveRegionPolicy.AdditionalVortexFloors.Length != 1 ||
        ObjectiveRegionPolicy.AdditionalVortexFloors[0] != 1)
    {
        Console.Error.WriteLine("objective region exported unnecessary upper floor planes");
        return 1;
    }
    Console.WriteLine("bounded snapshot floors: passed (ground plus required upper floor)");
    return 0;
}

if (args[0] == "active-objective-region")
{
    string Placement(string kind, int x = 0, int y = 0, int z = 0, string rotation = "NoRotate",
        string island = "hub", string definition = "default") =>
        ObjectiveRegionPolicy.MachinePlacementKey(kind, definition, island, x, y, z, rotation);
    if (Placement("cutter") != null || Placement("conveyor") != null)
    {
        Console.Error.WriteLine("unrelated building invalidated the active objective region");
        return 1;
    }
    foreach (string kind in new[] { "stacker", "half_destroyer" })
    {
        string original = Placement(kind);
        if (original == null || original != Placement(kind) ||
            original == Placement(kind, x: 1) || original == Placement(kind, y: 1) ||
            original == Placement(kind, z: 1) || original == Placement(kind, rotation: "RotateCW") ||
            original == Placement(kind, island: "source") || original == Placement(kind, definition: "other"))
        {
            Console.Error.WriteLine("stale or unstable region key for " + kind);
            return 1;
        }
    }
    Console.WriteLine("active-objective region machine policy: passed");
    return 0;
}

if (args[0] == "route" || args[0] == "notch-route")
{
    ActionParameters parameters = new ActionParameters
    {
        Route = new List<Coordinate>
        {
            Coordinate.At(-14, 45, 0),
            Coordinate.At(-12, 45, 0),
            Coordinate.At(-12, 42, 0),
            Coordinate.At(-12, 37, 0),
            Coordinate.At(-12, 20, 0),
            Coordinate.At(-22, 20, 0),
            Coordinate.At(-22, 8, 0),
            Coordinate.At(-21, 8, 0)
        },
        StartDirection = "East",
        EndDirection = "East"
    };
    IslandTransitionSnapshot transition = new IslandTransitionSnapshot
    {
        Identifier = "notch:-12:42:0:-12:37:0",
        Start = Coordinate.At(-12, 42, 0),
        End = Coordinate.At(-12, 37, 0),
        Kind = "native_space_belt_notch_gap",
        SourceIsland = "resource-island",
        DestinationIsland = "hub-island",
        Direction = "North"
    };
    NativeConveyorRouteEncoding encoding = ConveyorRouteEncoding.Build(
        parameters,
        new List<IslandTransitionSnapshot> { transition });
    if (encoding.Segments.Count != 5 ||
        encoding.Segments[1].Start.Key != "-12:45:0" ||
        encoding.Segments[1].End.Key != "-12:20:0" ||
        encoding.Segments[1].Direction != "North")
    {
        Console.Error.WriteLine("conveyor control segments were encoded incorrectly");
        return 1;
    }
    if (args[0] == "route")
    {
        Console.WriteLine("conveyor route encoding: passed");
        return 0;
    }
    if (encoding.TransitionIdentifiers.Count != 1 ||
        encoding.Segments[1].TransitionIdentifiers.Count != 1 ||
        encoding.RequestedCoordinateKeys.Contains("-12:41:0") ||
        encoding.RequestedCoordinateKeys.Contains("-12:38:0") ||
        !encoding.RequestedCoordinateKeys.Contains("-12:42:0") ||
        !encoding.RequestedCoordinateKeys.Contains("-12:37:0"))
    {
        Console.Error.WriteLine("notch transition was encoded as ordinary void conveyor tiles");
        return 1;
    }
    Console.WriteLine("notch-transition encoding: passed");
    return 0;
}

Console.Error.WriteLine("unknown harness mode");
return 2;
