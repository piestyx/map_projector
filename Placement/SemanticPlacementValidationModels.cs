using System.Collections.Generic;

namespace mapproj;

internal sealed class SemanticPlacementValidationDiagnostic
{
    public string SchemaVersion;
    public string RecordedAtUtc;
    public string GameVersion;
    public string ModVersion;
    public string StateSchemaVersion;
    public int ExportTick;
    public int ThreadId;
    public string ThreadContext;
    public string SessionIdentity;
    public string TutorialStep;
    public IReadOnlyList<PlacementDiagnosticCell> HighlightedCells;
    public PlacementDiagnosticCell SelectedTarget;
    public string PlacementInitiatorId;
    public string InitiatorType;
    public bool? CanStartPlacement;
    public string PlacerType;
    public string PlacementDataType;
    public string PlacementInputType;
    public IReadOnlyList<string> TrackerTypes;
    public IReadOnlyList<string> ProcessorTypes;
    public string FixedRotation;
    public bool IsFlipped;
    public bool UseForce;
    public bool Confirmed;
    public bool Cancelled;
    public int? BuildingCount;
    public int? IslandCount;
    public string ExpectedDefinitionGroupId;
    public string ExpectedSemanticIdentity;
    public string RepresentingDefinitionId;
    public string CandidateDefinitionId;
    public bool? CandidateBelongsToExpectedGroup;
    public string CandidateTitle;
    public SemanticCoordinate CandidatePosition;
    public string CandidateRotation;
    public string CandidateAllowability;
    public int? CandidateAllowabilityValue;
    public bool? WillBePlaced;
    public bool? CanAfford;
    public bool? CanAffordBlueprintCost;
    public bool? CanFitChunkLimit;
    public int? ExtraBuildingRemovalCount;
    public int? ExtraIslandRemovalCount;
    public IReadOnlyList<string> ProcessorErrors;
    public string PreStateHash;
    public string PostStateHash;
    public int? PrePlacedBuildingCount;
    public int? PostPlacedBuildingCount;
    public int PreScheduledActionCount;
    public int PostScheduledActionCount;
    public bool ValidExecutionEventObserved;
    public bool InvalidExecutionEventObserved;
    public bool FailedExecutionEventObserved;
    public bool RunnerActionFlagObserved;
    public bool ActionSchedulingObserved;
    public bool MapStateEquivalent;
    public bool PlacementStateCleanedUp;
    public string Result;
    public IReadOnlyList<string> RejectionReasons;
    public string ExceptionType;
    public string ExceptionMessage;
}

internal sealed class SemanticPlacementValidationContext
{
    public RuntimeStatus Runtime;
    public LearningSurfaceStatus LearningSurface;
    public PlacedBuildingsSurface BeforeBuildings;
}

internal sealed class SemanticCoordinate
{
    public int X;
    public int Y;
    public int? Z;
}
