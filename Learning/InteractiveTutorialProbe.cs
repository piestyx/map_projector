using System;
using System.Reflection;
using UnityEngine;

namespace mapproj;

public partial class Main
{
    // This reads the one active Belt Anchors tutorial dialog. It does not touch input,
    // placement state, or UI state.
    private InteractiveTutorialSurface ProbeInteractiveTutorial(object localizationResolver)
    {
        InteractiveTutorialSurface surface = InteractiveTutorialSurface.AttemptedUnavailable();
        try
        {
            HUDDialogSimpleInfo infoDialog = FindVisibleSupportedSimpleInfoDialog(
                out string dialogIdentity,
                out string titleTextKey);
            if (infoDialog != null)
            {
                return ProbeSupportedSimpleInfoDialog(
                    infoDialog,
                    dialogIdentity,
                    titleTextKey,
                    localizationResolver);
            }

            HUDDialogBeltAnchorsTutorial dialog = FindVisibleBeltAnchorsDialog();
            if (dialog == null)
            {
                return surface;
            }

            surface.Visible = true;
            surface.DialogType = nameof(HUDDialogBeltAnchorsTutorial);
            surface.TutorialKind = "belt_anchors";
            object currentStep = TryGetFieldValueRecursive(dialog, "CurrentStep");
            if (currentStep != null)
            {
                surface.PhaseId = currentStep.ToString();
                if (TryConvertToInt(currentStep, out int phaseIndex))
                {
                    surface.PhaseIndex = phaseIndex;
                }
            }

            object instructions = TryGetFieldValueRecursive(dialog, "UIInstructionsText");
            object instructionText = TryGetFieldValueRecursive(instructions, "_Text");
            if (TryGetNonEmptyString(instructionText, out string lazyText))
            {
                surface.InstructionLazyText = lazyText;
                surface.InstructionTextKey = TryGetLazyTextKey(lazyText);
            }

            if (TryResolveLocalizedText(instructionText, localizationResolver, out string resolvedText))
            {
                surface.InstructionText = resolvedText;
                surface.InstructionTextPlain = NormalizeRichTextPlain(
                    resolvedText,
                    out _);
            }

            PopulateBeltAnchorSemantics(surface);
            surface.SourceSignal =
                "GameSessionOrchestrator.DialogStack.OpenDialogs; " +
                "HUDDialogBeltAnchorsTutorial.CurrentStep; UIInstructionsText._Text";
            return surface;
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"interactive_tutorial_failed:{ex.GetType().Name}");
            return surface;
        }
    }

    private InteractiveTutorialSurface ProbeSupportedSimpleInfoDialog(
        HUDDialogSimpleInfo dialog,
        string dialogIdentity,
        string titleTextKey,
        object localizationResolver)
    {
        InteractiveTutorialSurface surface = InteractiveTutorialSurface.AttemptedUnavailable();
        surface.Visible = true;
        surface.DialogType = nameof(HUDDialogSimpleInfo);
        surface.DialogIdentity = dialogIdentity;
        surface.TutorialKind = "tutorial_info";
        surface.PhaseId = titleTextKey;
        surface.TitleTextKey = titleTextKey;

        object title = TryGetFieldValueRecursive(
            TryGetFieldValueRecursive(dialog, "UIReferences"),
            "UITitleText");
        object titleText = TryGetFieldValueRecursive(title, "_Text");
        if (TryResolveLocalizedText(titleText, localizationResolver, out string resolvedTitle))
        {
            surface.TitleText = NormalizeRichTextPlain(resolvedTitle, out _);
        }

        object description = TryGetFieldValueRecursive(dialog, "UIDescription");
        object descriptionText = TryGetFieldValueRecursive(description, "_Text");
        if (TryGetNonEmptyString(descriptionText, out string lazyText))
        {
            surface.InstructionLazyText = lazyText;
            surface.InstructionTextKey = TryGetLazyTextKey(lazyText);
        }
        if (TryResolveLocalizedText(descriptionText, localizationResolver, out string resolvedText))
        {
            surface.InstructionText = resolvedText;
            surface.InstructionTextPlain = NormalizeRichTextPlain(resolvedText, out _);
        }
        surface.ExpectedInteraction = "acknowledge_info";
        surface.ExpectedControl = "native_confirm";
        surface.SourceSignal =
            "GameSessionOrchestrator.DialogStack.OpenDialogs; " +
            "HUDDialogSimpleInfo.UIReferences.UITitleText._Text; UIDescription._Text";
        return surface;
    }

    private HUDDialogSimpleInfo FindVisibleSupportedSimpleInfoDialog(
        out string dialogIdentity,
        out string titleTextKey)
    {
        dialogIdentity = null;
        titleTextKey = null;
        System.Collections.IEnumerable openDialogs = TryGetOpenDialogs(TryGetDialogStack());
        if (openDialogs == null) return null;
        UnityEngine.Object[] dialogs = Resources.FindObjectsOfTypeAll(typeof(HUDDialogSimpleInfo));
        if (dialogs == null) return null;
        for (int i = 0; i < dialogs.Length; i++)
        {
            HUDDialogSimpleInfo dialog = dialogs[i] as HUDDialogSimpleInfo;
            if (dialog == null || !dialog.Visible || !IsOpenInDialogStack(openDialogs, dialog))
                continue;
            object title = TryGetFieldValueRecursive(
                TryGetFieldValueRecursive(dialog, "UIReferences"),
                "UITitleText");
            string key = TryGetLazyTextKey(TryGetFieldValueRecursive(title, "_Text")?.ToString());
            if (key == "tutorial.TPSplittersPopup.title")
            {
                dialogIdentity = "splitting_belts";
                titleTextKey = key;
                return dialog;
            }
            if (key == "tutorial.TPHalfDestroyersPopup.title")
            {
                dialogIdentity = "combining_machines";
                titleTextKey = key;
                return dialog;
            }
            if (key == "tutorial.TPFirstMilestoneDelivery_MergersPopup.title")
            {
                dialogIdentity = "merging_belts";
                titleTextKey = key;
                return dialog;
            }
        }
        return null;
    }

    private HUDDialogBeltAnchorsTutorial FindVisibleBeltAnchorsDialog()
    {
        object dialogStack = TryGetDialogStack();
        System.Collections.IEnumerable openDialogs = TryGetOpenDialogs(dialogStack);
        if (openDialogs == null)
        {
            return null;
        }

        UnityEngine.Object[] dialogs = Resources.FindObjectsOfTypeAll(
            typeof(HUDDialogBeltAnchorsTutorial));
        if (dialogs == null)
        {
            return null;
        }

        for (int i = 0; i < dialogs.Length; i++)
        {
            HUDDialogBeltAnchorsTutorial dialog = dialogs[i] as HUDDialogBeltAnchorsTutorial;
            if (dialog != null && dialog.Visible && IsOpenInDialogStack(openDialogs, dialog))
            {
                return dialog;
            }
        }

        return null;
    }

    private object TryGetDialogStack()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionDialogStackField == null)
        {
            GameSessionDialogStackField = currentSubOrchestrator.GetType().GetField(
                "DialogStack",
                BindingFlags.NonPublic | BindingFlags.Instance);
        }

        return GameSessionDialogStackField?.GetValue(currentSubOrchestrator);
    }

    private System.Collections.IEnumerable TryGetOpenDialogs(object dialogStack)
    {
        if (dialogStack == null)
        {
            return null;
        }

        if (HudDialogStackOpenDialogsField == null)
        {
            HudDialogStackOpenDialogsField = dialogStack.GetType().GetField(
                "OpenDialogs",
                BindingFlags.NonPublic | BindingFlags.Instance);
        }

        return HudDialogStackOpenDialogsField?.GetValue(dialogStack) as System.Collections.IEnumerable;
    }

    private static bool IsOpenInDialogStack(
        System.Collections.IEnumerable openDialogs,
        object expected)
    {
        foreach (object dialog in openDialogs)
        {
            if (ReferenceEquals(dialog, expected))
            {
                return true;
            }
        }

        return false;
    }

    private static void PopulateBeltAnchorSemantics(InteractiveTutorialSurface surface)
    {
        switch (surface.PhaseId)
        {
            case "Step0MoveIntoCircle":
                surface.ExpectedInteraction = "continue_drag_to_target";
                surface.ExpectedControl = "move_while_held";
                break;
            case "Step1SelectConveyorBelt":
                surface.ExpectedInteraction = "select_tool";
                surface.ExpectedControl = "press";
                surface.Tool = "BeltDefaultVariant";
                break;
            case "Step2StartMouseDown":
                surface.ExpectedInteraction = "begin_drag";
                surface.ExpectedControl = "hold";
                break;
            case "Step3MoveRight":
            case "Step5MoveDown":
            case "Step7MoveRightAgain":
                surface.ExpectedInteraction = "continue_drag_to_target";
                surface.ExpectedControl = "move_while_held";
                break;
            case "Step4PlaceAnchor":
            case "Step6SecondAnchor":
                surface.ExpectedInteraction = "place_anchor";
                surface.ExpectedControl = "press_while_held";
                break;
            case "Step8Release":
                surface.ExpectedInteraction = "release_drag";
                surface.ExpectedControl = "release";
                break;
            case "Step9Deselect":
                surface.ExpectedInteraction = "finish_or_cancel";
                surface.ExpectedControl = "stop";
                break;
            case "Step10Done":
                surface.ExpectedInteraction = "finish_or_cancel";
                surface.ExpectedControl = "stop";
                break;
        }
    }
}
