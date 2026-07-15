using System;
using System.Collections.Generic;

namespace mapproj;

internal static class NativePlacementInputIdentity
{
    internal static bool IsRotatorAreaInput(Type type)
    {
        if (type == null || !type.IsGenericType) return false;
        Type[] arguments = type.GetGenericArguments();
        return IsRotatorAreaInput(
            type.GetGenericTypeDefinition().FullName,
            Array.ConvertAll(arguments, argument => argument.FullName));
    }

    internal static bool IsRotatorAreaInput(
        string genericType,
        IReadOnlyList<string> argumentTypes)
    {
        return genericType == "AreaPlacementInput`2" &&
               argumentTypes != null &&
               argumentTypes.Count == 2 &&
               argumentTypes[0] == "Game.Core.Coordinates.GlobalTileTransform" &&
               argumentTypes[1] == "Game.Core.Coordinates.GlobalTileCoordinate";
    }
}
