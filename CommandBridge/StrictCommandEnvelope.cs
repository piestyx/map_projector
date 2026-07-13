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
        bool supportedOrientation = command.Orientation == "NoRotate" ||
                                    command.Orientation == "RotateCW" ||
                                    command.Orientation == "Rotate180" ||
                                    command.Orientation == "RotateCCW";
        if ((!versionOne && !versionTwo) || !supportedOrientation ||
            (versionOne && command.Orientation != "NoRotate") ||
            command.PlacementInitiatorId != "ExtractorPlacementInitiator")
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
            ",\"placement_initiator_id\":\"ExtractorPlacementInitiator\",\"schema_version\":" + Quote(command.SchemaVersion) +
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
                if (name == "coordinate") Object(new HashSet<string>(new[] { "x", "y", "z" }, StringComparer.Ordinal), true); else Value(nullable != null && nullable.Contains(name));
                SkipWhitespace(); if (!End && Text[Index] == ',') { Index++; continue; }
                Expect('}');
                if (seen.Count != allowed.Count) throw new FormatException("missing command fields");
                return;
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
