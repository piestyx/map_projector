using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

internal static class RequestLedger
{
    public static string Digest(byte[] bytes)
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(bytes);
        StringBuilder value = new StringBuilder(digest.Length * 2);
        for (int index = 0; index < digest.Length; index++)
            value.Append(digest[index].ToString("x2", CultureInfo.InvariantCulture));
        return value.ToString();
    }

    public static RequestLedgerEntry Load(string directory, string requestId)
    {
        string path = Path.Combine(directory, requestId + ".json");
        if (!File.Exists(path)) return null;
        var entry = SnapshotJson.ReadObject<RequestLedgerEntry>(File.ReadAllBytes(path));
        if (entry == null || entry.RequestId != requestId ||
            (entry.Result != null && entry.Result.RequestId != requestId) ||
            (entry.State != "claimed" && entry.State != "executing" && entry.State != "terminal"))
            throw new InvalidDataException("Invalid request ledger entry");
        return entry;
    }

    public static void Save(string directory, RequestLedgerEntry entry)
    {
        entry.UpdatedAt = DateTime.UtcNow.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            CultureInfo.InvariantCulture);
        string path = Path.Combine(directory, entry.RequestId + ".json");
        AtomicFile.Write(path, stream =>
            new DataContractJsonSerializer(typeof(RequestLedgerEntry)).WriteObject(stream, entry),
            durable: true, replace: entry.State != "claimed");
    }
}
