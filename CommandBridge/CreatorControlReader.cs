using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace mapproj;

[DataContract]
internal sealed class CreatorControlRecord
{
    [DataMember(Name="record_id", IsRequired=true)] public string RecordId;
    [DataMember(Name="schema_version", IsRequired=true)] public string SchemaVersion;
    [DataMember(Name="state", IsRequired=true)] public string State;
    [DataMember(Name="revision", IsRequired=true)] public int Revision;
    [DataMember(Name="issued_at", IsRequired=true)] public string IssuedAt;
    [DataMember(Name="expires_at", IsRequired=false)] public string ExpiresAt;
    [DataMember(Name="reason", IsRequired=true)] public string Reason;
    [DataMember(Name="source_id", IsRequired=true)] public string SourceId;
}

internal static class CreatorControlReader
{
    private const string Schema = "orielle.shapez2.creator_control.1";

    public static bool TryRead(string bridgeRoot, out CreatorControlRecord record, out string reason)
    {
        record = null;
        reason = null;
        string path = Path.Combine(bridgeRoot, "creator_control", "current.json");
        try
        {
            if (!File.Exists(path)) { reason = "creator_control_uninitialised"; return false; }
            string raw = File.ReadAllText(path);
            StrictCommandEnvelope.ValidateCreatorControl(raw);
            using FileStream stream = File.OpenRead(path);
            record = (CreatorControlRecord)new DataContractJsonSerializer(typeof(CreatorControlRecord)).ReadObject(stream);
            if (record == null || record.SchemaVersion != Schema || record.Revision < 1 ||
                string.IsNullOrWhiteSpace(record.RecordId) || string.IsNullOrWhiteSpace(record.Reason) ||
                string.IsNullOrWhiteSpace(record.SourceId))
            { reason = "creator_control_malformed"; record = null; return false; }
            if (record.State != "running" && record.State != "paused" && record.State != "stopped")
            { reason = "creator_control_state_invalid"; record = null; return false; }
            if (!DateTime.TryParse(record.IssuedAt, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out DateTime issued))
            { reason = "creator_control_timestamp_invalid"; record = null; return false; }
            DateTime expires = default(DateTime);
            if (record.ExpiresAt != null && !DateTime.TryParse(record.ExpiresAt, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out expires))
            { reason = "creator_control_expiry_invalid"; record = null; return false; }
            if (record.State == "stopped" && record.ExpiresAt != null)
            { reason = "creator_control_stopped_expiry_invalid"; record = null; return false; }
            if (record.State == "paused" && record.ExpiresAt != null && DateTime.UtcNow >= expires)
            { record.State = "running"; }
            return true;
        }
        catch (Exception ex) when (ex is IOException || ex is SerializationException || ex is InvalidDataException || ex is FormatException)
        {
            reason = "creator_control_malformed";
            record = null;
            return false;
        }
    }
}
