using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace mapproj;

public partial class Main
{
    private void TryAppendMeaningfulObservationEvent(
        DateTime exportedAtUtc,
        ObservationTraceStatus observationTrace,
        LearningSurfaceStatus learningSurface,
        PlacedBuildingsSurface placedBuildings)
    {
        if (!ShouldExportMeaningfulObservationEvent(observationTrace))
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(EventLogPath))
        {
            AddDiagnosticWarning(EventExportUnavailableWarning);
            return;
        }

        string eventIdentity = BuildMeaningfulObservationEventIdentity(observationTrace);
        if (!string.IsNullOrWhiteSpace(eventIdentity) &&
            eventIdentity == LastWrittenMeaningfulEventIdentity)
        {
            AddDiagnosticWarning(EventDuplicateSuppressedWarning);
            return;
        }

        try
        {
            MeaningfulEventRecord record = BuildMeaningfulEventRecord(
                exportedAtUtc: exportedAtUtc,
                observationTrace: observationTrace,
                learningSurface: learningSurface,
                placedBuildings: placedBuildings);

            string eventDirectory = Path.GetDirectoryName(EventLogPath);
            if (!string.IsNullOrWhiteSpace(eventDirectory))
            {
                Directory.CreateDirectory(eventDirectory);
            }

            string line = MeaningfulEventJson.Serialize(record);
            File.AppendAllText(EventLogPath, line + Environment.NewLine, new UTF8Encoding(false));
            LastWrittenMeaningfulEventIdentity = eventIdentity;
        }
        catch (Exception ex)
        {
            AddDiagnosticWarning(EventAppendFailedWarning);
            Logger.Error?.Log($"map_projector meaningful event append failed: {ex}");
        }
    }

    private static bool ShouldExportMeaningfulObservationEvent(ObservationTraceStatus observationTrace)
    {
        return observationTrace != null &&
               observationTrace.Outcome != null &&
               observationTrace.Outcome.Classified &&
               !string.IsNullOrWhiteSpace(observationTrace.Outcome.Kind) &&
               !string.Equals(observationTrace.Outcome.Kind, ObservationOutcomeKinds.None, StringComparison.Ordinal);
    }

    private static string BuildMeaningfulObservationEventIdentity(ObservationTraceStatus observationTrace)
    {
        if (observationTrace == null)
        {
            return null;
        }

        ObservationTraceOutcome outcome = observationTrace.Outcome;
        ObservationTraceDelta delta = observationTrace.Delta;
        return string.Join(
            "|",
            observationTrace.TraceEpoch.ToString(),
            observationTrace.Tick.ToString(),
            outcome?.Kind ?? string.Empty,
            outcome?.Confidence ?? string.Empty,
            delta?.ProgressDelta?.ToString() ?? string.Empty,
            delta?.BuildingCountDelta?.ToString() ?? string.Empty,
            delta?.PreviousTutorialStepId ?? string.Empty,
            delta?.CurrentTutorialStepId ?? string.Empty);
    }

    private static MeaningfulEventRecord BuildMeaningfulEventRecord(
        DateTime exportedAtUtc,
        ObservationTraceStatus observationTrace,
        LearningSurfaceStatus learningSurface,
        PlacedBuildingsSurface placedBuildings)
    {
        MeaningfulEventTutorial tutorial = BuildMeaningfulEventTutorial(observationTrace, learningSurface);
        LearningToolItem tool = ResolveMeaningfulEventTool(learningSurface);
        PlacedBuildingItem placedBuilding = ResolveMeaningfulEventPlacedBuilding(
            observationTrace,
            placedBuildings,
            tool);
        return new MeaningfulEventRecord
        {
            SchemaVersion = "event.0.1",
            ExportTick = observationTrace?.Tick ?? 0,
            ExportedAtUtc = exportedAtUtc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            EventKind = observationTrace?.Outcome?.Kind,
            Confidence = observationTrace?.Outcome?.Confidence,
            TraceEpoch = observationTrace?.TraceEpoch ?? 0,
            Tutorial = tutorial,
            Tool = BuildMeaningfulEventTool(tool),
            Delta = BuildMeaningfulEventDelta(observationTrace?.Delta),
            PlacedBuilding = BuildMeaningfulEventPlacedBuilding(placedBuilding),
            Notes = observationTrace?.Outcome?.Notes == null
                ? new List<string>()
                : new List<string>(observationTrace.Outcome.Notes)
        };
    }

    private static MeaningfulEventTutorial BuildMeaningfulEventTutorial(
        ObservationTraceStatus observationTrace,
        LearningSurfaceStatus learningSurface)
    {
        LearningTutorialSurface tutorial = learningSurface?.Tutorial;
        ObservationSnapshot previous = observationTrace?.Previous;
        ObservationSnapshot current = observationTrace?.Current;
        return new MeaningfulEventTutorial
        {
            StepId = current?.TutorialStepId ?? tutorial?.StepId,
            PreviousStepId = previous?.TutorialStepId,
            InstructionTextPlain = tutorial?.InstructionTextPlain,
            InputHints = BuildMeaningfulEventInputHints(tutorial?.InputHints),
            ProgressBefore = previous?.ProgressCurrent,
            ProgressAfter = current?.ProgressCurrent,
            ProgressRequired = current?.ProgressRequired ?? previous?.ProgressRequired
        };
    }

    private static IReadOnlyList<string> BuildMeaningfulEventInputHints(IReadOnlyList<InputHintSurface> inputHints)
    {
        List<string> values = new List<string>();
        if (inputHints == null)
        {
            return values;
        }

        for (int i = 0; i < inputHints.Count; i++)
        {
            InputHintSurface hint = inputHints[i];
            if (hint == null)
            {
                continue;
            }

            string text = !string.IsNullOrWhiteSpace(hint.Name)
                ? hint.Name
                : hint.Kind;
            if (string.IsNullOrWhiteSpace(text) || values.Contains(text))
            {
                continue;
            }

            values.Add(text);
        }

        return values;
    }

    private static LearningToolItem ResolveMeaningfulEventTool(LearningSurfaceStatus learningSurface)
    {
        if (learningSurface?.HighlightTargets?.Items == null ||
            learningSurface.AvailableTools?.Items == null)
        {
            return null;
        }

        IReadOnlyList<LearningToolItem> tools = learningSurface.AvailableTools.Items;
        IReadOnlyList<LearningHighlightTargetItem> targets = learningSurface.HighlightTargets.Items;
        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target == null ||
                target.MatchesAvailableTool != true ||
                !target.MatchingToolIndex.HasValue)
            {
                continue;
            }

            int index = target.MatchingToolIndex.Value;
            if (index < 0 || index >= tools.Count)
            {
                continue;
            }

            return tools[index];
        }

        return null;
    }

    private static MeaningfulEventTool BuildMeaningfulEventTool(LearningToolItem tool)
    {
        return new MeaningfulEventTool
        {
            Label = tool?.Label,
            DefinitionId = tool?.DefinitionId,
            PlacementInitiatorId = tool?.PlacementInitiatorId,
            InferredHotbarKey = tool?.InferredHotbarKey
        };
    }

    private static MeaningfulEventDelta BuildMeaningfulEventDelta(ObservationTraceDelta delta)
    {
        return new MeaningfulEventDelta
        {
            ProgressDelta = delta?.ProgressDelta,
            BuildingCountDelta = delta?.BuildingCountDelta
        };
    }

    private static PlacedBuildingItem ResolveMeaningfulEventPlacedBuilding(
        ObservationTraceStatus observationTrace,
        PlacedBuildingsSurface placedBuildings,
        LearningToolItem tool)
    {
        if (placedBuildings?.Items == null || placedBuildings.Items.Count == 0)
        {
            return null;
        }

        if (observationTrace?.Delta?.BuildingCountDelta > 0)
        {
            PlacedBuildingItem matchedToTool = FindPlacedBuildingMatchingTool(placedBuildings.Items, tool);
            if (matchedToTool != null)
            {
                return matchedToTool;
            }

            PlacedBuildingItem matchedToTutorial = FindPlacedBuildingMarkedAsTutorialMatch(placedBuildings.Items);
            if (matchedToTutorial != null)
            {
                return matchedToTutorial;
            }

            return placedBuildings.Items[placedBuildings.Items.Count - 1];
        }

        if (string.Equals(
                observationTrace?.Outcome?.Kind,
                ObservationOutcomeKinds.PossibleFailureOrRecovery,
                StringComparison.Ordinal))
        {
            return FindPlacedBuildingMarkedAsTutorialMatch(placedBuildings.Items);
        }

        return null;
    }

    private static PlacedBuildingItem FindPlacedBuildingMatchingTool(
        IReadOnlyList<PlacedBuildingItem> items,
        LearningToolItem tool)
    {
        if (items == null || tool == null)
        {
            return null;
        }

        for (int i = items.Count - 1; i >= 0; i--)
        {
            PlacedBuildingItem item = items[i];
            if (item == null)
            {
                continue;
            }

            if (DoesPlacedBuildingMatchTool(
                    item.DefinitionId,
                    item.VariantId,
                    tool,
                    out string unused))
            {
                return item;
            }
        }

        return null;
    }

    private static PlacedBuildingItem FindPlacedBuildingMarkedAsTutorialMatch(IReadOnlyList<PlacedBuildingItem> items)
    {
        if (items == null)
        {
            return null;
        }

        for (int i = items.Count - 1; i >= 0; i--)
        {
            PlacedBuildingItem item = items[i];
            if (item?.MatchesCurrentTutorialTool == true)
            {
                return item;
            }
        }

        return null;
    }

    private static MeaningfulEventPlacedBuilding BuildMeaningfulEventPlacedBuilding(PlacedBuildingItem placedBuilding)
    {
        if (placedBuilding == null)
        {
            return MeaningfulEventPlacedBuilding.Unavailable();
        }

        return new MeaningfulEventPlacedBuilding
        {
            Available = true,
            DefinitionId = placedBuilding.DefinitionId,
            VariantId = placedBuilding.VariantId,
            Label = placedBuilding.Label,
            Position = BuildMeaningfulEventPlacedBuildingPosition(placedBuilding.TransformPosition),
            Orientation = placedBuilding.Orientation?.Value
        };
    }

    private static MeaningfulEventPlacedBuildingPosition BuildMeaningfulEventPlacedBuildingPosition(
        PlacedBuildingPosition position)
    {
        if (position == null || !position.Available)
        {
            return MeaningfulEventPlacedBuildingPosition.Unavailable();
        }

        return new MeaningfulEventPlacedBuildingPosition
        {
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            CoordinateSpace = position.CoordinateSpace
        };
    }
}
