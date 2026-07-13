using System.Collections.Generic;

namespace mapproj;

internal sealed class OrientationAnalysisDiagnostic
{
    public string SchemaVersion;
    public string CaptureId;
    public string Mode;
    public string RecordedAtUtc;
    public string GameVersion;
    public string ModVersion;
    public string ProbeVersion;
    public string StateSchemaVersion;
    public string GameInstanceId;
    public string StateRevision;
    public int ExportTick;
    public string TutorialStep;
    public PlacementDiagnosticCell Target;
    public string TargetSource;
    public OrientationSourceAnalysisReference SourceAnalysis;
    public OrientationTargetObservation TargetObservation;
    public OrientationFootprintObservation TargetFootprintObservation;
    public IReadOnlyList<PlacementDiagnosticCell> HighlightedTargets;
    public IReadOnlyList<string> OrientationsProbed;
    public bool OrientationCoverageComplete;
    public bool PlacementLifecycleStarted;
    public bool PlacementProcessorsRun;
    public string PlacementInitiatorId;
    public string InitiatorType;
    public bool? CanStartPlacement;
    public string PlacerType;
    public string PlacementDataType;
    public string PlacementInputType;
    public IReadOnlyList<string> ProcessorTypes;
    public string ExpectedDefinitionGroupId;
    public string ExpectedSemanticIdentity;
    public string RepresentingDefinitionId;
    public string IslandSurfaceQuery;
    public string RoutingAvailability;
    public OrientationObservedGeometry ObservedGeometry;
    public IReadOnlyList<OrientationCurrentOutputRelationship> CurrentOutputRelationships;
    public IReadOnlyList<OrientationAnalysisResult> OrientationResults;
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
    public bool MutationPerformed;
    public string Result;
    public IReadOnlyList<string> RejectionReasons;
    public IReadOnlyList<string> Limitations;
    public string ExceptionType;
    public string ExceptionMessage;
}

internal static class OrientationAnalysisModeValues
{
    public const string FullOrientationProbe = "full_orientation_probe";
    public const string GeometryOnlyObservation = "geometry_only_observation";
}

internal sealed class OrientationSourceAnalysisReference
{
    public string Path;
    public string Sha256;
    public string SchemaVersion;
    public string CaptureId;
    public string RecordedAtUtc;
    public string GameInstanceId;
    public string StateRevision;
}

internal sealed class OrientationFootprintObservation
{
    public IReadOnlyList<OrientationFootprintTileObservation> Tiles;
    public int OccupiedTileCount;
}

internal sealed class OrientationFootprintTileObservation
{
    public SemanticCoordinate Coordinate;
    public bool Occupied;
    public string DefinitionId;
    public string VariantId;
    public string Orientation;
}

internal sealed class OrientationCurrentOutputRelationship
{
    public string CanonicalCommandValue;
    public OrientationOutputRelationship Relationship;
}

internal sealed class OrientationTargetObservation
{
    public SemanticCoordinate Coordinate;
    public bool IslandBuildingSurfaceAvailable;
    public bool Occupied;
    public bool HighlightedExtractorTarget;
    public bool? GeneralBuildingPlacementAvailable;
    public bool? RoutingSurfaceAvailable;
}

internal sealed class OrientationObservedGeometry
{
    public int SampleRadius;
    public IReadOnlyList<OrientationGeometryCell> Cells;
}

internal sealed class OrientationGeometryCell
{
    public SemanticCoordinate Coordinate;
    public string DirectionFromTarget;
    public int Distance;
    public bool IslandBuildingSurfaceAvailable;
    public bool Occupied;
    public bool HighlightedExtractorTarget;
    public bool? GeneralBuildingPlacementAvailable;
    public bool? RoutingSurfaceAvailable;
}

internal sealed class OrientationAnalysisResult
{
    public string CanonicalCommandValue;
    public string PlacementLifecycleStartRotation;
    public string InputPreferredRotation;
    public string NativeRotationValue;
    public OrientationLinePivot LineStartPivot;
    public OrientationLinePivot LineEndPivot;
    public int CandidateCount;
    public int IslandCount;
    public string ConcreteDefinitionId;
    public bool CandidateBelongsToExpectedGroup;
    public SemanticCoordinate CandidatePosition;
    public string CandidateRotation;
    public string Allowability;
    public int? AllowabilityValue;
    public bool WillBePlaced;
    public bool CanAfford;
    public bool CanAffordBlueprintCost;
    public bool CanFitChunkLimit;
    public int BuildingRemovalCount;
    public int IslandRemovalCount;
    public IReadOnlyList<string> ProcessorErrors;
    public IReadOnlyList<SemanticCoordinate> CandidateFootprint;
    public IReadOnlyList<OrientationNativeOutput> NativeOutputs;
    public IReadOnlyList<OrientationOutputRelationship> DerivedOutputRelationships;
    public IReadOnlyList<SemanticCoordinate> NearbyOccupiedTiles;
    public IReadOnlyList<OrientationDirectionalGeometrySummary> DirectionalGeometrySummaries;
    public bool ExtractorPlacementValid;
    public IReadOnlyList<string> RejectionReasons;
}

internal sealed class OrientationLinePivot
{
    public SemanticCoordinate Coordinate;
    public string Direction;
}

internal sealed class OrientationNativeOutput
{
    public string ConnectorType;
    public SemanticCoordinate PivotCoordinate;
    public string Direction;
}

internal sealed class OrientationOutputRelationship
{
    public SemanticCoordinate OutputTile;
    public bool SourceFootprintOccupied;
    public bool OutputTileOccupied;
    public bool OutputTileHighlightedExtractorTarget;
    public bool OutputTileIslandBuildingSurfaceAvailable;
    public bool? GeneralBuildingPlacementAvailable;
    public bool? RoutingSurfaceAvailable;
}

internal sealed class OrientationDirectionalGeometrySummary
{
    public string Direction;
    public int SampledTileCount;
    public int IslandBuildingSurfaceTileCount;
    public int OccupiedTileCount;
    public int UnoccupiedTileCount;
    public int HighlightedExtractorTargetCount;
    public int? GeneralBuildingPlacementAvailableCount;
    public int? RoutingSurfaceAvailableCount;
}
