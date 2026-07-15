using System.Runtime.Serialization;

namespace mapproj;

[DataContract]
internal sealed class NativeCoordinate
{
    [DataMember(Name = "x", IsRequired = true)] public int X;
    [DataMember(Name = "y", IsRequired = true)] public int Y;
    [DataMember(Name = "z", IsRequired = true)] public short Z;
}

[DataContract]
internal sealed class NativePlacementCommand
{
    [DataMember(Name = "command_id", IsRequired = true)] public string CommandId;
    [DataMember(Name = "correlation_id", IsRequired = true)] public string CorrelationId;
    [DataMember(Name = "schema_version", IsRequired = true)] public string SchemaVersion;
    [DataMember(Name = "command_type", IsRequired = true)] public string CommandType;
    [DataMember(Name = "issued_at", IsRequired = true)] public string IssuedAt;
    [DataMember(Name = "expires_at", IsRequired = true)] public string ExpiresAt;
    [DataMember(Name = "session_identity", IsRequired = true)] public string SessionIdentity;
    [DataMember(Name = "expected_state_revision", IsRequired = true)] public string ExpectedStateRevision;
    [DataMember(Name = "coordinate", IsRequired = true)] public NativeCoordinate Coordinate;
    [DataMember(Name = "orientation", IsRequired = true)] public string Orientation;
    [DataMember(Name = "placement_initiator_id", IsRequired = true)] public string PlacementInitiatorId;
    [DataMember(Name = "authority_decision_id", IsRequired = true)] public string AuthorityDecisionId;
    [DataMember(Name = "authority_policy_version", IsRequired = true)] public string AuthorityPolicyVersion;
    [DataMember(Name = "source_proposal_id", IsRequired = true)] public string SourceProposalId;
    [DataMember(Name = "source_action_id", IsRequired = true)] public string SourceActionId;
    public int X => Coordinate?.X ?? 0;
    public int Y => Coordinate?.Y ?? 0;
    public int Z => Coordinate?.Z ?? 0;
}

internal sealed class NativeDeletionCommand
{
    public string CommandId;
    public string CorrelationId;
    public string SchemaVersion;
    public string CommandType;
    public string IssuedAt;
    public string ExpiresAt;
    public string SessionIdentity;
    public string ExpectedStateRevision;
    public string ExpectedDefinitionId;
    public string ExpectedOrientation;
    public int CreatorControlRevision;
    public string AuthorityDecisionId;
    public string AuthorityPolicyVersion;
    public string SourceProposalId;
    public string SourceActionId;
    public NativeCoordinate Coordinate;
    public int X => Coordinate?.X ?? 0;
    public int Y => Coordinate?.Y ?? 0;
    public int Z => Coordinate?.Z ?? 0;
}

internal sealed class NativeGuidedBeltRouteCommand
{
    public string CommandId;
    public string CorrelationId;
    public string SchemaVersion;
    public string CommandType;
    public string IssuedAt;
    public string ExpiresAt;
    public string SessionIdentity;
    public string ExpectedStateRevision;
    public string TutorialStepId;
    public string PlacementInitiatorId;
    public string BeltDefinitionId;
    public NativeCoordinate[] RoutePoints;
    public NativeCoordinate[] Anchors;
    public string RouteFingerprint;
    public int CreatorControlRevision;
    public string AuthorityDecisionId;
    public string AuthorityPolicyVersion;
    public string SourceProposalId;
    public string SourceActionId;
}

internal sealed class NativeTutorialInfoCommand
{
    public string CommandId;
    public string CorrelationId;
    public string SchemaVersion;
    public string CommandType;
    public string IssuedAt;
    public string ExpiresAt;
    public string SessionIdentity;
    public string ExpectedStateRevision;
    public string DialogType;
    public string DialogIdentity;
    public string TitleTextKey;
    public int CreatorControlRevision;
    public string AuthorityDecisionId;
    public string AuthorityPolicyVersion;
    public string SourceProposalId;
    public string SourceActionId;
}

internal sealed class CreatorControlRecord { }
