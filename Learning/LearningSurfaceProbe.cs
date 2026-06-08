using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace mapproj;

public partial class Main
{
    private LearningSurfaceStatus ProbeLearningSurface(RuntimeStatus runtime)
    {
        if (runtime == null || !runtime.GameplaySessionDetected)
        {
            return LearningSurfaceStatus.SkippedNotInGameplay();
        }

        LearningSurfaceStatus learningSurface = LearningSurfaceStatus.AttemptedStatus();
        try
        {
            object tutorialManager = TryGetTutorialManager();
            object currentStep = TryGetPropertyValue(tutorialManager, "CurrentMainStep");
            object localizationResolver = TryGetLocalizationResolver();
            object playerInteraction = TryGetPlayerInteractionOrchestrator();
            object placementInitiatorRegistry = TryGetPlacementInitiatorRegistry(playerInteraction);
            learningSurface.Tutorial = ProbeLearningTutorial(currentStep, localizationResolver);
            learningSurface.HighlightTargets = ProbeLearningHighlightTargets(tutorialManager);
            learningSurface.AvailableTools = ProbeAvailableTools(
                playerInteraction,
                placementInitiatorRegistry,
                localizationResolver);
            ConnectHighlightTargetsToAvailableTools(learningSurface.HighlightTargets, learningSurface.AvailableTools);
            ProbeLearningHighlightTargetPlacementGeometry(currentStep, learningSurface.HighlightTargets);
            learningSurface.Status = DetermineLearningSurfaceStatus(learningSurface);
            return learningSurface;
        }
        catch (Exception ex)
        {
            learningSurface.Status = LearningSurfaceStatusValues.Failed;
            AddDiagnosticError($"learning_surface_failed:{ex.GetType().Name}:{ex.Message}");
            LogLearningSurfaceFailure(ex);
            return learningSurface;
        }
    }

    private static LearningTutorialSurface ProbeLearningTutorial(object currentStep, object localizationResolver)
    {
        LearningTutorialSurface tutorial = LearningTutorialSurface.Unavailable();
        if (currentStep == null)
        {
            return tutorial;
        }

        List<string> sourceSignals = new List<string>();
        string rawStepId = null;
        object stepId = TryGetPropertyValue(currentStep, "Id");
        if (TryGetNonEmptyString(stepId, out rawStepId))
        {
            tutorial.StepId = NormalizeTutorialStepId(rawStepId);
            sourceSignals.Add("Game.Tutorial.TutorialManager.CurrentMainStep.Id");
        }

        object builtText = TryInvokeParameterlessMethod(currentStep, "BuildText");
        if (TryGetNonEmptyString(builtText, out string instructionLazyText))
        {
            tutorial.InstructionLazyText = instructionLazyText;
            tutorial.InstructionTextKey = TryGetLazyTextKey(instructionLazyText);
            sourceSignals.Add("Game.Tutorial.TutorialManager.CurrentMainStep.BuildText().ToString()");
        }

        if (tutorial.StepId == null &&
            TryParseLazyTextKey(tutorial.InstructionLazyText, out string parsedStepId))
        {
            tutorial.StepId = parsedStepId;
            sourceSignals.Add("LazyText[...] fallback");
        }

        if (tutorial.InstructionTextKey == null)
        {
            tutorial.InstructionTextKey = tutorial.StepId;
        }

        if (TryResolveLocalizedText(builtText, localizationResolver, out string resolvedInstructionText))
        {
            tutorial.InstructionText = resolvedInstructionText;
            tutorial.InstructionTextPlain = NormalizeRichTextPlain(
                resolvedInstructionText,
                out IReadOnlyList<InputHintSurface> inputHints);
            tutorial.InputHints = inputHints;
            sourceSignals.Add("Core.Localization.IText.Build(StringBuilder, GlobalLocalizationManager.Resolver, DefaultTextStyleProvider.Instance)");
        }

        if (TryExtractTutorialProgress(
                currentStep,
                out int progressCurrent,
                out int progressRequired,
                out string progressSourceSignal))
        {
            tutorial.ProgressCurrent = progressCurrent;
            tutorial.ProgressRequired = progressRequired;
            tutorial.Progress = LearningProgressSurface.From(progressCurrent, progressRequired);
            sourceSignals.Add(progressSourceSignal);
        }

        tutorial.Available =
            tutorial.StepId != null ||
            tutorial.InstructionLazyText != null ||
            tutorial.InstructionTextKey != null ||
            tutorial.InstructionText != null ||
            tutorial.ProgressCurrent.HasValue ||
            tutorial.ProgressRequired.HasValue;
        tutorial.SourceSignal = sourceSignals.Count == 0 ? null : string.Join("; ", sourceSignals);
        return tutorial;
    }

    private static bool TryExtractTutorialProgress(
        object currentStep,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;

        object executors = TryGetPropertyValue(currentStep, "TutorialStepExecutors");
        if (!(executors is IEnumerable enumerable))
        {
            return false;
        }

        int executorCount = 0;
        foreach (object executor in enumerable)
        {
            executorCount++;
            if (executorCount > MaxTutorialExecutors)
            {
                return false;
            }

            if (TryExtractTutorialProgressFromExecutor(
                    executor,
                    out progressCurrent,
                    out progressRequired,
                    out sourceSignal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryExtractTutorialProgressFromExecutor(
        object executor,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;
        if (executor == null)
        {
            return false;
        }

        Type type = executor.GetType();
        while (type != null)
        {
            FieldInfo[] fields = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                if (!IsPotentialTutorialProgressField(fields[i]))
                {
                    continue;
                }

                object fieldValue;
                try
                {
                    fieldValue = fields[i].GetValue(executor);
                }
                catch
                {
                    continue;
                }

                if (TryExtractTutorialProgressFromValue(
                        fieldValue,
                        out progressCurrent,
                        out progressRequired,
                        out sourceSignal))
                {
                    return true;
                }
            }

            type = type.BaseType;
        }

        return false;
    }

    private static bool IsPotentialTutorialProgressField(FieldInfo field)
    {
        if (field == null)
        {
            return false;
        }

        string fieldName = field.Name ?? string.Empty;
        string fieldTypeName = field.FieldType?.Name ?? string.Empty;
        string fieldFullTypeName = field.FieldType?.FullName ?? string.Empty;
        return fieldName.IndexOf("Binder", StringComparison.OrdinalIgnoreCase) >= 0 ||
               fieldTypeName.IndexOf("Binder", StringComparison.OrdinalIgnoreCase) >= 0 ||
               fieldFullTypeName.IndexOf("StringBinders", StringComparison.Ordinal) >= 0;
    }

    private static bool TryExtractTutorialProgressFromValue(
        object value,
        out int progressCurrent,
        out int progressRequired,
        out string sourceSignal)
    {
        progressCurrent = 0;
        progressRequired = 0;
        sourceSignal = null;
        if (value == null)
        {
            return false;
        }

        if (IsTutorialProgressBinder(value) &&
            TryReadTutorialProgressBinder(value, out progressCurrent, out progressRequired))
        {
            sourceSignal = "TutorialStepExecutors.*.TutorialStepPlacementCountStringBinder";
            return true;
        }

        if (!(value is IEnumerable enumerable) || value is string)
        {
            return false;
        }

        int binderCount = 0;
        foreach (object item in enumerable)
        {
            binderCount++;
            if (binderCount > MaxNestedStringBinders)
            {
                return false;
            }

            if (IsTutorialProgressBinder(item) &&
                TryReadTutorialProgressBinder(item, out progressCurrent, out progressRequired))
            {
                sourceSignal = "TutorialStepExecutors.*.StringBinders.*.TutorialStepPlacementCountStringBinder";
                return true;
            }
        }

        return false;
    }

    private static bool IsTutorialProgressBinder(object value)
    {
        if (value == null)
        {
            return false;
        }

        Type type = value.GetType();
        return type.Name == "TutorialStepPlacementCountStringBinder" ||
               type.FullName == "Game.Core.Tutorial.StringBinders.TutorialStepPlacementCountStringBinder";
    }

    private static bool TryReadTutorialProgressBinder(
        object binder,
        out int progressCurrent,
        out int progressRequired)
    {
        progressCurrent = 0;
        progressRequired = 0;
        if (!TryGetIntFieldValueRecursive(binder, "Current", out progressCurrent) ||
            !TryGetIntFieldValueRecursive(binder, "Required", out progressRequired))
        {
            return false;
        }

        return progressRequired > 0;
    }

    private static LearningHighlightTargetsSurface ProbeLearningHighlightTargets(object tutorialManager)
    {
        LearningHighlightTargetsSurface targets = LearningHighlightTargetsSurface.Unavailable();
        if (tutorialManager == null)
        {
            return targets;
        }

        object highlightedPlacers = TryGetPropertyValue(tutorialManager, "HighlightedPlacers") ??
                                    TryInvokeParameterlessMethod(tutorialManager, "GetHighlightedPlacers");
        if (!(highlightedPlacers is IEnumerable enumerable))
        {
            return targets;
        }

        try
        {
            List<LearningHighlightTargetItem> items = new List<LearningHighlightTargetItem>();
            int count = 0;
            foreach (object item in enumerable)
            {
                count++;
                if (count > MaxHighlightTargetCountProbe)
                {
                    return LearningHighlightTargetsSurface.Unavailable();
                }

                if (items.Count < MaxHighlightTargetItems)
                {
                    items.Add(BuildHighlightTargetItem(item));
                }
            }

            targets.Available = true;
            targets.Count = count;
            targets.Items = items;
            return targets;
        }
        catch
        {
            return LearningHighlightTargetsSurface.Unavailable();
        }
    }

    private static LearningHighlightTargetItem BuildHighlightTargetItem(object target)
    {
        return new LearningHighlightTargetItem
        {
            TypeName = target?.GetType().FullName,
            TargetKey = TryReadHighlightTargetKey(target),
            PlacementGeometryAvailable = false,
            PlacementGeometryStatus = PlacementGeometryStatusValues.Unavailable,
            CellCount = null,
            Bounds = HighlightTargetBounds.Unavailable(),
            Cells = new List<HighlightTargetCell>(),
            PlacementGeometrySourceSignal = null,
            Warnings = new List<string>(),
            SourceSignal = "Game.Tutorial.TutorialManager.HighlightedPlacers"
        };
    }

    private static string TryReadHighlightTargetKey(object target)
    {
        if (target == null)
        {
            return null;
        }

        object id = TryGetFieldValueRecursive(target, "Id") ?? TryGetPropertyValue(target, "Id");
        if (TryGetNonEmptyString(id, out string idText))
        {
            return idText;
        }

        return TryGetNonEmptyString(target, out string targetText) ? targetText : null;
    }

    private LearningAvailableToolsSurface ProbeAvailableTools(
        object playerInteraction,
        object placementInitiatorRegistry,
        object localizationResolver)
    {
        LearningAvailableToolsSurface tools = LearningAvailableToolsSurface.AttemptedUnavailable();
        if (playerInteraction == null)
        {
            return tools;
        }

        object toolbar = TryGetToolbarModel(playerInteraction);
        object rootElement = TryGetPropertyValue(toolbar, "RootElement");
        if (rootElement == null)
        {
            return tools;
        }

        List<ToolbarElementSnapshot> elements = new List<ToolbarElementSnapshot>();
        if (!TryCollectToolbarElements(rootElement, elements, new List<int>(), MaxToolbarElements))
        {
            return tools;
        }

        List<LearningToolItem> items = new List<LearningToolItem>();
        for (int i = 0; i < elements.Count && items.Count < MaxAvailableToolItems; i++)
        {
            object element = elements[i].Element;
            if (!IsAvailableToolbarCandidate(element))
            {
                continue;
            }

            items.Add(BuildAvailableToolItem(
                element,
                toolbarIndex: items.Count,
                toolbarPath: FormatToolbarPath(elements[i].Path),
                placementInitiatorRegistry: placementInitiatorRegistry,
                localizationResolver: localizationResolver));
        }

        tools.Available = items.Count > 0;
        tools.Items = items;
        return tools;
    }

    private object TryGetPlayerInteractionOrchestrator()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionPlayerInteractionOrchestratorField == null)
        {
            GameSessionPlayerInteractionOrchestratorField = currentSubOrchestrator.GetType().GetField(
                "PlayerInteractionOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionPlayerInteractionOrchestratorField == null)
            {
                return null;
            }
        }

        return GameSessionPlayerInteractionOrchestratorField.GetValue(currentSubOrchestrator);
    }

    private object TryGetLocalizationResolver()
    {
        object currentSubOrchestrator = TryGetCurrentSubOrchestrator();
        if (currentSubOrchestrator == null)
        {
            return null;
        }

        if (GameSessionLocalizationManagerField == null)
        {
            GameSessionLocalizationManagerField = currentSubOrchestrator.GetType().GetField(
                "LocalizationManager",
                BindingFlags.NonPublic | BindingFlags.Instance);
            if (GameSessionLocalizationManagerField == null)
            {
                return null;
            }
        }

        object localizationManager = GameSessionLocalizationManagerField.GetValue(currentSubOrchestrator);
        return TryGetPropertyValue(localizationManager, "Resolver");
    }

    private object TryGetToolbarModel(object playerInteraction)
    {
        if (playerInteraction == null)
        {
            return null;
        }

        if (PlayerInteractionToolbarField == null)
        {
            PlayerInteractionToolbarField = playerInteraction.GetType().GetField(
                "Toolbar",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (PlayerInteractionToolbarField == null)
            {
                return null;
            }
        }

        return PlayerInteractionToolbarField.GetValue(playerInteraction);
    }

    private object TryGetPlacementInitiatorRegistry(object playerInteraction)
    {
        if (playerInteraction == null)
        {
            return null;
        }

        if (PlayerInteractionPlacementInitiatorRegistryField == null)
        {
            PlayerInteractionPlacementInitiatorRegistryField = playerInteraction.GetType().GetField(
                "PlacementInitiatorRegistry",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (PlayerInteractionPlacementInitiatorRegistryField == null)
            {
                return null;
            }
        }

        return PlayerInteractionPlacementInitiatorRegistryField.GetValue(playerInteraction);
    }

    private static bool TryCollectToolbarElements(
        object element,
        List<ToolbarElementSnapshot> elements,
        List<int> path,
        int maxElements)
    {
        if (element == null)
        {
            return true;
        }

        if (elements.Count >= maxElements)
        {
            return false;
        }

        elements.Add(new ToolbarElementSnapshot
        {
            Element = element,
            Path = path.ToArray()
        });

        object children = TryInvokeParameterlessMethod(element, "GetChildren") ??
                          TryGetPropertyValue(element, "Children");
        if (!(children is IEnumerable enumerable))
        {
            return true;
        }

        int childIndex = 0;
        foreach (object child in enumerable)
        {
            path.Add(childIndex);
            if (!TryCollectToolbarElements(child, elements, path, maxElements))
            {
                return false;
            }

            path.RemoveAt(path.Count - 1);
            childIndex++;
        }

        return true;
    }

    private static bool IsAvailableToolbarCandidate(object element)
    {
        if (element == null)
        {
            return false;
        }

        if (TryGetBoolProperty(element, "Shown", out bool shown) && !shown)
        {
            return false;
        }

        if (TryGetBoolProperty(element, "IsUnlocked", out bool unlocked) && !unlocked)
        {
            return false;
        }

        object presentationData = TryGetPropertyValue(element, "PresentationData");
        if (presentationData == null)
        {
            return false;
        }

        string typeName = element.GetType().Name;
        return typeName != "RootToolbarElement";
    }

    private static LearningToolItem BuildAvailableToolItem(
        object element,
        int toolbarIndex,
        string toolbarPath,
        object placementInitiatorRegistry,
        object localizationResolver)
    {
        string typeName = element?.GetType().FullName;
        string titleLazyText = TryReadToolbarTitleLazyText(element);
        string labelKey = TryGetLazyTextKey(titleLazyText);
        string contentKey = TryExtractContentKeyFromLabelKey(labelKey);
        string definitionId = TryReadToolbarDefinitionId(element, labelKey);
        object placementInitiator = TryGetPropertyValue(element, "PlacementInitiator") ??
                                    TryGetFieldValueRecursive(element, "<PlacementInitiator>k__BackingField");
        string placementInitiatorId = TryResolvePlacementInitiatorId(placementInitiatorRegistry, placementInitiator);
        string label = TryResolveToolbarLabel(element, localizationResolver);
        int[] parsedToolbarPathIndices = TryParseToolbarPathIndices(toolbarPath);
        int? toolbarCategoryIndex = parsedToolbarPathIndices != null && parsedToolbarPathIndices.Length >= 1
            ? parsedToolbarPathIndices[0]
            : null;
        int? toolbarChildIndex = parsedToolbarPathIndices != null && parsedToolbarPathIndices.Length >= 2
            ? parsedToolbarPathIndices[1]
            : null;
        bool hasHotbarInference = TryInferHotbarFromToolbarPath(
            typeName,
            parsedToolbarPathIndices,
            out int inferredHotbarSlot,
            out string inferredHotbarKey);

        return new LearningToolItem
        {
            Slot = null,
            Key = null,
            InferredHotbarSlot = hasHotbarInference ? inferredHotbarSlot : null,
            InferredHotbarKey = hasHotbarInference ? inferredHotbarKey : null,
            HotbarInferenceSource = hasHotbarInference ? "toolbar_path_child_index_plus_one" : null,
            HotbarInferenceConfidence = hasHotbarInference ? "derived_not_runtime_keybinding" : null,
            Label = label,
            LabelKey = labelKey,
            TitleLazyText = titleLazyText,
            DefinitionId = definitionId,
            PlacementInitiatorId = placementInitiatorId,
            BuildingOrToolKey = placementInitiatorId,
            ContentKey = contentKey,
            ToolbarIndex = toolbarIndex,
            ToolbarPath = toolbarPath,
            ToolbarPathIndices = parsedToolbarPathIndices,
            ToolbarCategoryIndex = toolbarCategoryIndex,
            ToolbarChildIndex = toolbarChildIndex,
            TypeName = typeName,
            SourceSignal = "Game.Orchestration.PlayerInteractionOrchestrator.Toolbar.RootElement.GetChildren().PresentationData; " +
                           "PlayerInteractionOrchestrator.PlacementInitiatorRegistry.Serial(PlacementInitiatorId)"
        };
    }

    private static string TryReadToolbarTitleLazyText(object element)
    {
        object presentationData = TryGetPropertyValue(element, "PresentationData");
        object title = TryGetPropertyValue(presentationData, "Title");
        return TryGetNonEmptyString(title, out string titleText) ? titleText : null;
    }

    private static string TryReadToolbarDefinitionId(object element, string labelKey)
    {
        string definitionFromLabel = TryExtractDefinitionIdFromLabelKey(labelKey);
        if (!string.IsNullOrWhiteSpace(definitionFromLabel))
        {
            return definitionFromLabel;
        }

        object placementInitiator = TryGetPropertyValue(element, "PlacementInitiator") ??
                                    TryGetFieldValueRecursive(element, "<PlacementInitiator>k__BackingField");
        if (TryReadDefinitionIdFromPlacementInitiator(placementInitiator, out string definitionId))
        {
            return definitionId;
        }

        object blueprintEntry = TryGetFieldValueRecursive(element, "BlueprintEntry");
        if (TryGetNonEmptyString(blueprintEntry, out string blueprintEntryText))
        {
            return blueprintEntryText;
        }

        object entityType = TryGetPropertyValue(element, "EntityType") ??
                            TryGetFieldValueRecursive(element, "<EntityType>k__BackingField");
        return TryGetNonEmptyString(entityType, out string entityTypeText) ? entityTypeText : null;
    }

    private static string TryResolveToolbarLabel(object element, object localizationResolver)
    {
        object presentationData = TryGetPropertyValue(element, "PresentationData");
        object title = TryGetPropertyValue(presentationData, "Title");
        return TryResolveLocalizedText(title, localizationResolver, out string label) ? label : null;
    }

    private static string TryResolvePlacementInitiatorId(object registry, object placementInitiator)
    {
        if (registry == null || placementInitiator == null)
        {
            return null;
        }

        try
        {
            object placementInitiatorIds = TryGetFieldValueRecursive(registry, "PlacementInitiatorIds");
            if (!(placementInitiatorIds is IDictionary idMap) ||
                !idMap.Contains(placementInitiator))
            {
                return null;
            }

            object runtimeId = idMap[placementInitiator];
            object serial = TryInvokeMethod(registry, "Serial", runtimeId);
            if (TryReadSerializedPlacerId(serial, out string serializedId))
            {
                return serializedId;
            }

            return TryGetNonEmptyString(serial, out string serialText) ? serialText : null;
        }
        catch
        {
            return null;
        }
    }

    private static bool TryReadDefinitionIdFromPlacementInitiator(object placementInitiator, out string definitionId)
    {
        definitionId = null;
        object placer = TryGetFieldValueRecursive(placementInitiator, "Placer");
        object placerData = TryGetPropertyValue(placer, "PlacerData") ??
                            TryGetFieldValueRecursive(placer, "<PlacerData>k__BackingField");
        object definition = TryGetFieldValueRecursive(placerData, "Definition") ??
                            TryGetPropertyValue(placerData, "Definition");
        object id = TryGetPropertyValue(definition, "Id") ??
                    TryGetFieldValueRecursive(definition, "<Id>k__BackingField") ??
                    TryGetFieldValueRecursive(definition, "Id");
        if (TryGetNonEmptyString(id, out definitionId))
        {
            return true;
        }

        return false;
    }

    private static string FormatToolbarPath(IReadOnlyList<int> path)
    {
        if (path == null || path.Count == 0)
        {
            return "root";
        }

        StringBuilder builder = new StringBuilder("root");
        for (int i = 0; i < path.Count; i++)
        {
            builder.Append("/");
            builder.Append(path[i].ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private static int[] TryParseToolbarPathIndices(string toolbarPath)
    {
        if (string.IsNullOrWhiteSpace(toolbarPath))
        {
            return null;
        }

        string[] segments = toolbarPath.Split('/');
        if (segments.Length == 0 || segments[0] != "root")
        {
            return null;
        }

        int[] indices = new int[segments.Length - 1];
        for (int i = 1; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return null;
            }

            indices[i - 1] = index;
        }

        return indices;
    }

    private static bool TryInferHotbarFromToolbarPath(
        string typeName,
        IReadOnlyList<int> toolbarPathIndices,
        out int inferredHotbarSlot,
        out string inferredHotbarKey)
    {
        inferredHotbarSlot = 0;
        inferredHotbarKey = null;
        if (toolbarPathIndices == null ||
            toolbarPathIndices.Count != 2 ||
            !IsHotbarInferrableToolbarElementType(typeName))
        {
            return false;
        }

        int childIndex = toolbarPathIndices[1];
        if (childIndex < 0)
        {
            return false;
        }

        inferredHotbarSlot = childIndex + 1;
        inferredHotbarKey = inferredHotbarSlot.ToString(CultureInfo.InvariantCulture);
        return true;
    }

    private static bool IsHotbarInferrableToolbarElementType(string typeName)
    {
        string simpleName = GetSimpleTypeName(typeName);
        return simpleName == "EmphasizablePlacementToolbarElement" ||
               simpleName == "PlacementToolbarElement";
    }

    private static string GetSimpleTypeName(string typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }

        int lastDot = typeName.LastIndexOf('.');
        return lastDot >= 0 && lastDot < typeName.Length - 1
            ? typeName.Substring(lastDot + 1)
            : typeName;
    }

    private static string TryGetLazyTextKey(string lazyText)
    {
        return TryParseLazyTextKey(lazyText, out string key) ? key : null;
    }

    private static string TryExtractContentKeyFromLabelKey(string labelKey)
    {
        if (string.IsNullOrWhiteSpace(labelKey))
        {
            return null;
        }

        const string titleSuffix = ".title";
        const string descriptionSuffix = ".description";
        if (labelKey.EndsWith(titleSuffix, StringComparison.Ordinal))
        {
            return labelKey.Substring(0, labelKey.Length - titleSuffix.Length);
        }

        if (labelKey.EndsWith(descriptionSuffix, StringComparison.Ordinal))
        {
            return labelKey.Substring(0, labelKey.Length - descriptionSuffix.Length);
        }

        return labelKey;
    }

    private static string TryExtractDefinitionIdFromLabelKey(string labelKey)
    {
        string contentKey = TryExtractContentKeyFromLabelKey(labelKey);
        if (string.IsNullOrWhiteSpace(contentKey))
        {
            return null;
        }

        int separatorIndex = contentKey.LastIndexOf('.');
        if (separatorIndex < 0 || separatorIndex >= contentKey.Length - 1)
        {
            return contentKey;
        }

        return contentKey.Substring(separatorIndex + 1);
    }

    private static void ConnectHighlightTargetsToAvailableTools(
        LearningHighlightTargetsSurface highlightTargets,
        LearningAvailableToolsSurface availableTools)
    {
        if (highlightTargets == null || highlightTargets.Items == null ||
            availableTools == null || availableTools.Items == null)
        {
            return;
        }

        for (int i = 0; i < highlightTargets.Items.Count; i++)
        {
            LearningHighlightTargetItem target = highlightTargets.Items[i];
            if (string.IsNullOrWhiteSpace(target.TargetKey))
            {
                continue;
            }

            bool matched = false;
            for (int j = 0; j < availableTools.Items.Count; j++)
            {
                LearningToolItem tool = availableTools.Items[j];
                if (target.TargetKey != tool.BuildingOrToolKey &&
                    target.TargetKey != tool.PlacementInitiatorId)
                {
                    continue;
                }

                target.MatchesAvailableTool = true;
                target.MatchingToolIndex = j;
                target.MatchingToolKey = ResolveMatchingToolKey(target.TargetKey, tool);
                target.TargetLabel = tool.Label;
                matched = true;
                break;
            }

            if (!matched)
            {
                target.MatchesAvailableTool = false;
            }
        }
    }

    private static string ResolveMatchingToolKey(string targetKey, LearningToolItem tool)
    {
        if (tool == null || string.IsNullOrWhiteSpace(targetKey))
        {
            return null;
        }

        if (targetKey == tool.PlacementInitiatorId)
        {
            return tool.PlacementInitiatorId;
        }

        if (targetKey == tool.BuildingOrToolKey)
        {
            return tool.BuildingOrToolKey;
        }

        return null;
    }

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

        List<HighlightGeometryCandidate> candidates = CollectHighlightGeometryCandidates(currentStep);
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
                    MarkHighlightGeometryUnavailable(target);
                    continue;
                }

                ApplyHighlightGeometryCandidates(target, selected, associatedBySingleTargetInference);
            }
            catch
            {
                target.PlacementGeometryAvailable = false;
                target.PlacementGeometryStatus = PlacementGeometryStatusValues.Failed;
                target.CellCount = null;
                target.Bounds = HighlightTargetBounds.Unavailable();
                target.Cells = new List<HighlightTargetCell>();
                AddWarning(target, HighlightGeometryProbeFailedWarning);
            }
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

            TryCollectPendingBuildingGeometryCandidates(executor, candidates);
        }

        return candidates;
    }

    private static void TryCollectPendingBuildingGeometryCandidates(
        object executor,
        List<HighlightGeometryCandidate> candidates)
    {
        if (executor == null ||
            GetSimpleTypeName(executor.GetType().FullName) != "TSE_PendingBuildingsDrawer")
        {
            return;
        }

        object entries = TryGetFieldValueRecursive(executor, "Entries");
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

            object transform = TryGetFieldValueRecursive(entry, "Transform");
            if (!TryReadTransformCell(
                    transform,
                    "Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries.Transform.Position",
                    out HighlightTargetCell cell))
            {
                continue;
            }

            object definition = TryGetFieldValueRecursive(entry, "Definition");
            List<HighlightTargetCell> cells = new List<HighlightTargetCell> { cell };
            candidates.Add(new HighlightGeometryCandidate
            {
                KeySignals = BuildDefinitionKeySignals(definition),
                Cells = cells,
                CellCount = cells.Count,
                Bounds = BuildBoundsFromCells(cells),
                SourceSignal = "Game.Core.Tutorial.StepExecutors.TSE_PendingBuildingsDrawer.Entries"
            });
        }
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
        string coordinateSpace = ResolveCoordinateSpace(coordinate.GetType());
        cell = new HighlightTargetCell
        {
            X = x,
            Y = y,
            Z = z,
            CoordinateSpace = coordinateSpace,
            SourceSignal = sourceSignal
        };
        return true;
    }

    private static string ResolveCoordinateSpace(Type type)
    {
        if (type == null)
        {
            return "unknown";
        }

        string typeName = type.FullName ?? type.Name ?? string.Empty;
        if (typeName.IndexOf("GlobalTile", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return "global_tile";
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

        if (typeName.IndexOf("LocalChunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
            typeName.EndsWith(".ChunkVector", StringComparison.Ordinal))
        {
            return "local_chunk";
        }

        return "unknown";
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

        return selected;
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

    private static void MarkHighlightGeometryUnavailable(LearningHighlightTargetItem target)
    {
        target.PlacementGeometryAvailable = false;
        target.PlacementGeometryStatus = PlacementGeometryStatusValues.Unavailable;
        target.CellCount = null;
        target.Bounds = HighlightTargetBounds.Unavailable();
        target.Cells = new List<HighlightTargetCell>();
        AddWarning(target, HighlightProviderGeometryNotFoundWarning);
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
        HighlightTargetBounds bounds = HighlightTargetBounds.Unavailable();
        string sourceSignal = null;

        for (int i = 0; i < candidates.Count; i++)
        {
            HighlightGeometryCandidate candidate = candidates[i];
            if (candidate == null)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(sourceSignal))
            {
                sourceSignal = candidate.SourceSignal;
            }

            int candidateCellCount = candidate.CellCount ?? 0;
            if (candidate.Cells != null && candidate.Cells.Count > candidateCellCount)
            {
                candidateCellCount = candidate.Cells.Count;
            }

            cellCount += candidateCellCount;
            bounds = CombineBounds(bounds, candidate.Bounds);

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

                bounds = IncludeCellInBounds(bounds, cell);
                coordinateSpaceUnknown =
                    coordinateSpaceUnknown ||
                    string.Equals(cell.CoordinateSpace, "unknown", StringComparison.Ordinal);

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

        target.CellCount = cellCount > 0 ? cellCount : null;
        target.Bounds = bounds;
        target.Cells = cells;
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
            MarkHighlightGeometryUnavailable(target);
        }

        if (cellsTruncated)
        {
            AddWarning(target, HighlightCellsTruncatedWarning);
        }

        if (coordinateSpaceUnknown)
        {
            AddWarning(target, HighlightCoordinateSpaceUnknownWarning);
        }

        if (associatedBySingleTargetInference)
        {
            AddWarning(target, HighlightGeometrySingleTargetInferredWarning);
        }
    }

    private static HighlightTargetBounds BuildBoundsFromCells(IReadOnlyList<HighlightTargetCell> cells)
    {
        HighlightTargetBounds bounds = HighlightTargetBounds.Unavailable();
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

        if (bounds == null || !bounds.Available)
        {
            return new HighlightTargetBounds
            {
                Available = true,
                CoordinateSpace = cell.CoordinateSpace,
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
            bounds.CoordinateSpace = "mixed";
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
            left.CoordinateSpace = "mixed";
        }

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

    private static string DetermineLearningSurfaceStatus(LearningSurfaceStatus learningSurface)
    {
        if (learningSurface == null || !learningSurface.Attempted)
        {
            return LearningSurfaceStatusValues.NotAttempted;
        }

        int availableSections = 0;
        if (learningSurface.Tutorial != null && learningSurface.Tutorial.Available)
        {
            availableSections++;
        }

        if (learningSurface.HighlightTargets != null && learningSurface.HighlightTargets.Available)
        {
            availableSections++;
        }

        if (learningSurface.AvailableTools != null && learningSurface.AvailableTools.Available)
        {
            availableSections++;
        }

        if (availableSections == 0)
        {
            return LearningSurfaceStatusValues.Unavailable;
        }

        return availableSections == 3
            ? LearningSurfaceStatusValues.Available
            : LearningSurfaceStatusValues.Partial;
    }
}
