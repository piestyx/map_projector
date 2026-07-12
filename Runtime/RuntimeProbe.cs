using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using ShapezShifter.Kit;

namespace mapproj;

public partial class Main
{
    private RuntimeStatus ProbeRuntimeStatus()
    {
        RuntimeStatus status = RuntimeStatus.NotChecked();
        status.ProbeAttempted = true;

        try
        {
            var core = GameHelper.Core;
            status.CoreAvailable = core != null;
            if (!status.CoreAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeUnavailable;
                return status;
            }

            var localPlayer = core.LocalPlayer;
            status.LocalPlayerAvailable = localPlayer != null;
            if (!status.LocalPlayerAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeAvailableNoPlayer;
                return status;
            }

            status.CurrentMapHandleAvailable = localPlayer.CurrentMap != null;
            if (!status.CurrentMapHandleAvailable)
            {
                status.ProbeStatus = RuntimeProbeStatus.RuntimeAvailableNoMapHandle;
                return status;
            }

            status.GameplaySessionDetected = TryDetectGameplaySession(out string gameplaySessionSignal);
            status.GameplaySessionSignal = gameplaySessionSignal;
            status.GameInstanceId = ResolveGameInstanceId(status.GameplaySessionDetected);
            status.ProbeStatus = status.GameplaySessionDetected
                ? RuntimeProbeStatus.GameplaySessionDetected
                : RuntimeProbeStatus.RuntimeAvailableMapHandleOnly;
            return status;
        }
        catch (Exception ex)
        {
            status.ProbeStatus = RuntimeProbeStatus.ProbeFailed;
            AddDiagnosticError($"runtime_probe_failed:{ex.GetType().Name}:{ex.Message}");
            LogProbeFailure(ex);
            return status;
        }
    }

    private bool TryDetectGameplaySession(out string signal)
    {
        const string signalName = "Game.Orchestration.Game.CurrentState";
        signal = signalName + "=unavailable";

        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null)
        {
            return false;
        }

        if (GameOrchestratorGameField == null)
        {
            GameOrchestratorGameField = orchestrator.GetType().GetField(
                "Game",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameOrchestratorGameField == null)
            {
                return false;
            }
        }

        object game = GameOrchestratorGameField.GetValue(orchestrator);
        if (game == null)
        {
            return false;
        }

        if (GameCurrentStateProperty == null)
        {
            GameCurrentStateProperty = game.GetType().GetProperty(
                "CurrentState",
                BindingFlags.Public | BindingFlags.Instance);
            if (GameCurrentStateProperty == null)
            {
                return false;
            }
        }

        object currentState = GameCurrentStateProperty.GetValue(game, null);
        string currentStateName = currentState?.ToString();
        if (string.IsNullOrWhiteSpace(currentStateName))
        {
            return false;
        }

        signal = signalName + "=" + currentStateName;
        return currentStateName == "InGame";
    }

    private object TryGetGameOrchestrator()
    {
        if (GameBootstrapperType == null)
        {
            GameBootstrapperType = ResolveLoadedType("Game.Orchestration.GameBootstrapper", "Game.Orchestration");
            if (GameBootstrapperType == null)
            {
                return null;
            }
        }

        if (GameBootstrapperOrchestratorField == null)
        {
            GameBootstrapperOrchestratorField = GameBootstrapperType.GetField(
                "GameOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Static);
            if (GameBootstrapperOrchestratorField == null)
            {
                return null;
            }
        }

        return GameBootstrapperOrchestratorField.GetValue(null);
    }

    private object TryGetCurrentSubOrchestrator()
    {
        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null)
        {
            return null;
        }

        if (GameOrchestratorCurrentSubOrchestratorField == null)
        {
            GameOrchestratorCurrentSubOrchestratorField = orchestrator.GetType().GetField(
                "CurrentSubOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameOrchestratorCurrentSubOrchestratorField == null)
            {
                return null;
            }
        }

        return GameOrchestratorCurrentSubOrchestratorField.GetValue(orchestrator);
    }

    private ReconnaissanceStatus ProbeReconnaissance(RuntimeStatus runtime)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return ReconnaissanceStatus.SkippedNotInGameplay();
        }

        ReconnaissanceStatus reconnaissance = ReconnaissanceStatus.AttemptedStatus();
        try
        {
            object map = TryGetCurrentMapHandle();
            reconnaissance.MapSummary = ProbeMapSummary(map);

            object tutorialManager = TryGetTutorialManager();
            reconnaissance.TutorialOrObjective = ProbeTutorialOrObjective(tutorialManager);
            reconnaissance.HighlightMarkers = ProbeHighlightMarkers(tutorialManager);
            reconnaissance.Status = DetermineReconnaissanceStatus(reconnaissance);
            return reconnaissance;
        }
        catch (Exception ex)
        {
            reconnaissance.Status = ReconnaissanceStatusValues.Failed;
            AddDiagnosticError($"reconnaissance_failed:{ex.GetType().Name}:{ex.Message}");
            LogReconnaissanceFailure(ex);
            return reconnaissance;
        }
    }

    private object TryGetCurrentMapHandle()
    {
        var core = GameHelper.Core;
        if (core == null)
        {
            return null;
        }

        var localPlayer = core.LocalPlayer;
        if (localPlayer == null)
        {
            return null;
        }

        return localPlayer.CurrentMap;
    }

    private string ResolveGameInstanceId(bool gameplaySessionDetected)
    {
        if (!gameplaySessionDetected)
        {
            LastObservedGameInstanceHandle = null;
            CurrentGameInstanceId = null;
            return null;
        }

        object currentMapHandle = TryGetCurrentMapHandle();
        if (currentMapHandle == null)
        {
            LastObservedGameInstanceHandle = null;
            CurrentGameInstanceId = null;
            return null;
        }

        if (!ReferenceEquals(currentMapHandle, LastObservedGameInstanceHandle))
        {
            GameInstanceEpoch++;
            LastObservedGameInstanceHandle = currentMapHandle;
            CurrentGameInstanceId = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "game-instance-{0:D8}-map-{1:x8}",
                GameInstanceEpoch,
                RuntimeHelpers.GetHashCode(currentMapHandle));
        }

        return CurrentGameInstanceId;
    }

    private object TryGetTutorialManager()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionTutorialField == null)
        {
            GameSessionTutorialField = currentSubOrchestrator.GetType().GetField(
                "Tutorial",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionTutorialField == null)
            {
                return null;
            }
        }

        return GameSessionTutorialField.GetValue(currentSubOrchestrator);
    }
}
