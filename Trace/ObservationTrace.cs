using System;
using System.Collections.Generic;

namespace mapproj;

public partial class Main
{
    private ObservationTraceStatus ProbeObservationTrace(
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface)
    {
        try
        {
            if (runtime == null || !runtime.GameplaySessionDetected)
            {
                List<string> notes = new List<string>();
                if (PreviousObservation != null)
                {
                    return ResetObservationTrace(
                        reason: "gameplay_session_ended",
                        current: ObservationSnapshot.Empty(ExportTick),
                        previous: PreviousObservation,
                        notes: new List<string> { TraceResetOnNonGameplayWarning });
                }

                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: null,
                    current: ObservationSnapshot.Empty(ExportTick),
                    previous: null,
                    notes: notes,
                    recentEvents: RecentObservationEvents);
            }

            ObservationSnapshot current = BuildObservationSnapshot(
                tick: ExportTick,
                reconnaissance: reconnaissance,
                learningSurface: learningSurface);
            ObservationSnapshot previous = PreviousObservation;
            if (IsObservationSnapshotUnavailable(current))
            {
                string resetReason = "observation_data_unavailable";
                if (previous != null)
                {
                    return ResetObservationTrace(
                        reason: resetReason,
                        current: current,
                        previous: previous,
                        notes: new List<string> { TraceResetOnDataUnavailableWarning });
                }

                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: resetReason,
                    current: current,
                    previous: null,
                    notes: new List<string> { TraceResetOnDataUnavailableWarning },
                    recentEvents: RecentObservationEvents);
            }

            if (previous == null)
            {
                PreviousObservation = current;
                string resetReason = ObservationTraceStarted ? "first_observation_after_reset" : "mod_started";
                ObservationTraceStarted = true;
                return ObservationTraceStatus.NotAvailable(
                    tick: ExportTick,
                    previousTick: null,
                    traceEpoch: ObservationTraceEpoch,
                    resetReason: resetReason,
                    current: current,
                    previous: null,
                    notes: new List<string> { PreviousObservationUnavailableWarning },
                    recentEvents: RecentObservationEvents);
            }

            if (DidObservationSessionReset(previous, current, out string sessionResetReason))
            {
                return ResetObservationTrace(
                    reason: sessionResetReason,
                    current: current,
                    previous: previous,
                    notes: new List<string> { TraceResetOnDataUnavailableWarning });
            }

            ObservationTraceDelta delta = BuildObservationTraceDelta(previous, current);
            ObservationTraceOutcome outcome = ClassifyObservationOutcome(delta, previous, current);
            List<ObservationTraceEvent> newEvents = BuildObservationTraceEvents(ExportTick, delta, previous, current, outcome);
            for (int i = 0; i < newEvents.Count; i++)
            {
                AddRecentObservationEvent(newEvents[i]);
            }

            PreviousObservation = current;
            return new ObservationTraceStatus
            {
                Available = true,
                Tick = ExportTick,
                PreviousTick = previous.Tick,
                TraceEpoch = ObservationTraceEpoch,
                ResetReason = null,
                Current = current,
                Previous = previous,
                Delta = delta,
                Outcome = outcome,
                RecentEvents = new List<ObservationTraceEvent>(RecentObservationEvents)
            };
        }
        catch
        {
            return ObservationTraceStatus.NotAvailable(
                tick: ExportTick,
                previousTick: PreviousObservation?.Tick,
                traceEpoch: ObservationTraceEpoch,
                resetReason: "observation_trace_failed",
                current: ObservationSnapshot.Empty(ExportTick),
                previous: PreviousObservation,
                notes: new List<string> { "observation_trace_failed" },
                recentEvents: RecentObservationEvents);
        }
    }

    private ObservationTraceStatus ResetObservationTrace(
        string reason,
        ObservationSnapshot current,
        ObservationSnapshot previous,
        IReadOnlyList<string> notes)
    {
        ObservationTraceEpoch++;
        PreviousObservation = null;
        RecentObservationEvents.Clear();
        AddRecentObservationEvent(ObservationTraceEvent.ResetEvent(ExportTick, reason, ObservationTraceEpoch));
        return ObservationTraceStatus.NotAvailable(
            tick: ExportTick,
            previousTick: previous?.Tick,
            traceEpoch: ObservationTraceEpoch,
            resetReason: reason,
            current: current,
            previous: previous,
            notes: notes,
            recentEvents: RecentObservationEvents);
    }

    private static bool IsObservationSnapshotUnavailable(ObservationSnapshot snapshot)
    {
        return snapshot == null || !snapshot.BuildingCount.HasValue;
    }

    private static bool DidObservationSessionReset(
        ObservationSnapshot previous,
        ObservationSnapshot current,
        out string resetReason)
    {
        resetReason = null;
        if (previous == null || current == null)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(previous.TutorialStepId) &&
            string.IsNullOrWhiteSpace(current.TutorialStepId))
        {
            resetReason = "tutorial_step_unavailable_after_available";
            return true;
        }

        if (previous.BuildingCount.HasValue && !current.BuildingCount.HasValue)
        {
            resetReason = "map_building_count_unavailable_after_available";
            return true;
        }

        bool buildingCountDropped =
            previous.BuildingCount.HasValue &&
            current.BuildingCount.HasValue &&
            current.BuildingCount.Value < previous.BuildingCount.Value;
        bool progressMovedBackward =
            previous.ProgressCurrent.HasValue &&
            current.ProgressCurrent.HasValue &&
            current.ProgressCurrent.Value < previous.ProgressCurrent.Value;
        if (buildingCountDropped &&
            (progressMovedBackward || !StringEquals(previous.TutorialStepId, current.TutorialStepId)))
        {
            resetReason = "possible_save_or_session_transition";
            return true;
        }

        return false;
    }

    private static ObservationSnapshot BuildObservationSnapshot(
        int tick,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface)
    {
        LearningTutorialSurface tutorial = learningSurface?.Tutorial;
        LearningHighlightTargetsSurface highlightTargets = learningSurface?.HighlightTargets;
        MapSummaryRecon mapSummary = reconnaissance?.MapSummary;
        return new ObservationSnapshot
        {
            Tick = tick,
            TutorialStepId = tutorial?.StepId,
            ProgressCurrent = tutorial?.ProgressCurrent,
            ProgressRequired = tutorial?.ProgressRequired,
            ProgressComplete = tutorial?.Progress?.Complete == true,
            BuildingCount = mapSummary?.BuildingCount,
            HighlightTargetCount = highlightTargets != null && highlightTargets.Available
                ? highlightTargets.Count
                : null
        };
    }

    private static ObservationTraceDelta BuildObservationTraceDelta(
        ObservationSnapshot previous,
        ObservationSnapshot current)
    {
        int? progressDelta = ComputeNullableDelta(previous.ProgressCurrent, current.ProgressCurrent);
        int? buildingCountDelta = ComputeNullableDelta(previous.BuildingCount, current.BuildingCount);
        int? highlightTargetCountDelta = ComputeNullableDelta(previous.HighlightTargetCount, current.HighlightTargetCount);
        return new ObservationTraceDelta
        {
            TutorialStepChanged = !StringEquals(previous.TutorialStepId, current.TutorialStepId),
            PreviousTutorialStepId = previous.TutorialStepId,
            CurrentTutorialStepId = current.TutorialStepId,
            ProgressChanged = !NullableIntEquals(previous.ProgressCurrent, current.ProgressCurrent) ||
                              !NullableIntEquals(previous.ProgressRequired, current.ProgressRequired),
            ProgressDelta = progressDelta,
            BuildingCountChanged = !NullableIntEquals(previous.BuildingCount, current.BuildingCount),
            BuildingCountDelta = buildingCountDelta,
            HighlightTargetCountChanged = !NullableIntEquals(previous.HighlightTargetCount, current.HighlightTargetCount),
            HighlightTargetCountDelta = highlightTargetCountDelta
        };
    }

    private static ObservationTraceOutcome ClassifyObservationOutcome(
        ObservationTraceDelta delta,
        ObservationSnapshot previous,
        ObservationSnapshot current)
    {
        List<string> notes = new List<string>();
        int progressDelta = delta.ProgressDelta ?? 0;
        bool progressRequiredUnchanged = NullableIntEquals(previous.ProgressRequired, current.ProgressRequired);
        if (delta.TutorialStepChanged &&
            IsRecoveryLikeTutorialStep(current.TutorialStepId))
        {
            notes.Add("tutorial_step_changed_to_recovery_like_instruction");
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.PossibleFailureOrRecovery,
                confidence: "tutorial_recovery_step",
                notes: notes);
        }

        if ((progressDelta > 0 &&
             current.ProgressRequired.HasValue &&
             current.ProgressCurrent.HasValue &&
             current.ProgressCurrent.Value >= current.ProgressRequired.Value) ||
            (!previous.ProgressComplete && current.ProgressComplete))
        {
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.TaskComplete,
                confidence: "observed_progress_complete",
                notes: notes);
        }

        if (progressDelta > 0 &&
            progressRequiredUnchanged &&
            current.ProgressCurrent.HasValue &&
            current.ProgressRequired.HasValue &&
            current.ProgressCurrent.Value < current.ProgressRequired.Value)
        {
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.PartialSuccess,
                confidence: "observed_progress_delta",
                notes: notes);
        }

        if (delta.BuildingCountChanged &&
            !delta.ProgressChanged &&
            !delta.TutorialStepChanged)
        {
            notes.Add("building_count_changed_without_progress_or_step_change");
            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.ManualStateChangeObserved,
                confidence: "observed_building_count_delta",
                notes: notes);
        }

        if (HasRelevantObservationChange(delta))
        {
            if (delta.ProgressChanged && !progressRequiredUnchanged)
            {
                notes.Add("progress_required_changed");
            }

            return ObservationTraceOutcome.CreateClassified(
                kind: ObservationOutcomeKinds.UnknownChange,
                confidence: "relevant_fields_changed",
                notes: notes);
        }

        return ObservationTraceOutcome.Unclassified(
            kind: ObservationOutcomeKinds.None,
            confidence: "no_relevant_delta",
            notes: notes);
    }

    private static bool IsRecoveryLikeTutorialStep(string stepId)
    {
        if (string.IsNullOrWhiteSpace(stepId))
        {
            return false;
        }

        string[] recoveryTokens =
        {
            "DeleteWrong",
            "Wrong",
            "Misaligned",
            "Invalid",
            "Delete",
            "Fix"
        };

        for (int i = 0; i < recoveryTokens.Length; i++)
        {
            if (stepId.IndexOf(recoveryTokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasRelevantObservationChange(ObservationTraceDelta delta)
    {
        return delta != null &&
               (delta.TutorialStepChanged ||
                delta.ProgressChanged ||
                delta.BuildingCountChanged ||
                delta.HighlightTargetCountChanged);
    }

    private static List<ObservationTraceEvent> BuildObservationTraceEvents(
        int tick,
        ObservationTraceDelta delta,
        ObservationSnapshot previous,
        ObservationSnapshot current,
        ObservationTraceOutcome outcome)
    {
        List<ObservationTraceEvent> events = new List<ObservationTraceEvent>();
        if (delta == null)
        {
            return events;
        }

        if (delta.TutorialStepChanged)
        {
            events.Add(ObservationTraceEvent.StringEvent(
                tick,
                "tutorial_step_changed",
                previous.TutorialStepId,
                current.TutorialStepId));
        }

        if (delta.ProgressChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "progress_changed",
                previous.ProgressCurrent,
                current.ProgressCurrent,
                delta.ProgressDelta));
        }

        if (delta.BuildingCountChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "building_count_changed",
                previous.BuildingCount,
                current.BuildingCount,
                delta.BuildingCountDelta));
        }

        if (delta.HighlightTargetCountChanged)
        {
            events.Add(ObservationTraceEvent.IntEvent(
                tick,
                "highlight_target_count_changed",
                previous.HighlightTargetCount,
                current.HighlightTargetCount,
                delta.HighlightTargetCountDelta));
        }

        if (outcome != null &&
            outcome.Classified &&
            !string.Equals(outcome.Kind, ObservationOutcomeKinds.None, StringComparison.Ordinal))
        {
            events.Add(ObservationTraceEvent.OutcomeEvent(
                tick,
                outcome,
                previous,
                current,
                delta));
        }

        return events;
    }

    private void AddRecentObservationEvent(ObservationTraceEvent traceEvent)
    {
        if (traceEvent == null)
        {
            return;
        }

        RecentObservationEvents.Add(traceEvent);
        while (RecentObservationEvents.Count > MaxRecentObservationEvents)
        {
            RecentObservationEvents.RemoveAt(0);
        }
    }

    private static int? ComputeNullableDelta(int? previous, int? current)
    {
        if (!previous.HasValue || !current.HasValue)
        {
            return null;
        }

        return current.Value - previous.Value;
    }

    private static bool NullableIntEquals(int? left, int? right)
    {
        return left.HasValue == right.HasValue &&
               (!left.HasValue || left.Value == right.Value);
    }

    private static bool StringEquals(string left, string right)
    {
        return string.Equals(left, right, StringComparison.Ordinal);
    }

    private static string NormalizeTutorialStepId(string rawStepId)
    {
        if (string.IsNullOrWhiteSpace(rawStepId))
        {
            return null;
        }

        string trimmedStepId = rawStepId.Trim();
        if (TryParseLazyTextKey(trimmedStepId, out string parsedStepId))
        {
            return parsedStepId;
        }

        return trimmedStepId.StartsWith("tutorial.", StringComparison.Ordinal)
            ? trimmedStepId
            : "tutorial." + trimmedStepId;
    }

    private static bool TryParseLazyTextKey(string lazyText, out string key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(lazyText))
        {
            return false;
        }

        const string prefix = "LazyText[";
        const string suffix = "]";
        string trimmed = lazyText.Trim();
        if (!trimmed.StartsWith(prefix, StringComparison.Ordinal) ||
            !trimmed.EndsWith(suffix, StringComparison.Ordinal) ||
            trimmed.Length <= prefix.Length + suffix.Length)
        {
            return false;
        }

        key = trimmed.Substring(prefix.Length, trimmed.Length - prefix.Length - suffix.Length);
        return !string.IsNullOrWhiteSpace(key);
    }

}
