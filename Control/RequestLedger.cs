using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

internal static class RequestLedger
{
    public static string DigestFile(string path)
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(File.ReadAllBytes(path));
        StringBuilder value = new StringBuilder(digest.Length * 2);
        for (int index = 0; index < digest.Length; index++)
            value.Append(digest[index].ToString("x2", CultureInfo.InvariantCulture));
        return value.ToString();
    }

    public static RequestLedgerEntry Load(string directory, string requestId)
    {
        string path = Path.Combine(directory, requestId + ".json");
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return (RequestLedgerEntry)new DataContractJsonSerializer(
            typeof(RequestLedgerEntry)).ReadObject(stream);
    }

    public static void Save(string directory, RequestLedgerEntry entry)
    {
        Directory.CreateDirectory(directory);
        entry.UpdatedAt = DateTime.UtcNow.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
            CultureInfo.InvariantCulture);
        string path = Path.Combine(directory, entry.RequestId + ".json");
        string temporary = path + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            new DataContractJsonSerializer(typeof(RequestLedgerEntry)).WriteObject(stream, entry);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Delete(path);
        File.Move(temporary, path);
    }
}

