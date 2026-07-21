using System;
using System.Collections.Generic;
using Game.Core.Coordinates;

namespace mapproj;

internal static class RuntimeProbeStatus
{
    public const string NotChecked = "not_checked";
    public const string RuntimeUnavailable = "runtime_unavailable";
    public const string RuntimeAvailableNoPlayer = "runtime_available_no_player";
    public const string RuntimeAvailableNoMapHandle = "runtime_available_no_map_handle";
    public const string RuntimeAvailableMapHandleOnly = "runtime_available_map_handle_only";
    public const string GameplaySessionDetected = "gameplay_session_detected";
    public const string ProbeFailed = "probe_failed";
}

internal sealed class RuntimeStatus
{
    public bool ProbeAttempted;
    public bool CoreAvailable;
    public bool LocalPlayerAvailable;
    public bool CurrentMapHandleAvailable;
    public bool GameplaySessionDetected;
    public string GameplaySessionSignal;
    public string GameInstanceId;
    public string ProbeStatus;

    public static RuntimeStatus NotChecked()
    {
        return new RuntimeStatus
        {
            ProbeAttempted = false,
            CoreAvailable = false,
            LocalPlayerAvailable = false,
            CurrentMapHandleAvailable = false,
            GameplaySessionDetected = false,
            GameplaySessionSignal = null,
            GameInstanceId = null,
            ProbeStatus = RuntimeProbeStatus.NotChecked
        };
    }
}

internal sealed class LastOrielleCommandStatus
{
    public string SchemaVersion = "shapez2.last_orielle_command.v1";
    public string GameInstanceId;
    public string CommandId;
    public string CorrelationId;
    public string CommandType;
    public string LifecycleState;
    public string TerminalDisposition;
    public string TerminalReason;
    public string ProcessedAtUtc;
    public string CurrentRevision;
    public string AcceptedRevision;
    public string Orientation;
    public LastOrielleCommandCoordinate Coordinate;
}

internal sealed class LastOrielleCommandCoordinate
{
    public int X;
    public int Y;
    public int Z;
}

internal static class ReconnaissanceStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class ReconnaissanceStatus
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public string Status;
    public MapSummaryRecon MapSummary;
    public TutorialOrObjectiveRecon TutorialOrObjective;
    public HighlightMarkersRecon HighlightMarkers;

    public static ReconnaissanceStatus NotAttemptedStatus()
    {
        return new ReconnaissanceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.NotAttempted,
            MapSummary = MapSummaryRecon.NotAttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.NotAttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.NotAttemptedStatus()
        };
    }

    public static ReconnaissanceStatus SkippedNotInGameplay()
    {
        return new ReconnaissanceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.SkippedNotInGameplay,
            MapSummary = MapSummaryRecon.NotAttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.NotAttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.NotAttemptedStatus()
        };
    }

    public static ReconnaissanceStatus AttemptedStatus()
    {
        return new ReconnaissanceStatus
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Status = ReconnaissanceStatusValues.Unavailable,
            MapSummary = MapSummaryRecon.AttemptedStatus(),
            TutorialOrObjective = TutorialOrObjectiveRecon.AttemptedStatus(),
            HighlightMarkers = HighlightMarkersRecon.AttemptedStatus()
        };
    }
}

internal sealed class MapSummaryRecon
{
    public bool Attempted;
    public bool Available;
    public string TypeName;
    public int? EntityCount;
    public int? IslandCount;
    public int? BuildingCount;

    public static MapSummaryRecon NotAttemptedStatus()
    {
        return new MapSummaryRecon
        {
            Attempted = false,
            Available = false,
            TypeName = null,
            EntityCount = null,
            IslandCount = null,
            BuildingCount = null
        };
    }

    public static MapSummaryRecon AttemptedStatus()
    {
        return new MapSummaryRecon
        {
            Attempted = true,
            Available = false,
            TypeName = null,
            EntityCount = null,
            IslandCount = null,
            BuildingCount = null
        };
    }
}

internal sealed class TutorialOrObjectiveRecon
{
    public bool Attempted;
    public bool Available;
    public string InstructionText;
    public string SourceSignal;

    public static TutorialOrObjectiveRecon NotAttemptedStatus()
    {
        return new TutorialOrObjectiveRecon
        {
            Attempted = false,
            Available = false,
            InstructionText = null,
            SourceSignal = null
        };
    }

    public static TutorialOrObjectiveRecon AttemptedStatus()
    {
        return new TutorialOrObjectiveRecon
        {
            Attempted = true,
            Available = false,
            InstructionText = null,
            SourceSignal = null
        };
    }
}

internal sealed class HighlightMarkersRecon
{
    public bool Attempted;
    public bool Available;
    public int? MarkerCount;
    public string SourceSignal;

    public static HighlightMarkersRecon NotAttemptedStatus()
    {
        return new HighlightMarkersRecon
        {
            Attempted = false,
            Available = false,
            MarkerCount = null,
            SourceSignal = null
        };
    }

    public static HighlightMarkersRecon AttemptedStatus()
    {
        return new HighlightMarkersRecon
        {
            Attempted = true,
            Available = false,
            MarkerCount = null,
            SourceSignal = null
        };
    }
}

internal static class LearningSurfaceStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class LearningSurfaceStatus
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public string Status;
    public LearningTutorialSurface Tutorial;
    public LearningHighlightTargetsSurface HighlightTargets;
    public LearningAvailableToolsSurface AvailableTools;
    public InteractiveTutorialSurface InteractiveTutorial;
    public GuidedBeltRouteSurface GuidedBeltRoute;
    public DeliveryObjectiveSurface DeliveryObjective;
    public ShapeResourceSurface ShapeResources;
    public SquareExtractionSurface SquareExtraction;

    public static LearningSurfaceStatus NotAttemptedStatus()
    {
        return new LearningSurfaceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.NotAttempted,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.NotAttempted(),
            InteractiveTutorial = InteractiveTutorialSurface.NotAttempted()
            ,GuidedBeltRoute = GuidedBeltRouteSurface.NotAttempted()
            ,DeliveryObjective = DeliveryObjectiveSurface.NotAttempted()
            ,ShapeResources = ShapeResourceSurface.NotAttempted()
            ,SquareExtraction = SquareExtractionSurface.NotAttempted()
        };
    }

    public static LearningSurfaceStatus SkippedNotInGameplay()
    {
        return new LearningSurfaceStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.SkippedNotInGameplay,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.NotAttempted(),
            InteractiveTutorial = InteractiveTutorialSurface.NotAttempted()
            ,GuidedBeltRoute = GuidedBeltRouteSurface.NotAttempted()
            ,DeliveryObjective = DeliveryObjectiveSurface.NotAttempted()
            ,ShapeResources = ShapeResourceSurface.NotAttempted()
            ,SquareExtraction = SquareExtractionSurface.NotAttempted()
        };
    }

    public static LearningSurfaceStatus AttemptedStatus()
    {
        return new LearningSurfaceStatus
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Status = LearningSurfaceStatusValues.Unavailable,
            Tutorial = LearningTutorialSurface.Unavailable(),
            HighlightTargets = LearningHighlightTargetsSurface.Unavailable(),
            AvailableTools = LearningAvailableToolsSurface.AttemptedUnavailable(),
            InteractiveTutorial = InteractiveTutorialSurface.AttemptedUnavailable()
            ,GuidedBeltRoute = GuidedBeltRouteSurface.AttemptedUnavailable()
            ,DeliveryObjective = DeliveryObjectiveSurface.AttemptedUnavailable()
            ,ShapeResources = ShapeResourceSurface.AttemptedUnavailable()
            ,SquareExtraction = SquareExtractionSurface.AttemptedUnavailable()
        };
    }
}

internal sealed class DeliveryObjectiveSurface
{
    public bool Available;
    public string GoalId;
    public string ShapeCode;
    public int? Current;
    public int? Required;
    public string DestinationId;
    public string SourceSignal;
    public string Limitation;

    public static DeliveryObjectiveSurface NotAttempted() => new DeliveryObjectiveSurface();
    public static DeliveryObjectiveSurface AttemptedUnavailable() => new DeliveryObjectiveSurface
    {
        Limitation = "no_single_active_shape_delivery_goal"
    };
}

internal sealed class ShapeResourceSurface
{
    public bool Available;
    public string ShapeCode;
    public string CoordinateSpace;
    public IReadOnlyList<ShapeResourceChunk> Chunks;
    public string SourceSignal;
    public string Limitation;

    public static ShapeResourceSurface NotAttempted() => new ShapeResourceSurface
    {
        Chunks = new List<ShapeResourceChunk>()
    };

    public static ShapeResourceSurface AttemptedUnavailable() => new ShapeResourceSurface
    {
        Chunks = new List<ShapeResourceChunk>(),
        Limitation = "active_delivery_shape_resource_not_found"
    };
}

internal sealed class ShapeResourceChunk
{
    public int X;
    public int Y;
    public int Z;
}

internal sealed class SquareExtractionSurface
{
    public bool Available;
    public string ShapeCode;
    public string CoordinateSpace;
    public string PlacementInitiatorId;
    public string DefinitionGroupId;
    public IReadOnlyList<SquareExtractionCandidate> Candidates;
    public IReadOnlyList<VortexBeltInput> VortexInputs;
    public bool DeliveryRouteAvailable;
    public IReadOnlyList<SemanticCoordinate> DeliveryRoutePoints;
    public IReadOnlyList<SemanticCoordinate> DeliveryRouteAnchors;
    public SemanticCoordinate DeliveryRouteSourceTarget;
    public string DeliveryRouteSourceOrientation;
    public bool DeliveryRouteRequiresExtractorReplacement;
    public string DeliveryRouteSourceSignal;
    public string DeliveryRouteLimitation;
    public string SourceSignal;
    public string Limitation;

    public static SquareExtractionSurface NotAttempted() => new SquareExtractionSurface
    {
        Candidates = new List<SquareExtractionCandidate>(),
        VortexInputs = new List<VortexBeltInput>(),
        DeliveryRoutePoints = new List<SemanticCoordinate>(),
        DeliveryRouteAnchors = new List<SemanticCoordinate>()
    };

    public static SquareExtractionSurface AttemptedUnavailable() => new SquareExtractionSurface
    {
        Candidates = new List<SquareExtractionCandidate>(),
        VortexInputs = new List<VortexBeltInput>(),
        DeliveryRoutePoints = new List<SemanticCoordinate>(),
        DeliveryRouteAnchors = new List<SemanticCoordinate>(),
        Limitation = "bounded_square_extraction_geometry_unavailable"
    };
}

internal sealed class SquareExtractionCandidate
{
    public int X;
    public int Y;
    public int Z;
    public string Orientation;
    public string OutputDirection;
    public int OutputX;
    public int OutputY;
    public int OutputZ;
    public string ResourceChunk;
    public bool ResourceRequirementValid;
    public bool PlacementRequirementsValid;
    public bool TargetOccupied;
    public string ObservedDefinitionId;
    public string ObservedOrientation;
}

internal sealed class VortexBeltInput
{
    public string DefinitionId;
    public int X;
    public int Y;
    public int Z;
    public string InputDirection;
    public string HubDefinitionId;
}

internal sealed class GuidedBeltRouteSurface
{
    public bool Available;
    public string TutorialStepId;
    public string PlacementInitiatorId;
    public string BeltDefinitionId;
    public string CoordinateSpace;
    public IReadOnlyList<HighlightTargetCell> Points;
    public IReadOnlyList<HighlightTargetCell> Anchors;
    public IReadOnlyList<GuidedBeltExpectedBuilding> ExpectedBuildings;
    public TileDirection? NativeStartInputDirection;
    public TileDirection? NativeEndOutputDirection;
    public bool Complete;
    public string SourceSignal;
    public string Limitation;

    public static GuidedBeltRouteSurface NotAttempted()
    {
        return new GuidedBeltRouteSurface
        {
            Available = false,
            Points = new List<HighlightTargetCell>(),
            Anchors = new List<HighlightTargetCell>(),
            ExpectedBuildings = new List<GuidedBeltExpectedBuilding>()
        };
    }

    public static GuidedBeltRouteSurface AttemptedUnavailable()
    {
        return new GuidedBeltRouteSurface
        {
            Available = false,
            Points = new List<HighlightTargetCell>(),
            Anchors = new List<HighlightTargetCell>(),
            ExpectedBuildings = new List<GuidedBeltExpectedBuilding>(),
            Limitation = "native_highlighted_route_unavailable"
        };
    }
}

internal sealed class GuidedBeltExpectedBuilding
{
    public string DefinitionId;
    public HighlightTargetCell Coordinate;
    public string Rotation;
    public TileDirection? NativeInputDirection;
    public TileDirection? NativeOutputDirection;
}

internal sealed class InteractiveTutorialSurface
{
    public bool Available;
    public bool Visible;
    public string DialogType;
    public string DialogIdentity;
    public string TitleText;
    public string TitleTextKey;
    public string TutorialKind;
    public string PhaseId;
    public int? PhaseIndex;
    public string InstructionLazyText;
    public string InstructionText;
    public string InstructionTextPlain;
    public string InstructionTextKey;
    public string ExpectedInteraction;
    public string ExpectedControl;
    public string Tool;
    public string SourceSignal;

    public static InteractiveTutorialSurface NotAttempted()
    {
        return new InteractiveTutorialSurface { Available = false, Visible = false };
    }

    public static InteractiveTutorialSurface AttemptedUnavailable()
    {
        return new InteractiveTutorialSurface { Available = true, Visible = false };
    }
}

internal sealed class LearningTutorialSurface
{
    public bool Available;
    public string StepId;
    public string InstructionLazyText;
    public string InstructionText;
    public string InstructionTextPlain;
    public string InstructionTextKey;
    public int? ProgressCurrent;
    public int? ProgressRequired;
    public LearningProgressSurface Progress;
    public IReadOnlyList<InputHintSurface> InputHints;
    public string SourceSignal;

    public static LearningTutorialSurface Unavailable()
    {
        return new LearningTutorialSurface
        {
            Available = false,
            StepId = null,
            InstructionLazyText = null,
            InstructionText = null,
            InstructionTextPlain = null,
            InstructionTextKey = null,
            ProgressCurrent = null,
            ProgressRequired = null,
            Progress = LearningProgressSurface.Unavailable(),
            InputHints = new List<InputHintSurface>(),
            SourceSignal = null
        };
    }
}

internal sealed class InputHintSurface
{
    public string Kind;
    public string Name;
    public string Source;
}

internal sealed class LearningProgressSurface
{
    public bool Available;
    public int? Current;
    public int? Required;
    public bool Complete;
    public double? Ratio;

    public static LearningProgressSurface Unavailable()
    {
        return new LearningProgressSurface
        {
            Available = false,
            Current = null,
            Required = null,
            Complete = false,
            Ratio = null
        };
    }

    public static LearningProgressSurface From(int current, int required)
    {
        return new LearningProgressSurface
        {
            Available = true,
            Current = current,
            Required = required,
            Complete = required > 0 && current >= required,
            Ratio = required > 0 ? (double)current / required : null
        };
    }
}

internal sealed class LearningHighlightTargetsSurface
{
    public bool Available;
    public int Count;
    public IReadOnlyList<LearningHighlightTargetItem> Items;

    public static LearningHighlightTargetsSurface Unavailable()
    {
        return new LearningHighlightTargetsSurface
        {
            Available = false,
            Count = 0,
            Items = new List<LearningHighlightTargetItem>()
        };
    }
}

internal sealed class LearningHighlightTargetItem
{
    public string TypeName;
    public string TargetKey;
    public string TargetLabel;
    public bool? MatchesAvailableTool;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public bool PlacementGeometryAvailable;
    public string PlacementGeometryStatus;
    public string CoordinateSpace;
    public int? CellCount;
    public HighlightTargetBounds Bounds;
    public IReadOnlyList<HighlightTargetCell> Cells;
    public string PlacementGeometrySourceSignal;
    public IReadOnlyList<string> Warnings;
    public string SourceSignal;
}

internal static class PlacementGeometryStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string Unavailable = "unavailable";
    public const string CountOnly = "count_only";
    public const string BoundsOnly = "bounds_only";
    public const string CellsAvailable = "cells_available";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class HighlightTargetBounds
{
    public bool Available;
    public string CoordinateSpace;
    public string BoundsSource;
    public string SourceSignal;
    public int? MinX;
    public int? MinY;
    public int? MinZ;
    public int? MaxX;
    public int? MaxY;
    public int? MaxZ;

    public static HighlightTargetBounds Unavailable()
    {
        return new HighlightTargetBounds
        {
            Available = false,
            CoordinateSpace = null,
            BoundsSource = null,
            SourceSignal = null,
            MinX = null,
            MinY = null,
            MinZ = null,
            MaxX = null,
            MaxY = null,
            MaxZ = null
        };
    }
}

internal static class HighlightBoundsSourceValues
{
    public const string ComputedFromExportedCells = "computed_from_exported_cells";
}

internal sealed class HighlightTargetCell
{
    public int X;
    public int Y;
    public int? Z;
    public string CoordinateSpace;
    public string SourceSignal;
}

internal sealed class HighlightGeometryCandidate
{
    public IReadOnlyList<string> KeySignals;
    public IReadOnlyList<HighlightTargetCell> Cells;
    public int? CellCount;
    public HighlightTargetBounds Bounds;
    public string SourceSignal;
}

internal static class ObservationOutcomeKinds
{
    public const string None = "none";
    public const string PartialSuccess = "partial_success";
    public const string TaskComplete = "task_complete";
    public const string PossibleFailureOrRecovery = "possible_failure_or_recovery";
    public const string ManualStateChangeObserved = "manual_state_change_observed";
    public const string UnknownChange = "unknown_change";
}

internal sealed class ObservationTraceStatus
{
    public bool Available;
    public int Tick;
    public int? PreviousTick;
    public int TraceEpoch;
    public string ResetReason;
    public ObservationSnapshot Current;
    public ObservationSnapshot Previous;
    public ObservationTraceDelta Delta;
    public ObservationTraceOutcome Outcome;
    public IReadOnlyList<ObservationTraceEvent> RecentEvents;

    public static ObservationTraceStatus NotAvailable(
        int tick,
        int? previousTick,
        int traceEpoch,
        string resetReason,
        ObservationSnapshot current,
        ObservationSnapshot previous,
        IReadOnlyList<string> notes,
        IReadOnlyList<ObservationTraceEvent> recentEvents)
    {
        return new ObservationTraceStatus
        {
            Available = false,
            Tick = tick,
            PreviousTick = previousTick,
            TraceEpoch = traceEpoch,
            ResetReason = resetReason,
            Current = current ?? ObservationSnapshot.Empty(tick),
            Previous = previous,
            Delta = ObservationTraceDelta.Empty(),
            Outcome = ObservationTraceOutcome.Unclassified(
                kind: ObservationOutcomeKinds.None,
                confidence: "not_available",
                notes: notes),
            RecentEvents = recentEvents == null
                ? new List<ObservationTraceEvent>()
                : new List<ObservationTraceEvent>(recentEvents)
        };
    }
}

internal sealed class ObservationSnapshot
{
    public int Tick;
    public string TutorialStepId;
    public int? ProgressCurrent;
    public int? ProgressRequired;
    public bool ProgressComplete;
    public int? BuildingCount;
    public int? HighlightTargetCount;

    public static ObservationSnapshot Empty(int tick)
    {
        return new ObservationSnapshot
        {
            Tick = tick,
            TutorialStepId = null,
            ProgressCurrent = null,
            ProgressRequired = null,
            ProgressComplete = false,
            BuildingCount = null,
            HighlightTargetCount = null
        };
    }
}

internal sealed class ObservationTraceDelta
{
    public bool TutorialStepChanged;
    public string PreviousTutorialStepId;
    public string CurrentTutorialStepId;
    public bool ProgressChanged;
    public int? ProgressDelta;
    public bool BuildingCountChanged;
    public int? BuildingCountDelta;
    public bool HighlightTargetCountChanged;
    public int? HighlightTargetCountDelta;

    public static ObservationTraceDelta Empty()
    {
        return new ObservationTraceDelta
        {
            TutorialStepChanged = false,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressChanged = false,
            ProgressDelta = null,
            BuildingCountChanged = false,
            BuildingCountDelta = null,
            HighlightTargetCountChanged = false,
            HighlightTargetCountDelta = null
        };
    }
}

internal sealed class ObservationTraceOutcome
{
    public bool Classified;
    public string Kind;
    public string Confidence;
    public IReadOnlyList<string> Notes;

    public static ObservationTraceOutcome CreateClassified(
        string kind,
        string confidence,
        IReadOnlyList<string> notes)
    {
        return new ObservationTraceOutcome
        {
            Classified = true,
            Kind = kind,
            Confidence = confidence,
            Notes = notes ?? new List<string>()
        };
    }

    public static ObservationTraceOutcome Unclassified(
        string kind,
        string confidence,
        IReadOnlyList<string> notes)
    {
        return new ObservationTraceOutcome
        {
            Classified = false,
            Kind = kind,
            Confidence = confidence,
            Notes = notes ?? new List<string>()
        };
    }
}

internal sealed class ObservationTraceEvent
{
    public int Tick;
    public string Kind;
    public int? FromInt;
    public int? ToInt;
    public string FromString;
    public string ToStringValue;
    public int? Delta;
    public string OutcomeKind;
    public string Confidence;
    public string PreviousTutorialStepId;
    public string CurrentTutorialStepId;
    public int? ProgressDelta;
    public int? BuildingCountDelta;
    public string ResetReason;
    public int? TraceEpoch;

    public static ObservationTraceEvent IntEvent(
        int tick,
        string kind,
        int? from,
        int? to,
        int? delta)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = kind,
            FromInt = from,
            ToInt = to,
            FromString = null,
            ToStringValue = null,
            Delta = delta,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent StringEvent(
        int tick,
        string kind,
        string from,
        string to)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = kind,
            FromInt = null,
            ToInt = null,
            FromString = from,
            ToStringValue = to,
            Delta = null,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent OutcomeEvent(
        int tick,
        ObservationTraceOutcome outcome,
        ObservationSnapshot previous,
        ObservationSnapshot current,
        ObservationTraceDelta delta)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = "outcome_classified",
            FromInt = null,
            ToInt = null,
            FromString = null,
            ToStringValue = null,
            Delta = null,
            OutcomeKind = outcome?.Kind,
            Confidence = outcome?.Confidence,
            PreviousTutorialStepId = previous?.TutorialStepId,
            CurrentTutorialStepId = current?.TutorialStepId,
            ProgressDelta = delta?.ProgressDelta,
            BuildingCountDelta = delta?.BuildingCountDelta,
            ResetReason = null,
            TraceEpoch = null
        };
    }

    public static ObservationTraceEvent ResetEvent(
        int tick,
        string reason,
        int traceEpoch)
    {
        return new ObservationTraceEvent
        {
            Tick = tick,
            Kind = "trace_reset",
            FromInt = null,
            ToInt = null,
            FromString = null,
            ToStringValue = null,
            Delta = null,
            OutcomeKind = null,
            Confidence = null,
            PreviousTutorialStepId = null,
            CurrentTutorialStepId = null,
            ProgressDelta = null,
            BuildingCountDelta = null,
            ResetReason = reason,
            TraceEpoch = traceEpoch
        };
    }
}

internal sealed class LearningAvailableToolsSurface
{
    public bool Attempted;
    public bool Available;
    public IReadOnlyList<LearningToolItem> Items;

    public static LearningAvailableToolsSurface NotAttempted()
    {
        return new LearningAvailableToolsSurface
        {
            Attempted = false,
            Available = false,
            Items = new List<LearningToolItem>()
        };
    }

    public static LearningAvailableToolsSurface AttemptedUnavailable()
    {
        return new LearningAvailableToolsSurface
        {
            Attempted = true,
            Available = false,
            Items = new List<LearningToolItem>()
        };
    }
}

internal sealed class LearningToolItem
{
    public int? Slot;
    public string Key;
    public int? InferredHotbarSlot;
    public string InferredHotbarKey;
    public string HotbarInferenceSource;
    public string HotbarInferenceConfidence;
    public string Label;
    public string LabelKey;
    public string TitleLazyText;
    public string DefinitionId;
    public string PlacementInitiatorId;
    public string BuildingOrToolKey;
    public string ContentKey;
    public int? ToolbarIndex;
    public string ToolbarPath;
    public int[] ToolbarPathIndices;
    public int? ToolbarCategoryIndex;
    public int? ToolbarChildIndex;
    public string TypeName;
    public string SourceSignal;
}

internal static class PlacedBuildingsStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string CountOnly = "count_only";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal static class SpatialSubstrateStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string SkippedNotInGameplay = "skipped_not_in_gameplay";
    public const string Unavailable = "unavailable";
    public const string CountOnly = "count_only";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class SpatialSubstrateStatus
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public bool Available;
    public string Status;
    public string CoordinateSpace;
    public SpatialSubstrateIslandsSurface Islands;
    public SpatialSubstrateExternalFileReference ExternalFile;
    public IReadOnlyList<string> Limitations;

    public static SpatialSubstrateStatus NotAttempted()
    {
        return new SpatialSubstrateStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = SpatialSubstrateStatusValues.NotAttempted,
            CoordinateSpace = null,
            Islands = SpatialSubstrateIslandsSurface.NotAttempted(),
            ExternalFile = SpatialSubstrateExternalFileReference.CreateUnavailable(),
            Limitations = DefaultLimitations()
        };
    }

    public static SpatialSubstrateStatus SkippedNotInGameplay()
    {
        return new SpatialSubstrateStatus
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = SpatialSubstrateStatusValues.SkippedNotInGameplay,
            CoordinateSpace = null,
            Islands = SpatialSubstrateIslandsSurface.NotAttempted(),
            ExternalFile = SpatialSubstrateExternalFileReference.CreateUnavailable(),
            Limitations = DefaultLimitations()
        };
    }

    public static SpatialSubstrateStatus AttemptedStatus()
    {
        return new SpatialSubstrateStatus
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Available = false,
            Status = SpatialSubstrateStatusValues.Unavailable,
            CoordinateSpace = null,
            Islands = SpatialSubstrateIslandsSurface.AttemptedStatus(),
            ExternalFile = SpatialSubstrateExternalFileReference.CreateUnavailable(),
            Limitations = DefaultLimitations()
        };
    }

    private static IReadOnlyList<string> DefaultLimitations()
    {
        return new List<string>
        {
            "valid_placement_not_inferred",
            "empty_space_requires_substrate_bounds"
        };
    }
}

internal sealed class SpatialSubstrateIslandsSurface
{
    public bool Attempted;
    public bool Available;
    public int? Count;
    public int MaxItems;
    public bool ItemsInlined;
    public IReadOnlyList<SpatialSubstrateIslandItem> Items;

    public static SpatialSubstrateIslandsSurface NotAttempted()
    {
        return new SpatialSubstrateIslandsSurface
        {
            Attempted = false,
            Available = false,
            Count = null,
            MaxItems = 32,
            ItemsInlined = false,
            Items = new List<SpatialSubstrateIslandItem>()
        };
    }

    public static SpatialSubstrateIslandsSurface AttemptedStatus()
    {
        return new SpatialSubstrateIslandsSurface
        {
            Attempted = true,
            Available = false,
            Count = null,
            MaxItems = 32,
            ItemsInlined = false,
            Items = new List<SpatialSubstrateIslandItem>()
        };
    }
}

internal sealed class SpatialSubstrateExternalFileReference
{
    public bool Available;
    public string Path;
    public string SchemaVersion;
    public int? ExportTick;
    public string ExportedAtUtc;

    public static SpatialSubstrateExternalFileReference CreateUnavailable()
    {
        return new SpatialSubstrateExternalFileReference
        {
            Available = false,
            Path = "spatial_substrate.json",
            SchemaVersion = "spatial_substrate.0.1",
            ExportTick = null,
            ExportedAtUtc = null
        };
    }
}

internal sealed class SpatialSubstrateIslandItem
{
    public int Index;
    public string TypeName;
    public string DefinitionId;
    public bool TransformAvailable;
    public PlacedBuildingPosition Position;
    public PlacedBuildingOrientation Orientation;
    public SpatialSubstrateBounds Bounds;
    public SpatialSubstrateFootprint Footprint;
    public string SourceSignal;
    public IReadOnlyList<string> Warnings;
}

internal sealed class SpatialSubstrateBounds
{
    public bool Available;
    public string CoordinateSpace;
    public int? MinX;
    public int? MinY;
    public int? MinZ;
    public int? MaxX;
    public int? MaxY;
    public int? MaxZ;
    public string SourceSignal;

    public static SpatialSubstrateBounds Unavailable()
    {
        return new SpatialSubstrateBounds
        {
            Available = false,
            CoordinateSpace = null,
            MinX = null,
            MinY = null,
            MinZ = null,
            MaxX = null,
            MaxY = null,
            MaxZ = null,
            SourceSignal = null
        };
    }
}

internal sealed class SpatialSubstrateFootprint
{
    public bool Available;
    public string CoordinateSpace;
    public int? CellCount;
    public int MaxCells;
    public IReadOnlyList<HighlightTargetCell> Cells;
    public string SourceSignal;

    public static SpatialSubstrateFootprint Unavailable()
    {
        return new SpatialSubstrateFootprint
        {
            Available = false,
            CoordinateSpace = null,
            CellCount = null,
            MaxCells = 64,
            Cells = new List<HighlightTargetCell>(),
            SourceSignal = null
        };
    }
}

internal static class CoordinateModelStatusValues
{
    public const string NotAttempted = "not_attempted";
    public const string Unavailable = "unavailable";
    public const string Partial = "partial";
    public const string Available = "available";
    public const string Failed = "failed";
}

internal sealed class CoordinateModelStatus
{
    public bool Attempted;
    public bool Available;
    public string Status;
    public IReadOnlyList<CoordinateObservedSpace> ObservedSpaces;
    public IReadOnlyList<CoordinateRelationship> Relationships;
    public IReadOnlyList<CoordinateConversionApi> ConversionApis;
    public IReadOnlyList<CoordinateConversionExample> ConversionExamples;
    public IReadOnlyList<string> Notes;
    public IReadOnlyList<string> Limitations;

    public static CoordinateModelStatus NotAttempted()
    {
        return new CoordinateModelStatus
        {
            Attempted = false,
            Available = false,
            Status = CoordinateModelStatusValues.NotAttempted,
            ObservedSpaces = DefaultObservedSpaces(),
            Relationships = DefaultRelationships(),
            ConversionApis = DefaultConversionApis(),
            ConversionExamples = DefaultConversionExamples(),
            Notes = DefaultNotes(),
            Limitations = DefaultLimitations()
        };
    }

    public static CoordinateModelStatus AttemptedStatus()
    {
        return new CoordinateModelStatus
        {
            Attempted = true,
            Available = false,
            Status = CoordinateModelStatusValues.Unavailable,
            ObservedSpaces = DefaultObservedSpaces(),
            Relationships = DefaultRelationships(),
            ConversionApis = DefaultConversionApis(),
            ConversionExamples = DefaultConversionExamples(),
            Notes = DefaultNotes(),
            Limitations = DefaultLimitations()
        };
    }

    private static IReadOnlyList<CoordinateObservedSpace> DefaultObservedSpaces()
    {
        return new List<CoordinateObservedSpace>
        {
            new CoordinateObservedSpace
            {
                Name = "global_tile",
                Available = false,
                Source = "placed_buildings.transform_position.coordinate_space",
                SourceTypes = new List<string> { "GlobalTileCoordinate", "GlobalTileTransform" }
            },
            new CoordinateObservedSpace
            {
                Name = "global_chunk",
                Available = false,
                Source = "spatial_substrate.coordinate_space",
                SourceTypes = new List<string> { "GlobalChunkCoordinate", "GlobalChunkBounds" }
            }
        };
    }

    private static IReadOnlyList<CoordinateRelationship> DefaultRelationships()
    {
        return new List<CoordinateRelationship>
        {
            CoordinateRelationship.Unavailable("global_chunk", "global_tile", "scale")
        };
    }

    private static IReadOnlyList<CoordinateConversionApi> DefaultConversionApis()
    {
        return new List<CoordinateConversionApi>
        {
            CoordinateConversionApi.Unavailable(
                "island_tile + global_chunk",
                "global_tile",
                new List<string> { "conversion_api_not_exported" })
        };
    }

    private static IReadOnlyList<CoordinateConversionExample> DefaultConversionExamples()
    {
        return new List<CoordinateConversionExample>
        {
            CoordinateConversionExample.Unavailable(
                "conversion_example_unavailable",
                new List<string> { "runtime_conversion_example_not_available" })
        };
    }

    private static IReadOnlyList<string> DefaultNotes()
    {
        return new List<string>
        {
            "islands_are_composed_of_chunks",
            "chunks_are_space_view_units",
            "island_chunk_presence_does_not_imply_tile_placement_validity"
        };
    }

    private static IReadOnlyList<string> DefaultLimitations()
    {
        return new List<string>
        {
            "no_coordinate_conversion_applied",
            "global_chunk_expansion_not_applied",
            "valid_placement_not_inferred",
            "empty_space_not_inferred"
        };
    }
}

internal sealed class CoordinateObservedSpace
{
    public string Name;
    public bool Available;
    public string Source;
    public IReadOnlyList<string> SourceTypes;
}

internal sealed class CoordinateRelationship
{
    public string From;
    public string To;
    public bool Available;
    public string Kind;
    public int? XMultiplier;
    public int? YMultiplier;
    public int? ZMultiplier;
    public string SourceSignal;
    public string Confidence;

    public static CoordinateRelationship Unavailable(string from, string to, string kind)
    {
        return new CoordinateRelationship
        {
            From = from,
            To = to,
            Available = false,
            Kind = kind,
            XMultiplier = null,
            YMultiplier = null,
            ZMultiplier = null,
            SourceSignal = null,
            Confidence = "unverified"
        };
    }
}

internal sealed class CoordinateConversionApi
{
    public string From;
    public string To;
    public bool Available;
    public string SourceSignal;
    public IReadOnlyList<string> Notes;

    public static CoordinateConversionApi Unavailable(
        string from,
        string to,
        IReadOnlyList<string> notes)
    {
        return new CoordinateConversionApi
        {
            From = from,
            To = to,
            Available = false,
            SourceSignal = null,
            Notes = notes ?? new List<string>()
        };
    }
}

internal sealed class CoordinateExampleCoordinate
{
    public int? X;
    public int? Y;
    public int? Z;
    public int? ChunkX;
    public int? ChunkY;
    public int? LocalX;
    public int? LocalY;

    public static CoordinateExampleCoordinate Point(int x, int y, int z)
    {
        return new CoordinateExampleCoordinate
        {
            X = x,
            Y = y,
            Z = z
        };
    }

    public static CoordinateExampleCoordinate LocalTile(int chunkX, int chunkY, int localX, int localY, int z)
    {
        return new CoordinateExampleCoordinate
        {
            ChunkX = chunkX,
            ChunkY = chunkY,
            LocalX = localX,
            LocalY = localY,
            Z = z
        };
    }
}

internal sealed class CoordinateExampleBounds
{
    public bool Available;
    public int? MinX;
    public int? MinY;
    public int? MinZ;
    public int? MaxX;
    public int? MaxY;
    public int? MaxZ;
    public string BoundsSemantics;
}

internal sealed class CoordinateConversionExample
{
    public string Kind;
    public bool Available;
    public string SourceSpace;
    public CoordinateExampleCoordinate Source;
    public string TargetSpace;
    public CoordinateExampleCoordinate Target;
    public CoordinateExampleBounds TargetBounds;
    public string SourceSignal;
    public string Confidence;
    public IReadOnlyList<string> Notes;

    public static CoordinateConversionExample Unavailable(
        string kind,
        IReadOnlyList<string> notes)
    {
        return new CoordinateConversionExample
        {
            Kind = kind,
            Available = false,
            SourceSpace = null,
            Source = null,
            TargetSpace = null,
            Target = null,
            TargetBounds = null,
            SourceSignal = null,
            Confidence = "unavailable",
            Notes = notes ?? new List<string>()
        };
    }
}

internal sealed class PlacedBuildingsSurface
{
    public bool Attempted;
    public bool GatedByGameplaySession;
    public bool Available;
    public string Status;
    public int? Count;
    public int MaxItems;
    public IReadOnlyList<PlacedBuildingItem> Items;
    public string SourceSignal;

    public static PlacedBuildingsSurface NotAttempted()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.NotAttempted,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }

    public static PlacedBuildingsSurface SkippedNotInGameplay()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = false,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.SkippedNotInGameplay,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }

    public static PlacedBuildingsSurface AttemptedStatus()
    {
        return new PlacedBuildingsSurface
        {
            Attempted = true,
            GatedByGameplaySession = true,
            Available = false,
            Status = PlacedBuildingsStatusValues.Unavailable,
            Count = null,
            MaxItems = 32,
            Items = new List<PlacedBuildingItem>(),
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingItem
{
    public int Index;
    public string TypeName;
    public string DefinitionId;
    public string VariantId;
    public string Label;
    public PlacedBuildingPosition TransformPosition;
    public PlacedBuildingOrientation Orientation;
    public bool MatchesCurrentTutorialTool;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public string SourceSignal;
}

internal sealed class PlacedBuildingPosition
{
    public bool Available;
    public int? X;
    public int? Y;
    public int? Z;
    public string CoordinateSpace;
    public string SourceSignal;

    public static PlacedBuildingPosition Unavailable()
    {
        return new PlacedBuildingPosition
        {
            Available = false,
            X = null,
            Y = null,
            Z = null,
            CoordinateSpace = null,
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingOrientation
{
    public bool Available;
    public string Value;
    public string Raw;
    public string SourceSignal;

    public static PlacedBuildingOrientation Unavailable()
    {
        return new PlacedBuildingOrientation
        {
            Available = false,
            Value = null,
            Raw = null,
            SourceSignal = null
        };
    }
}

internal sealed class PlacedBuildingToolMatch
{
    public bool Matched;
    public int? MatchingToolIndex;
    public string MatchingToolKey;
    public string Label;

    public static PlacedBuildingToolMatch None()
    {
        return new PlacedBuildingToolMatch
        {
            Matched = false,
            MatchingToolIndex = null,
            MatchingToolKey = null,
            Label = null
        };
    }
}

internal sealed class ToolbarElementSnapshot
{
    public object Element;
    public int[] Path;
}

internal sealed class MeaningfulEventRecord
{
    public string SchemaVersion;
    public int ExportTick;
    public string ExportedAtUtc;
    public string EventKind;
    public string Confidence;
    public int TraceEpoch;
    public MeaningfulEventTutorial Tutorial;
    public MeaningfulEventTool Tool;
    public MeaningfulEventDelta Delta;
    public MeaningfulEventPlacedBuilding PlacedBuilding;
    public IReadOnlyList<string> Notes;
}

internal sealed class MeaningfulEventTutorial
{
    public string StepId;
    public string PreviousStepId;
    public string InstructionTextPlain;
    public IReadOnlyList<string> InputHints;
    public int? ProgressBefore;
    public int? ProgressAfter;
    public int? ProgressRequired;
}

internal sealed class MeaningfulEventTool
{
    public string Label;
    public string DefinitionId;
    public string PlacementInitiatorId;
    public string InferredHotbarKey;
}

internal sealed class MeaningfulEventDelta
{
    public int? ProgressDelta;
    public int? BuildingCountDelta;
}

internal sealed class MeaningfulEventPlacedBuilding
{
    public bool Available;
    public string DefinitionId;
    public string VariantId;
    public string Label;
    public MeaningfulEventPlacedBuildingPosition Position;
    public string Orientation;

    public static MeaningfulEventPlacedBuilding Unavailable()
    {
        return new MeaningfulEventPlacedBuilding
        {
            Available = false,
            DefinitionId = null,
            VariantId = null,
            Label = null,
            Position = MeaningfulEventPlacedBuildingPosition.Unavailable(),
            Orientation = null
        };
    }
}

internal sealed class MeaningfulEventPlacedBuildingPosition
{
    public int? X;
    public int? Y;
    public int? Z;
    public string CoordinateSpace;

    public static MeaningfulEventPlacedBuildingPosition Unavailable()
    {
        return new MeaningfulEventPlacedBuildingPosition
        {
            X = null,
            Y = null,
            Z = null,
            CoordinateSpace = null
        };
    }
}
