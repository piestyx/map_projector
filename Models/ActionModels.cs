using System.Collections.Generic;
using System.Runtime.Serialization;

namespace mapproj;

[DataContract]
internal sealed class ActionRequest
{
    [DataMember(Name = "schema_version", Order = 1, IsRequired = true)] public string SchemaVersion;
    [DataMember(Name = "request_id", Order = 2, IsRequired = true)] public string RequestId;
    [DataMember(Name = "action", Order = 3, IsRequired = true)] public string Action;
    [DataMember(Name = "source_revision", Order = 4, IsRequired = true)] public string SourceRevision;
    [DataMember(Name = "expires_at", Order = 5, IsRequired = true)] public string ExpiresAt;
    [DataMember(Name = "parameters", Order = 6, IsRequired = true)] public ActionParameters Parameters;
    [DataMember(Name = "game_instance_id", Order = 7)] public string GameInstanceId;
    [DataMember(Name = "episode_id", Order = 8)] public string EpisodeId;
    [DataMember(Name = "save_id", Order = 9)] public string SaveId;
    [DataMember(Name = "training_config_id", Order = 10)] public string TrainingConfigId;
}

[DataContract]
internal sealed class ActionParameters
{
    [DataMember(Name = "coordinate", Order = 1, EmitDefaultValue = false)] public Coordinate Coordinate;
    [DataMember(Name = "orientation", Order = 2, EmitDefaultValue = false)] public string Orientation;
    [DataMember(Name = "route", Order = 3, EmitDefaultValue = false)] public List<Coordinate> Route;
    [DataMember(Name = "start_direction", Order = 4, EmitDefaultValue = false)] public string StartDirection;
    [DataMember(Name = "end_direction", Order = 5, EmitDefaultValue = false)] public string EndDirection;
    [DataMember(Name = "expected_definition", Order = 6, EmitDefaultValue = false)] public string ExpectedDefinition;
    [DataMember(Name = "floor_transitions", Order = 7, EmitDefaultValue = false)] public List<FloorTransitionAction> FloorTransitions;
    [DataMember(Name = "route_controls", Order = 8, EmitDefaultValue = false)] public List<RouteControlAction> RouteControls;
}

[DataContract]
internal sealed class RouteControlAction
{
    [DataMember(Name = "coordinate", Order = 1, IsRequired = true)] public Coordinate Coordinate;
    [DataMember(Name = "kind", Order = 2, IsRequired = true)] public string Kind;
    [DataMember(Name = "direction", Order = 3, IsRequired = true)] public string Direction;
}

[DataContract]
internal sealed class FloorTransitionAction
{
    [DataMember(Name = "start", Order = 1, IsRequired = true)] public Coordinate Start;
    [DataMember(Name = "end", Order = 2, IsRequired = true)] public Coordinate End;
    [DataMember(Name = "direction", Order = 3, IsRequired = true)] public string Direction;
}

[DataContract]
internal sealed class ActionResult
{
    [DataMember(Name = "request_id", Order = 1)] public string RequestId;
    [DataMember(Name = "action", Order = 2)] public string Action;
    [DataMember(Name = "disposition", Order = 3)] public string Disposition;
    [DataMember(Name = "reason", Order = 4)] public string Reason;
    [DataMember(Name = "affected_entity_count", Order = 5)] public int AffectedEntityCount;
    [DataMember(Name = "affected_coordinates", Order = 6)] public List<Coordinate> AffectedCoordinates = new List<Coordinate>();
    [DataMember(Name = "game_instance_id", Order = 7)] public string GameInstanceId;
    [DataMember(Name = "episode_id", Order = 8)] public string EpisodeId;
}

[DataContract]
internal sealed class RequestLedgerEntry
{
    [DataMember(Name = "request_id", Order = 1)] public string RequestId;
    [DataMember(Name = "request_digest", Order = 2)] public string RequestDigest;
    [DataMember(Name = "action", Order = 3)] public string Action;
    [DataMember(Name = "state", Order = 4)] public string State;
    [DataMember(Name = "disposition", Order = 5, EmitDefaultValue = false)] public string Disposition;
    [DataMember(Name = "reason", Order = 6, EmitDefaultValue = false)] public string Reason;
    [DataMember(Name = "updated_at", Order = 7)] public string UpdatedAt;
    // Older ledgers only stored disposition and reason. Keep the full outcome for recovery.
    [DataMember(Name = "result", Order = 8, EmitDefaultValue = false)] public ActionResult Result;
}

internal sealed class RuntimeState
{
    public bool GameAvailable;
    public string GameInstanceId;
}
