using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace mapproj;

public partial class Main
{
    private static void ProbeLearningHighlightTargetPlacementGeometry(
        object currentStep,
        LearningHighlightTargetsSurface highlightTargets)
    {
        if (highlightTargets == null || highlightTargets.Items == null)
        {
            return;
        }

        IReadOnlyList<LearningHighlightTargetItem> targets = highlightTargets.Items;
        if (targets.Count == 0)
        {
            return;
        }

        List<HighlightGeometryCandidate> candidates;
        try
        {
            candidates = CollectHighlightGeometryCandidates(currentStep);
        }
        catch
        {
            MarkHighlightGeometryFailed(targets);
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target == null)
            {
                continue;
            }

            try
            {
                bool associatedBySingleTargetInference;
                List<HighlightGeometryCandidate> selected = SelectGeometryCandidatesForTarget(
                    target,
                    candidates,
                    targets.Count,
                    out associatedBySingleTargetInference);

                if (selected.Count == 0)
                {
                    MarkHighlightGeometryUnavailable(target, providerFound: false);
                    continue;
                }

                ApplyHighlightGeometryCandidates(target, selected, associatedBySingleTargetInference);
            }
            catch
            {
                MarkHighlightGeometryFailed(target);
            }
        }
    }

    private static void MarkHighlightGeometryFailed(IReadOnlyList<LearningHighlightTargetItem> targets)
    {
        if (targets == null)
        {
            return;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            MarkHighlightGeometryFailed(targets[i]);
        }
    }

    private static List<HighlightGeometryCandidate> CollectHighlightGeometryCandidates(object currentStep)
    {
        List<HighlightGeometryCandidate> candidates = new List<HighlightGeometryCandidate>();
        object executors = TryGetPropertyValue(currentStep, "TutorialStepExecutors");
        if (!(executors is IEnumerable enumerable))
        {
            return candidates;
        }

        int executorCount = 0;
        foreach (object executor in enumerable)
        {
            executorCount++;
            if (executorCount > MaxTutorialExecutors ||
                candidates.Count >= MaxHighlightGeometryProbeItems)
            {
                break;
            }

            try
            {
                TryCollectPendingBuildingDrawerGeometryCandidates(executor, candidates);
                TryCollectExecutorIndicatorGeometryCandidates(executor, candidates);
            }
            catch
            {
                // Geometry reconnaissance is best-effort and must not fail the heartbeat.
            }
        }

        return candidates;
    }

    private static void TryCollectPendingBuildingDrawerGeometryCandidates(
        object executor,
        List<HighlightGeometryCandidate> candidates)
    {
        if (executor == null ||
            candidates == null ||
            GetSimpleTypeName(executor.GetType().FullName) != "TSE_PendingBuildingsDrawer")
        {
            return;
        }

        object entries = TryGetFieldValueRecursive(executor, "Entries") ??
                         TryGetPropertyValue(executor, "Entries");
        TryCollectPendingBuildingEntryGeometryCandidates(
            entries,
            "Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries",
            candidates);
    }

    private static void TryCollectExecutorIndicatorGeometryCandidates(
        object executor,
        List<HighlightGeometryCandidate> candidates)
    {
        if (executor == null ||
            candidates == null)
        {
            return;
        }

        string executorTypeName = GetSimpleTypeName(executor.GetType().FullName);
        if (executorTypeName == "TSE_PendingBuildingsDrawer")
        {
            return;
        }

        object indicator = TryGetFieldValueRecursive(executor, "Indicator") ??
                           TryGetPropertyValue(executor, "Indicator");
        if (indicator == null ||
            GetSimpleTypeName(indicator.GetType().FullName) != "TutorialPendingBuildingsWorldIndicator")
        {
            return;
        }

        object entries = TryGetFieldValueRecursive(indicator, "Entries") ??
                         TryGetPropertyValue(indicator, "Entries");
        TryCollectPendingBuildingEntryGeometryCandidates(
            entries,
            $"Game.Core.Tutorial.StepExecutors.{executorTypeName}.Indicator.Entries",
            candidates);
    }

    private static void TryCollectPendingBuildingEntryGeometryCandidates(
        object entries,
        string sourceSignal,
        List<HighlightGeometryCandidate> candidates)
    {
        if (!(entries is IEnumerable enumerable))
        {
            return;
        }

        int entryCount = 0;
        foreach (object entry in enumerable)
        {
            entryCount++;
            if (entryCount > MaxHighlightGeometryProbeItems ||
                candidates.Count >= MaxHighlightGeometryProbeItems)
            {
                break;
            }

            if (!TryCreateHighlightGeometryCandidate(entry, sourceSignal, out HighlightGeometryCandidate candidate))
            {
                continue;
            }

            TryAddHighlightGeometryCandidate(candidates, candidate);
        }
    }

    private static bool TryCreateHighlightGeometryCandidate(
        object entry,
        string sourceSignal,
        out HighlightGeometryCandidate candidate)
    {
        candidate = null;
        if (entry == null)
        {
            return false;
        }

        object transform = TryGetFieldValueRecursive(entry, "Transform") ??
                           TryGetPropertyValue(entry, "Transform");
        if (!TryReadTransformCell(
                transform,
                sourceSignal + ".Transform.Position",
                out HighlightTargetCell cell))
        {
            return false;
        }

        object definition = TryGetFieldValueRecursive(entry, "Definition") ??
                            TryGetPropertyValue(entry, "Definition");
        List<HighlightTargetCell> cells = new List<HighlightTargetCell> { cell };
        candidate = new HighlightGeometryCandidate
        {
            KeySignals = BuildDefinitionKeySignals(definition),
            Cells = cells,
            CellCount = cells.Count,
            Bounds = HighlightTargetBounds.Unavailable(),
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static void TryAddHighlightGeometryCandidate(
        List<HighlightGeometryCandidate> candidates,
        HighlightGeometryCandidate candidate)
    {
        if (candidate == null ||
            candidates == null ||
            IsDuplicateHighlightGeometryCandidate(candidates, candidate))
        {
            return;
        }

        candidates.Add(candidate);
    }

    private static bool IsDuplicateHighlightGeometryCandidate(
        IReadOnlyList<HighlightGeometryCandidate> candidates,
        HighlightGeometryCandidate candidate)
    {
        if (candidates == null || candidate == null)
        {
            return false;
        }

        HighlightTargetCell candidateCell = TryGetSingleHighlightCell(candidate);
        for (int i = 0; i < candidates.Count; i++)
        {
            HighlightGeometryCandidate existing = candidates[i];
            HighlightTargetCell existingCell = TryGetSingleHighlightCell(existing);
            if (!AreHighlightCellsEquivalent(existingCell, candidateCell))
            {
                continue;
            }

            if (DoHighlightKeySignalsOverlap(existing?.KeySignals, candidate.KeySignals) ||
                string.Equals(existing?.SourceSignal, candidate.SourceSignal, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static HighlightTargetCell TryGetSingleHighlightCell(HighlightGeometryCandidate candidate)
    {
        if (candidate?.Cells == null || candidate.Cells.Count != 1)
        {
            return null;
        }

        return candidate.Cells[0];
    }

    private static bool AreHighlightCellsEquivalent(HighlightTargetCell left, HighlightTargetCell right)
    {
        return left != null &&
               right != null &&
               left.X == right.X &&
               left.Y == right.Y &&
               left.Z == right.Z &&
               string.Equals(left.CoordinateSpace, right.CoordinateSpace, StringComparison.Ordinal);
    }

    private static bool DoHighlightKeySignalsOverlap(
        IReadOnlyList<string> leftSignals,
        IReadOnlyList<string> rightSignals)
    {
        if (leftSignals == null || rightSignals == null)
        {
            return false;
        }

        for (int i = 0; i < leftSignals.Count; i++)
        {
            for (int j = 0; j < rightSignals.Count; j++)
            {
                if (ArePlacementKeysRelated(leftSignals[i], rightSignals[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryReadTransformCell(
        object transform,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        object position = TryGetFieldValueRecursive(transform, "Position") ??
                          TryGetPropertyValue(transform, "Position");
        return TryReadCoordinate(position, sourceSignal, out cell);
    }

    private static bool TryReadCoordinate(
        object coordinate,
        string sourceSignal,
        out HighlightTargetCell cell)
    {
        cell = null;
        if (coordinate == null ||
            !TryReadIntLikeFieldValueRecursive(coordinate, "x", out int x) ||
            !TryReadIntLikeFieldValueRecursive(coordinate, "y", out int y))
        {
            return false;
        }

        int zValue;
        int? z = TryReadIntLikeFieldValueRecursive(coordinate, "z", out zValue) ? zValue : null;
        cell = new HighlightTargetCell
        {
            X = x,
            Y = y,
            Z = z,
            CoordinateSpace = ResolveCoordinateSpace(coordinate.GetType()),
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static string ResolveCoordinateSpace(Type type)
    {
        if (type == null)
        {
            return null;
        }

        string typeName = type.FullName ?? type.Name ?? string.Empty;
        if (typeName.IndexOf("GlobalTile", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "global_tile";
        }

        if (typeName.IndexOf("IslandTile", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "island_tile";
        }

        if (typeName.IndexOf("LocalTile", StringComparison.OrdinalIgnoreCase) >= 0 ||
            typeName.EndsWith(".TileVector", StringComparison.Ordinal))
        {
            return "local_tile";
        }

        if (typeName.IndexOf("GlobalChunk", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "global_chunk";
        }

        if (typeName.IndexOf("IslandChunk", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "island_chunk";
        }

        if (typeName.IndexOf("LocalChunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
            typeName.EndsWith(".ChunkVector", StringComparison.Ordinal))
        {
            return "local_chunk";
        }

        return null;
    }

    private static List<HighlightGeometryCandidate> SelectGeometryCandidatesForTarget(
        LearningHighlightTargetItem target,
        IReadOnlyList<HighlightGeometryCandidate> candidates,
        int targetCount,
        out bool associatedBySingleTargetInference)
    {
        associatedBySingleTargetInference = false;
        List<HighlightGeometryCandidate> selected = new List<HighlightGeometryCandidate>();
        if (candidates == null || candidates.Count == 0)
        {
            return selected;
        }

        for (int i = 0; i < candidates.Count; i++)
        {
            if (DoesGeometryCandidateMatchTarget(target, candidates[i]))
            {
                selected.Add(candidates[i]);
            }
        }

        if (selected.Count > 0)
        {
            return selected;
        }

        if (targetCount == 1 && candidates.Count == 1)
        {
            associatedBySingleTargetInference = true;
            selected.Add(candidates[0]);
        }

        // Some tutorial vocabulary deliberately differs from the concrete building
        // vocabulary: the Half Destroyer initiator creates CutterHalf variants.  A
        // one-placer tutorial can nevertheless own several exact pending-building
        // entries.  Bind that sequence only when all entries describe the same
        // concrete definition family; do not use this fallback for mixed routes.
        if (selected.Count == 0 && targetCount == 1 &&
            CandidatesHaveOneDefinitionFamily(candidates))
        {
            associatedBySingleTargetInference = true;
            selected.AddRange(candidates);
        }

        return selected;
    }

    private static bool CandidatesHaveOneDefinitionFamily(
        IReadOnlyList<HighlightGeometryCandidate> candidates)
    {
        if (candidates == null || candidates.Count < 2)
        {
            return false;
        }

        HighlightGeometryCandidate first = candidates[0];
        for (int i = 1; i < candidates.Count; i++)
        {
            if (!DoHighlightKeySignalsOverlap(first?.KeySignals, candidates[i]?.KeySignals))
            {
                return false;
            }
        }

        return true;
    }

    private static bool DoesGeometryCandidateMatchTarget(
        LearningHighlightTargetItem target,
        HighlightGeometryCandidate candidate)
    {
        if (target == null || candidate == null || candidate.KeySignals == null)
        {
            return false;
        }

        List<string> targetSignals = BuildTargetKeySignals(target);
        for (int i = 0; i < targetSignals.Count; i++)
        {
            for (int j = 0; j < candidate.KeySignals.Count; j++)
            {
                if (ArePlacementKeysRelated(targetSignals[i], candidate.KeySignals[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static List<string> BuildTargetKeySignals(LearningHighlightTargetItem target)
    {
        List<string> signals = new List<string>();
        AddKeySignal(signals, target.TargetKey);
        AddKeySignal(signals, target.MatchingToolKey);
        AddKeySignal(signals, target.TargetLabel);
        return signals;
    }

    private static List<string> BuildDefinitionKeySignals(object definition)
    {
        List<string> signals = new List<string>();
        AddKeySignal(signals, definition);

        object id = TryGetPropertyValue(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "<Id>k__BackingField");
        AddKeySignal(signals, id);
        AddNestedKeySignals(signals, id);

        object groupId = TryGetPropertyValue(definition, "GroupId") ??
                         TryGetFieldValueRecursive(definition, "GroupId") ??
                         TryGetFieldValueRecursive(definition, "<GroupId>k__BackingField");
        AddKeySignal(signals, groupId);
        AddNestedKeySignals(signals, groupId);

        object name = TryGetPropertyValue(definition, "Name") ??
                      TryGetFieldValueRecursive(definition, "Name") ??
                      TryGetFieldValueRecursive(definition, "<Name>k__BackingField");
        AddKeySignal(signals, name);

        return signals;
    }

    private static void AddNestedKeySignals(List<string> signals, object value)
    {
        if (value == null)
        {
            return;
        }

        AddKeySignal(signals, TryGetPropertyValue(value, "Name") ?? TryGetFieldValueRecursive(value, "Name"));
        AddKeySignal(signals, TryGetPropertyValue(value, "Id") ?? TryGetFieldValueRecursive(value, "Id"));
    }

    private static void AddKeySignal(List<string> signals, object value)
    {
        if (signals == null ||
            !TryGetNonEmptyString(value, out string text) ||
            signals.Contains(text))
        {
            return;
        }

        signals.Add(text);
    }

    private static bool ArePlacementKeysRelated(string left, string right)
    {
        string normalizedLeft = NormalizePlacementMatchKey(left);
        string normalizedRight = NormalizePlacementMatchKey(right);
        if (normalizedLeft.Length < 3 || normalizedRight.Length < 3)
        {
            return false;
        }

        return normalizedLeft == normalizedRight ||
               normalizedLeft.IndexOf(normalizedRight, StringComparison.Ordinal) >= 0 ||
               normalizedRight.IndexOf(normalizedLeft, StringComparison.Ordinal) >= 0;
    }

    private static string NormalizePlacementMatchKey(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string lower = value.ToLowerInvariant();
        string[] removableTokens =
        {
            "initiator",
            "placement",
            "placer",
            "building",
            "definition",
            "default",
            "variant",
            "group",
            "tool"
        };

        for (int i = 0; i < removableTokens.Length; i++)
        {
            lower = lower.Replace(removableTokens[i], string.Empty);
        }

        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < lower.Length; i++)
        {
            char c = lower[i];
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static void MarkHighlightGeometryUnavailable(
        LearningHighlightTargetItem target,
        bool providerFound)
    {
        if (target == null)
        {
            return;
        }

        target.PlacementGeometryAvailable = false;
        target.PlacementGeometryStatus = PlacementGeometryStatusValues.Unavailable;
        target.CoordinateSpace = null;
        target.CellCount = null;
        target.Bounds = HighlightTargetBounds.Unavailable();
        target.Cells = new List<HighlightTargetCell>();
        target.PlacementGeometrySourceSignal = null;

        if (providerFound)
        {
            AddWarning(target, HighlightGeometryCellsNotFoundWarning);
            AddWarning(target, HighlightGeometryBoundsNotFoundWarning);
        }
        else
        {
            AddWarning(target, HighlightGeometryProviderNotFoundWarning);
        }
    }

    private static void MarkHighlightGeometryFailed(LearningHighlightTargetItem target)
    {
        if (target == null)
        {
            return;
        }

        target.PlacementGeometryAvailable = false;
        target.PlacementGeometryStatus = PlacementGeometryStatusValues.Failed;
        target.CoordinateSpace = null;
        target.CellCount = null;
        target.Bounds = HighlightTargetBounds.Unavailable();
        target.Cells = new List<HighlightTargetCell>();
        target.PlacementGeometrySourceSignal = null;
        AddWarning(target, HighlightGeometryProbeFailedWarning);
    }

    private static void ApplyHighlightGeometryCandidates(
        LearningHighlightTargetItem target,
        IReadOnlyList<HighlightGeometryCandidate> candidates,
        bool associatedBySingleTargetInference)
    {
        List<HighlightTargetCell> cells = new List<HighlightTargetCell>();
        int cellCount = 0;
        bool cellsTruncated = false;
        bool coordinateSpaceUnknown = false;
        bool runtimeBoundsAvailable = false;
        HighlightTargetBounds runtimeBounds = HighlightTargetBounds.Unavailable();
        string sourceSignal = null;

        for (int i = 0; i < candidates.Count; i++)
        {
            HighlightGeometryCandidate candidate = candidates[i];
            if (candidate == null)
            {
                continue;
            }

            sourceSignal = CombineSourceSignal(sourceSignal, candidate.SourceSignal);

            int candidateCellCount = candidate.CellCount ?? 0;
            if (candidate.Cells != null && candidate.Cells.Count > candidateCellCount)
            {
                candidateCellCount = candidate.Cells.Count;
            }

            cellCount += candidateCellCount;

            if (candidate.Bounds != null && candidate.Bounds.Available)
            {
                runtimeBounds = CombineBounds(runtimeBounds, candidate.Bounds);
                runtimeBoundsAvailable = runtimeBounds.Available;
            }

            if (candidate.Cells == null)
            {
                continue;
            }

            for (int j = 0; j < candidate.Cells.Count; j++)
            {
                HighlightTargetCell cell = candidate.Cells[j];
                if (cell == null)
                {
                    continue;
                }

                coordinateSpaceUnknown = coordinateSpaceUnknown || string.IsNullOrWhiteSpace(cell.CoordinateSpace);

                if (cells.Count < MaxHighlightGeometryCells)
                {
                    cells.Add(cell);
                }
                else
                {
                    cellsTruncated = true;
                }
            }
        }

        HighlightTargetBounds computedBounds = !runtimeBoundsAvailable && cells.Count > 0
            ? BuildBoundsFromCells(cells, sourceSignal, HighlightBoundsSourceValues.ComputedFromExportedCells)
            : HighlightTargetBounds.Unavailable();
        HighlightTargetBounds bounds = runtimeBoundsAvailable ? runtimeBounds : computedBounds;

        target.CellCount = cellCount > 0 ? cellCount : null;
        target.Bounds = bounds;
        target.Cells = cells;
        target.CoordinateSpace = DetermineHighlightTargetCoordinateSpace(bounds, cells);
        target.PlacementGeometrySourceSignal = sourceSignal;

        if (cells.Count > 0 && bounds.Available)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.Available;
        }
        else if (cells.Count > 0)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.CellsAvailable;
        }
        else if (bounds.Available)
        {
            target.PlacementGeometryAvailable = true;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.BoundsOnly;
        }
        else if (target.CellCount.HasValue)
        {
            target.PlacementGeometryAvailable = false;
            target.PlacementGeometryStatus = PlacementGeometryStatusValues.CountOnly;
        }
        else
        {
            MarkHighlightGeometryUnavailable(target, providerFound: true);
            if (associatedBySingleTargetInference)
            {
                AddWarning(target, HighlightGeometrySingleTargetInferredWarning);
            }

            return;
        }

        if (cells.Count == 0)
        {
            AddWarning(target, HighlightGeometryCellsNotFoundWarning);
        }

        if (!runtimeBoundsAvailable)
        {
            AddWarning(target, HighlightGeometryBoundsNotFoundWarning);
        }

        if (cellsTruncated)
        {
            AddWarning(target, HighlightGeometryCellsTruncatedWarning);
        }

        if (coordinateSpaceUnknown || string.IsNullOrWhiteSpace(target.CoordinateSpace))
        {
            AddWarning(target, HighlightGeometryCoordinateSpaceUnknownWarning);
        }

        if (associatedBySingleTargetInference)
        {
            AddWarning(target, HighlightGeometrySingleTargetInferredWarning);
        }
    }

    private static string DetermineHighlightTargetCoordinateSpace(
        HighlightTargetBounds bounds,
        IReadOnlyList<HighlightTargetCell> cells)
    {
        if (bounds != null && bounds.Available && !string.IsNullOrWhiteSpace(bounds.CoordinateSpace))
        {
            return bounds.CoordinateSpace;
        }

        if (cells == null || cells.Count == 0)
        {
            return null;
        }

        string coordinateSpace = null;
        for (int i = 0; i < cells.Count; i++)
        {
            string next = cells[i]?.CoordinateSpace;
            if (string.IsNullOrWhiteSpace(next))
            {
                return null;
            }

            if (coordinateSpace == null)
            {
                coordinateSpace = next;
                continue;
            }

            if (!string.Equals(coordinateSpace, next, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return coordinateSpace;
    }

    private static string CombineSourceSignal(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left))
        {
            return string.IsNullOrWhiteSpace(right) ? null : right;
        }

        if (string.IsNullOrWhiteSpace(right))
        {
            return left;
        }

        return string.Equals(left, right, StringComparison.Ordinal) ? left : null;
    }

    private static HighlightTargetBounds BuildBoundsFromCells(
        IReadOnlyList<HighlightTargetCell> cells,
        string sourceSignal,
        string boundsSource)
    {
        HighlightTargetBounds bounds = HighlightTargetBounds.Unavailable();
        bounds.SourceSignal = sourceSignal;
        bounds.BoundsSource = boundsSource;
        if (cells == null)
        {
            return bounds;
        }

        for (int i = 0; i < cells.Count; i++)
        {
            bounds = IncludeCellInBounds(bounds, cells[i]);
        }

        return bounds;
    }

    private static HighlightTargetBounds IncludeCellInBounds(
        HighlightTargetBounds bounds,
        HighlightTargetCell cell)
    {
        if (cell == null)
        {
            return bounds ?? HighlightTargetBounds.Unavailable();
        }

        string boundsSource = bounds?.BoundsSource;
        string sourceSignal = bounds?.SourceSignal;
        if (bounds == null || !bounds.Available)
        {
            return new HighlightTargetBounds
            {
                Available = true,
                CoordinateSpace = cell.CoordinateSpace,
                BoundsSource = boundsSource,
                SourceSignal = sourceSignal,
                MinX = cell.X,
                MinY = cell.Y,
                MinZ = cell.Z,
                MaxX = cell.X,
                MaxY = cell.Y,
                MaxZ = cell.Z
            };
        }

        bounds.MinX = Math.Min(bounds.MinX.Value, cell.X);
        bounds.MinY = Math.Min(bounds.MinY.Value, cell.Y);
        bounds.MaxX = Math.Max(bounds.MaxX.Value, cell.X);
        bounds.MaxY = Math.Max(bounds.MaxY.Value, cell.Y);
        bounds.MinZ = CombineNullableMinimum(bounds.MinZ, cell.Z);
        bounds.MaxZ = CombineNullableMaximum(bounds.MaxZ, cell.Z);
        if (!string.Equals(bounds.CoordinateSpace, cell.CoordinateSpace, StringComparison.Ordinal))
        {
            bounds.CoordinateSpace = null;
        }

        return bounds;
    }

    private static HighlightTargetBounds CombineBounds(
        HighlightTargetBounds left,
        HighlightTargetBounds right)
    {
        if (right == null || !right.Available)
        {
            return left ?? HighlightTargetBounds.Unavailable();
        }

        if (left == null || !left.Available)
        {
            return new HighlightTargetBounds
            {
                Available = true,
                CoordinateSpace = right.CoordinateSpace,
                BoundsSource = right.BoundsSource,
                SourceSignal = right.SourceSignal,
                MinX = right.MinX,
                MinY = right.MinY,
                MinZ = right.MinZ,
                MaxX = right.MaxX,
                MaxY = right.MaxY,
                MaxZ = right.MaxZ
            };
        }

        left.MinX = CombineNullableMinimum(left.MinX, right.MinX);
        left.MinY = CombineNullableMinimum(left.MinY, right.MinY);
        left.MinZ = CombineNullableMinimum(left.MinZ, right.MinZ);
        left.MaxX = CombineNullableMaximum(left.MaxX, right.MaxX);
        left.MaxY = CombineNullableMaximum(left.MaxY, right.MaxY);
        left.MaxZ = CombineNullableMaximum(left.MaxZ, right.MaxZ);
        if (!string.Equals(left.CoordinateSpace, right.CoordinateSpace, StringComparison.Ordinal))
        {
            left.CoordinateSpace = null;
        }

        if (!string.Equals(left.BoundsSource, right.BoundsSource, StringComparison.Ordinal))
        {
            left.BoundsSource = null;
        }

        left.SourceSignal = CombineSourceSignal(left.SourceSignal, right.SourceSignal);
        return left;
    }

    private static int? CombineNullableMinimum(int? left, int? right)
    {
        if (!left.HasValue)
        {
            return right;
        }

        if (!right.HasValue)
        {
            return left;
        }

        return Math.Min(left.Value, right.Value);
    }

    private static int? CombineNullableMaximum(int? left, int? right)
    {
        if (!left.HasValue)
        {
            return right;
        }

        if (!right.HasValue)
        {
            return left;
        }

        return Math.Max(left.Value, right.Value);
    }

    private static void AddWarning(LearningHighlightTargetItem target, string warning)
    {
        if (target == null)
        {
            return;
        }

        List<string> warnings = target.Warnings as List<string>;
        if (warnings == null)
        {
            warnings = target.Warnings == null
                ? new List<string>()
                : new List<string>(target.Warnings);
            target.Warnings = warnings;
        }

        if (!warnings.Contains(warning))
        {
            warnings.Add(warning);
        }
    }
}
