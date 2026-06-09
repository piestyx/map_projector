using System;
using System.Collections.Generic;

namespace mapproj;

public partial class Main
{
    private void LogWriteFailure(Exception ex)
    {
        DateTime now = DateTime.UtcNow;
        if ((now - LastFailureLogUtc).TotalSeconds < 30)
        {
            return;
        }

        LastFailureLogUtc = now;
        Logger.Error?.Log($"map_projector heartbeat write failed: {ex}");
    }

    private void AddDiagnosticError(string error)
    {
        AddDiagnostic(DiagnosticErrors, error);
    }

    private void AddDiagnosticWarning(string warning)
    {
        AddDiagnostic(DiagnosticWarnings, warning);
    }
    private void LogRuntimeStatusTransition(RuntimeStatus status)
    {
        if (status.ProbeStatus != RuntimeProbeStatus.ProbeFailed && !FirstProbeSuccessLogged)
        {
            FirstProbeSuccessLogged = true;
            Logger.Info?.Log(
                "map_projector availability probe succeeded: " +
                $"status={status.ProbeStatus}, " +
                $"core={status.CoreAvailable}, " +
                $"local_player={status.LocalPlayerAvailable}, " +
                $"current_map_handle={status.CurrentMapHandleAvailable}, " +
                $"gameplay_session={status.GameplaySessionDetected}, " +
                $"signal={status.GameplaySessionSignal ?? "none"}");
        }

        if (LastProbeStatus != RuntimeProbeStatus.RuntimeAvailableMapHandleOnly &&
            status.ProbeStatus == RuntimeProbeStatus.RuntimeAvailableMapHandleOnly)
        {
            Logger.Info?.Log("map_projector runtime transition: map handle available, gameplay session not proven");
        }
        else if (LastProbeStatus != RuntimeProbeStatus.GameplaySessionDetected &&
                 status.ProbeStatus == RuntimeProbeStatus.GameplaySessionDetected)
        {
            Logger.Info?.Log($"map_projector runtime transition: gameplay session detected ({status.GameplaySessionSignal})");
        }
        else if (LastProbeStatus == RuntimeProbeStatus.GameplaySessionDetected &&
                 status.ProbeStatus != RuntimeProbeStatus.GameplaySessionDetected)
        {
            Logger.Info?.Log($"map_projector runtime transition: gameplay session no longer detected ({status.ProbeStatus})");
        }

        LastProbeStatus = status.ProbeStatus;
    }

    private void LogProbeFailure(Exception ex)
    {
        if (FirstProbeFailureLogged)
        {
            return;
        }

        FirstProbeFailureLogged = true;
        Logger.Error?.Log($"map_projector availability probe failed: {ex}");
    }

    private void LogReconnaissanceStatus(ReconnaissanceStatus reconnaissance)
    {
        if (reconnaissance == null ||
            !reconnaissance.Attempted ||
            reconnaissance.Status == ReconnaissanceStatusValues.Failed ||
            FirstReconnaissanceSuccessLogged)
        {
            return;
        }

        FirstReconnaissanceSuccessLogged = true;
        Logger.Info?.Log(
            "map_projector reconnaissance completed: " +
            $"status={reconnaissance.Status}, " +
            $"map_summary={reconnaissance.MapSummary?.Available}, " +
            $"tutorial_or_objective={reconnaissance.TutorialOrObjective?.Available}, " +
            $"highlight_markers={reconnaissance.HighlightMarkers?.Available}");
    }

    private void LogReconnaissanceFailure(Exception ex)
    {
        if (FirstReconnaissanceFailureLogged)
        {
            return;
        }

        FirstReconnaissanceFailureLogged = true;
        Logger.Error?.Log($"map_projector reconnaissance failed: {ex}");
    }

    private void LogLearningSurfaceStatus(LearningSurfaceStatus learningSurface)
    {
        if (learningSurface == null ||
            !learningSurface.Attempted ||
            learningSurface.Status == LearningSurfaceStatusValues.Failed ||
            FirstLearningSurfaceSuccessLogged)
        {
            return;
        }

        FirstLearningSurfaceSuccessLogged = true;
        Logger.Info?.Log(
            "map_projector learning surface completed: " +
            $"status={learningSurface.Status}, " +
            $"tutorial={learningSurface.Tutorial?.Available}, " +
            $"highlight_targets={learningSurface.HighlightTargets?.Available}, " +
            $"available_tools={learningSurface.AvailableTools?.Available}");
    }

    private void LogLearningSurfaceFailure(Exception ex)
    {
        if (FirstLearningSurfaceFailureLogged)
        {
            return;
        }

        FirstLearningSurfaceFailureLogged = true;
        Logger.Error?.Log($"map_projector learning surface failed: {ex}");
    }

    private void LogSpatialSubstrateStatus(SpatialSubstrateStatus spatialSubstrate)
    {
        if (spatialSubstrate == null ||
            !spatialSubstrate.Attempted ||
            spatialSubstrate.Status == SpatialSubstrateStatusValues.Failed ||
            FirstSpatialSubstrateSuccessLogged)
        {
            return;
        }

        FirstSpatialSubstrateSuccessLogged = true;
        Logger.Info?.Log(
            "map_projector spatial substrate completed: " +
            $"status={spatialSubstrate.Status}, " +
            $"available={spatialSubstrate.Available}, " +
            $"coordinate_space={spatialSubstrate.CoordinateSpace ?? "none"}, " +
            $"island_count={spatialSubstrate.Islands?.Count}");
    }

    private void LogSpatialSubstrateFailure(Exception ex)
    {
        if (FirstSpatialSubstrateFailureLogged)
        {
            return;
        }

        FirstSpatialSubstrateFailureLogged = true;
        Logger.Error?.Log($"map_projector spatial substrate failed: {ex}");
    }

    private IReadOnlyList<string> BuildHeartbeatWarnings(
        RuntimeStatus runtime,
        ReconnaissanceStatus reconnaissance,
        LearningSurfaceStatus learningSurface,
        SpatialSubstrateStatus spatialSubstrate,
        CoordinateModelStatus coordinateModel,
        ObservationTraceStatus observationTrace)
    {
        List<string> warnings = new List<string>(DiagnosticWarnings);
        if (runtime.CurrentMapHandleAvailable && !runtime.GameplaySessionDetected)
        {
            AddDiagnostic(warnings, MapHandleOnlyWarning);
        }

        AddObservationTraceWarnings(warnings, observationTrace);

        if (reconnaissance != null && reconnaissance.Attempted)
        {
            if (reconnaissance.MapSummary == null || !reconnaissance.MapSummary.Available)
            {
                AddDiagnostic(warnings, MapSummaryUnavailableWarning);
            }
            else if (reconnaissance.MapSummary.EntityCount == null &&
                     reconnaissance.MapSummary.IslandCount == null &&
                     reconnaissance.MapSummary.BuildingCount == null)
            {
                AddDiagnostic(warnings, MapSummaryCountsUnavailableWarning);
            }

            if (reconnaissance.TutorialOrObjective == null || !reconnaissance.TutorialOrObjective.Available)
            {
                AddDiagnostic(warnings, TutorialInstructionUnavailableWarning);
            }

            if (reconnaissance.HighlightMarkers == null || !reconnaissance.HighlightMarkers.Available)
            {
                AddDiagnostic(warnings, HighlightMarkersUnavailableWarning);
            }
        }

        if (learningSurface != null && learningSurface.Attempted)
        {
            if (learningSurface.Tutorial == null || !learningSurface.Tutorial.Available)
            {
                AddDiagnostic(warnings, LearningSurfaceTutorialUnavailableWarning);
            }
            else
            {
                if (learningSurface.Tutorial.ProgressCurrent == null ||
                    learningSurface.Tutorial.ProgressRequired == null)
                {
                    AddDiagnostic(warnings, TutorialProgressUnavailableWarning);
                }

                if (!string.IsNullOrWhiteSpace(learningSurface.Tutorial.InstructionTextKey) &&
                    string.IsNullOrWhiteSpace(learningSurface.Tutorial.InstructionText))
                {
                    AddDiagnostic(warnings, LocalizationResolutionUnavailableWarning);
                }

                if (learningSurface.Tutorial.InputHints != null &&
                    learningSurface.Tutorial.InputHints.Count > 0)
                {
                    AddDiagnostic(warnings, SpriteInputHintExtractedWarning);
                }
            }

            if (learningSurface.HighlightTargets == null || !learningSurface.HighlightTargets.Available)
            {
                AddDiagnostic(warnings, LearningSurfaceHighlightTargetsUnavailableWarning);
            }

            if (learningSurface.AvailableTools == null || !learningSurface.AvailableTools.Available)
            {
                AddDiagnostic(warnings, AvailableToolsUnavailableWarning);
            }
            else
            {
                IReadOnlyList<LearningToolItem> toolItems = learningSurface.AvailableTools.Items;
                if (toolItems != null)
                {
                    for (int i = 0; i < toolItems.Count; i++)
                    {
                        LearningToolItem tool = toolItems[i];
                        if (tool == null)
                        {
                            continue;
                        }

                        if (tool.Slot == null || string.IsNullOrWhiteSpace(tool.Key))
                        {
                            AddDiagnostic(warnings, HotbarRuntimeKeybindingUnavailableWarning);
                        }

                        if (tool.InferredHotbarSlot != null ||
                            !string.IsNullOrWhiteSpace(tool.InferredHotbarKey))
                        {
                            AddDiagnostic(warnings, HotbarKeyInferredWarning);
                        }

                        if (string.IsNullOrWhiteSpace(tool.DefinitionId) ||
                            tool.DefinitionId == "Building")
                        {
                            AddDiagnostic(warnings, ToolDefinitionIdGenericWarning);
                        }

                        if (!string.IsNullOrWhiteSpace(tool.LabelKey) &&
                            string.IsNullOrWhiteSpace(tool.Label))
                        {
                            AddDiagnostic(warnings, LocalizationResolutionUnavailableWarning);
                        }
                    }
                }
            }

            if (learningSurface.HighlightTargets != null &&
                learningSurface.HighlightTargets.Available &&
                learningSurface.AvailableTools != null &&
                learningSurface.AvailableTools.Available)
            {
                IReadOnlyList<LearningHighlightTargetItem> targetItems = learningSurface.HighlightTargets.Items;
                if (targetItems != null)
                {
                    for (int i = 0; i < targetItems.Count; i++)
                    {
                        LearningHighlightTargetItem target = targetItems[i];
                        if (target == null)
                        {
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(target.TargetKey) &&
                            target.MatchesAvailableTool != true)
                        {
                            AddDiagnostic(warnings, HighlightToolMatchUnavailableWarning);
                        }

                        if (target.PlacementGeometryStatus == PlacementGeometryStatusValues.Unavailable)
                        {
                            AddDiagnostic(warnings, HighlightGeometryProviderNotFoundWarning);
                        }
                        else if (target.PlacementGeometryStatus == PlacementGeometryStatusValues.Failed)
                        {
                            AddDiagnostic(warnings, HighlightGeometryProbeFailedWarning);
                        }

                        if (target.Warnings == null)
                        {
                            continue;
                        }

                        for (int j = 0; j < target.Warnings.Count; j++)
                        {
                            AddDiagnostic(warnings, target.Warnings[j]);
                        }
                    }
                }
            }
        }

        if (spatialSubstrate != null && spatialSubstrate.Attempted)
        {
            if (spatialSubstrate.Status == SpatialSubstrateStatusValues.Failed)
            {
                AddDiagnostic(warnings, SpatialSubstrateProbeFailedWarning);
            }

            if (spatialSubstrate.Islands == null || !spatialSubstrate.Islands.Available)
            {
                AddDiagnostic(warnings, SpatialSubstrateIslandsNotFoundWarning);
            }

            if (string.IsNullOrWhiteSpace(spatialSubstrate.CoordinateSpace))
            {
                AddDiagnostic(warnings, SpatialSubstrateCoordinateSpaceUnknownWarning);
            }

            IReadOnlyList<SpatialSubstrateIslandItem> items = spatialSubstrate.Islands?.Items;
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    IReadOnlyList<string> itemWarnings = items[i]?.Warnings;
                    if (itemWarnings == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < itemWarnings.Count; j++)
                    {
                        string warning = itemWarnings[j];
                        if (warning == SpatialSubstrateBoundsNotFoundWarning ||
                            warning == SpatialSubstrateFootprintNotFoundWarning ||
                            warning == SpatialSubstrateCoordinateSpaceUnknownWarning ||
                            warning == SpatialSubstrateCellsTruncatedWarning ||
                            warning == SpatialSubstrateProbeFailedWarning)
                        {
                            AddDiagnostic(warnings, warning);
                        }
                    }
                }
            }

            if (spatialSubstrate.ExternalFile == null || !spatialSubstrate.ExternalFile.Available)
            {
                AddDiagnostic(warnings, SpatialSubstrateExternalFileUnavailableWarning);
            }
        }

        if (coordinateModel != null && coordinateModel.Attempted)
        {
            if (coordinateModel.Status == CoordinateModelStatusValues.Failed)
            {
                AddDiagnostic(warnings, CoordinateModelProbeFailedWarning);
            }

            bool anyRelationships = false;
            if (coordinateModel.Relationships != null)
            {
                for (int i = 0; i < coordinateModel.Relationships.Count; i++)
                {
                    anyRelationships |= coordinateModel.Relationships[i]?.Available == true;
                }
            }

            if (!anyRelationships)
            {
                AddDiagnostic(warnings, CoordinateModelConstantsNotFoundWarning);
                AddDiagnostic(warnings, CoordinateModelRelationshipUnverifiedWarning);
            }

            bool anyConversionApis = false;
            if (coordinateModel.ConversionApis != null)
            {
                for (int i = 0; i < coordinateModel.ConversionApis.Count; i++)
                {
                    anyConversionApis |= coordinateModel.ConversionApis[i]?.Available == true;
                }
            }

            if (!anyConversionApis)
            {
                AddDiagnostic(warnings, CoordinateModelConversionApiNotFoundWarning);
            }

            bool anyConversionExamples = false;
            bool anyBoundsSemanticsUnknown = false;
            bool conversionExampleFailed = false;
            if (coordinateModel.ConversionExamples != null)
            {
                for (int i = 0; i < coordinateModel.ConversionExamples.Count; i++)
                {
                    CoordinateConversionExample example = coordinateModel.ConversionExamples[i];
                    anyConversionExamples |= example?.Available == true;
                    if (example?.TargetBounds != null &&
                        example.TargetBounds.Available &&
                        string.Equals(example.TargetBounds.BoundsSemantics, "unknown", StringComparison.Ordinal))
                    {
                        anyBoundsSemanticsUnknown = true;
                    }

                    IReadOnlyList<string> notes = example?.Notes;
                    if (notes == null)
                    {
                        continue;
                    }

                    for (int j = 0; j < notes.Count; j++)
                    {
                        conversionExampleFailed |= string.Equals(
                            notes[j],
                            "runtime_conversion_example_failed",
                            StringComparison.Ordinal);
                    }
                }
            }

            if (!anyConversionExamples)
            {
                AddDiagnostic(warnings, CoordinateModelConversionExampleUnavailableWarning);
            }

            if (anyBoundsSemanticsUnknown)
            {
                AddDiagnostic(warnings, CoordinateModelBoundsSemanticsUnknownWarning);
            }

            if (conversionExampleFailed)
            {
                AddDiagnostic(warnings, CoordinateModelConversionExampleFailedWarning);
            }

            IReadOnlyList<string> coordinateModelNotes = coordinateModel.Notes;
            if (coordinateModelNotes != null)
            {
                for (int i = 0; i < coordinateModelNotes.Count; i++)
                {
                    if (string.Equals(
                            coordinateModelNotes[i],
                            "devlog_chunk_size_wording_may_not_match_runtime_constant",
                            StringComparison.Ordinal))
                    {
                        AddDiagnostic(warnings, CoordinateModelDevlogRuntimeScaleMismatchNotedWarning);
                    }
                }
            }
        }

        return warnings;
    }

    private IReadOnlyList<string> BuildSpatialSubstrateWarnings(SpatialSubstrateStatus spatialSubstrate)
    {
        List<string> warnings = new List<string>(DiagnosticWarnings);
        if (spatialSubstrate == null)
        {
            return warnings;
        }

        if (spatialSubstrate.Status == SpatialSubstrateStatusValues.Failed)
        {
            AddDiagnostic(warnings, SpatialSubstrateProbeFailedWarning);
        }

        if (spatialSubstrate.Islands == null || !spatialSubstrate.Islands.Available)
        {
            AddDiagnostic(warnings, SpatialSubstrateIslandsNotFoundWarning);
        }

        if (string.IsNullOrWhiteSpace(spatialSubstrate.CoordinateSpace))
        {
            AddDiagnostic(warnings, SpatialSubstrateCoordinateSpaceUnknownWarning);
        }

        IReadOnlyList<SpatialSubstrateIslandItem> items = spatialSubstrate.Islands?.Items;
        if (items == null)
        {
            return warnings;
        }

        for (int i = 0; i < items.Count; i++)
        {
            IReadOnlyList<string> itemWarnings = items[i]?.Warnings;
            if (itemWarnings == null)
            {
                continue;
            }

            for (int j = 0; j < itemWarnings.Count; j++)
            {
                AddDiagnostic(warnings, itemWarnings[j]);
            }
        }

        return warnings;
    }

    private static void AddObservationTraceWarnings(
        List<string> warnings,
        ObservationTraceStatus observationTrace)
    {
        if (observationTrace == null ||
            observationTrace.Outcome == null ||
            observationTrace.Outcome.Notes == null)
        {
            return;
        }

        for (int i = 0; i < observationTrace.Outcome.Notes.Count; i++)
        {
            string note = observationTrace.Outcome.Notes[i];
            if (note == PreviousObservationUnavailableWarning ||
                note == TraceResetOnNonGameplayWarning ||
                note == TraceResetOnDataUnavailableWarning)
            {
                AddDiagnostic(warnings, note);
            }
        }
    }

    private static void AddDiagnostic(List<string> diagnostics, string value)
    {
        if (diagnostics.Contains(value))
        {
            return;
        }

        if (diagnostics.Count >= MaxDiagnostics)
        {
            diagnostics.RemoveAt(0);
        }

        diagnostics.Add(value);
    }
}
