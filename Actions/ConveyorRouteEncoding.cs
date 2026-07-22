using System;
using System.Collections.Generic;

namespace mapproj;

internal sealed class NativeConveyorRouteSegment
{
    public Coordinate Start;
    public Coordinate End;
    public string Direction;
    public string StartDirection;
    public string EndDirection;
    public List<string> TransitionIdentifiers = new List<string>();
}

internal sealed class NativeConveyorRouteEncoding
{
    public List<NativeConveyorRouteSegment> Segments = new List<NativeConveyorRouteSegment>();
    public HashSet<string> RequestedCoordinateKeys = new HashSet<string>(StringComparer.Ordinal);
    public List<string> TransitionIdentifiers = new List<string>();
    public List<string> FloorTransitionIdentifiers = new List<string>();
    public List<FloorTransitionAction> FloorTransitions = new List<FloorTransitionAction>();
}

internal sealed class NativePlacementFact
{
    public Coordinate Coordinate;
    public string Definition;
    public string DefinitionType;
}

internal static class ConveyorRouteControls
{
    public static IReadOnlyList<FloorTransitionAction> ResolveFloorTransitions(
        ActionParameters parameters)
    {
        if (parameters.RouteControls != null && parameters.FloorTransitions != null)
            throw new FormatException("route controls and legacy floor transitions cannot be mixed");
        if (parameters.RouteControls == null)
            return parameters.FloorTransitions == null
                ? Array.Empty<FloorTransitionAction>()
                : parameters.FloorTransitions;
        List<FloorTransitionAction> transitions = new List<FloorTransitionAction>();
        for (int index = 0; index < parameters.RouteControls.Count; index++)
        {
            RouteControlAction control = parameters.RouteControls[index];
            if (control?.Kind != "floor_up" && control?.Kind != "floor_down") continue;
            int routeIndex = IndexOf(parameters.Route, control.Coordinate);
            if (routeIndex < 0 || routeIndex >= parameters.Route.Count - 1)
                throw new FormatException("floor control is not anchored in the route");
            int offset = control.Kind == "floor_up" ? 1 : -1;
            Coordinate end = parameters.Route[routeIndex + 1];
            if (end.X != control.Coordinate.X || end.Y != control.Coordinate.Y ||
                end.Z != control.Coordinate.Z + offset)
                throw new FormatException("floor control does not match the next route coordinate");
            transitions.Add(new FloorTransitionAction
            {
                Start = control.Coordinate,
                End = end,
                Direction = control.Direction
            });
        }
        return transitions;
    }

    public static void Validate(
        ActionParameters parameters,
        IReadOnlyList<FloorTransitionAction> transitions)
    {
        if (parameters.RouteControls == null) return;
        if (parameters.RouteControls.Count < 2 ||
            parameters.RouteControls.Count > parameters.Route.Count + 8)
            throw new FormatException("invalid conveyor route controls");
        int previousRouteIndex = -1;
        HashSet<int> turnIndices = new HashSet<int>();
        HashSet<int> floorIndices = new HashSet<int>();
        for (int controlIndex = 0;
             controlIndex < parameters.RouteControls.Count;
             controlIndex++)
        {
            RouteControlAction control = parameters.RouteControls[controlIndex];
            if (control == null || !ActionRequestValidator.IsDirection(control.Direction) ||
                (control.Kind != "continue" && control.Kind != "turn" &&
                 control.Kind != "floor_up" && control.Kind != "floor_down"))
                throw new FormatException("invalid conveyor route control");
            ValidateControlCoordinate(control.Coordinate);
            int routeIndex = IndexOf(parameters.Route, control.Coordinate, previousRouteIndex + 1);
            if (routeIndex < 0)
                throw new FormatException("route controls are not ordered route anchors");
            previousRouteIndex = routeIndex;
            if (control.Kind == "continue")
            {
                if (routeIndex != 0 && routeIndex != parameters.Route.Count - 1)
                    throw new FormatException("continue controls are only valid at route ends");
                continue;
            }
            if (routeIndex <= 0 || routeIndex >= parameters.Route.Count - 1)
                throw new FormatException("route anchor must be internal");
            if (control.Kind == "turn")
            {
                string incoming = DirectionBetween(
                    parameters.Route[routeIndex - 1], parameters.Route[routeIndex]);
                string outgoing = DirectionBetween(
                    parameters.Route[routeIndex], parameters.Route[routeIndex + 1]);
                if (incoming == null || outgoing == null || incoming == outgoing ||
                    outgoing != control.Direction || !turnIndices.Add(routeIndex))
                    throw new FormatException("turn control does not match a route turn");
            }
            else if (!floorIndices.Add(routeIndex))
                throw new FormatException("duplicate floor control");
        }
        if (parameters.RouteControls[0].Kind != "continue" ||
            parameters.RouteControls[0].Coordinate.Key != parameters.Route[0].Key ||
            parameters.RouteControls[parameters.RouteControls.Count - 1].Kind != "continue" ||
            parameters.RouteControls[parameters.RouteControls.Count - 1].Coordinate.Key !=
                parameters.Route[parameters.Route.Count - 1].Key)
            throw new FormatException("route controls must preserve both route ends");
        for (int index = 1; index < parameters.Route.Count; index++)
        {
            Coordinate before = parameters.Route[index - 1];
            Coordinate current = parameters.Route[index];
            if (before.Z != current.Z)
            {
                if (!floorIndices.Contains(index - 1))
                    throw new FormatException("route floor change has no floor anchor");
                continue;
            }
            if (index >= parameters.Route.Count - 1) continue;
            string incoming = DirectionBetween(before, current);
            string outgoing = DirectionBetween(current, parameters.Route[index + 1]);
            if (incoming != null && outgoing != null && incoming != outgoing &&
                !turnIndices.Contains(index))
                throw new FormatException("route turn has no turn anchor");
        }
        if (transitions.Count != floorIndices.Count)
            throw new FormatException("route floor controls are inconsistent");
    }

    private static int IndexOf(
        IReadOnlyList<Coordinate> route,
        Coordinate coordinate,
        int start = 0)
    {
        if (route == null || coordinate == null) return -1;
        for (int index = Math.Max(0, start); index < route.Count; index++)
            if (route[index]?.Key == coordinate.Key) return index;
        return -1;
    }

    private static void ValidateControlCoordinate(Coordinate coordinate)
    {
        if (coordinate == null || coordinate.Z < short.MinValue || coordinate.Z > short.MaxValue)
            throw new FormatException("invalid route control coordinate");
    }

    private static string DirectionBetween(Coordinate start, Coordinate end)
    {
        if (start == null || end == null || start.Z != end.Z) return null;
        if (end.X > start.X && end.Y == start.Y) return "East";
        if (end.X < start.X && end.Y == start.Y) return "West";
        if (end.Y > start.Y && end.X == start.X) return "South";
        if (end.Y < start.Y && end.X == start.X) return "North";
        return null;
    }
}

internal static class ConveyorLiftRealisation
{
    public static bool HasAll(
        IReadOnlyList<NativePlacementFact> placements,
        IReadOnlyList<FloorTransitionAction> transitions)
    {
        if (transitions == null || transitions.Count == 0) return false;
        for (int transitionIndex = 0; transitionIndex < transitions.Count; transitionIndex++)
        {
            FloorTransitionAction transition = transitions[transitionIndex];
            bool found = false;
            for (int placementIndex = 0; placementIndex < placements.Count; placementIndex++)
            {
                NativePlacementFact placement = placements[placementIndex];
                bool atAnchor = placement?.Coordinate?.Key == transition.Start?.Key ||
                                placement?.Coordinate?.Key == transition.End?.Key;
                bool lift = placement?.Definition?.IndexOf(
                                "Lift", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            placement?.DefinitionType?.IndexOf(
                                "Lift", StringComparison.OrdinalIgnoreCase) >= 0;
                if (!atAnchor || !lift) continue;
                found = true;
                break;
            }
            if (!found) return false;
        }
        return true;
    }
}

internal static class ConveyorRouteEncoding
{
    public static NativeConveyorRouteEncoding Build(
        ActionParameters parameters,
        IReadOnlyList<IslandTransitionSnapshot> availableTransitions)
    {
        if (parameters?.Route == null || parameters.Route.Count < 2)
            throw new FormatException("conveyor route requires at least two coordinates");

        IReadOnlyList<FloorTransitionAction> floorTransitions =
            ConveyorRouteControls.ResolveFloorTransitions(parameters);
        List<string> edgeDirections = new List<string>();
        Dictionary<int, string> transitionAtEdge = new Dictionary<int, string>();
        HashSet<int> floorTransitionEdges = new HashSet<int>();
        NativeConveyorRouteEncoding result = new NativeConveyorRouteEncoding();
        result.RequestedCoordinateKeys.Add(parameters.Route[0].Key);
        for (int index = 1; index < parameters.Route.Count; index++)
        {
            Coordinate start = parameters.Route[index - 1];
            Coordinate end = parameters.Route[index];
            FloorTransitionAction floorTransition = FindFloorTransition(
                start,
                end,
                floorTransitions);
            if (floorTransition != null)
            {
                edgeDirections.Add(floorTransition.Direction);
                floorTransitionEdges.Add(index - 1);
                string identifier = "floor:" + start.Key + ":" + end.Key;
                result.FloorTransitionIdentifiers.Add(identifier);
                result.FloorTransitions.Add(floorTransition);
                result.RequestedCoordinateKeys.Add(end.Key);
                continue;
            }
            string direction = DirectionBetween(start, end);
            edgeDirections.Add(direction);
            IslandTransitionSnapshot transition = FindTransition(
                start,
                end,
                direction,
                availableTransitions);
            if (transition != null)
            {
                transitionAtEdge.Add(index - 1, transition.Identifier);
                result.TransitionIdentifiers.Add(transition.Identifier);
                // A native notch transition has no ordinary conveyor coordinates in the void.
                // Path placement spans the paired notches and the game's notch processor replaces
                // the endpoints with sender and receiver ports.
                result.RequestedCoordinateKeys.Add(end.Key);
            }
            else
            {
                AddOrdinarySegmentCoordinates(result.RequestedCoordinateKeys, start, end);
            }
        }

        List<int> boundaries = new List<int> { 0 };
        for (int edge = 0; edge < edgeDirections.Count; edge++)
            if (floorTransitionEdges.Contains(edge))
            {
                AddBoundary(boundaries, edge);
                AddBoundary(boundaries, edge + 1);
            }
        for (int edge = 1; edge < edgeDirections.Count; edge++)
            if (!floorTransitionEdges.Contains(edge) &&
                !floorTransitionEdges.Contains(edge - 1) &&
                !string.Equals(
                    edgeDirections[edge], edgeDirections[edge - 1], StringComparison.Ordinal))
                AddBoundary(boundaries, edge);
        AddBoundary(boundaries, parameters.Route.Count - 1);
        boundaries.Sort();

        string incoming = parameters.StartDirection;
        for (int index = 1; index < boundaries.Count; index++)
        {
            int startIndex = boundaries[index - 1];
            int endIndex = boundaries[index];
            if (endIndex == startIndex + 1 && floorTransitionEdges.Contains(startIndex))
            {
                incoming = edgeDirections[startIndex];
                continue;
            }
            string direction = edgeDirections[startIndex];
            NativeConveyorRouteSegment segment = new NativeConveyorRouteSegment
            {
                Start = parameters.Route[startIndex],
                End = parameters.Route[endIndex],
                Direction = direction,
                StartDirection = incoming,
                EndDirection = index == boundaries.Count - 1
                    ? parameters.EndDirection
                    : direction
            };
            for (int edge = startIndex; edge < endIndex; edge++)
                if (transitionAtEdge.TryGetValue(edge, out string identifier))
                    segment.TransitionIdentifiers.Add(identifier);
            result.Segments.Add(segment);
            incoming = direction;
        }
        return result;
    }

    private static void AddBoundary(ICollection<int> boundaries, int value)
    {
        if (!boundaries.Contains(value)) boundaries.Add(value);
    }

    private static FloorTransitionAction FindFloorTransition(
        Coordinate start,
        Coordinate end,
        IReadOnlyList<FloorTransitionAction> transitions)
    {
        if (start.Z == end.Z) return null;
        if (transitions == null) return null;
        FloorTransitionAction matched = null;
        for (int index = 0; index < transitions.Count; index++)
        {
            FloorTransitionAction candidate = transitions[index];
            if (candidate?.Start?.Key != start.Key || candidate.End?.Key != end.Key) continue;
            if (matched != null)
                throw new FormatException("route floor transition is ambiguous");
            matched = candidate;
        }
        if (matched == null)
            throw new FormatException("route contains an undeclared floor transition");
        return matched;
    }

    private static IslandTransitionSnapshot FindTransition(
        Coordinate start,
        Coordinate end,
        string direction,
        IReadOnlyList<IslandTransitionSnapshot> transitions)
    {
        if (transitions == null) return null;
        IslandTransitionSnapshot matched = null;
        for (int index = 0; index < transitions.Count; index++)
        {
            IslandTransitionSnapshot candidate = transitions[index];
            if (candidate?.Start?.Key != start.Key || candidate.End?.Key != end.Key) continue;
            if (!string.Equals(
                    candidate.Kind,
                    "native_space_belt_notch_gap",
                    StringComparison.Ordinal) ||
                !string.Equals(candidate.Direction, direction, StringComparison.Ordinal))
                throw new FormatException("route transition contradicts the current snapshot");
            if (matched != null)
                throw new FormatException("route transition is ambiguous in the current snapshot");
            matched = candidate;
        }
        return matched;
    }

    private static void AddOrdinarySegmentCoordinates(
        ISet<string> coordinates,
        Coordinate start,
        Coordinate end)
    {
        int distance = Math.Abs(end.X - start.X) + Math.Abs(end.Y - start.Y);
        int stepX = Math.Sign(end.X - start.X);
        int stepY = Math.Sign(end.Y - start.Y);
        for (int step = 1; step <= distance; step++)
            coordinates.Add(Coordinate.At(
                start.X + step * stepX,
                start.Y + step * stepY,
                start.Z).Key);
    }

    private static string DirectionBetween(Coordinate start, Coordinate end)
    {
        int dx = end.X - start.X;
        int dy = end.Y - start.Y;
        if (dx > 0 && dy == 0 && start.Z == end.Z) return "East";
        if (dx < 0 && dy == 0 && start.Z == end.Z) return "West";
        if (dx == 0 && dy > 0 && start.Z == end.Z) return "South";
        if (dx == 0 && dy < 0 && start.Z == end.Z) return "North";
        throw new FormatException("route contains a non-cardinal segment");
    }
}
