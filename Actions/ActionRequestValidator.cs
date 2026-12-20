using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace mapproj;

internal static class ActionRequestValidator
{
    private const int MaximumExpandedRouteTiles = 4096;

    private static readonly Regex RequestId = new Regex(
        "^action-[a-zA-Z0-9][a-zA-Z0-9._-]{0,127}$",
        RegexOptions.CultureInvariant);

    public static void Validate(ActionRequest request)
    {
        if (request == null || (request.SchemaVersion != "orielle.shapez2.action.1" && request.SchemaVersion != "orielle.shapez2.action.2") ||
            !RequestId.IsMatch(request.RequestId ?? string.Empty) ||
            string.IsNullOrWhiteSpace(request.SourceRevision) ||
            request.Parameters == null)
            throw new FormatException("invalid action envelope");
        if (!DateTime.TryParse(
                request.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal,
                out _))
            throw new FormatException("invalid action expiry");
        if (request.SchemaVersion == "orielle.shapez2.action.2" &&
            (string.IsNullOrWhiteSpace(request.GameInstanceId) || string.IsNullOrWhiteSpace(request.EpisodeId) ||
             string.IsNullOrWhiteSpace(request.SaveId) || string.IsNullOrWhiteSpace(request.TrainingConfigId)))
            throw new FormatException("training action identity is required");
        switch (request.Action)
        {
            case "place_mini_miner":
            case "place_half_destroyer":
                ValidateSingleBuilding(request.Parameters);
                break;
            case "place_conveyor_route":
                ValidateConveyor(request.Parameters, false);
                break;
            case "place_conveyor_route_elevated":
                ValidateConveyor(request.Parameters, true);
                break;
            case "delete_building":
                ValidateDelete(request.Parameters);
                break;
            default:
                throw new FormatException("unsupported action kind");
        }
    }

    private static void ValidateSingleBuilding(ActionParameters parameters)
    {
        ValidateCoordinate(parameters.Coordinate);
        if (!IsOrientation(parameters.Orientation) || parameters.Route != null ||
            parameters.FloorTransitions != null || parameters.RouteControls != null ||
            parameters.ExpectedDefinition != null)
            throw new FormatException("invalid single-building parameters");
    }

    private static void ValidateConveyor(ActionParameters parameters, bool elevated)
    {
        if (parameters.Coordinate != null || parameters.Orientation != null ||
            parameters.ExpectedDefinition != null || parameters.Route == null ||
            parameters.Route.Count < 2 || parameters.Route.Count > 512 || parameters.Route.Contains(null) ||
            !IsDirection(parameters.StartDirection) || !IsDirection(parameters.EndDirection))
            throw new FormatException("invalid conveyor parameters");
        IReadOnlyList<FloorTransitionAction> transitions =
            ConveyorRouteControls.ResolveFloorTransitions(parameters);
        if ((!elevated && transitions.Count != 0) ||
            (elevated && (transitions.Count == 0 || transitions.Count > 8)))
            throw new FormatException("invalid conveyor floor transitions");
        HashSet<string> declared = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < transitions.Count; index++)
        {
            FloorTransitionAction transition = transitions[index];
            ValidateCoordinate(transition?.Start);
            ValidateCoordinate(transition?.End);
            if (transition.Start.X != transition.End.X ||
                transition.Start.Y != transition.End.Y ||
                Math.Abs(transition.End.Z - transition.Start.Z) != 1 ||
                !IsDirection(transition.Direction) ||
                !declared.Add(TransitionKey(transition.Start, transition.End)))
                throw new FormatException("invalid conveyor floor transition");
        }
        HashSet<string> observedTransitions = new HashSet<string>(StringComparer.Ordinal);
        for (int index = 0; index < parameters.Route.Count; index++)
        {
            Coordinate coordinate = parameters.Route[index];
            ValidateCoordinate(coordinate);
            if (index == 0) continue;
            Coordinate prior = parameters.Route[index - 1];
            if (prior.Z != coordinate.Z)
            {
                string key = TransitionKey(prior, coordinate);
                if (prior.X != coordinate.X || prior.Y != coordinate.Y ||
                    index < 2 || index >= parameters.Route.Count - 1 ||
                    !declared.Contains(key) || !observedTransitions.Add(key))
                    throw new FormatException("route contains an undeclared floor transition");
                FloorTransitionAction transition = null;
                for (int transitionIndex = 0;
                     transitionIndex < transitions.Count;
                     transitionIndex++)
                    if (TransitionKey(
                            transitions[transitionIndex].Start,
                            transitions[transitionIndex].End) == key)
                        transition = transitions[transitionIndex];
                if (transition == null ||
                    DirectionBetween(parameters.Route[index - 2], prior) != transition.Direction ||
                    DirectionBetween(coordinate, parameters.Route[index + 1]) != transition.Direction)
                    throw new FormatException("floor transition must continue a straight route");
                continue;
            }
            int changedAxes = Convert.ToInt32(prior.X != coordinate.X) +
                              Convert.ToInt32(prior.Y != coordinate.Y);
            if (changedAxes != 1)
                throw new FormatException("route contains a non-cardinal segment");
        }
        if (!observedTransitions.SetEquals(declared))
            throw new FormatException("conveyor floor transition is not in the route");
        ConveyorRouteControls.Validate(parameters, transitions);
        ExpandedRouteKeys(parameters.Route, transitions);
    }

    private static void ValidateDelete(ActionParameters parameters)
    {
        ValidateCoordinate(parameters.Coordinate);
        if (string.IsNullOrWhiteSpace(parameters.ExpectedDefinition) ||
            parameters.Orientation != null || parameters.Route != null ||
            parameters.FloorTransitions != null || parameters.RouteControls != null)
            throw new FormatException("invalid deletion parameters");
    }

    private static void ValidateCoordinate(Coordinate coordinate)
    {
        if (coordinate == null || coordinate.Z < short.MinValue || coordinate.Z > short.MaxValue)
            throw new FormatException("invalid coordinate");
    }

    internal static bool IsOrientation(string value) =>
        value == "NoRotate" || value == "RotateCW" ||
        value == "Rotate180" || value == "RotateCCW";

    internal static bool IsDirection(string value) =>
        value == "North" || value == "East" || value == "South" || value == "West";

    internal static HashSet<string> ExpandedRouteKeys(IReadOnlyList<Coordinate> route)
        => ExpandedRouteKeys(route, Array.Empty<FloorTransitionAction>());

    internal static HashSet<string> ExpandedRouteKeys(
        IReadOnlyList<Coordinate> route,
        IReadOnlyList<FloorTransitionAction> floorTransitions)
    {
        HashSet<string> observed = new HashSet<string>(StringComparer.Ordinal);
        if (route == null || route.Count == 0) return observed;
        observed.Add(route[0].Key);
        for (int index = 1; index < route.Count; index++)
        {
            Coordinate start = route[index - 1];
            Coordinate end = route[index];
            if (start.Z != end.Z)
            {
                if (!observed.Add(end.Key))
                    throw new FormatException("route contains a loop");
                continue;
            }
            long distance = Math.Abs((long)end.X - start.X) +
                            Math.Abs((long)end.Y - start.Y);
            if (distance <= 0 || observed.Count + distance > MaximumExpandedRouteTiles)
                throw new FormatException("route is too large");
            int stepX = Math.Sign((long)end.X - start.X);
            int stepY = Math.Sign((long)end.Y - start.Y);
            for (long step = 1; step <= distance; step++)
            {
                int x = checked(start.X + (int)(step * stepX));
                int y = checked(start.Y + (int)(step * stepY));
                string key = x + ":" + y + ":" + start.Z;
                if (!observed.Add(key)) throw new FormatException("route contains a loop");
            }
        }
        return observed;
    }

    private static string TransitionKey(Coordinate start, Coordinate end) =>
        start.Key + ">" + end.Key;

    private static string DirectionBetween(Coordinate start, Coordinate end)
    {
        if (start.Z != end.Z) return null;
        if (end.X > start.X && end.Y == start.Y) return "East";
        if (end.X < start.X && end.Y == start.Y) return "West";
        if (end.Y > start.Y && end.X == start.X) return "South";
        if (end.Y < start.Y && end.X == start.X) return "North";
        return null;
    }
}
