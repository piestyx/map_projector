using System;
using System.IO;
using System.Runtime.Serialization;

namespace mapproj;

internal static class CreatorControl
{
    public static bool IsRunning(string legacyBridgeRoot, out string reason)
    {
        reason = null;
        string path = Path.Combine(legacyBridgeRoot, "creator_control", "current.json");
        if (!File.Exists(path))
        {
            reason = "creator_control_missing";
            return false;
        }
        try
        {
            var record = SnapshotJson.ReadObject<CreatorControlRecord>(File.ReadAllBytes(path));
            if (record == null || string.IsNullOrWhiteSpace(record.State) ||
                record.Revision < 1 || record.ExpiresAt != null ||
                record.SchemaVersion != "orielle.shapez2.creator_control.1")
            {
                reason = "creator_control_invalid";
                return false;
            }
            if (record.State != "running")
            {
                reason = "creator_control_" + record.State;
                return false;
            }
            return true;
        }
        catch (Exception)
        {
            reason = "creator_control_invalid";
            return false;
        }
    }
}

[DataContract]
internal sealed class CreatorControlRecord
{
    [DataMember(Name = "state", IsRequired = true)] public string State;
    [DataMember(Name = "revision", IsRequired = true)] public int Revision;
    [DataMember(Name = "schema_version", IsRequired = true)] public string SchemaVersion;
    [DataMember(Name = "expires_at")] public string ExpiresAt;
}

