using System;
using System.Collections;
using System.Collections.Generic;

namespace mapproj;

public partial class Main
{
    private PlacedBuildingsSurface ProbePlacedBuildings(
        RuntimeStatus runtime,
        LearningSurfaceStatus learningSurface)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return PlacedBuildingsSurface.SkippedNotInGameplay();
        }

        PlacedBuildingsSurface placedBuildings = PlacedBuildingsSurface.AttemptedStatus();
        try
        {
            object map = TryGetCurrentMapHandle();
            if (map == null)
            {
                return placedBuildings;
            }

            if (TryGetIntProperty(map, "BuildingCount", out int buildingCount))
            {
                placedBuildings.Count = buildingCount;
            }

            object buildings = TryGetPropertyValue(map, "Buildings");
            if (!(buildings is IEnumerable enumerable))
            {
                placedBuildings.Available = placedBuildings.Count.HasValue;
                placedBuildings.Status = placedBuildings.Count.HasValue
                    ? PlacedBuildingsStatusValues.CountOnly
                    : PlacedBuildingsStatusValues.Unavailable;
                return placedBuildings;
            }

            List<PlacedBuildingItem> items = new List<PlacedBuildingItem>();
            int observedCount = 0;
            bool truncated = false;
            foreach (object building in enumerable)
            {
                observedCount++;
                if (items.Count < MaxPlacedBuildingItems)
                {
                    items.Add(BuildPlacedBuildingItem(building, items.Count, learningSurface));
                    continue;
                }

                truncated = true;
                break;
            }

            if (!placedBuildings.Count.HasValue && !truncated)
            {
                placedBuildings.Count = observedCount;
            }

            if (placedBuildings.Count.HasValue &&
                placedBuildings.Count.Value > MaxPlacedBuildingItems)
            {
                truncated = true;
            }

            placedBuildings.Available = true;
            placedBuildings.Items = items;
            placedBuildings.Status = truncated
                ? PlacedBuildingsStatusValues.Partial
                : PlacedBuildingsStatusValues.Available;
            placedBuildings.SourceSignal = "Game.Core.Map.Model.IMapModel.BuildingCount; IMapModel.Buildings";
            return placedBuildings;
        }
        catch (Exception ex)
        {
            placedBuildings.Status = PlacedBuildingsStatusValues.Failed;
            placedBuildings.Available = false;
            placedBuildings.Items = new List<PlacedBuildingItem>();
            AddDiagnosticError($"placed_buildings_probe_failed:{ex.GetType().Name}:{ex.Message}");
            return placedBuildings;
        }
    }

    private static PlacedBuildingItem BuildPlacedBuildingItem(
        object building,
        int index,
        LearningSurfaceStatus learningSurface)
    {
        object definition = TryGetPropertyValue(building, "Definition") ??
                            TryGetFieldValueRecursive(building, "<Definition>k__BackingField") ??
                            TryGetFieldValueRecursive(building, "Definition");
        string definitionId = TryReadStableId(definition);
        string variantId = TryReadVariantId(definition);
        object transform = TryGetPropertyValue(building, "Transform") ??
                           TryGetFieldValueRecursive(building, "<Transform>k__BackingField") ??
                           TryGetFieldValueRecursive(building, "Transform");
        PlacedBuildingToolMatch toolMatch = MatchPlacedBuildingToCurrentTutorialTool(
            definitionId,
            variantId,
            learningSurface);

        return new PlacedBuildingItem
        {
            Index = index,
            TypeName = building?.GetType().FullName,
            DefinitionId = definitionId,
            VariantId = variantId,
            Label = toolMatch.Label,
            TransformPosition = BuildPlacedBuildingPosition(transform),
            Orientation = BuildPlacedBuildingOrientation(transform),
            MatchesCurrentTutorialTool = toolMatch.Matched,
            MatchingToolIndex = toolMatch.MatchingToolIndex,
            MatchingToolKey = toolMatch.MatchingToolKey,
            SourceSignal = "Game.Core.Map.Model.IMapModel.Buildings -> BuildingModel.Definition/Transform"
        };
    }

    private static string TryReadStableId(object value)
    {
        object id = TryGetPropertyValue(value, "Id") ??
                    TryGetFieldValueRecursive(value, "Id") ??
                    TryGetFieldValueRecursive(value, "<Id>k__BackingField");
        if (TryGetNonEmptyString(id, out string idText))
        {
            return idText;
        }

        return TryGetNonEmptyString(value, out string valueText) ? valueText : null;
    }

    private static string TryReadVariantId(object definition)
    {
        object variant = TryGetPropertyValue(definition, "VariantId") ??
                         TryGetFieldValueRecursive(definition, "VariantId") ??
                         TryGetFieldValueRecursive(definition, "<VariantId>k__BackingField") ??
                         TryGetPropertyValue(definition, "Variant") ??
                         TryGetFieldValueRecursive(definition, "Variant");
        return TryReadStableId(variant);
    }

    private static PlacedBuildingPosition BuildPlacedBuildingPosition(object transform)
    {
        if (!TryReadTransformCell(
                transform,
                "Game.Core.Map.Model.BuildingModel.Transform.Position",
                out HighlightTargetCell cell))
        {
            return PlacedBuildingPosition.Unavailable();
        }

        return new PlacedBuildingPosition
        {
            Available = true,
            X = cell.X,
            Y = cell.Y,
            Z = cell.Z,
            CoordinateSpace = cell.CoordinateSpace,
            SourceSignal = cell.SourceSignal
        };
    }

    private static PlacedBuildingOrientation BuildPlacedBuildingOrientation(object transform)
    {
        object rotation = TryGetFieldValueRecursive(transform, "Rotation") ??
                          TryGetPropertyValue(transform, "Rotation");
        if (rotation == null)
        {
            return PlacedBuildingOrientation.Unavailable();
        }

        string raw = TryGetNonEmptyString(rotation, out string rawText) ? rawText : null;
        object value = TryGetPropertyValue(rotation, "Value") ??
                       TryGetFieldValueRecursive(rotation, "Value") ??
                       TryGetFieldValueRecursive(rotation, "<Value>k__BackingField");
        string normalized = TryGetNonEmptyString(value, out string valueText) ? valueText : raw;
        return new PlacedBuildingOrientation
        {
            Available = !string.IsNullOrWhiteSpace(raw) || !string.IsNullOrWhiteSpace(normalized),
            Value = normalized,
            Raw = raw,
            SourceSignal = "Game.Core.Map.Model.BuildingModel.Transform.Rotation"
        };
    }

    private static PlacedBuildingToolMatch MatchPlacedBuildingToCurrentTutorialTool(
        string definitionId,
        string variantId,
        LearningSurfaceStatus learningSurface)
    {
        if (learningSurface?.HighlightTargets?.Items == null ||
            learningSurface.AvailableTools?.Items == null)
        {
            return PlacedBuildingToolMatch.None();
        }

        IReadOnlyList<LearningToolItem> tools = learningSurface.AvailableTools.Items;
        IReadOnlyList<LearningHighlightTargetItem> targets = learningSurface.HighlightTargets.Items;
        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target == null ||
                target.MatchesAvailableTool != true ||
                !target.MatchingToolIndex.HasValue ||
                target.MatchingToolIndex.Value < 0 ||
                target.MatchingToolIndex.Value >= tools.Count)
            {
                continue;
            }

            int toolIndex = target.MatchingToolIndex.Value;
            LearningToolItem tool = tools[toolIndex];
            if (!DoesPlacedBuildingMatchTool(definitionId, variantId, tool, out string matchingToolKey))
            {
                continue;
            }

            return new PlacedBuildingToolMatch
            {
                Matched = true,
                MatchingToolIndex = toolIndex,
                MatchingToolKey = matchingToolKey,
                Label = tool.Label
            };
        }

        return PlacedBuildingToolMatch.None();
    }

    private static bool DoesPlacedBuildingMatchTool(
        string definitionId,
        string variantId,
        LearningToolItem tool,
        out string matchingToolKey)
    {
        matchingToolKey = null;
        if (tool == null)
        {
            return false;
        }

        string[] buildingSignals =
        {
            definitionId,
            variantId
        };
        string[] toolSignals =
        {
            tool.DefinitionId,
            tool.PlacementInitiatorId,
            tool.BuildingOrToolKey,
            tool.ContentKey
        };

        for (int i = 0; i < buildingSignals.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(buildingSignals[i]))
            {
                continue;
            }

            for (int j = 0; j < toolSignals.Length; j++)
            {
                if (string.IsNullOrWhiteSpace(toolSignals[j]) ||
                    !ArePlacementKeysRelated(buildingSignals[i], toolSignals[j]))
                {
                    continue;
                }

                matchingToolKey = toolSignals[j];
                return true;
            }
        }

        return false;
    }
}
