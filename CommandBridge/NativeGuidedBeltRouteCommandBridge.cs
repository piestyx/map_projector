using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Game.Core.Coordinates;
using Game.Core.Map.Simulation;
using Game.Placement.Data;
using Game.Placement.Processing;
using Game.Placement.Utils;

namespace mapproj;

/// <summary>Closed bridge for the exact tutorial-owned Conveyor Belt route.</summary>
public partial class Main
{
    private const string NativeGuidedBeltCommandSchema = "orielle.shapez2.guided_belt_route_command.1";
    private const string NativeGuidedBeltCommandType = "place_guided_belt_route_v1";
    private const string GuidedBeltInitiatorId = "ConveyorPathPlacementInitiator";
    private const string GuidedBeltDefinitionId = "BeltDefaultVariant";

    private void ProcessNativeGuidedBeltRouteCommand(
        string path,
        string outbox,
        string archive,
        string ledgerDirectory)
    {
        NativeGuidedBeltRouteCommand command = null;
        CommandLedgerEntry ledger = null;
        NativeCommandResult result = new NativeCommandResult
        {
            Disposition = "failed",
            ReasonCode = "unexpected_failure"
        };
        try
        {
            command = ReadNativeGuidedBeltRouteCommand(path);
            StrictCommandEnvelope.ValidateValues(command);
            result.CommandId = command.CommandId;
            result.CorrelationId = command.CorrelationId;
            string digest = PersistentCommandLedger.DigestFile(path);
            ledger = PersistentCommandLedger.Load(ledgerDirectory, command.CommandId);
            if (ledger != null)
            {
                if (!string.Equals(ledger.CommandDigest, digest, StringComparison.Ordinal))
                {
                    result.Disposition = "rejected";
                    result.ReasonCode = "command_payload_mismatch";
                }
                else
                {
                    result.Disposition = ledger.State == "terminal" ? "duplicate" : "uncertain";
                    result.ReasonCode = ledger.State == "terminal"
                        ? "duplicate_original_" + ledger.TerminalDisposition
                        : "execution_state_" + ledger.State;
                }
                return;
            }

            NativeCoordinate start = command.RoutePoints[0];
            ledger = new CommandLedgerEntry
            {
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                SessionIdentity = command.SessionIdentity,
                CommandType = command.CommandType,
                Orientation = "guided_route",
                CoordinateX = start.X,
                CoordinateY = start.Y,
                CoordinateZ = start.Z,
                CommandDigest = digest,
                State = "claimed"
            };
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            ExecuteNativeGuidedBeltRouteCommand(command, result, outbox, ledger, ledgerDirectory);
        }
        catch (SerializationException)
        {
            result.Disposition = "rejected";
            result.ReasonCode = "malformed_command";
        }
        catch (FormatException)
        {
            result.Disposition = "rejected";
            result.ReasonCode = "malformed_command";
        }
        catch (Exception ex)
        {
            result.Disposition = "failed";
            result.ReasonCode = "unexpected_failure";
            result.ExceptionType = ex.GetType().Name;
            Logger.Error?.Log($"map_projector guided belt bridge failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            result.ProcessedAtUtc = DateTime.UtcNow.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                CultureInfo.InvariantCulture);
            if (command != null) result.CommandId = command.CommandId;
            if (ledger != null && ledger.State != "terminal")
            {
                if (ledger.State == "execution_started")
                {
                    ledger.State = "uncertain";
                    ledger.TerminalReason = "terminal_response_missing_after_execution_started";
                }
                else
                {
                    ledger.State = "terminal";
                    ledger.TerminalDisposition = result.Disposition;
                    ledger.TerminalReason = result.ReasonCode;
                }
                PersistentCommandLedger.Save(ledgerDirectory, ledger);
            }
            WriteNativePlacementResult(outbox, result);
            try
            {
                string archived = Path.Combine(archive, Path.GetFileName(path));
                if (!File.Exists(archived)) File.Move(path, archived);
            }
            catch (IOException) { }
        }
    }

    private void ExecuteNativeGuidedBeltRouteCommand(
        NativeGuidedBeltRouteCommand command,
        NativeCommandResult result,
        string outbox,
        CommandLedgerEntry ledger,
        string ledgerDirectory)
    {
        result.ReceivedAtUtc = command.IssuedAt;
        if (!DateTime.TryParse(
                command.ExpiresAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal,
                out DateTime expiresAt) || expiresAt <= DateTime.UtcNow)
        {
            result.Disposition = "expired";
            result.ReasonCode = "expired_command";
            return;
        }

        RuntimeStatus runtime = ProbeRuntimeStatus();
        LearningSurfaceStatus learning = runtime.GameplaySessionDetected
            ? ProbeLearningSurface(runtime)
            : LearningSurfaceStatus.SkippedNotInGameplay();
        if (!runtime.GameplaySessionDetected) { Reject(result, "session_unavailable"); return; }
        if (string.IsNullOrWhiteSpace(runtime.GameInstanceId) ||
            !string.Equals(runtime.GameInstanceId, command.SessionIdentity, StringComparison.Ordinal))
        { Reject(result, "session_mismatch"); return; }
        if (!string.Equals(learning?.Tutorial?.StepId, command.TutorialStepId, StringComparison.Ordinal))
        { Reject(result, "tutorial_mismatch"); return; }
        if (!CreatorControlReader.TryRead(
                CommandBridgePath,
                out CreatorControlRecord control,
                out string controlReason))
        { Reject(result, controlReason); return; }
        if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
        if (control.Revision != command.CreatorControlRevision)
        { Reject(result, "creator_control_revision_mismatch"); return; }

        string currentRevision = DigestCurrentState();
        result.CurrentRevision = currentRevision;
        if (!string.Equals(currentRevision, command.ExpectedStateRevision, StringComparison.Ordinal))
        { Reject(result, "revision_mismatch"); return; }
        ledger.GameInstanceId = runtime.GameInstanceId;
        ledger.ObservationRevision = currentRevision;

        GuidedBeltRouteSurface currentRoute = learning.GuidedBeltRoute;
        if (!RouteMatchesCommand(currentRoute, command))
        { Reject(result, "guided_route_changed"); return; }
        if (!HasGuidedBeltTool(learning))
        { Reject(result, "guided_belt_tool_unavailable"); return; }

        object initiatorObject = TryResolvePlacementInitiator(
            TryGetPlacementInitiatorRegistry(TryGetPlayerInteractionOrchestrator()),
            GuidedBeltInitiatorId);
        if (!(initiatorObject is IPlacementInitiator initiator) ||
            !initiator.CanStartPlacement() || initiator.IsPlacing)
        { Reject(result, "initiator_unavailable"); return; }
        object placerObject = TryGetFieldValueRecursive(initiatorObject, "Placer") ??
                              TryGetPropertyValue(initiatorObject, "Placer");
        object runnerObject = TryGetFieldValueRecursive(initiatorObject, "PlacementRunner") ??
                              TryGetPropertyValue(initiatorObject, "PlacementRunner");
        if (!(placerObject is IEntityPlacer placer) ||
            !(runnerObject is IEntityPlacementRunner runner) ||
            !IsExpectedModularOverlappingPlacer(placer))
        { Reject(result, "native_placer_type_mismatch"); return; }
        if (!TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool active) || active)
        { Reject(result, "runner_busy"); return; }

        IPlacementData data = null;
        bool started = false;
        try
        {
            if (currentRoute.NativeStartInputDirection == null ||
                currentRoute.NativeEndOutputDirection == null)
            { Reject(result, "guided_route_endpoint_direction_unavailable"); return; }
            TileDirection initialDirection = currentRoute.NativeStartInputDirection.Value;
            runner.StartPlacement(placer, false, RotationForDirection(initialDirection));
            started = true;
            if (!runner.TryGetCurrentPlacer(out IEntityPlacer current, out data) ||
                !ReferenceEquals(current, placer) || !(data is OverlappingPlacementData))
            { Reject(result, "placement_data_mismatch"); return; }
            object inputObject = ExtractPlacementInput(placer.PlacementInput);
            if (!(inputObject is IPathPlacementInput<GlobalTileCoordinate, GlobalTilePivot, TileDirection> input))
            { Reject(result, "native_input_type_mismatch"); return; }
            if (input.InitialDirection != initialDirection)
            { Reject(result, "native_initial_direction_mismatch"); return; }
            PopulateGuidedBeltPathInput(
                inputObject,
                input,
                command,
                initialDirection,
                currentRoute.NativeEndOutputDirection.Value);
            object errorsObject = TryGetFieldValueRecursive(runnerObject, "PlacementErrors");
            object mapObject = TryGetFieldValueRecursive(runnerObject, "Map") ?? TryGetCurrentMapHandle();
            if (!(errorsObject is IPlacementErrors errors) || !(mapObject is IMapModel map))
            { Reject(result, "native_validation_context_unavailable"); return; }

            data.Clear();
            errors.ClearFlaggedErrors();
            InvokeNativeProcessorCollection(placer, data, errors, map, map.Layout.ToModel());
            if (!TryResolveNativeBeltPathDefinitionIds(
                    placer,
                    out HashSet<string> nativeBeltPathDefinitionIds))
            { Reject(result, "guided_route_definition_family_unavailable"); return; }
            if (!ValidateGuidedBeltPlacement(
                    data,
                    errors,
                    command,
                    currentRoute,
                    nativeBeltPathDefinitionIds,
                    out string rejection,
                    out string diagnostic))
            {
                result.Diagnostic = diagnostic;
                Reject(result, rejection);
                return;
            }
            result.Diagnostic = diagnostic;

            ledger.State = "validated";
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            if (!CreatorControlReader.TryRead(
                    CommandBridgePath,
                    out control,
                    out controlReason))
            { Reject(result, controlReason); return; }
            if (control.State != "running") { Reject(result, "creator_control_" + control.State); return; }
            if (control.Revision != command.CreatorControlRevision)
            { Reject(result, "creator_control_revision_mismatch"); return; }
            RuntimeStatus finalRuntime = ProbeRuntimeStatus();
            LearningSurfaceStatus finalLearning = finalRuntime.GameplaySessionDetected
                ? ProbeLearningSurface(finalRuntime)
                : LearningSurfaceStatus.SkippedNotInGameplay();
            GuidedBeltRouteSurface finalRoute = finalLearning.GuidedBeltRoute;
            if (!RouteMatchesCommand(finalRoute, command))
            { Reject(result, "guided_route_changed"); return; }
            if (expiresAt <= DateTime.UtcNow)
            { result.Disposition = "expired"; result.ReasonCode = "expired_command"; return; }
            string finalRevision = DigestCurrentState();
            result.CurrentRevision = finalRevision;
            if (!string.Equals(finalRevision, command.ExpectedStateRevision, StringComparison.Ordinal))
            { Reject(result, "revision_mismatch"); return; }

            System.Reflection.MethodInfo execute = runnerObject.GetType().GetMethod(
                "ExecutePlacementAction",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
            if (execute == null) { Reject(result, "scheduling_absent"); return; }

            result.Disposition = "accepted";
            result.ReasonCode = "native_guided_route_preconditions_passed";
            result.AcceptedRevision = finalRevision;
            ledger.State = "accepted";
            ledger.AcceptedDisposition = result.Disposition;
            ledger.AcceptedRevision = finalRevision;
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            WriteNativePlacementResult(outbox, result, ".accepted");

            SetBoolPropertyRequired(inputObject, "Confirmed", true);
            ledger.State = "execution_started";
            ledger.ExecutionAttempted = true;
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
            execute.Invoke(runnerObject, null);
            result.Disposition = "executed";
            result.ReasonCode = "native_guided_route_execution_invoked";
            ledger.State = "terminal";
            ledger.TerminalDisposition = result.Disposition;
            ledger.TerminalReason = result.ReasonCode;
            PersistentCommandLedger.Save(ledgerDirectory, ledger);
        }
        finally
        {
            if (started) runner.StopPlacement(placer);
            result.CleanupCompleted =
                !TryGetBoolProperty(runnerObject, "HasActivePlacer", out bool hasActive) ||
                !hasActive;
        }
    }

    private static bool HasGuidedBeltTool(LearningSurfaceStatus learning)
    {
        IReadOnlyList<LearningToolItem> items = learning?.AvailableTools?.Items;
        if (items == null) return false;
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i]?.DefinitionId, GuidedBeltDefinitionId, StringComparison.Ordinal) &&
                string.Equals(items[i]?.PlacementInitiatorId, GuidedBeltInitiatorId, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool RouteMatchesCommand(
        GuidedBeltRouteSurface route,
        NativeGuidedBeltRouteCommand command)
    {
        if (route == null || !route.Available || !route.Complete ||
            !string.Equals(route.TutorialStepId, command.TutorialStepId, StringComparison.Ordinal) ||
            !string.Equals(route.PlacementInitiatorId, command.PlacementInitiatorId, StringComparison.Ordinal) ||
            !string.Equals(route.BeltDefinitionId, command.BeltDefinitionId, StringComparison.Ordinal) ||
            route.Points == null || route.Anchors == null ||
            route.Points.Count != command.RoutePoints.Length ||
            route.Anchors.Count != command.Anchors.Length)
            return false;
        for (int i = 0; i < command.RoutePoints.Length; i++)
            if (!CellMatches(route.Points[i], command.RoutePoints[i])) return false;
        for (int i = 0; i < command.Anchors.Length; i++)
            if (!CellMatches(route.Anchors[i], command.Anchors[i])) return false;
        return true;
    }

    private static bool CellMatches(HighlightTargetCell cell, NativeCoordinate coordinate)
    {
        return cell != null && cell.Z != null && cell.X == coordinate.X &&
               cell.Y == coordinate.Y && cell.Z.Value == coordinate.Z;
    }

    private static void PopulateGuidedBeltPathInput(
        object inputObject,
        IPathPlacementInput<GlobalTileCoordinate, GlobalTilePivot, TileDirection> input,
        NativeGuidedBeltRouteCommand command,
        TileDirection nativeStartInputDirection,
        TileDirection nativeEndOutputDirection)
    {
        input.SegmentsStack.Clear();
        List<int> boundaries = new List<int> { 0 };
        for (int i = 0; i < command.Anchors.Length; i++)
        {
            int index = IndexOfCoordinate(command.RoutePoints, command.Anchors[i]);
            if (index <= boundaries[boundaries.Count - 1])
                throw new FormatException("route anchors are not strictly ordered");
            boundaries.Add(index);
        }
        boundaries.Add(command.RoutePoints.Length - 1);
        TileDirection previousDirection = default;
        for (int i = 1; i < boundaries.Count; i++)
        {
            int startIndex = boundaries[i - 1];
            int endIndex = boundaries[i];
            TileDirection direction = DirectionBetween(
                command.RoutePoints[startIndex],
                command.RoutePoints[startIndex + 1]);
            for (int point = startIndex + 1; point <= endIndex; point++)
                if (DirectionBetween(command.RoutePoints[point - 1], command.RoutePoints[point]) != direction)
                    throw new FormatException("route anchor does not delimit a straight segment");
            // A native checkpoint opens the next segment from the previous end
            // pivot. Preserve that incoming direction; the segment end carries
            // the new outgoing direction selected by the drag.
            TileDirection startDirection = i == 1
                ? nativeStartInputDirection
                : previousDirection;
            TileDirection endDirection = i == boundaries.Count - 1
                ? nativeEndOutputDirection
                : direction;
            GlobalTilePivot start = new GlobalTilePivot(
                ToGlobal(command.RoutePoints[startIndex]),
                startDirection);
            GlobalTilePivot end = new GlobalTilePivot(
                ToGlobal(command.RoutePoints[endIndex]),
                endDirection);
            input.SegmentsStack.Push(
                new PathPlacementInputSegment<GlobalTilePivot, TileDirection>(start, end, direction));
            previousDirection = direction;
        }
        SetBoolPropertyRequired(inputObject, "UseForce", false);
        SetBoolPropertyRequired(inputObject, "Cancelled", false);
        SetBoolPropertyRequired(inputObject, "Confirmed", false);
        SetBoolPropertyRequired(inputObject, "StartedDragging", true);
    }

    private static int IndexOfCoordinate(NativeCoordinate[] points, NativeCoordinate expected)
    {
        for (int i = 0; i < points.Length; i++)
            if (points[i].X == expected.X && points[i].Y == expected.Y && points[i].Z == expected.Z)
                return i;
        return -1;
    }

    private static GlobalTileCoordinate ToGlobal(NativeCoordinate coordinate)
    {
        return new GlobalTileCoordinate(coordinate.X, coordinate.Y, checked((short)coordinate.Z));
    }

    private static TileDirection DirectionBetween(NativeCoordinate start, NativeCoordinate end)
    {
        int dx = end.X - start.X;
        int dy = end.Y - start.Y;
        int dz = end.Z - start.Z;
        if (dx > 0 && dy == 0 && dz == 0) return TileDirection.East;
        if (dx < 0 && dy == 0 && dz == 0) return TileDirection.West;
        if (dx == 0 && dy > 0 && dz == 0) return TileDirection.South;
        if (dx == 0 && dy < 0 && dz == 0) return TileDirection.North;
        throw new FormatException("guided Conveyor Belt route contains an unsupported direction");
    }

    private static GridRotation RotationForDirection(TileDirection direction)
    {
        if (direction == TileDirection.East) return GridRotation.NoRotate;
        if (direction == TileDirection.South) return GridRotation.RotateCW;
        if (direction == TileDirection.West) return GridRotation.Rotate180;
        if (direction == TileDirection.North) return GridRotation.RotateCCW;
        throw new FormatException("guided Conveyor Belt route has an unsupported initial direction");
    }

    private static bool ValidateGuidedBeltPlacement(
        IPlacementData data,
        IPlacementErrors errors,
        NativeGuidedBeltRouteCommand command,
        GuidedBeltRouteSurface currentRoute,
        ISet<string> nativeBeltPathDefinitionIds,
        out string rejection,
        out string diagnostic)
    {
        List<BuildingPlacement> buildings = new List<BuildingPlacement>();
        List<IslandPlacement> islands = new List<IslandPlacement>();
        data.GetAllBuildings(buildings);
        data.GetAllIslands(islands);
        Dictionary<string, GuidedBeltExpectedBuilding> expected =
            new Dictionary<string, GuidedBeltExpectedBuilding>(StringComparer.Ordinal);
        IReadOnlyList<GuidedBeltExpectedBuilding> expectedBuildings = currentRoute.ExpectedBuildings;
        if (expectedBuildings == null || expectedBuildings.Count == 0)
        {
            rejection = "guided_route_expected_buildings_unavailable";
            diagnostic = "expected_building_count=0";
            return false;
        }
        for (int i = 0; i < expectedBuildings.Count; i++)
        {
            GuidedBeltExpectedBuilding expectedBuilding = expectedBuildings[i];
            expected.Add(RouteCellKey(expectedBuilding.Coordinate), expectedBuilding);
        }
        HashSet<string> actual = new HashSet<string>(StringComparer.Ordinal);
        bool placeable = true;
        bool definitionsMatch = true;
        bool rotationsMatch = true;
        List<string> mismatches = new List<string>();
        for (int i = 0; i < buildings.Count; i++)
        {
            BuildingPlacement building = buildings[i];
            GlobalTileCoordinate position = building.Descriptor.Transform.Position;
            string key = position.x.ToString(CultureInfo.InvariantCulture) + ":" +
                         position.y.ToString(CultureInfo.InvariantCulture) + ":" +
                         position.z.ToString(CultureInfo.InvariantCulture);
            actual.Add(key);
            string actualDefinition = building.Descriptor.Definition?.Id.Name;
            if (!expected.TryGetValue(key, out GuidedBeltExpectedBuilding expectedBuilding))
            {
                definitionsMatch = false;
                rotationsMatch = false;
            }
            else
            {
                // Conveyor paths intentionally upgrade straight belts to splitters/mergers.
                // The registered path placer's MatchingDefinitionFinder is the native semantic
                // identity; concrete internal variants still remain bounded by exact transforms.
                bool nativeEntryMatches = GuidedBeltDefinitionIdentity.MatchesNativeEntry(
                    expectedBuilding.DefinitionId,
                    actualDefinition,
                    RouteCellKey(expectedBuilding.Coordinate),
                    key,
                    expectedBuilding.Rotation,
                    building.Descriptor.Transform.Rotation.ToString(),
                    nativeBeltPathDefinitionIds);
                bool definitionMatches =
                    nativeBeltPathDefinitionIds.Contains(expectedBuilding.DefinitionId) &&
                    nativeBeltPathDefinitionIds.Contains(actualDefinition);
                bool rotationMatches = string.Equals(
                    expectedBuilding.Rotation,
                    building.Descriptor.Transform.Rotation.ToString(),
                    StringComparison.Ordinal);
                definitionsMatch &= definitionMatches;
                rotationsMatch &= nativeEntryMatches && rotationMatches;
                if ((!definitionMatches || !rotationMatches) && mismatches.Count < 8)
                    mismatches.Add(
                        key + ":expected=" + expectedBuilding.DefinitionId + "/" +
                        expectedBuilding.Rotation + ",actual=" + actualDefinition + "/" +
                        building.Descriptor.Transform.Rotation);
            }
            placeable &= building.PlacementAllowability != PlacementAllowability.InvalidPlacement &&
                         building.PlacementAllowability != PlacementAllowability.ValidPlacementButRequiresAcknowledge &&
                         BuildingPlacementFeedbackExtensions.WillBePlaced(building.PlacementAllowability);
        }
        int buildingRemovals = CountCollection(TryGetPropertyValue(data, "ExtraBuildingsToRemovePositions"));
        int islandRemovals = CountCollection(TryGetPropertyValue(data, "ExtraIslandsToRemovePositions"));
        int processorErrors = GatherPlacementErrors(errors).Count;
        bool positionsMatch = new HashSet<string>(
            expected.Keys,
            StringComparer.Ordinal).SetEquals(actual);
        diagnostic = string.Format(
            CultureInfo.InvariantCulture,
            "route_points={0};anchors={1};expected_building_count={2};building_count={3};island_count={4};positions_match={5};definitions_match={6};rotations_match={7};placeable={8};can_afford={9};can_afford_blueprint={10};can_fit_chunk={11};building_removals={12};island_removals={13};processor_errors={14}",
            command.RoutePoints.Length,
            command.Anchors.Length,
            expected.Count,
            buildings.Count,
            islands.Count,
            positionsMatch,
            definitionsMatch,
            rotationsMatch,
            placeable,
            data.CanAfford,
            data.CanAffordBlueprintCost,
            data.CanFitChunkLimit,
            buildingRemovals,
            islandRemovals,
            processorErrors);
        if (mismatches.Count > 0)
            diagnostic += ";mismatches=" + string.Join("|", mismatches);
        if (buildings.Count != expected.Count || !positionsMatch)
            rejection = "guided_route_candidate_mismatch";
        else if (islands.Count != 0) rejection = "candidate_island_count_mismatch";
        else if (!definitionsMatch) rejection = "guided_route_definition_mismatch";
        else if (!rotationsMatch) rejection = "guided_route_rotation_mismatch";
        else if (!placeable) rejection = "guided_route_not_placeable";
        else if (!data.CanAfford || !data.CanAffordBlueprintCost)
            rejection = "guided_route_unaffordable";
        else if (!data.CanFitChunkLimit) rejection = "guided_route_chunk_limit_failed";
        else if (buildingRemovals != 0) rejection = "guided_route_requests_building_removal";
        else if (islandRemovals != 0) rejection = "guided_route_requests_island_removal";
        else if (processorErrors != 0) rejection = "guided_route_processor_error";
        else { rejection = null; return true; }
        return false;
    }

    private static bool TryResolveNativeBeltPathDefinitionIds(
        IEntityPlacer placer,
        out HashSet<string> definitionIds)
    {
        definitionIds = new HashSet<string>(StringComparer.Ordinal);
        object processors = TryGetPropertyValue(placer, "PlacementProcessors");
        if (!(processors is IEnumerable enumerable)) return false;
        foreach (object processor in enumerable)
        {
            if (processor == null ||
                processor.GetType().FullName?.IndexOf(
                    "PathAnchorsAndFillingProcessor",
                    StringComparison.Ordinal) < 0)
                continue;
            object finder = TryGetFieldValueRecursive(processor, "MatchingDefinitionFinder") ??
                            TryGetPropertyValue(processor, "MatchingDefinitionFinder");
            object definitions = TryGetPropertyValue(finder, "Definitions");
            if (!(definitions is IEnumerable nativeDefinitions)) continue;
            foreach (object item in nativeDefinitions)
            {
                if (!(item is IBuildingDefinition definition) ||
                    string.IsNullOrWhiteSpace(definition.Id.Name))
                    continue;
                definitionIds.Add(definition.Id.Name);
            }
        }
        return definitionIds.Contains("BeltDefaultLeftInternalVariantMirrored") &&
               definitionIds.Contains("Splitter1To2LInternalVariantMirrored");
    }

    private static string GuidedCoordinateKey(NativeCoordinate coordinate)
    {
        return coordinate.X.ToString(CultureInfo.InvariantCulture) + ":" +
               coordinate.Y.ToString(CultureInfo.InvariantCulture) + ":" +
               coordinate.Z.ToString(CultureInfo.InvariantCulture);
    }

    private static NativeGuidedBeltRouteCommand ReadNativeGuidedBeltRouteCommand(string path)
    {
        string raw = File.ReadAllText(path, Encoding.UTF8);
        StrictCommandEnvelope.ValidateGuidedBelt(raw);
        using FileStream stream = File.OpenRead(path);
        return (NativeGuidedBeltRouteCommand)new DataContractJsonSerializer(
            typeof(NativeGuidedBeltRouteCommand)).ReadObject(stream);
    }
}

[DataContract]
internal sealed class NativeGuidedBeltRouteCommand
{
    [DataMember(Name="command_id", IsRequired=true)] public string CommandId;
    [DataMember(Name="correlation_id", IsRequired=true)] public string CorrelationId;
    [DataMember(Name="schema_version", IsRequired=true)] public string SchemaVersion;
    [DataMember(Name="command_type", IsRequired=true)] public string CommandType;
    [DataMember(Name="issued_at", IsRequired=true)] public string IssuedAt;
    [DataMember(Name="expires_at", IsRequired=true)] public string ExpiresAt;
    [DataMember(Name="session_identity", IsRequired=true)] public string SessionIdentity;
    [DataMember(Name="expected_state_revision", IsRequired=true)] public string ExpectedStateRevision;
    [DataMember(Name="tutorial_step_id", IsRequired=true)] public string TutorialStepId;
    [DataMember(Name="placement_initiator_id", IsRequired=true)] public string PlacementInitiatorId;
    [DataMember(Name="belt_definition_id", IsRequired=true)] public string BeltDefinitionId;
    [DataMember(Name="route_points", IsRequired=true)] public NativeCoordinate[] RoutePoints;
    [DataMember(Name="anchors", IsRequired=true)] public NativeCoordinate[] Anchors;
    [DataMember(Name="route_fingerprint", IsRequired=true)] public string RouteFingerprint;
    [DataMember(Name="creator_control_revision", IsRequired=true)] public int CreatorControlRevision;
    [DataMember(Name="authority_decision_id", IsRequired=true)] public string AuthorityDecisionId;
    [DataMember(Name="authority_policy_version", IsRequired=true)] public string AuthorityPolicyVersion;
    [DataMember(Name="source_proposal_id", IsRequired=true)] public string SourceProposalId;
    [DataMember(Name="source_action_id", IsRequired=true)] public string SourceActionId;
}
