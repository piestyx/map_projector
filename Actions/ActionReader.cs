using System;
using System.Runtime.Serialization;

namespace mapproj;

internal static class ActionReader
{
    public static bool TryRead(byte[] bytes, string fileId, out ActionRequest request)
    {
        request = null;
        try
        {
            var envelope = SnapshotJson.ReadObject<ActionRequest>(bytes);
            if (envelope == null || envelope.RequestId != fileId) return false;
            // Keep matching identity fields in the result even when parameters are invalid.
            request = envelope;
            ActionRequestValidator.Validate(request);
            return true;
        }
        catch (SerializationException) { return false; }
        catch (FormatException) { return false; }
    }
}
