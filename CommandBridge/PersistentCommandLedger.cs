using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

[DataContract]
internal sealed class CommandLedgerEntry
{
    [DataMember(Name="schema_version")] public string SchemaVersion = "shapez2.command_ledger.v1";
    [DataMember(Name="command_id")] public string CommandId;
    [DataMember(Name="correlation_id")] public string CorrelationId;
    [DataMember(Name="session_identity")] public string SessionIdentity;
    [DataMember(Name="game_instance_id")] public string GameInstanceId;
    [DataMember(Name="command_digest")] public string CommandDigest;
    [DataMember(Name="command_type")] public string CommandType;
    [DataMember(Name="orientation")] public string Orientation;
    [DataMember(Name="coordinate_x")] public int CoordinateX;
    [DataMember(Name="coordinate_y")] public int CoordinateY;
    [DataMember(Name="coordinate_z")] public int CoordinateZ;
    [DataMember(Name="state")] public string State;
    [DataMember(Name="accepted_disposition")] public string AcceptedDisposition;
    [DataMember(Name="terminal_disposition")] public string TerminalDisposition;
    [DataMember(Name="terminal_reason")] public string TerminalReason;
    [DataMember(Name="created_at_utc")] public string CreatedAtUtc;
    [DataMember(Name="updated_at_utc")] public string UpdatedAtUtc;
    [DataMember(Name="execution_attempted")] public bool ExecutionAttempted;
    [DataMember(Name="observation_revision")] public string ObservationRevision;
    [DataMember(Name="accepted_revision")] public string AcceptedRevision;
}

internal static class PersistentCommandLedger
{
    public static string DigestFile(string path)
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(File.ReadAllBytes(path));
        StringBuilder hex = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++) hex.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        return hex.ToString();
    }

    public static CommandLedgerEntry Load(string ledgerDirectory, string commandId)
    {
        string path = Path.Combine(ledgerDirectory, commandId + ".json");
        if (!File.Exists(path)) return null;
        using FileStream stream = File.OpenRead(path);
        return (CommandLedgerEntry)new DataContractJsonSerializer(typeof(CommandLedgerEntry)).ReadObject(stream);
    }

    public static void Save(string ledgerDirectory, CommandLedgerEntry entry)
    {
        Directory.CreateDirectory(ledgerDirectory);
        entry.UpdatedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        if (entry.CreatedAtUtc == null) entry.CreatedAtUtc = entry.UpdatedAtUtc;
        string destination = Path.Combine(ledgerDirectory, entry.CommandId + ".json");
        string temporary = destination + ".tmp";
        using (FileStream stream = File.Create(temporary))
        {
            new DataContractJsonSerializer(typeof(CommandLedgerEntry)).WriteObject(stream, entry);
            stream.Flush(true);
        }
        if (File.Exists(destination)) File.Replace(temporary, destination, null); else File.Move(temporary, destination);
    }

    public static CommandLedgerEntry LoadLatest(string ledgerDirectory)
    {
        if (string.IsNullOrWhiteSpace(ledgerDirectory) || !Directory.Exists(ledgerDirectory))
        {
            return null;
        }

        CommandLedgerEntry latest = null;
        foreach (string path in Directory.GetFiles(ledgerDirectory, "*.json"))
        {
            CommandLedgerEntry candidate;
            try
            {
                candidate = Load(ledgerDirectory, Path.GetFileNameWithoutExtension(path));
            }
            catch
            {
                continue;
            }

            if (candidate == null)
            {
                continue;
            }

            if (latest == null || string.CompareOrdinal(candidate.UpdatedAtUtc, latest.UpdatedAtUtc) > 0)
            {
                latest = candidate;
            }
        }

        return latest;
    }
}
