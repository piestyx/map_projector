using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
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
        return Utf8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    public static string AssignRevision(GameSnapshot snapshot)
    {
        string priorRevision = snapshot.Revision;
        string priorTime = snapshot.ExportedAt;
        int priorTick = snapshot.ExportTick;
        double? priorSimulation = snapshot.SimulationSeconds;
        using SHA256 sha = SHA256.Create();
        using MemoryStream facts = new MemoryStream();
        try
        {
            snapshot.SimulationSeconds = null;
            snapshot.Revision = string.Empty;
            snapshot.ExportedAt = string.Empty;
            snapshot.ExportTick = 0;
            Serializer(typeof(GameSnapshot)).WriteObject(facts, snapshot);
        }
        finally
        {
            snapshot.SimulationSeconds = priorSimulation;
            snapshot.Revision = priorRevision;
            snapshot.ExportedAt = priorTime;
            snapshot.ExportTick = priorTick;
        }
        byte[] digest = sha.ComputeHash(facts.GetBuffer(), 0, (int)facts.Length);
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

    public static T ReadObject<T>(byte[] bytes)
    {
        // DataContractJsonSerializer can finish an object at EOF or ignore a
        // second one. Require exactly one complete record before acting on it.
        int depth = 0;
        bool quoted = false, complete = false;
        for (int i = 0; i < bytes.Length; i++)
        {
            char c = (char)bytes[i];
            if (quoted)
            {
                if (c == '\\') i++;
                else if (c == '"') quoted = false;
                continue;
            }
            if (c is ' ' or '\t' or '\r' or '\n') continue;
            if (complete || (depth == 0 && c != '{'))
                throw new SerializationException("Expected a single JSON object.");
            if (c == '"') quoted = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) complete = true;
        }
        if (!complete) throw new SerializationException("Incomplete JSON object.");
        using MemoryStream stream = new MemoryStream(bytes, writable: false);
        return (T)Serializer(typeof(T)).ReadObject(stream);
    }

    public static void WriteAtomically(string path, GameSnapshot snapshot) =>
        AtomicFile.Write(path, stream => Serializer(typeof(GameSnapshot)).WriteObject(stream, snapshot));

    public static void WriteAtomically(string path, string contents) =>
        AtomicFile.Write(path, stream =>
        {
            byte[] bytes = Utf8.GetBytes(contents);
            stream.Write(bytes, 0, bytes.Length);
        });
}
