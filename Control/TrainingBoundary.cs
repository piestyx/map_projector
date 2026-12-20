using System;
using System.IO;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

// ORI-P1-01: closed authority/geometry checks, never route selection or task strategy.
[DataContract]
internal sealed class TrainingRegion
{
    [DataMember(Name = "min_x", IsRequired = true)] public int MinX;
    [DataMember(Name = "max_x", IsRequired = true)] public int MaxX;
    [DataMember(Name = "min_y", IsRequired = true)] public int MinY;
    [DataMember(Name = "max_y", IsRequired = true)] public int MaxY;
    public bool Contains(Coordinate point) => point != null && point.Z == 0 &&
        point.X >= MinX && point.X <= MaxX && point.Y >= MinY && point.Y <= MaxY;
}

[DataContract]
internal sealed class TrainingConfig
{
    [DataMember(Name = "save_id", IsRequired = true)] public string SaveId;
    [DataMember(Name = "region", IsRequired = true)] public TrainingRegion Region;
    [DataMember(Name = "objective_identifier", IsRequired = true)] public string ObjectiveIdentifier;
    [DataMember(Name = "target_shape", IsRequired = true)] public string TargetShape;
    [DataMember(Name = "required", IsRequired = true)] public int Required;
    [DataMember(Name = "segment_tiles", IsRequired = true)] public int SegmentTiles;
    public string Digest;
}

[DataContract]
internal sealed class EpisodeBinding
{
    [DataMember(Name = "episode_id", IsRequired = true)] public string EpisodeId;
    [DataMember(Name = "game_instance_id", IsRequired = true)] public string GameInstanceId;
    [DataMember(Name = "save_id", IsRequired = true)] public string SaveId;
    [DataMember(Name = "training_config_id", IsRequired = true)] public string TrainingConfigId;
}

internal static class TrainingBoundary
{
    public static T Read<T>(string path)
        => SnapshotJson.ReadObject<T>(File.ReadAllBytes(path));

    public static TrainingConfig ReadConfig(string path)
    {
        // Parse and hash the same bytes; a replaced configuration cannot mix identities.
        byte[] bytes = File.ReadAllBytes(path);
        TrainingConfig value = SnapshotJson.ReadObject<TrainingConfig>(bytes);
        ValidateConfig(value);
        using SHA256 sha = SHA256.Create();
        StringBuilder digest = new StringBuilder();
        foreach (byte item in sha.ComputeHash(bytes)) digest.Append(item.ToString("x2"));
        value.Digest = digest.ToString();
        return value;
    }

    public static void ValidateConfig(TrainingConfig config)
    {
        TrainingRegion r = config?.Region;
        if (r == null || r.MinX > r.MaxX || r.MinY > r.MaxY ||
            (long)r.MaxX - r.MinX + 1 > 4096L / ((long)r.MaxY - r.MinY + 1) ||
            string.IsNullOrWhiteSpace(config.SaveId) ||
            string.IsNullOrWhiteSpace(config.ObjectiveIdentifier) ||
            string.IsNullOrWhiteSpace(config.TargetShape) || config.Required <= 0 ||
            config.SegmentTiles < 2 || config.SegmentTiles > 8)
            throw new FormatException("invalid bounded training configuration");
    }

    public static string Reject(ActionRequest request, GameSnapshot snapshot, TrainingConfig config)
    {
        if (request.SchemaVersion != "orielle.shapez2.action.2" ||
            string.IsNullOrWhiteSpace(snapshot.EpisodeId) ||
            request.GameInstanceId != snapshot.GameInstanceId ||
            request.EpisodeId != snapshot.EpisodeId || request.SaveId != snapshot.SaveId ||
            request.TrainingConfigId != snapshot.TrainingConfigId ||
            config.Digest != snapshot.TrainingConfigId || config.SaveId != snapshot.SaveId)
            return "episode_boundary_mismatch";
        ActionParameters p = request.Parameters;
        if (request.Action == "place_conveyor_route")
        {
            if (p.Route == null || p.Route.Count < 2 || p.Route.Count > 8) return "segment_size_mismatch";
            bool pairedNotch = snapshot.IslandTransitions.Exists(link =>
                link.Start.Key == p.Route[0].Key && link.End.Key == p.Route[p.Route.Count - 1].Key);
            if (p.Route.Count != config.SegmentTiles && !pairedNotch) return "segment_size_mismatch";
            for (int index = 0; index < p.Route.Count; index++)
            {
                if (!config.Region.Contains(p.Route[index])) return "outside_training_region";
                if (index > 0 && Math.Abs((long)p.Route[index].X - p.Route[index - 1].X) +
                    Math.Abs((long)p.Route[index].Y - p.Route[index - 1].Y) != 1)
                    return "non_primitive_segment";
            }
        }
        else if (request.Action != "place_mini_miner" && request.Action != "delete_building")
            return "outside_training_vocabulary";
        else if (!config.Region.Contains(p.Coordinate)) return "outside_training_region";
        if (request.Action == "delete_building")
        {
            BuildingSnapshot target = snapshot.PlacedBuildings.Find(item =>
                item.Coordinate.Key == p.Coordinate.Key && item.Definition == p.ExpectedDefinition);
            if (target == null || (target.Kind != "mini_miner" && target.Kind != "conveyor") ||
                (target.Definition?.IndexOf("BeltPort", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0)
                return "outside_training_vocabulary";
            if (target.OccupiedTiles.Count == 0 || target.OccupiedTiles.Exists(item => !config.Region.Contains(item)))
                return "outside_training_region";
        }
        return null;
    }
}
