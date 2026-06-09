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
            bool hasTilesPerChunk = TryGetTilesPerChunkRuntimeConstant(out int tilesPerChunk);
            coordinateModel.ObservedSpaces = BuildObservedSpaces(placedBuildings, spatialSubstrate);
            coordinateModel.Relationships = BuildCoordinateRelationships(hasTilesPerChunk ? (int?)tilesPerChunk : null);

            bool islandTileApiPresent = HasIslandTileToGlobalApi();
            bool localTileTransformApiPresent = HasLocalTileTransformToGlobalApi();
            bool islandTileApiCallable;
            bool localTileTransformApiCallable;
            bool boundsSemanticsKnown;
            bool conversionExampleFailed;

            coordinateModel.ConversionExamples = BuildCoordinateConversionExamples(
                spatialSubstrate,
                hasTilesPerChunk ? (int?)tilesPerChunk : null,
                out islandTileApiCallable,
                out localTileTransformApiCallable,
                out boundsSemanticsKnown,
                out conversionExampleFailed);
            coordinateModel.ConversionApis = BuildCoordinateConversionApis(
                islandTileApiPresent,
                islandTileApiCallable,
                localTileTransformApiPresent,
                localTileTransformApiCallable);
            coordinateModel.Notes = BuildCoordinateNotes(hasTilesPerChunk ? (int?)tilesPerChunk : null);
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

    private static IReadOnlyList<CoordinateRelationship> BuildCoordinateRelationships(int? tilesPerChunk)
    {
        List<CoordinateRelationship> relationships = new List<CoordinateRelationship>();
        CoordinateRelationship relationship = CoordinateRelationship.Unavailable(
            from: "global_chunk",
            to: "global_tile",
            kind: "scale");

        if (tilesPerChunk.HasValue)
        {
            relationship.Available = true;
            relationship.XMultiplier = tilesPerChunk.Value;
            relationship.YMultiplier = tilesPerChunk.Value;
            relationship.ZMultiplier = null;
            relationship.SourceSignal = "Game.Core.Coordinates.CoordinateConstants.TILES_PER_CHUNK";
            relationship.Confidence = "runtime_constant";
        }

        relationships.Add(relationship);
        return relationships;
    }

    private static IReadOnlyList<CoordinateConversionApi> BuildCoordinateConversionApis(
        bool islandTileApiPresent,
        bool islandTileApiCallable,
        bool localTileTransformApiPresent,
        bool localTileTransformApiCallable)
    {
        List<CoordinateConversionApi> apis = new List<CoordinateConversionApi>();

        apis.Add(new CoordinateConversionApi
        {
            From = "island_tile + global_chunk",
            To = "global_tile",
            Available = islandTileApiPresent,
            SourceSignal = islandTileApiPresent
                ? "Game.Core.Coordinates.IslandTileCoordinate.ToGlobal(Game.Core.Coordinates.GlobalChunkCoordinate)"
                : null,
            Notes = islandTileApiPresent
                ? new List<string>
                {
                    islandTileApiCallable ? "runtime_callable_checked" : "runtime_signature_found_not_called"
                }
                : new List<string> { "conversion_api_not_exported" }
        });

        apis.Add(new CoordinateConversionApi
        {
            From = "local_tile_transform + global_chunk_transform",
            To = "global_tile_transform",
            Available = localTileTransformApiPresent,
            SourceSignal = localTileTransformApiPresent
                ? "Game.Core.Coordinates.LocalTileTransform.ToGlobal(Game.Core.Coordinates.GlobalChunkTransform)"
                : null,
            Notes = localTileTransformApiPresent
                ? new List<string>
                {
                    localTileTransformApiCallable ? "runtime_callable_checked" : "runtime_signature_found_not_called"
                }
                : new List<string> { "conversion_api_not_exported" }
        });

        return apis;
    }

    private static IReadOnlyList<CoordinateConversionExample> BuildCoordinateConversionExamples(
        SpatialSubstrateStatus spatialSubstrate,
        int? tilesPerChunk,
        out bool islandTileApiCallable,
        out bool localTileTransformApiCallable,
        out bool boundsSemanticsKnown,
        out bool conversionExampleFailed)
    {
        islandTileApiCallable = false;
        localTileTransformApiCallable = false;
        boundsSemanticsKnown = false;
        conversionExampleFailed = false;

        try
        {
            Type globalChunkCoordinateType = ResolveLoadedType(
                "Game.Core.Coordinates.GlobalChunkCoordinate",
                "Game.Core.Coordinates");
            Type islandTileCoordinateType = ResolveLoadedType(
                "Game.Core.Coordinates.IslandTileCoordinate",
                "Game.Core.Coordinates");
            Type globalChunkBoundsType = ResolveLoadedType(
                "Game.Core.Coordinates.GlobalChunkBounds",
                "Game.Core.Coordinates");
            Type globalTileBoundsType = ResolveLoadedType(
                "Game.Core.Coordinates.GlobalTileBounds",
                "Game.Core.Coordinates");
            Type tileVectorType = ResolveLoadedType(
                "Game.Core.Coordinates.TileVector",
                "Game.Core.Coordinates");
            Type localTileTransformType = ResolveLoadedType(
                "Game.Core.Coordinates.LocalTileTransform",
                "Game.Core.Coordinates");
            Type globalChunkTransformType = ResolveLoadedType(
                "Game.Core.Coordinates.GlobalChunkTransform",
                "Game.Core.Coordinates");
            Type gridRotationType = ResolveLoadedType(
                "Game.Core.Coordinates.GridRotation",
                "Game.Core.Coordinates");
            if (globalChunkCoordinateType == null ||
                islandTileCoordinateType == null ||
                globalChunkBoundsType == null ||
                globalTileBoundsType == null)
            {
                return new List<CoordinateConversionExample>
                {
                    CoordinateConversionExample.Unavailable(
                        "conversion_example_unavailable",
                        new List<string> { "runtime_conversion_example_not_available" })
                };
            }

            List<CoordinateExampleCoordinate> sampleChunks = BuildExampleChunks(spatialSubstrate);
            List<CoordinateConversionExample> examples = new List<CoordinateConversionExample>();
            object islandTileOrigin = CreateStructInstance(
                islandTileCoordinateType,
                (short)0,
                (short)0,
                (short)0);
            MethodInfo islandTileToGlobalMethod = GetMethod(
                islandTileCoordinateType,
                "ToGlobal",
                globalChunkCoordinateType.MakeByRefType());

            for (int i = 0; i < sampleChunks.Count; i++)
            {
                CoordinateExampleCoordinate chunk = sampleChunks[i];
                if (chunk?.X == null || chunk.Y == null || chunk.Z == null)
                {
                    continue;
                }

                object globalChunkCoordinate = CreateStructInstance(
                    globalChunkCoordinateType,
                    chunk.X.Value,
                    chunk.Y.Value,
                    (short)chunk.Z.Value);
                if (globalChunkCoordinate == null || islandTileOrigin == null || islandTileToGlobalMethod == null)
                {
                    continue;
                }

                if (!TryInvokeCoordinateMethod(
                        islandTileOrigin,
                        islandTileToGlobalMethod,
                        globalChunkCoordinate,
                        out CoordinateExampleCoordinate target))
                {
                    continue;
                }

                islandTileApiCallable = true;
                examples.Add(new CoordinateConversionExample
                {
                    Kind = "chunk_origin_to_global_tile",
                    Available = true,
                    SourceSpace = "global_chunk",
                    Source = CoordinateExampleCoordinate.Point(
                        chunk.X.Value,
                        chunk.Y.Value,
                        chunk.Z.Value),
                    TargetSpace = "global_tile",
                    Target = target,
                    TargetBounds = null,
                    SourceSignal =
                        "Game.Core.Coordinates.IslandTileCoordinate.ToGlobal(Game.Core.Coordinates.GlobalChunkCoordinate)",
                    Confidence = "runtime_api",
                    Notes = new List<string>()
                });
            }

            CoordinateExampleCoordinate preferredBoundsChunk =
                FindFirstMatchingChunk(sampleChunks, c => c.X < 0 || c.Y < 0) ??
                (sampleChunks.Count > 0 ? sampleChunks[0] : null);
            if (preferredBoundsChunk?.X != null &&
                preferredBoundsChunk.Y != null &&
                preferredBoundsChunk.Z != null &&
                TryBuildBoundsExample(
                    preferredBoundsChunk,
                    globalChunkCoordinateType,
                    globalChunkBoundsType,
                    globalTileBoundsType,
                    tilesPerChunk,
                    out CoordinateConversionExample boundsExample,
                    out bool boundsKnown))
            {
                boundsSemanticsKnown = boundsKnown;
                examples.Add(boundsExample);
            }

            CoordinateExampleCoordinate preferredIslandTileChunk =
                FindFirstMatchingChunk(sampleChunks, c => c.X < 0 || c.Y < 0) ??
                (sampleChunks.Count > 0 ? sampleChunks[0] : null);
            if (preferredIslandTileChunk?.X != null &&
                preferredIslandTileChunk.Y != null &&
                preferredIslandTileChunk.Z != null &&
                TryBuildIslandTileExample(
                    preferredIslandTileChunk,
                    islandTileCoordinateType,
                    globalChunkCoordinateType,
                    out CoordinateConversionExample islandTileExample))
            {
                islandTileApiCallable = true;
                examples.Add(islandTileExample);
            }

            CoordinateExampleCoordinate preferredLocalTransformChunk =
                sampleChunks.Count > 0 ? sampleChunks[0] : null;
            if (preferredLocalTransformChunk?.X != null &&
                preferredLocalTransformChunk.Y != null &&
                preferredLocalTransformChunk.Z != null &&
                TryBuildLocalTileTransformExample(
                    preferredLocalTransformChunk,
                    tileVectorType,
                    localTileTransformType,
                    globalChunkCoordinateType,
                    globalChunkTransformType,
                    gridRotationType,
                    out CoordinateConversionExample localTransformExample))
            {
                localTileTransformApiCallable = true;
                examples.Add(localTransformExample);
            }

            if (examples.Count == 0)
            {
                return new List<CoordinateConversionExample>
                {
                    CoordinateConversionExample.Unavailable(
                        "conversion_example_unavailable",
                        new List<string> { "runtime_conversion_example_not_available" })
                };
            }

            if (examples.Count > 8)
            {
                return examples.GetRange(0, 8);
            }

            return examples;
        }
        catch
        {
            conversionExampleFailed = true;
            boundsSemanticsKnown = false;
            return new List<CoordinateConversionExample>
            {
                CoordinateConversionExample.Unavailable(
                    "conversion_example_unavailable",
                    new List<string> { "runtime_conversion_example_failed" })
            };
        }
    }

    private static IReadOnlyList<string> BuildCoordinateNotes(int? tilesPerChunk)
    {
        List<string> notes = new List<string>
        {
            "islands_are_composed_of_chunks",
            "chunks_are_space_view_units",
            "island_chunk_presence_does_not_imply_tile_placement_validity"
        };

        if (tilesPerChunk == 20)
        {
            notes.Add("chunk_to_tile_scale_runtime_constant_is_20");
            notes.Add("devlog_chunk_size_wording_may_not_match_runtime_constant");
        }
        else if (tilesPerChunk.HasValue)
        {
            notes.Add("chunk_to_tile_scale_runtime_constant_detected");
        }

        return notes;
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

        bool anyConversionExamples = false;
        if (coordinateModel.ConversionExamples != null)
        {
            for (int i = 0; i < coordinateModel.ConversionExamples.Count; i++)
            {
                anyConversionExamples |= coordinateModel.ConversionExamples[i]?.Available == true;
            }
        }

        if (!anyObservedSpaces && !anyRelationships && !anyConversionApis && !anyConversionExamples)
        {
            return CoordinateModelStatusValues.Unavailable;
        }

        if (anyObservedSpaces && anyRelationships && anyConversionExamples)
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

    private static bool TryGetTilesPerChunkRuntimeConstant(out int tilesPerChunk)
    {
        Type coordinateConstantsType = ResolveLoadedType(
            "Game.Core.Coordinates.CoordinateConstants",
            "Game.Core.Coordinates");
        return TryGetPublicStaticIntFieldValue(coordinateConstantsType, "TILES_PER_CHUNK", out tilesPerChunk);
    }

    private static bool HasIslandTileToGlobalApi()
    {
        Type islandTileCoordinateType = ResolveLoadedType(
            "Game.Core.Coordinates.IslandTileCoordinate",
            "Game.Core.Coordinates");
        Type globalChunkCoordinateType = ResolveLoadedType(
            "Game.Core.Coordinates.GlobalChunkCoordinate",
            "Game.Core.Coordinates");
        return GetMethod(
                   islandTileCoordinateType,
                   "ToGlobal",
                   globalChunkCoordinateType?.MakeByRefType()) != null ||
               HasInstanceMethod(
                   islandTileCoordinateType,
                   "ToGlobal",
                   globalChunkCoordinateType);
    }

    private static bool HasLocalTileTransformToGlobalApi()
    {
        Type localTileTransformType = ResolveLoadedType(
            "Game.Core.Coordinates.LocalTileTransform",
            "Game.Core.Coordinates");
        Type globalChunkTransformType = ResolveLoadedType(
            "Game.Core.Coordinates.GlobalChunkTransform",
            "Game.Core.Coordinates");
        return GetMethod(
                   localTileTransformType,
                   "ToGlobal",
                   globalChunkTransformType?.MakeByRefType()) != null ||
               HasInstanceMethod(
                   localTileTransformType,
                   "ToGlobal",
                   globalChunkTransformType);
    }

    private static List<CoordinateExampleCoordinate> BuildExampleChunks(SpatialSubstrateStatus spatialSubstrate)
    {
        List<CoordinateExampleCoordinate> chunks = new List<CoordinateExampleCoordinate>();
        AddUniqueChunk(chunks, 0, 0, 0);

        CoordinateExampleCoordinate firstNegative = FindFirstObservedChunk(
            spatialSubstrate,
            coordinate => coordinate.X < 0 || coordinate.Y < 0);
        if (firstNegative?.X != null && firstNegative.Y != null && firstNegative.Z != null)
        {
            AddUniqueChunk(chunks, firstNegative.X.Value, firstNegative.Y.Value, firstNegative.Z.Value);
        }

        CoordinateExampleCoordinate firstPositive = FindFirstObservedChunk(
            spatialSubstrate,
            coordinate => (coordinate.X > 0 || coordinate.Y > 0) &&
                          coordinate.X >= 0 &&
                          coordinate.Y >= 0) ??
            FindFirstObservedChunk(
                spatialSubstrate,
                coordinate => coordinate.X > 0 || coordinate.Y > 0);
        if (firstPositive?.X != null && firstPositive.Y != null && firstPositive.Z != null)
        {
            AddUniqueChunk(chunks, firstPositive.X.Value, firstPositive.Y.Value, firstPositive.Z.Value);
        }

        return chunks;
    }

    private static CoordinateExampleCoordinate FindFirstObservedChunk(
        SpatialSubstrateStatus spatialSubstrate,
        Func<CoordinateExampleCoordinate, bool> predicate)
    {
        IReadOnlyList<SpatialSubstrateIslandItem> items = spatialSubstrate?.Islands?.Items;
        if (items == null || predicate == null)
        {
            return null;
        }

        for (int i = 0; i < items.Count; i++)
        {
            SpatialSubstrateIslandItem item = items[i];
            IReadOnlyList<HighlightTargetCell> footprintCells = item?.Footprint?.Cells;
            if (footprintCells != null)
            {
                for (int j = 0; j < footprintCells.Count; j++)
                {
                    HighlightTargetCell cell = footprintCells[j];
                    if (!string.Equals(cell?.CoordinateSpace, "global_chunk", StringComparison.Ordinal) ||
                        cell == null)
                    {
                        continue;
                    }

                    CoordinateExampleCoordinate candidate = CoordinateExampleCoordinate.Point(
                        cell.X,
                        cell.Y,
                        cell.Z ?? 0);
                    if (predicate(candidate))
                    {
                        return candidate;
                    }
                }
            }

            if (string.Equals(item?.Position?.CoordinateSpace, "global_chunk", StringComparison.Ordinal) &&
                item.Position.X.HasValue &&
                item.Position.Y.HasValue)
            {
                CoordinateExampleCoordinate candidate = CoordinateExampleCoordinate.Point(
                    item.Position.X.Value,
                    item.Position.Y.Value,
                    item.Position.Z ?? 0);
                if (predicate(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static CoordinateExampleCoordinate FindFirstMatchingChunk(
        IReadOnlyList<CoordinateExampleCoordinate> chunks,
        Func<CoordinateExampleCoordinate, bool> predicate)
    {
        if (chunks == null || predicate == null)
        {
            return null;
        }

        for (int i = 0; i < chunks.Count; i++)
        {
            CoordinateExampleCoordinate chunk = chunks[i];
            if (chunk != null && predicate(chunk))
            {
                return chunk;
            }
        }

        return null;
    }

    private static void AddUniqueChunk(List<CoordinateExampleCoordinate> chunks, int x, int y, int z)
    {
        if (chunks == null)
        {
            return;
        }

        for (int i = 0; i < chunks.Count; i++)
        {
            CoordinateExampleCoordinate existing = chunks[i];
            if (existing?.X == x && existing.Y == y && existing.Z == z)
            {
                return;
            }
        }

        chunks.Add(CoordinateExampleCoordinate.Point(x, y, z));
    }

    private static bool TryBuildBoundsExample(
        CoordinateExampleCoordinate chunk,
        Type globalChunkCoordinateType,
        Type globalChunkBoundsType,
        Type globalTileBoundsType,
        int? tilesPerChunk,
        out CoordinateConversionExample example,
        out bool boundsSemanticsKnown)
    {
        example = null;
        boundsSemanticsKnown = false;
        if (chunk?.X == null || chunk.Y == null || chunk.Z == null)
        {
            return false;
        }

        object globalChunkCoordinate = CreateStructInstance(
            globalChunkCoordinateType,
            chunk.X.Value,
            chunk.Y.Value,
            (short)chunk.Z.Value);
        MethodInfo fromMethod = GetMethod(
            globalChunkBoundsType,
            "From",
            globalChunkCoordinateType);
        MethodInfo toTileBoundsMethod = GetParameterlessMethod(globalChunkBoundsType, "ToTileBounds");
        if (globalChunkCoordinate == null || fromMethod == null || toTileBoundsMethod == null)
        {
            return false;
        }

        object chunkBounds = fromMethod.Invoke(null, new[] { globalChunkCoordinate });
        object tileBounds = toTileBoundsMethod.Invoke(chunkBounds, null);
        if (!TryReadBounds(
                tileBounds,
                "Game.Core.Coordinates.GlobalChunkBounds.From(Game.Core.Coordinates.GlobalChunkCoordinate) -> Game.Core.Coordinates.GlobalChunkBounds.ToTileBounds()",
                out SpatialSubstrateBounds runtimeBounds))
        {
            return false;
        }

        string boundsSemantics = "unknown";
        bool hasInclusiveMethod = HasAnyPublicInstanceMethod(globalTileBoundsType, "ComputeTilesInVolumeInclusive");
        if (hasInclusiveMethod &&
            runtimeBounds.MinX.HasValue &&
            runtimeBounds.MaxX.HasValue &&
            runtimeBounds.MinY.HasValue &&
            runtimeBounds.MaxY.HasValue &&
            tilesPerChunk.HasValue &&
            runtimeBounds.MaxX.Value - runtimeBounds.MinX.Value + 1 == tilesPerChunk.Value &&
            runtimeBounds.MaxY.Value - runtimeBounds.MinY.Value + 1 == tilesPerChunk.Value)
        {
            boundsSemantics = "inclusive_or_runtime_observed";
            boundsSemanticsKnown = true;
        }

        example = new CoordinateConversionExample
        {
            Kind = "chunk_to_global_tile_bounds",
            Available = true,
            SourceSpace = "global_chunk",
            Source = CoordinateExampleCoordinate.Point(
                chunk.X.Value,
                chunk.Y.Value,
                chunk.Z.Value),
            TargetSpace = "global_tile",
            Target = null,
            TargetBounds = new CoordinateExampleBounds
            {
                Available = true,
                MinX = runtimeBounds.MinX,
                MinY = runtimeBounds.MinY,
                MinZ = runtimeBounds.MinZ,
                MaxX = runtimeBounds.MaxX,
                MaxY = runtimeBounds.MaxY,
                MaxZ = runtimeBounds.MaxZ,
                BoundsSemantics = boundsSemantics
            },
            SourceSignal =
                "Game.Core.Coordinates.GlobalChunkBounds.From(Game.Core.Coordinates.GlobalChunkCoordinate) -> Game.Core.Coordinates.GlobalChunkBounds.ToTileBounds()",
            Confidence = "runtime_api",
            Notes = new List<string>()
        };
        return true;
    }

    private static bool TryBuildIslandTileExample(
        CoordinateExampleCoordinate chunk,
        Type islandTileCoordinateType,
        Type globalChunkCoordinateType,
        out CoordinateConversionExample example)
    {
        example = null;
        if (chunk?.X == null || chunk.Y == null || chunk.Z == null)
        {
            return false;
        }

        object islandTileCoordinate = CreateStructInstance(
            islandTileCoordinateType,
            (short)1,
            (short)1,
            (short)0);
        object globalChunkCoordinate = CreateStructInstance(
            globalChunkCoordinateType,
            chunk.X.Value,
            chunk.Y.Value,
            (short)chunk.Z.Value);
        MethodInfo toGlobalMethod = GetMethod(
            islandTileCoordinateType,
            "ToGlobal",
            globalChunkCoordinateType.MakeByRefType());
        if (islandTileCoordinate == null || globalChunkCoordinate == null || toGlobalMethod == null)
        {
            return false;
        }

        if (!TryInvokeCoordinateMethod(
                islandTileCoordinate,
                toGlobalMethod,
                globalChunkCoordinate,
                out CoordinateExampleCoordinate target))
        {
            return false;
        }

        example = new CoordinateConversionExample
        {
            Kind = "island_tile_to_global_tile",
            Available = true,
            SourceSpace = "island_tile + global_chunk",
            Source = CoordinateExampleCoordinate.LocalTile(
                chunk.X.Value,
                chunk.Y.Value,
                1,
                1,
                0),
            TargetSpace = "global_tile",
            Target = target,
            TargetBounds = null,
            SourceSignal =
                "Game.Core.Coordinates.IslandTileCoordinate.ToGlobal(Game.Core.Coordinates.GlobalChunkCoordinate)",
            Confidence = "runtime_api",
            Notes = new List<string>()
        };
        return true;
    }

    private static bool TryBuildLocalTileTransformExample(
        CoordinateExampleCoordinate chunk,
        Type tileVectorType,
        Type localTileTransformType,
        Type globalChunkCoordinateType,
        Type globalChunkTransformType,
        Type gridRotationType,
        out CoordinateConversionExample example)
    {
        example = null;
        if (chunk?.X == null || chunk.Y == null || chunk.Z == null ||
            tileVectorType == null ||
            localTileTransformType == null ||
            globalChunkCoordinateType == null ||
            globalChunkTransformType == null ||
            gridRotationType == null)
        {
            return false;
        }

        object noRotate = GetPublicStaticFieldValue(gridRotationType, "NoRotate");
        object tileVector = CreateStructInstance(tileVectorType, 0, 0, (short)0);
        object localTileTransform = CreateStructInstance(localTileTransformType, tileVector, noRotate);
        object globalChunkCoordinate = CreateStructInstance(
            globalChunkCoordinateType,
            chunk.X.Value,
            chunk.Y.Value,
            (short)chunk.Z.Value);
        object globalChunkTransform = CreateStructInstance(globalChunkTransformType, globalChunkCoordinate, noRotate);
        MethodInfo toGlobalMethod = GetMethod(
            localTileTransformType,
            "ToGlobal",
            globalChunkTransformType.MakeByRefType());
        if (localTileTransform == null ||
            globalChunkCoordinate == null ||
            globalChunkTransform == null ||
            noRotate == null ||
            toGlobalMethod == null)
        {
            return false;
        }

        object result = toGlobalMethod.Invoke(localTileTransform, new[] { globalChunkTransform });
        object position = TryGetFieldValueRecursive(result, "Position") ??
                          TryGetPropertyValue(result, "Position") ??
                          TryGetPropertyValue(result, "Game.Core.Coordinates.ITransform<Game.Core.Coordinates.GlobalTileCoordinate,Game.Core.Coordinates.GlobalTileTransform>.Position");
        if (!TryReadCoordinateLike(position,
                "Game.Core.Coordinates.LocalTileTransform.ToGlobal(Game.Core.Coordinates.GlobalChunkTransform)",
                out HighlightTargetCell targetCell))
        {
            return false;
        }

        example = new CoordinateConversionExample
        {
            Kind = "local_tile_transform_to_global_tile",
            Available = true,
            SourceSpace = "local_tile_transform + global_chunk_transform",
            Source = CoordinateExampleCoordinate.LocalTile(
                chunk.X.Value,
                chunk.Y.Value,
                0,
                0,
                0),
            TargetSpace = "global_tile",
            Target = CoordinateExampleCoordinate.Point(
                targetCell.X,
                targetCell.Y,
                targetCell.Z ?? 0),
            TargetBounds = null,
            SourceSignal =
                "Game.Core.Coordinates.LocalTileTransform.ToGlobal(Game.Core.Coordinates.GlobalChunkTransform)",
            Confidence = "runtime_api",
            Notes = new List<string>()
        };
        return true;
    }

    private static bool TryInvokeCoordinateMethod(
        object target,
        MethodInfo method,
        object argument,
        out CoordinateExampleCoordinate coordinate)
    {
        coordinate = null;
        if (target == null || method == null || argument == null)
        {
            return false;
        }

        object result = method.Invoke(target, new[] { argument });
        if (!TryReadCoordinateLike(result, method.Name, out HighlightTargetCell cell))
        {
            return false;
        }

        coordinate = CoordinateExampleCoordinate.Point(cell.X, cell.Y, cell.Z ?? 0);
        return true;
    }

    private static object CreateStructInstance(Type type, params object[] args)
    {
        if (type == null)
        {
            return null;
        }

        try
        {
            ConstructorInfo[] constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < constructors.Length; i++)
            {
                ConstructorInfo constructor = constructors[i];
                ParameterInfo[] parameters = constructor.GetParameters();
                if (parameters.Length != args.Length)
                {
                    continue;
                }

                bool compatible = true;
                for (int j = 0; j < parameters.Length; j++)
                {
                    object argument = args[j];
                    Type parameterType = parameters[j].ParameterType;
                    if (argument == null)
                    {
                        compatible = !parameterType.IsValueType || Nullable.GetUnderlyingType(parameterType) != null;
                    }
                    else
                    {
                        compatible = parameterType.IsInstanceOfType(argument);
                    }

                    if (!compatible)
                    {
                        break;
                    }
                }

                if (compatible)
                {
                    return constructor.Invoke(args);
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static MethodInfo GetMethod(Type type, string methodName, Type parameterType)
    {
        if (type == null || string.IsNullOrWhiteSpace(methodName) || parameterType == null)
        {
            return null;
        }

        try
        {
            return type.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static,
                null,
                new[] { parameterType },
                null);
        }
        catch
        {
            return null;
        }
    }

    private static MethodInfo GetParameterlessMethod(Type type, string methodName)
    {
        if (type == null || string.IsNullOrWhiteSpace(methodName))
        {
            return null;
        }

        try
        {
            return type.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Instance,
                null,
                Type.EmptyTypes,
                null);
        }
        catch
        {
            return null;
        }
    }

    private static object GetPublicStaticFieldValue(Type type, string fieldName)
    {
        if (type == null || string.IsNullOrWhiteSpace(fieldName))
        {
            return null;
        }

        try
        {
            FieldInfo field = type.GetField(fieldName, BindingFlags.Public | BindingFlags.Static);
            return field == null ? null : field.GetValue(null);
        }
        catch
        {
            return null;
        }
    }

    private static bool HasAnyPublicInstanceMethod(Type type, string methodName)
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
                if (methods[i].Name == methodName)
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
}
