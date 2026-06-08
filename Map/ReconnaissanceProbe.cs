using System;
using System.Collections;
using System.Collections.Generic;

namespace mapproj;

public partial class Main
{
    private static MapSummaryRecon ProbeMapSummary(object map)
    {
        MapSummaryRecon summary = MapSummaryRecon.AttemptedStatus();
        if (map == null)
        {
            return summary;
        }

        summary.TypeName = map.GetType().FullName;
        if (TryGetIntProperty(map, "EntityCount", out int entityCount))
        {
            summary.EntityCount = entityCount;
        }

        if (TryGetIntProperty(map, "IslandCount", out int islandCount))
        {
            summary.IslandCount = islandCount;
        }

        if (TryGetIntProperty(map, "BuildingCount", out int buildingCount))
        {
            summary.BuildingCount = buildingCount;
        }

        summary.Available = !string.IsNullOrWhiteSpace(summary.TypeName);
        return summary;
    }

    private static TutorialOrObjectiveRecon ProbeTutorialOrObjective(object tutorialManager)
    {
        TutorialOrObjectiveRecon tutorial = TutorialOrObjectiveRecon.AttemptedStatus();
        if (tutorialManager == null)
        {
            return tutorial;
        }

        object currentStep = TryGetPropertyValue(tutorialManager, "CurrentMainStep");
        if (currentStep == null)
        {
            return tutorial;
        }

        object builtText = TryInvokeParameterlessMethod(currentStep, "BuildText");
        if (TryGetNonEmptyString(builtText, out string instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.BuildText().ToString()";
            return tutorial;
        }

        object baseText = TryGetPropertyValue(currentStep, "BaseText");
        if (TryGetNonEmptyString(baseText, out instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.BaseText.ToString()";
            return tutorial;
        }

        object stepId = TryGetPropertyValue(currentStep, "Id");
        if (TryGetNonEmptyString(stepId, out instructionText))
        {
            tutorial.Available = true;
            tutorial.InstructionText = instructionText;
            tutorial.SourceSignal = "Game.Tutorial.TutorialManager.CurrentMainStep.Id";
        }

        return tutorial;
    }

    private static HighlightMarkersRecon ProbeHighlightMarkers(object tutorialManager)
    {
        const int MaxMarkerCountProbe = 1000;

        HighlightMarkersRecon markers = HighlightMarkersRecon.AttemptedStatus();
        if (tutorialManager == null)
        {
            return markers;
        }

        object highlightedPlacers = TryGetPropertyValue(tutorialManager, "HighlightedPlacers") ??
                                    TryInvokeParameterlessMethod(tutorialManager, "GetHighlightedPlacers");
        if (highlightedPlacers is IEnumerable enumerable &&
            TryCountEnumerableBounded(enumerable, MaxMarkerCountProbe, out int markerCount))
        {
            markers.Available = true;
            markers.MarkerCount = markerCount;
            markers.SourceSignal = "Game.Tutorial.TutorialManager.HighlightedPlacers";
        }

        return markers;
    }

    private static string DetermineReconnaissanceStatus(ReconnaissanceStatus reconnaissance)
    {
        if (reconnaissance == null || !reconnaissance.Attempted)
        {
            return ReconnaissanceStatusValues.NotAttempted;
        }

        int availableSections = 0;
        if (reconnaissance.MapSummary != null && reconnaissance.MapSummary.Available)
        {
            availableSections++;
        }

        if (reconnaissance.TutorialOrObjective != null && reconnaissance.TutorialOrObjective.Available)
        {
            availableSections++;
        }

        if (reconnaissance.HighlightMarkers != null && reconnaissance.HighlightMarkers.Available)
        {
            availableSections++;
        }

        if (availableSections == 0)
        {
            return ReconnaissanceStatusValues.Unavailable;
        }

        return availableSections == 3
            ? ReconnaissanceStatusValues.Available
            : ReconnaissanceStatusValues.Partial;
    }

}
