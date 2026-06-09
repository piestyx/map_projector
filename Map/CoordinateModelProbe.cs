using System;
using System.Collections.Generic;
using System.Reflection;

namespace mapproj;

public partial class Main
{
    private CoordinateModelStatus ProbeCoordinateModel(
        PlacedBuildingsSurface placedBuildings,
        SpatialSubstrateStatus spatialSubstrate)
    {
        CoordinateModelStatus coordinateModel = CoordinateModelStatus.AttemptedStatus();
        try
        {
            coordinateModel.ObservedSpaces = BuildObservedSpaces(placedBuildings, spatialSubstrate);
            coordinateModel.Relationships = BuildCoordinateRelationships();
            coordinateModel.ConversionApis = BuildCoordinateConversionApis();
            coordinateModel.Status = DetermineCoordinateModelStatus(coordinateModel);
            coordinateModel.Available = coordinateModel.Status == CoordinateModelStatusValues.Available ||
                                        coordinateModel.Status == CoordinateModelStatusValues.Partial;
            return coordinateModel;
        }
        catch (Exception ex)
        {
            coordinateModel.Available = false;
            coordinateModel.Status = CoordinateModelStatusValues.Failed;
            AddDiagnosticError($"coordinate_model_probe_failed:{ex.GetType().Name}:{ex.Message}");
            return coordinateModel;
        }
    }

    private static IReadOnlyList<CoordinateObservedSpace> BuildObservedSpaces(
        PlacedBuildingsSurface placedBuildings,
        SpatialSubstrateStatus spatialSubstrate)
    {
        List<CoordinateObservedSpace> spaces = new List<CoordinateObservedSpace>
        {
            new CoordinateObservedSpace
            {
                Name = "global_tile",
                Available = HasPlacedBuildingCoordinateSpace(placedBuildings, "global_tile"),
                Source = "placed_buildings.transform_position.coordinate_space",
                SourceTypes = new List<string> { "GlobalTileCoordinate", "GlobalTileTransform" }
            },
            new CoordinateObservedSpace
            {
                Name = "global_chunk",
                Available = HasSpatialSubstrateCoordinateSpace(spatialSubstrate, "global_chunk"),
                Source = "spatial_substrate.coordinate_space",
                SourceTypes = new List<string> { "GlobalChunkCoordinate", "GlobalChunkBounds" }
            }
        };
        return spaces;
    }

    private static IReadOnlyList<CoordinateRelationship> BuildCoordinateRelationships()
    {
        List<CoordinateRelationship> relationships = new List<CoordinateRelationship>();
        CoordinateRelationship relationship = CoordinateRelationship.Unavailable(
            from: "global_chunk",
            to: "global_tile",
            kind: "scale");

        Type coordinateConstantsType = ResolveLoadedType(
            "Game.Core.Coordinates.CoordinateConstants",
            "Game.Core.Coordinates");
        if (TryGetPublicStaticIntFieldValue(coordinateConstantsType, "TILES_PER_CHUNK", out int tilesPerChunk))
        {
            relationship.Available = true;
            relationship.XMultiplier = tilesPerChunk;
            relationship.YMultiplier = tilesPerChunk;
            relationship.ZMultiplier = null;
            relationship.SourceSignal = "Game.Core.Coordinates.CoordinateConstants.TILES_PER_CHUNK";
            relationship.Confidence = "runtime_constant";
        }

        relationships.Add(relationship);
        return relationships;
    }

    private static IReadOnlyList<CoordinateConversionApi> BuildCoordinateConversionApis()
    {
        List<CoordinateConversionApi> apis = new List<CoordinateConversionApi>();
        CoordinateConversionApi api = CoordinateConversionApi.Unavailable(
            from: "global_chunk",
            to: "global_tile",
            notes: new List<string> { "conversion_api_not_exported" });

        Type islandTileCoordinateType = ResolveLoadedType(
            "Game.Core.Coordinates.IslandTileCoordinate",
            "Game.Core.Coordinates");
        Type globalChunkCoordinateType = ResolveLoadedType(
            "Game.Core.Coordinates.GlobalChunkCoordinate",
            "Game.Core.Coordinates");
        if (HasInstanceMethod(
                islandTileCoordinateType,
                "ToGlobal",
                globalChunkCoordinateType))
        {
            api.Notes = new List<string>
            {
                "conversion_api_not_exported",
                "related_runtime_api:Game.Core.Coordinates.IslandTileCoordinate.ToGlobal(Game.Core.Coordinates.GlobalChunkCoordinate)"
            };
        }

        Type localTileTransformType = ResolveLoadedType(
            "Game.Core.Coordinates.LocalTileTransform",
            "Game.Core.Coordinates");
        Type globalChunkTransformType = ResolveLoadedType(
            "Game.Core.Coordinates.GlobalChunkTransform",
            "Game.Core.Coordinates");
        if (HasInstanceMethod(
                localTileTransformType,
                "ToGlobal",
                globalChunkTransformType))
        {
            List<string> notes = new List<string>(api.Notes ?? new List<string>());
            AddUnique(notes,
                "related_runtime_api:Game.Core.Coordinates.LocalTileTransform.ToGlobal(Game.Core.Coordinates.GlobalChunkTransform)");
            api.Notes = notes;
        }

        apis.Add(api);
        return apis;
    }

    private static string DetermineCoordinateModelStatus(CoordinateModelStatus coordinateModel)
    {
        if (coordinateModel == null || !coordinateModel.Attempted)
        {
            return CoordinateModelStatusValues.NotAttempted;
        }

        if (coordinateModel.Status == CoordinateModelStatusValues.Failed)
        {
            return CoordinateModelStatusValues.Failed;
        }

        bool anyObservedSpaces = false;
        if (coordinateModel.ObservedSpaces != null)
        {
            for (int i = 0; i < coordinateModel.ObservedSpaces.Count; i++)
            {
                anyObservedSpaces |= coordinateModel.ObservedSpaces[i]?.Available == true;
            }
        }

        bool anyRelationships = false;
        if (coordinateModel.Relationships != null)
        {
            for (int i = 0; i < coordinateModel.Relationships.Count; i++)
            {
                anyRelationships |= coordinateModel.Relationships[i]?.Available == true;
            }
        }

        bool anyConversionApis = false;
        if (coordinateModel.ConversionApis != null)
        {
            for (int i = 0; i < coordinateModel.ConversionApis.Count; i++)
            {
                anyConversionApis |= coordinateModel.ConversionApis[i]?.Available == true;
            }
        }

        if (!anyObservedSpaces && !anyRelationships && !anyConversionApis)
        {
            return CoordinateModelStatusValues.Unavailable;
        }

        if (anyObservedSpaces && anyRelationships)
        {
            return CoordinateModelStatusValues.Available;
        }

        return CoordinateModelStatusValues.Partial;
    }

    private static bool HasPlacedBuildingCoordinateSpace(
        PlacedBuildingsSurface placedBuildings,
        string coordinateSpace)
    {
        if (placedBuildings?.Items == null)
        {
            return false;
        }

        for (int i = 0; i < placedBuildings.Items.Count; i++)
        {
            PlacedBuildingPosition position = placedBuildings.Items[i]?.TransformPosition;
            if (string.Equals(position?.CoordinateSpace, coordinateSpace, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasSpatialSubstrateCoordinateSpace(
        SpatialSubstrateStatus spatialSubstrate,
        string coordinateSpace)
    {
        if (string.Equals(spatialSubstrate?.CoordinateSpace, coordinateSpace, StringComparison.Ordinal))
        {
            return true;
        }

        if (spatialSubstrate?.Islands?.Items == null)
        {
            return false;
        }

        for (int i = 0; i < spatialSubstrate.Islands.Items.Count; i++)
        {
            SpatialSubstrateIslandItem item = spatialSubstrate.Islands.Items[i];
            if (string.Equals(item?.Position?.CoordinateSpace, coordinateSpace, StringComparison.Ordinal) ||
                string.Equals(item?.Bounds?.CoordinateSpace, coordinateSpace, StringComparison.Ordinal) ||
                string.Equals(item?.Footprint?.CoordinateSpace, coordinateSpace, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetPublicStaticIntFieldValue(Type type, string fieldName, out int value)
    {
        value = 0;
        if (type == null || string.IsNullOrWhiteSpace(fieldName))
        {
            return false;
        }

        try
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            if (field == null)
            {
                return false;
            }

            object rawValue = field.IsLiteral ? field.GetRawConstantValue() : field.GetValue(null);
            return TryConvertToInt(rawValue, out value);
        }
        catch
        {
            value = 0;
            return false;
        }
    }

    private static bool HasInstanceMethod(Type type, string methodName, Type singleParameterType)
    {
        if (type == null || string.IsNullOrWhiteSpace(methodName))
        {
            return false;
        }

        try
        {
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method.Name != methodName)
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 1)
                {
                    continue;
                }

                Type parameterType = parameters[0].ParameterType;
                if (parameterType == singleParameterType ||
                    parameterType.IsByRef && parameterType.GetElementType() == singleParameterType)
                {
                    return true;
                }
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static void AddUnique(List<string> values, string value)
    {
        if (values == null || string.IsNullOrWhiteSpace(value) || values.Contains(value))
        {
            return;
        }

        values.Add(value);
    }
}
