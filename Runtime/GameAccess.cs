using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using ShapezShifter.Kit;

namespace mapproj;

public partial class Main
{
    private RuntimeState ReadRuntimeState()
    {
        RuntimeState result = new RuntimeState();
        try
        {
            object map = TryGetCurrentMapHandle();
            result.GameAvailable = map is IMapModel && TryDetectGameplaySession();
            result.GameInstanceId = ResolveGameInstanceId(result.GameAvailable, map);
            if (result.GameAvailable) LastRuntimeAccessFailure = null;
        }
        catch (Exception error)
        {
            LogRuntimeAccessFailure(error);
            result.GameAvailable = false;
            result.GameInstanceId = null;
        }
        return result;
    }

    private bool TryDetectGameplaySession()
    {
        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null) return false;
        if (GameOrchestratorGameField == null)
            GameOrchestratorGameField = orchestrator.GetType().GetField(
                "Game", BindingFlags.NonPublic | BindingFlags.Instance);
        object game = GameOrchestratorGameField?.GetValue(orchestrator);
        if (game == null) return false;
        if (GameCurrentStateProperty == null)
            GameCurrentStateProperty = game.GetType().GetProperty(
                "CurrentState", BindingFlags.Public | BindingFlags.Instance);
        return string.Equals(
            GameCurrentStateProperty?.GetValue(game, null)?.ToString(),
            "InGame",
            StringComparison.Ordinal);
    }

    private object TryGetGameOrchestrator()
    {
        if (GameBootstrapperType == null)
            GameBootstrapperType = ResolveLoadedType(
                "Game.Orchestration.GameBootstrapper", "Game.Orchestration");
        if (GameBootstrapperType == null) return null;
        if (GameBootstrapperOrchestratorField == null)
            GameBootstrapperOrchestratorField = GameBootstrapperType.GetField(
                "GameOrchestrator", BindingFlags.NonPublic | BindingFlags.Static);
        return GameBootstrapperOrchestratorField?.GetValue(null);
    }

    private object TryGetCurrentSubOrchestrator()
    {
        object orchestrator = TryGetGameOrchestrator();
        if (orchestrator == null) return null;
        if (GameOrchestratorCurrentSubOrchestratorField == null)
            GameOrchestratorCurrentSubOrchestratorField = orchestrator.GetType().GetField(
                "CurrentSubOrchestrator", BindingFlags.NonPublic | BindingFlags.Instance);
        return GameOrchestratorCurrentSubOrchestratorField?.GetValue(orchestrator);
    }

    private object TryGetResearchManager()
    {
        // The active session manager is assigned once a loaded game is ready. Prefer this
        // native access point over walking the orchestration object graph, whose lifetime
        // can lag behind the live map during save loading.
        try
        {
            object research = GameHelper.Core?.Research;
            if (research != null) return research;
        }
        catch (Exception error)
        {
            LogRuntimeAccessFailure(error);
        }

        object session = TryGetCurrentSubOrchestrator();
        return TryGetFieldValueRecursive(session, "Research") ??
               TryGetPropertyValue(session, "Research");
    }

    private object TryGetCurrentMapHandle()
    {
        // These are publicized native members. The former implementation used this direct
        // access successfully; reflection only inspected properties and misses field-backed
        // members in the live runtime.
        var core = GameHelper.Core;
        if (core == null) return null;
        var player = core.LocalPlayer;
        return player == null ? null : player.CurrentMap;
    }

    private void LogRuntimeAccessFailure(Exception error)
    {
        string summary = error.GetType().Name + ": " + error.Message;
        if (string.Equals(LastRuntimeAccessFailure, summary, StringComparison.Ordinal)) return;
        LastRuntimeAccessFailure = summary;
        Logger.Warning?.Log("map_projector runtime access failed: " + summary);
    }

    private object TryGetPlayerInteractionOrchestrator()
    {
        object session = TryGetCurrentSubOrchestrator();
        if (session == null) return null;
        if (GameSessionPlayerInteractionOrchestratorField == null)
            GameSessionPlayerInteractionOrchestratorField = session.GetType().GetField(
                "PlayerInteractionOrchestrator",
                BindingFlags.NonPublic | BindingFlags.Instance);
        return GameSessionPlayerInteractionOrchestratorField?.GetValue(session);
    }

    private object TryGetPlacementInitiatorRegistry(object playerInteraction)
    {
        if (playerInteraction == null) return null;
        if (PlayerInteractionPlacementInitiatorRegistryField == null)
            PlayerInteractionPlacementInitiatorRegistryField = playerInteraction.GetType().GetField(
                "PlacementInitiatorRegistry",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return PlayerInteractionPlacementInitiatorRegistryField?.GetValue(playerInteraction);
    }

    private object TryGetToolbarModel(object playerInteraction)
    {
        if (playerInteraction == null) return null;
        if (PlayerInteractionToolbarField == null)
            PlayerInteractionToolbarField = playerInteraction.GetType().GetField(
                "Toolbar", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        return PlayerInteractionToolbarField?.GetValue(playerInteraction);
    }

    private static object TryResolvePlacementInitiator(object registry, string expectedId)
    {
        object idMapValue = TryGetFieldValueRecursive(registry, "PlacementInitiatorIds");
        if (!(idMapValue is IDictionary idMap)) return null;
        foreach (DictionaryEntry entry in idMap)
            if (string.Equals(
                    TryResolvePlacementInitiatorId(registry, entry.Key),
                    expectedId,
                    StringComparison.Ordinal))
                return entry.Key;
        return null;
    }

    private static string TryResolvePlacementInitiatorId(object registry, object initiator)
    {
        try
        {
            object ids = TryGetFieldValueRecursive(registry, "PlacementInitiatorIds");
            if (!(ids is IDictionary map) || !map.Contains(initiator)) return null;
            object runtimeId = map[initiator];
            object serial = TryInvokeMethod(registry, "Serial", runtimeId);
            object value = TryGetPropertyValue(serial, "Value") ?? serial;
            return value?.ToString();
        }
        catch (Exception) { return null; }
    }

    private string ResolveGameInstanceId(bool available, object map)
    {
        // Preserve identity across brief gaps without keeping an unloaded map alive.
        if (!available || map == null) return null;
        if (LastMapHandle == null || !LastMapHandle.TryGetTarget(out object previous) ||
            !ReferenceEquals(map, previous))
        {
            GameInstanceEpoch++;
            LastMapHandle = new WeakReference<object>(map);
            CurrentGameInstanceId = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "game-{0:D4}-{1}",
                GameInstanceEpoch,
                Guid.NewGuid().ToString("N"));
        }
        return CurrentGameInstanceId;
    }

    private static Type ResolveLoadedType(string fullName, string assemblyName)
    {
        Type direct = Type.GetType(fullName + ", " + assemblyName, false);
        if (direct != null) return direct;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type candidate = assembly.GetType(fullName, false);
            if (candidate != null) return candidate;
        }
        return null;
    }

    private static object TryGetPropertyValue(object target, string propertyName)
    {
        if (target == null) return null;
        try
        {
            return target.GetType().GetProperty(
                propertyName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?.GetValue(target, null);
        }
        catch (Exception) { return null; }
    }

    private static object TryGetFieldValueRecursive(object target, string fieldName)
    {
        if (target == null) return null;
        try
        {
            Type type = target.GetType();
            while (type != null)
            {
                FieldInfo field = type.GetField(
                    fieldName,
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (field != null) return field.GetValue(target);
                type = type.BaseType;
            }
        }
        catch (Exception) { }
        return null;
    }

    private static object TryInvokeMethod(object target, string name, params object[] arguments)
    {
        if (target == null) return null;
        try
        {
            foreach (MethodInfo method in target.GetType().GetMethods(
                         BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                if (method.Name == name && method.GetParameters().Length == arguments.Length)
                    return method.Invoke(target, arguments);
        }
        catch (Exception) { }
        return null;
    }

    private static bool TryGetIntProperty(object target, string name, out int value)
    {
        value = 0;
        object raw = TryGetPropertyValue(target, name);
        try
        {
            if (raw is int integer) { value = integer; return true; }
            if (raw is short signed) { value = signed; return true; }
            if (raw is ushort unsigned) { value = unsigned; return true; }
            if (raw is long wide && wide >= int.MinValue && wide <= int.MaxValue)
            { value = (int)wide; return true; }
        }
        catch (Exception) { }
        return false;
    }

    private static bool TryGetBoolProperty(object target, string name, out bool value)
    {
        value = false;
        object raw = TryGetPropertyValue(target, name);
        if (!(raw is bool boolean)) return false;
        value = boolean;
        return true;
    }

    private static bool TryReadCoordinateComponent(
        object coordinate,
        string fieldName,
        string propertyName,
        out int value)
    {
        value = 0;
        object raw = TryGetFieldValueRecursive(coordinate, fieldName) ??
                     TryGetPropertyValue(coordinate, propertyName);
        try { value = Convert.ToInt32(raw); return raw != null; }
        catch (Exception) { return false; }
    }

    private static int CountCollection(object value)
    {
        if (value is ICollection collection) return collection.Count;
        return TryGetIntProperty(value, "Count", out int count) ? count : 0;
    }

    private static IReadOnlyList<string> GatherPlacementErrors(IPlacementErrors errors)
    {
        List<Exception> exceptions = new List<Exception>();
        errors.GatherExceptions(exceptions);
        List<string> result = new List<string>();
        for (int index = 0; index < exceptions.Count; index++)
            result.Add(exceptions[index].GetType().Name + ":" + exceptions[index].Message);
        return result;
    }

    private static void SetPropertyRequired(object target, string name, object value)
    {
        PropertyInfo property = target?.GetType().GetProperty(
            name, BindingFlags.Public | BindingFlags.Instance);
        if (property?.CanWrite != true)
            throw new MissingMemberException(target?.GetType().FullName, name);
        property.SetValue(target, value);
    }

    private static void SetBoolPropertyRequired(object target, string name, bool value) =>
        SetPropertyRequired(target, name, value);
}
