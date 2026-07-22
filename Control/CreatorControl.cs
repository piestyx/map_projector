using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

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
            using FileStream stream = File.OpenRead(path);
            CreatorControlRecord record = (CreatorControlRecord)new DataContractJsonSerializer(
                typeof(CreatorControlRecord)).ReadObject(stream);
            if (record == null || string.IsNullOrWhiteSpace(record.State))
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
}

