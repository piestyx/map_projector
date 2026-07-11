using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace mapproj;

public partial class Main
{
    private const string ExpectedMiniMinerTutorialStep = "tutorial.TSExtractorBelts_2_PlaceExtractors";
    private const string ExpectedMiniMinerPlacementInitiator = "ExtractorPlacementInitiator";

    private static readonly string[] PlacementMemberFilters =
    {
        "Place",
        "Placement",
        "Validate",
        "Allow",
        "Requirement",
        "Execute",
        "Confirm",
        "Commit",
        "Create",
        "Start",
        "End",
        "Preview",
        "Predict",
        "Action",
        "Event",
        "Tracker"
    };

    private void TryHandlePlacementCallPathTrigger()
    {
        Keyboard keyboard = Keyboard.current;
        bool pressed = keyboard != null && keyboard.f12Key.wasPressedThisFrame;
        if (pressed && !PlacementInvestigationTriggerLatched)
        {
            PlacementInvestigationTriggerLatched = true;
            if (!PlacementInvestigationCompleted)
            {
                PlacementInvestigationCompleted = true;
                RunPlacementCallPathInvestigation();
            }
            else
            {
                Logger.Warning?.Log(
                    "map_projector placement call-path investigation already ran; reload the mod to repeat");
            }
        }

        if (keyboard == null || !keyboard.f12Key.isPressed)
        {
            PlacementInvestigationTriggerLatched = false;
        }
    }

    private void RunPlacementCallPathInvestigation()
    {
        RuntimeStatus runtime = ProbeRuntimeStatus();
        LearningSurfaceStatus learningSurface = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        PlacedBuildingsSurface beforeBuildings = runtime.GameplaySessionDetected
            ? ProbePlacedBuildings(runtime, learningSurface)
            : PlacedBuildingsSurface.SkippedNotInGameplay();
        PlacementCallPathDiagnostic diagnostic = new PlacementCallPathDiagnostic
        {
            SchemaVersion = "placement_call_path.0.1",
            RecordedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
            GameVersion = Application.version,
            ModVersion = "0.0.1",
            StateSchemaVersion = "1.5",
            Trigger = "developer_key_f12",
            ThreadId = System.Threading.Thread.CurrentThread.ManagedThreadId,
            ThreadContext = "ShapezShifter.Flow.GameFlowExtensions.OnTick -> ITickRewirer.Tick",
            GameplaySessionDetected = runtime.GameplaySessionDetected,
            TutorialStep = learningSurface?.Tutorial?.StepId,
            ProgressCurrent = learningSurface?.Tutorial?.ProgressCurrent,
            ProgressRequired = learningSurface?.Tutorial?.ProgressRequired,
            PostTutorialStep = learningSurface?.Tutorial?.StepId,
            PostProgressCurrent = learningSurface?.Tutorial?.ProgressCurrent,
            PostProgressRequired = learningSurface?.Tutorial?.ProgressRequired,
            PlacementInitiatorId = null,
            HighlightedCells = BuildPlacementDiagnosticCells(learningSurface),
            PostHighlightedCells = BuildPlacementDiagnosticCells(learningSurface),
            RuntimeObjects = new List<PlacementRuntimeObjectDiagnostic>(),
            UnresolvedReferences = new List<string>(),
            PreExportTick = ExportTick,
            PostExportTick = ExportTick,
            PreBuildingCount = beforeBuildings?.Count,
            PostBuildingCount = beforeBuildings?.Count,
            GameplayStateEquivalent = false,
            MutationAttempted = false,
            Result = "rejected",
            Reason = null,
            ExceptionType = null,
            ExceptionMessage = null
        };

        try
        {
            if (!runtime.GameplaySessionDetected)
            {
                diagnostic.Reason = "gameplay_session_unavailable";
                return;
            }

            if (!string.Equals(
                    diagnostic.TutorialStep,
                    ExpectedMiniMinerTutorialStep,
                    StringComparison.Ordinal))
            {
                diagnostic.Reason = "unexpected_tutorial_step";
                return;
            }

            LearningToolItem miniMinerTool = FindMiniMinerTool(learningSurface);
            if (miniMinerTool == null)
            {
                diagnostic.Reason = "mini_miner_tool_unavailable";
                return;
            }

            diagnostic.PlacementInitiatorId = miniMinerTool.PlacementInitiatorId;
            if (!string.Equals(
                    diagnostic.PlacementInitiatorId,
                    ExpectedMiniMinerPlacementInitiator,
                    StringComparison.Ordinal))
            {
                diagnostic.Reason = "unexpected_placement_initiator";
                return;
            }

            object playerInteraction = TryGetPlayerInteractionOrchestrator();
            object placementRegistry = TryGetPlacementInitiatorRegistry(playerInteraction);
            object placementInitiator = TryResolvePlacementInitiator(
                placementRegistry,
                ExpectedMiniMinerPlacementInitiator);
            object entityPlacer = TryGetFieldValueRecursive(placementInitiator, "Placer") ??
                                  TryGetPropertyValue(placementInitiator, "Placer");
            object entityPlacementRunner = TryGetFieldValueRecursive(placementInitiator, "PlacementRunner") ??
                                           TryGetPropertyValue(placementInitiator, "PlacementRunner");
            object placerData = TryGetPropertyValue(entityPlacer, "PlacerData");
            object buildingDefinition = TryGetFieldValueRecursive(placerData, "Definition") ??
                                        TryGetPropertyValue(placerData, "Definition");
            object placementData = TryGetFieldValueRecursive(entityPlacementRunner, "CurrentPlacementData");
            object placementDataType = TryGetPropertyValue(entityPlacer, "PlacementDataType");
            object playerActionManager = TryGetFieldValueRecursive(entityPlacementRunner, "PlayerActions");
            object placementErrors = TryGetFieldValueRecursive(entityPlacementRunner, "PlacementErrors");
            object trackers = TryGetPropertyValue(entityPlacer, "PlacementTrackers");
            object processors = TryGetPropertyValue(entityPlacer, "PlacementProcessors");
            object map = TryGetFieldValueRecursive(entityPlacementRunner, "Map") ?? TryGetCurrentMapHandle();

            List<PlacementRuntimeObjectDiagnostic> objects =
                (List<PlacementRuntimeObjectDiagnostic>)diagnostic.RuntimeObjects;
            objects.Add(DescribePlacementObject("player_interaction", playerInteraction));
            objects.Add(DescribePlacementObject("placement_initiator_registry", placementRegistry));
            objects.Add(DescribePlacementObject("placement_initiator", placementInitiator));
            objects.Add(DescribePlacementObject("entity_placer", entityPlacer));
            objects.Add(DescribePlacementObject("placer_data", placerData));
            objects.Add(DescribePlacementObject("building_definition", buildingDefinition));
            objects.Add(DescribePlacementObject("entity_placement_runner", entityPlacementRunner));
            objects.Add(DescribePlacementObject("placement_data", placementData));
            objects.Add(DescribePlacementObject("placement_data_type", placementDataType));
            objects.Add(DescribePlacementObject("placement_errors", placementErrors));
            objects.Add(DescribePlacementObject("placement_trackers", trackers));
            objects.Add(DescribePlacementObject("placement_processors", processors));
            AddPlacementCollectionObjects(objects, "placement_tracker", trackers);
            AddPlacementCollectionObjects(objects, "placement_processor", processors);
            objects.Add(DescribePlacementObject("player_action_manager", playerActionManager));
            objects.Add(DescribePlacementObject("map", map));

            List<string> unresolved = (List<string>)diagnostic.UnresolvedReferences;
            AddUnresolved(unresolved, "placement_initiator", placementInitiator);
            AddUnresolved(unresolved, "entity_placer", entityPlacer);
            AddUnresolved(unresolved, "placer_data", placerData);
            AddUnresolved(unresolved, "building_definition", buildingDefinition);
            AddUnresolved(unresolved, "entity_placement_runner", entityPlacementRunner);
            AddUnresolved(unresolved, "current_placement_data_without_active_placement", placementData);
            AddUnresolved(unresolved, "placement_errors", placementErrors);
            AddUnresolved(unresolved, "placement_trackers", trackers);
            AddUnresolved(unresolved, "placement_processors", processors);
            AddUnresolved(unresolved, "player_action_manager", playerActionManager);

            diagnostic.Result = "inspected";
            diagnostic.Reason = placementData == null
                ? "current_placement_data_unavailable_without_starting_placement"
                : "validation_and_commit_path_not_proven";
        }
        catch (Exception ex)
        {
            diagnostic.Result = "failed";
            diagnostic.Reason = "placement_call_path_probe_failed";
            diagnostic.ExceptionType = ex.GetType().FullName;
            diagnostic.ExceptionMessage = ex.Message;
            Logger.Error?.Log($"map_projector placement call-path investigation failed: {ex}");
        }
        finally
        {
            LearningSurfaceStatus afterLearningSurface = runtime.GameplaySessionDetected
                ? ProbeLearningSurface(runtime)
                : LearningSurfaceStatus.SkippedNotInGameplay();
            PlacedBuildingsSurface afterBuildings = runtime.GameplaySessionDetected
                ? ProbePlacedBuildings(runtime, afterLearningSurface)
                : PlacedBuildingsSurface.SkippedNotInGameplay();
            diagnostic.PostExportTick = ExportTick;
            diagnostic.PostBuildingCount = afterBuildings?.Count;
            diagnostic.PostTutorialStep = afterLearningSurface?.Tutorial?.StepId;
            diagnostic.PostProgressCurrent = afterLearningSurface?.Tutorial?.ProgressCurrent;
            diagnostic.PostProgressRequired = afterLearningSurface?.Tutorial?.ProgressRequired;
            diagnostic.PostHighlightedCells = BuildPlacementDiagnosticCells(afterLearningSurface);
            diagnostic.GameplayStateEquivalent =
                diagnostic.PreExportTick == diagnostic.PostExportTick &&
                diagnostic.PreBuildingCount == diagnostic.PostBuildingCount &&
                string.Equals(
                    diagnostic.TutorialStep,
                    diagnostic.PostTutorialStep,
                    StringComparison.Ordinal) &&
                diagnostic.ProgressCurrent == diagnostic.PostProgressCurrent &&
                diagnostic.ProgressRequired == diagnostic.PostProgressRequired &&
                PlacementCellsEquivalent(
                    diagnostic.HighlightedCells,
                    diagnostic.PostHighlightedCells) &&
                diagnostic.MutationAttempted == false;
            TryAppendPlacementDiagnostic(diagnostic);
        }
    }

    private static LearningToolItem FindMiniMinerTool(LearningSurfaceStatus learningSurface)
    {
        IReadOnlyList<LearningToolItem> tools = learningSurface?.AvailableTools?.Items;
        if (tools == null)
        {
            return null;
        }

        for (int i = 0; i < tools.Count; i++)
        {
            LearningToolItem tool = tools[i];
            if (tool != null &&
                string.Equals(
                    tool.PlacementInitiatorId,
                    ExpectedMiniMinerPlacementInitiator,
                    StringComparison.Ordinal))
            {
                return tool;
            }
        }

        return null;
    }

    private static IReadOnlyList<PlacementDiagnosticCell> BuildPlacementDiagnosticCells(
        LearningSurfaceStatus learningSurface)
    {
        List<PlacementDiagnosticCell> result = new List<PlacementDiagnosticCell>();
        IReadOnlyList<LearningHighlightTargetItem> targets = learningSurface?.HighlightTargets?.Items;
        if (targets == null)
        {
            return result;
        }

        for (int i = 0; i < targets.Count; i++)
        {
            LearningHighlightTargetItem target = targets[i];
            if (target?.Cells == null)
            {
                continue;
            }

            for (int j = 0; j < target.Cells.Count; j++)
            {
                HighlightTargetCell cell = target.Cells[j];
                if (cell == null)
                {
                    continue;
                }

                result.Add(new PlacementDiagnosticCell
                {
                    TargetKey = target.TargetKey,
                    X = cell.X,
                    Y = cell.Y,
                    Z = cell.Z,
                    CoordinateSpace = cell.CoordinateSpace
                });
            }
        }

        return result;
    }

    private static object TryResolvePlacementInitiator(object registry, string expectedId)
    {
        object idMapValue = TryGetFieldValueRecursive(registry, "PlacementInitiatorIds");
        if (!(idMapValue is IDictionary idMap))
        {
            return null;
        }

        foreach (DictionaryEntry entry in idMap)
        {
            object candidate = entry.Key;
            string candidateId = TryResolvePlacementInitiatorId(registry, candidate);
            if (string.Equals(candidateId, expectedId, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return null;
    }

    private static PlacementRuntimeObjectDiagnostic DescribePlacementObject(string role, object value)
    {
        Type type = value as Type ?? value?.GetType();
        if (type == null)
        {
            return new PlacementRuntimeObjectDiagnostic
            {
                Role = role,
                Resolved = false,
                TypeName = null,
                Interfaces = new List<string>(),
                Members = new List<string>()
            };
        }

        List<string> interfaces = new List<string>();
        Type[] implementedInterfaces = type.GetInterfaces();
        Array.Sort(implementedInterfaces, (left, right) =>
            string.Compare(left?.FullName, right?.FullName, StringComparison.Ordinal));
        for (int i = 0; i < implementedInterfaces.Length; i++)
        {
            interfaces.Add(implementedInterfaces[i].FullName ?? implementedInterfaces[i].Name);
        }

        List<string> members = CollectPlacementMembers(type);
        return new PlacementRuntimeObjectDiagnostic
        {
            Role = role,
            Resolved = true,
            TypeName = type.FullName ?? type.Name,
            Interfaces = interfaces,
            Members = members
        };
    }

    private static void AddPlacementCollectionObjects(
        List<PlacementRuntimeObjectDiagnostic> objects,
        string role,
        object collection)
    {
        if (!(collection is IEnumerable enumerable))
        {
            return;
        }

        int index = 0;
        foreach (object item in enumerable)
        {
            if (index >= MaxPlacementDiagnosticMembers)
            {
                break;
            }

            objects.Add(DescribePlacementObject($"{role}[{index}]", item));
            index++;
        }
    }

    private static bool PlacementCellsEquivalent(
        IReadOnlyList<PlacementDiagnosticCell> left,
        IReadOnlyList<PlacementDiagnosticCell> right)
    {
        if (left == null || right == null || left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            PlacementDiagnosticCell leftCell = left[i];
            PlacementDiagnosticCell rightCell = right[i];
            if (leftCell == null || rightCell == null ||
                leftCell.X != rightCell.X ||
                leftCell.Y != rightCell.Y ||
                leftCell.Z != rightCell.Z ||
                !string.Equals(leftCell.TargetKey, rightCell.TargetKey, StringComparison.Ordinal) ||
                !string.Equals(leftCell.CoordinateSpace, rightCell.CoordinateSpace, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static List<string> CollectPlacementMembers(Type type)
    {
        List<string> members = new List<string>();
        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        MethodInfo[] methods = type.GetMethods(flags);
        for (int i = 0; i < methods.Length && members.Count < MaxPlacementDiagnosticMembers; i++)
        {
            MethodInfo method = methods[i];
            if (IsPlacementMemberName(method.Name))
            {
                members.Add("method " + FormatPlacementMethod(method));
            }
        }

        PropertyInfo[] properties = type.GetProperties(flags);
        for (int i = 0; i < properties.Length && members.Count < MaxPlacementDiagnosticMembers; i++)
        {
            PropertyInfo property = properties[i];
            if (IsPlacementMemberName(property.Name) || IsEventType(property.PropertyType))
            {
                members.Add(
                    $"property {FormatTypeName(property.PropertyType)} {property.Name}");
            }
        }

        FieldInfo[] fields = type.GetFields(flags);
        for (int i = 0; i < fields.Length && members.Count < MaxPlacementDiagnosticMembers; i++)
        {
            FieldInfo field = fields[i];
            if (IsPlacementMemberName(field.Name) || IsEventType(field.FieldType))
            {
                members.Add($"field {FormatTypeName(field.FieldType)} {field.Name}");
            }
        }

        members.Sort(StringComparer.Ordinal);
        return members;
    }

    private static string FormatPlacementMethod(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        List<string> parameterText = new List<string>();
        for (int i = 0; i < parameters.Length; i++)
        {
            parameterText.Add(
                $"{FormatTypeName(parameters[i].ParameterType)} {parameters[i].Name}");
        }

        return $"{FormatTypeName(method.ReturnType)} {method.Name}({string.Join(", ", parameterText)})";
    }

    private static bool IsPlacementMemberName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        for (int i = 0; i < PlacementMemberFilters.Length; i++)
        {
            if (name.IndexOf(PlacementMemberFilters[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsEventType(Type type)
    {
        string name = type?.FullName ?? type?.Name;
        return name != null && name.IndexOf("Core.Events.IEvent", StringComparison.Ordinal) >= 0;
    }

    private static string FormatTypeName(Type type)
    {
        if (type == null)
        {
            return "unknown";
        }

        if (type.IsByRef)
        {
            return FormatTypeName(type.GetElementType()) + "&";
        }

        return type.FullName ?? type.Name;
    }

    private static void AddUnresolved(List<string> unresolved, string role, object value)
    {
        if (value == null)
        {
            unresolved.Add(role);
        }
    }

    private void TryAppendPlacementDiagnostic(PlacementCallPathDiagnostic diagnostic)
    {
        if (string.IsNullOrWhiteSpace(PlacementDiagnosticsPath))
        {
            Logger.Error?.Log("map_projector placement diagnostic path unavailable");
            return;
        }

        try
        {
            string directory = Path.GetDirectoryName(PlacementDiagnosticsPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(
                PlacementDiagnosticsPath,
                PlacementDiagnosticsJson.Serialize(diagnostic));
            Logger.Info?.Log(
                $"map_projector placement call-path diagnostic written: {PlacementDiagnosticsPath}");
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"placement_call_path_write_failed:{ex.GetType().Name}:{ex.Message}");
            Logger.Error?.Log($"map_projector placement call-path diagnostic write failed: {ex}");
        }
    }
}
