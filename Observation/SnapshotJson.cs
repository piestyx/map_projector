using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

internal static class SnapshotJson
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

    public static string Serialise(GameSnapshot snapshot)
    {
        using MemoryStream stream = new MemoryStream();
        Serializer(typeof(GameSnapshot)).WriteObject(stream, snapshot);
        return Utf8.GetString(stream.ToArray());
    }

    public static string AssignRevision(GameSnapshot snapshot)
    {
        string priorRevision = snapshot.Revision;
        string priorTime = snapshot.ExportedAt;
        int priorTick = snapshot.ExportTick;
        snapshot.Revision = string.Empty;
        snapshot.ExportedAt = string.Empty;
        snapshot.ExportTick = 0;
        string facts = Serialise(snapshot);
        snapshot.Revision = priorRevision;
        snapshot.ExportedAt = priorTime;
        snapshot.ExportTick = priorTick;
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(Utf8.GetBytes(facts));
        StringBuilder value = new StringBuilder("shapez2:", 72);
        for (int index = 0; index < digest.Length; index++)
            value.Append(digest[index].ToString("x2", CultureInfo.InvariantCulture));
        snapshot.Revision = value.ToString();
        return snapshot.Revision;
    }

    public static DataContractJsonSerializer Serializer(Type type) =>
        new DataContractJsonSerializer(
            type,
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });

    public static void WriteAtomically(string path, string contents)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, contents, Utf8);
        if (File.Exists(path)) File.Delete(path);
        File.Move(temporary, path);
    }
}

