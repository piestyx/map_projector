using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

internal static class StrictCommandEnvelope
{
    private static readonly HashSet<string> Root = new HashSet<string>(StringComparer.Ordinal)
    {
        "command_id", "correlation_id", "schema_version", "command_type", "issued_at", "expires_at",
        "session_identity", "expected_state_revision", "coordinate", "orientation", "placement_initiator_id",
        "authority_decision_id", "authority_policy_version", "source_proposal_id", "source_action_id"
    };
    private static readonly HashSet<string> DeleteRoot = new HashSet<string>(StringComparer.Ordinal)
    {
        "command_id", "correlation_id", "schema_version", "command_type", "issued_at", "expires_at",
        "session_identity", "expected_state_revision", "coordinate", "expected_definition_id",
        "expected_orientation", "creator_control_revision", "authority_decision_id",
        "authority_policy_version", "source_proposal_id", "source_action_id"
    };
    private static readonly HashSet<string> GuidedBeltRoot = new HashSet<string>(StringComparer.Ordinal)
    {
        "command_id", "correlation_id", "schema_version", "command_type", "issued_at", "expires_at",
        "session_identity", "expected_state_revision", "tutorial_step_id", "placement_initiator_id",
        "belt_definition_id", "route_points", "anchors", "route_fingerprint",
        "creator_control_revision", "authority_decision_id", "authority_policy_version",
        "source_proposal_id", "source_action_id"
    };
    private static readonly HashSet<string> TutorialInfoRoot = new HashSet<string>(StringComparer.Ordinal)
    {
        "command_id", "correlation_id", "schema_version", "command_type", "issued_at", "expires_at",
        "session_identity", "expected_state_revision", "dialog_type", "dialog_identity",
        "title_text_key", "creator_control_revision", "authority_decision_id",
        "authority_policy_version", "source_proposal_id", "source_action_id"
    };
    private static readonly HashSet<string> DeleteNullable = new HashSet<string>(StringComparer.Ordinal)
    {
        "expected_orientation"
    };
    private static readonly HashSet<string> CreatorControlRoot = new HashSet<string>(StringComparer.Ordinal)
    {
        "record_id", "schema_version", "state", "revision", "issued_at", "expires_at", "reason", "source_id"
    };
    private static readonly HashSet<string> CreatorControlNullable = new HashSet<string>(StringComparer.Ordinal)
    {
        "expires_at"
    };

    public static void Validate(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("empty command");
        Parser parser = new Parser(json);
        parser.Object(Root, false);
        parser.SkipWhitespace();
        if (!parser.End) throw new FormatException("trailing command data");
    }

    public static void ValidateCreatorControl(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("empty creator control");
        Parser parser = new Parser(json);
        parser.Object(CreatorControlRoot, false, CreatorControlNullable);
        parser.SkipWhitespace();
        if (!parser.End) throw new FormatException("trailing creator-control data");
    }

    public static void ValidateDelete(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("empty command");
        Parser parser = new Parser(json);
        parser.Object(DeleteRoot, false, DeleteNullable);
        parser.SkipWhitespace();
        if (!parser.End) throw new FormatException("trailing command data");
    }

    public static void ValidateGuidedBelt(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("empty command");
        Parser parser = new Parser(json);
        parser.Object(GuidedBeltRoot, false);
        parser.SkipWhitespace();
        if (!parser.End) throw new FormatException("trailing command data");
    }

    public static void ValidateTutorialInfo(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new FormatException("empty command");
        Parser parser = new Parser(json);
        parser.Object(TutorialInfoRoot, false);
        parser.SkipWhitespace();
        if (!parser.End) throw new FormatException("trailing command data");
    }

    public static void ValidateValues(NativePlacementCommand command)
    {
        string[] values = { command.CommandId, command.CorrelationId, command.SchemaVersion, command.CommandType,
            command.IssuedAt, command.ExpiresAt, command.SessionIdentity, command.ExpectedStateRevision,
            command.Orientation, command.AuthorityDecisionId, command.AuthorityPolicyVersion,
            command.SourceProposalId, command.SourceActionId };
        for (int i = 0; i < values.Length; i++) if (string.IsNullOrWhiteSpace(values[i])) throw new FormatException("null or blank command field");
        if (command.Coordinate == null) throw new FormatException("coordinate is required");
        bool versionOne = command.SchemaVersion == "orielle.shapez2.command.1" &&
                          command.CommandType == "place_mini_miner_v1";
        bool versionTwo = command.SchemaVersion == "orielle.shapez2.command.2" &&
                          command.CommandType == "place_mini_miner_v2";
        bool halfDestroyer = command.SchemaVersion == "orielle.shapez2.half_destroyer_command.1" &&
                            command.CommandType == "place_half_destroyer_v1";
        bool rotator = command.SchemaVersion == "orielle.shapez2.rotator_command.1" &&
                       command.CommandType == "place_rotator_v1";
        bool squareExtractor =
            command.SchemaVersion == "orielle.shapez2.square_extractor_command.1" &&
            command.CommandType == "place_square_extractor_v1";
        bool supportedOrientation = command.Orientation == "NoRotate" ||
                                    command.Orientation == "RotateCW" ||
                                    command.Orientation == "Rotate180" ||
                                    command.Orientation == "RotateCCW";
        if ((!versionOne && !versionTwo && !halfDestroyer && !rotator && !squareExtractor) ||
            !supportedOrientation ||
            (versionOne && command.Orientation != "NoRotate") ||
            (halfDestroyer && command.PlacementInitiatorId != "HalfDestroyerPlacementInitiator") ||
            (rotator && command.PlacementInitiatorId != "RotatorCwPlacementInitiator") ||
            (!halfDestroyer && !rotator &&
             command.PlacementInitiatorId != "ExtractorPlacementInitiator"))
            throw new FormatException("unsupported command version or shape");
        if (!DateTime.TryParseExact(command.IssuedAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)
            || !DateTime.TryParseExact(command.ExpiresAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            throw new FormatException("timestamps are not canonical UTC values");
        string commandId = CanonicalId("cmd", command);
        string correlationId = CanonicalId("cor", command);
        if (!string.Equals(command.CommandId, commandId, StringComparison.Ordinal) || !string.Equals(command.CorrelationId, correlationId, StringComparison.Ordinal))
            throw new FormatException("command or correlation ID does not match canonical content");
    }

    public static void ValidateValues(NativeDeletionCommand command)
    {
        string[] values = { command.CommandId, command.CorrelationId, command.SchemaVersion,
            command.CommandType, command.IssuedAt, command.ExpiresAt, command.SessionIdentity,
            command.ExpectedStateRevision, command.ExpectedDefinitionId, command.AuthorityDecisionId,
            command.AuthorityPolicyVersion, command.SourceProposalId, command.SourceActionId };
        for (int i = 0; i < values.Length; i++) if (string.IsNullOrWhiteSpace(values[i])) throw new FormatException("null or blank command field");
        if (command.Coordinate == null || command.CreatorControlRevision < 1)
            throw new FormatException("coordinate and positive creator control revision are required");
        if (command.SchemaVersion != "orielle.shapez2.delete_command.1" || command.CommandType != "delete_mini_miner_v1" ||
            (command.ExpectedDefinitionId != "ExtractorDefaultVariant" && command.ExpectedDefinitionId != "ExtractorDefaultInternalVariant"))
            throw new FormatException("unsupported command version or shape");
        if (!DateTime.TryParseExact(command.IssuedAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)
            || !DateTime.TryParseExact(command.ExpiresAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            throw new FormatException("timestamps are not canonical UTC values");
        string commandId = CanonicalId("cmd", command);
        string correlationId = CanonicalId("cor", command);
        if (!string.Equals(command.CommandId, commandId, StringComparison.Ordinal) || !string.Equals(command.CorrelationId, correlationId, StringComparison.Ordinal))
            throw new FormatException("command or correlation ID does not match canonical content");
    }

    public static void ValidateValues(NativeGuidedBeltRouteCommand command)
    {
        string[] values = { command.CommandId, command.CorrelationId, command.SchemaVersion,
            command.CommandType, command.IssuedAt, command.ExpiresAt, command.SessionIdentity,
            command.ExpectedStateRevision, command.TutorialStepId, command.PlacementInitiatorId,
            command.BeltDefinitionId, command.RouteFingerprint, command.AuthorityDecisionId,
            command.AuthorityPolicyVersion, command.SourceProposalId, command.SourceActionId };
        for (int i = 0; i < values.Length; i++)
            if (string.IsNullOrWhiteSpace(values[i])) throw new FormatException("null or blank command field");
        bool guided = command.SchemaVersion == "orielle.shapez2.guided_belt_route_command.1" &&
                      command.CommandType == "place_guided_belt_route_v1";
        bool squareDelivery =
            command.SchemaVersion == "orielle.shapez2.square_delivery_belt_route_command.1" &&
            command.CommandType == "place_square_delivery_route_v1";
        if ((!guided && !squareDelivery) ||
            (command.TutorialStepId != "tutorial.TSExtractorBelts_3_ConnectExtractors" &&
             command.TutorialStepId != "tutorial.TSHalfDestroyers_2_ConnectHalfDestroyersToExtractors" &&
             command.TutorialStepId != "tutorial.TSFirstMilestoneDelivery_1_CompleteMilestoneDelivery" &&
             command.TutorialStepId != "MS1_ClassicOnboarding") ||
            command.PlacementInitiatorId != "ConveyorPathPlacementInitiator" ||
            command.BeltDefinitionId != "BeltDefaultVariant" || command.CreatorControlRevision < 1)
            throw new FormatException("unsupported guided belt command version or shape");
        ValidateRoute(command.RoutePoints, command.Anchors);
        if (!DateTime.TryParseExact(command.IssuedAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)
            || !DateTime.TryParseExact(command.ExpiresAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            throw new FormatException("timestamps are not canonical UTC values");
        string routeFingerprint = GuidedRouteFingerprint(command);
        if (!string.Equals(command.RouteFingerprint, routeFingerprint, StringComparison.Ordinal))
            throw new FormatException("route fingerprint does not match canonical route");
        if (!string.Equals(command.CommandId, CanonicalId("cmd", command), StringComparison.Ordinal) ||
            !string.Equals(command.CorrelationId, CanonicalId("cor", command), StringComparison.Ordinal))
            throw new FormatException("command or correlation ID does not match canonical content");
    }

    public static void ValidateValues(NativeTutorialInfoCommand command)
    {
        string[] values = { command.CommandId, command.CorrelationId, command.SchemaVersion,
            command.CommandType, command.IssuedAt, command.ExpiresAt, command.SessionIdentity,
            command.ExpectedStateRevision, command.DialogType, command.DialogIdentity,
            command.TitleTextKey, command.AuthorityDecisionId, command.AuthorityPolicyVersion,
            command.SourceProposalId, command.SourceActionId };
        for (int i = 0; i < values.Length; i++)
            if (string.IsNullOrWhiteSpace(values[i])) throw new FormatException("null or blank command field");
        bool supportedDialog = command.DialogType == "HUDDialogSimpleInfo" &&
            ((command.DialogIdentity == "splitting_belts" &&
              command.TitleTextKey == "tutorial.TPSplittersPopup.title") ||
             (command.DialogIdentity == "combining_machines" &&
              command.TitleTextKey == "tutorial.TPHalfDestroyersPopup.title") ||
             (command.DialogIdentity == "merging_belts" &&
              command.TitleTextKey == "tutorial.TPFirstMilestoneDelivery_MergersPopup.title"));
        if (command.SchemaVersion != "orielle.shapez2.dialog_acknowledgement_command.1" ||
            command.CommandType != "acknowledge_tutorial_info_v1" ||
            command.CreatorControlRevision < 1 || !supportedDialog)
            throw new FormatException("unsupported tutorial info command version or shape");
        if (!DateTime.TryParseExact(command.IssuedAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _) ||
            !DateTime.TryParseExact(command.ExpiresAt, "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _))
            throw new FormatException("timestamps are not canonical UTC values");
        if (!string.Equals(command.CommandId, CanonicalId("cmd", command), StringComparison.Ordinal) ||
            !string.Equals(command.CorrelationId, CanonicalId("cor", command), StringComparison.Ordinal))
            throw new FormatException("command or correlation ID does not match canonical content");
    }

    private static string CanonicalId(string prefix, NativePlacementCommand command)
    {
        string canonical = "{\"authority_decision_id\":" + Quote(command.AuthorityDecisionId) +
            ",\"authority_policy_version\":" + Quote(command.AuthorityPolicyVersion) +
            ",\"command_type\":" + Quote(command.CommandType) +
            ",\"coordinate\":{\"x\":" + command.X.ToString(CultureInfo.InvariantCulture) +
            ",\"y\":" + command.Y.ToString(CultureInfo.InvariantCulture) +
            ",\"z\":" + command.Z.ToString(CultureInfo.InvariantCulture) + "}" +
            ",\"expected_state_revision\":" + Quote(command.ExpectedStateRevision) +
            ",\"expires_at\":" + Quote(command.ExpiresAt) +
            ",\"issued_at\":" + Quote(command.IssuedAt) +
            ",\"orientation\":" + Quote(command.Orientation) +
            ",\"placement_initiator_id\":" + Quote(command.PlacementInitiatorId) + ",\"schema_version\":" + Quote(command.SchemaVersion) +
            ",\"session_identity\":" + Quote(command.SessionIdentity) +
            ",\"source_action_id\":" + Quote(command.SourceActionId) +
            ",\"source_proposal_id\":" + Quote(command.SourceProposalId) + "}";
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        StringBuilder hex = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++) hex.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        return prefix + "-" + hex;
    }

    private static string CanonicalId(string prefix, NativeDeletionCommand command)
    {
        string canonical = "{\"authority_decision_id\":" + Quote(command.AuthorityDecisionId) +
            ",\"authority_policy_version\":" + Quote(command.AuthorityPolicyVersion) +
            ",\"command_type\":\"delete_mini_miner_v1\"" +
            ",\"coordinate\":{\"x\":" + command.X.ToString(CultureInfo.InvariantCulture) +
            ",\"y\":" + command.Y.ToString(CultureInfo.InvariantCulture) +
            ",\"z\":" + command.Z.ToString(CultureInfo.InvariantCulture) + "}" +
            ",\"creator_control_revision\":" + command.CreatorControlRevision.ToString(CultureInfo.InvariantCulture) +
            ",\"expected_definition_id\":" + Quote(command.ExpectedDefinitionId) +
            ",\"expected_orientation\":" + (command.ExpectedOrientation == null ? "null" : Quote(command.ExpectedOrientation)) +
            ",\"expected_state_revision\":" + Quote(command.ExpectedStateRevision) +
            ",\"expires_at\":" + Quote(command.ExpiresAt) +
            ",\"issued_at\":" + Quote(command.IssuedAt) +
            ",\"schema_version\":\"orielle.shapez2.delete_command.1\"" +
            ",\"session_identity\":" + Quote(command.SessionIdentity) +
            ",\"source_action_id\":" + Quote(command.SourceActionId) +
            ",\"source_proposal_id\":" + Quote(command.SourceProposalId) + "}";
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        StringBuilder hex = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++) hex.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        return prefix + "-" + hex;
    }

    private static string CanonicalId(string prefix, NativeGuidedBeltRouteCommand command)
    {
        string canonical = "{\"anchors\":" + Coordinates(command.Anchors) +
            ",\"authority_decision_id\":" + Quote(command.AuthorityDecisionId) +
            ",\"authority_policy_version\":" + Quote(command.AuthorityPolicyVersion) +
            ",\"belt_definition_id\":\"BeltDefaultVariant\"" +
            ",\"command_type\":" + Quote(command.CommandType) +
            ",\"creator_control_revision\":" + command.CreatorControlRevision.ToString(CultureInfo.InvariantCulture) +
            ",\"expected_state_revision\":" + Quote(command.ExpectedStateRevision) +
            ",\"expires_at\":" + Quote(command.ExpiresAt) +
            ",\"issued_at\":" + Quote(command.IssuedAt) +
            ",\"placement_initiator_id\":\"ConveyorPathPlacementInitiator\"" +
            ",\"route_fingerprint\":" + Quote(command.RouteFingerprint) +
            ",\"route_points\":" + Coordinates(command.RoutePoints) +
            ",\"schema_version\":" + Quote(command.SchemaVersion) +
            ",\"session_identity\":" + Quote(command.SessionIdentity) +
            ",\"source_action_id\":" + Quote(command.SourceActionId) +
            ",\"source_proposal_id\":" + Quote(command.SourceProposalId) +
            ",\"tutorial_step_id\":" + Quote(command.TutorialStepId) + "}";
        return Digest(prefix, canonical);
    }

    private static string CanonicalId(string prefix, NativeTutorialInfoCommand command)
    {
        string canonical = "{\"authority_decision_id\":" + Quote(command.AuthorityDecisionId) +
            ",\"authority_policy_version\":" + Quote(command.AuthorityPolicyVersion) +
            ",\"command_type\":\"acknowledge_tutorial_info_v1\"" +
            ",\"creator_control_revision\":" + command.CreatorControlRevision.ToString(CultureInfo.InvariantCulture) +
            ",\"dialog_identity\":" + Quote(command.DialogIdentity) +
            ",\"dialog_type\":\"HUDDialogSimpleInfo\"" +
            ",\"expected_state_revision\":" + Quote(command.ExpectedStateRevision) +
            ",\"expires_at\":" + Quote(command.ExpiresAt) +
            ",\"issued_at\":" + Quote(command.IssuedAt) +
            ",\"schema_version\":\"orielle.shapez2.dialog_acknowledgement_command.1\"" +
            ",\"session_identity\":" + Quote(command.SessionIdentity) +
            ",\"source_action_id\":" + Quote(command.SourceActionId) +
            ",\"source_proposal_id\":" + Quote(command.SourceProposalId) +
            ",\"title_text_key\":" + Quote(command.TitleTextKey) + "}";
        return Digest(prefix, canonical);
    }

    private static string GuidedRouteFingerprint(NativeGuidedBeltRouteCommand command)
    {
        string canonical = "{\"anchors\":" + Coordinates(command.Anchors) +
            ",\"belt_definition_id\":\"BeltDefaultVariant\"" +
            ",\"placement_initiator_id\":\"ConveyorPathPlacementInitiator\"" +
            ",\"route_points\":" + Coordinates(command.RoutePoints) +
            ",\"tutorial_step_id\":" + Quote(command.TutorialStepId) + "}";
        return Digest(null, canonical);
    }

    private static string Coordinates(NativeCoordinate[] coordinates)
    {
        StringBuilder result = new StringBuilder("[");
        for (int i = 0; i < coordinates.Length; i++)
        {
            if (i > 0) result.Append(',');
            NativeCoordinate coordinate = coordinates[i];
            result.Append("{\"x\":").Append(coordinate.X.ToString(CultureInfo.InvariantCulture))
                .Append(",\"y\":").Append(coordinate.Y.ToString(CultureInfo.InvariantCulture))
                .Append(",\"z\":").Append(coordinate.Z.ToString(CultureInfo.InvariantCulture)).Append('}');
        }
        return result.Append(']').ToString();
    }

    private static string Digest(string prefix, string canonical)
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        StringBuilder hex = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++)
            hex.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        return prefix == null ? hex.ToString() : prefix + "-" + hex;
    }

    private static void ValidateRoute(NativeCoordinate[] points, NativeCoordinate[] anchors)
    {
        if (points == null || anchors == null || points.Length < 2 || points.Length > 128)
            throw new FormatException("route points or anchors are missing or out of bounds");
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, int> indexes = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < points.Length; i++)
        {
            NativeCoordinate point = points[i] ?? throw new FormatException("route coordinate is null");
            string key = CoordinateKey(point);
            if (!seen.Add(key)) throw new FormatException("route points must not repeat");
            indexes.Add(key, i);
            if (i > 0)
            {
                NativeCoordinate previous = points[i - 1];
                int dx = point.X - previous.X;
                int dy = point.Y - previous.Y;
                int dz = point.Z - previous.Z;
                if (dz != 0 || (dx == 0 && dy == 0) || (dx != 0 && dy != 0))
                    throw new FormatException("route control points must form ordered axial segments");
            }
        }
        if (anchors.Length != points.Length - 2)
            throw new FormatException("anchors must identify every interior route control point");
        int previousIndex = -1;
        HashSet<string> seenAnchors = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < anchors.Length; i++)
        {
            NativeCoordinate anchor = anchors[i] ?? throw new FormatException("route anchor is null");
            string key = CoordinateKey(anchor);
            if (!seenAnchors.Add(key) || !indexes.TryGetValue(key, out int index) ||
                index <= previousIndex || index != i + 1)
                throw new FormatException("anchors must be ordered interior route points");
            previousIndex = index;
        }
    }

    private static string CoordinateKey(NativeCoordinate coordinate)
    {
        return coordinate.X.ToString(CultureInfo.InvariantCulture) + ":" +
               coordinate.Y.ToString(CultureInfo.InvariantCulture) + ":" +
               coordinate.Z.ToString(CultureInfo.InvariantCulture);
    }

    private static string Quote(string value)
    {
        StringBuilder result = new StringBuilder("\"");
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '\\' || c == '"') result.Append('\\');
            result.Append(c);
        }
        return result.Append('"').ToString();
    }

    private sealed class Parser
    {
        private readonly string Text;
        private int Index;
        public bool End { get { return Index >= Text.Length; } }
        public Parser(string text) { Text = text; }
        public void SkipWhitespace() { while (!End && char.IsWhiteSpace(Text[Index])) Index++; }
        public void Object(HashSet<string> allowed, bool nested, HashSet<string> nullable = null)
        {
            SkipWhitespace(); Expect('{'); HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal); SkipWhitespace();
            if (!End && Text[Index] == '}') { Index++; throw new FormatException("missing command fields"); }
            while (true)
            {
                string name = String(); if (!allowed.Contains(name) || !seen.Add(name)) throw new FormatException("unknown or duplicate command field: " + name);
                SkipWhitespace(); Expect(':');
                if (name == "coordinate") Object(new HashSet<string>(new[] { "x", "y", "z" }, StringComparer.Ordinal), true);
                else if (name == "route_points" || name == "anchors") CoordinateArray();
                else Value(nullable != null && nullable.Contains(name));
                SkipWhitespace(); if (!End && Text[Index] == ',') { Index++; continue; }
                Expect('}');
                if (seen.Count != allowed.Count) throw new FormatException("missing command fields");
                return;
            }
        }
        private void CoordinateArray()
        {
            SkipWhitespace(); Expect('['); SkipWhitespace();
            if (!End && Text[Index] == ']') { Index++; return; }
            while (true)
            {
                Object(new HashSet<string>(new[] { "x", "y", "z" }, StringComparer.Ordinal), true);
                SkipWhitespace();
                if (!End && Text[Index] == ',') { Index++; continue; }
                Expect(']'); return;
            }
        }
        private void Value(bool allowNull = false)
        {
            SkipWhitespace(); if (End) throw new FormatException("missing value");
            if (Text[Index] == '"') { String(); return; }
            if (Text[Index] == '{') { throw new FormatException("unexpected nested object"); }
            if (Text[Index] == '[') throw new FormatException("unexpected array");
            int start = Index; while (!End && Text[Index] != ',' && Text[Index] != '}') Index++;
            string token = Text.Substring(start, Index - start).Trim(); if (token.Length == 0 || (token == "null" && !allowNull) || token == "true" || token == "false") throw new FormatException("invalid scalar value");
        }
        private string String()
        {
            SkipWhitespace(); Expect('"'); StringBuilder result = new StringBuilder();
            while (!End) { char c = Text[Index++]; if (c == '"') return result.ToString(); if (c == '\\') { if (End) throw new FormatException("bad escape"); char escaped = Text[Index++]; if (escaped != '"' && escaped != '\\' && escaped != '/' && escaped != 'b' && escaped != 'f' && escaped != 'n' && escaped != 'r' && escaped != 't') throw new FormatException("unsupported escape"); result.Append(escaped); } else result.Append(c); }
            throw new FormatException("unterminated string");
        }
        private void Expect(char expected) { SkipWhitespace(); if (End || Text[Index++] != expected) throw new FormatException("malformed command JSON"); }
    }
}
