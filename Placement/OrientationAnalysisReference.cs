using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace mapproj;

[DataContract]
internal sealed class OrientationAnalysisFullReference
{
    [DataMember(Name = "schema_version", Order = 1)]
    public string SchemaVersion { get; set; }

    [DataMember(Name = "full_artifact_path", Order = 2)]
    public string FullArtifactPath { get; set; }

    [DataMember(Name = "full_artifact_schema_version", Order = 3)]
    public string FullArtifactSchemaVersion { get; set; }

    [DataMember(Name = "full_artifact_sha256", Order = 4)]
    public string FullArtifactSha256 { get; set; }

    [DataMember(Name = "capture_id", Order = 5)]
    public string CaptureId { get; set; }

    [DataMember(Name = "mode", Order = 6)]
    public string Mode { get; set; }

    [DataMember(Name = "recorded_at_utc", Order = 7)]
    public string RecordedAtUtc { get; set; }

    [DataMember(Name = "game_instance_id", Order = 8)]
    public string GameInstanceId { get; set; }

    [DataMember(Name = "state_revision", Order = 9)]
    public string StateRevision { get; set; }

    [DataMember(Name = "target", Order = 10)]
    public OrientationReferenceTarget Target { get; set; }

    [DataMember(Name = "orientation_coverage_complete", Order = 11)]
    public bool OrientationCoverageComplete { get; set; }

    [DataMember(Name = "placement_lifecycle_started", Order = 12)]
    public bool PlacementLifecycleStarted { get; set; }

    [DataMember(Name = "placement_processors_run", Order = 13)]
    public bool PlacementProcessorsRun { get; set; }

    [DataMember(Name = "map_state_equivalent", Order = 14)]
    public bool MapStateEquivalent { get; set; }

    [DataMember(Name = "placement_state_cleaned_up", Order = 15)]
    public bool PlacementStateCleanedUp { get; set; }

    [DataMember(Name = "mutation_performed", Order = 16)]
    public bool MutationPerformed { get; set; }

    [DataMember(Name = "pre_state_hash", Order = 17)]
    public string PreStateHash { get; set; }

    [DataMember(Name = "post_state_hash", Order = 18)]
    public string PostStateHash { get; set; }

    [DataMember(Name = "pre_placed_building_count", Order = 19)]
    public int? PrePlacedBuildingCount { get; set; }

    [DataMember(Name = "post_placed_building_count", Order = 20)]
    public int? PostPlacedBuildingCount { get; set; }

    [DataMember(Name = "pre_scheduled_action_count", Order = 21)]
    public int PreScheduledActionCount { get; set; }

    [DataMember(Name = "post_scheduled_action_count", Order = 22)]
    public int PostScheduledActionCount { get; set; }

    [DataMember(Name = "execution_event_observed", Order = 23)]
    public bool ExecutionEventObserved { get; set; }

    [DataMember(Name = "runner_action_flag_observed", Order = 24)]
    public bool RunnerActionFlagObserved { get; set; }

    [DataMember(Name = "action_scheduling_observed", Order = 25)]
    public bool ActionSchedulingObserved { get; set; }

    [DataMember(Name = "result", Order = 26)]
    public string Result { get; set; }

    [DataMember(Name = "orientation_results", Order = 27)]
    public List<OrientationReferenceResult> OrientationResults { get; set; }
}

[DataContract]
internal sealed class OrientationReferenceTarget
{
    [DataMember(Name = "target_key", Order = 1)] public string TargetKey { get; set; }
    [DataMember(Name = "x", Order = 2)] public int X { get; set; }
    [DataMember(Name = "y", Order = 3)] public int Y { get; set; }
    [DataMember(Name = "z", Order = 4)] public int? Z { get; set; }
    [DataMember(Name = "coordinate_space", Order = 5)] public string CoordinateSpace { get; set; }
}

[DataContract]
internal sealed class OrientationReferenceResult
{
    [DataMember(Name = "canonical_command_value", Order = 1)]
    public string CanonicalCommandValue { get; set; }

    [DataMember(Name = "candidate_rotation", Order = 2)]
    public string CandidateRotation { get; set; }

    [DataMember(Name = "candidate_count", Order = 3)] public int CandidateCount { get; set; }
    [DataMember(Name = "island_count", Order = 4)] public int IslandCount { get; set; }

    [DataMember(Name = "concrete_definition_id", Order = 5)]
    public string ConcreteDefinitionId { get; set; }

    [DataMember(Name = "candidate_belongs_to_expected_group", Order = 6)]
    public bool CandidateBelongsToExpectedGroup { get; set; }

    [DataMember(Name = "candidate_footprint", Order = 7)]
    public List<OrientationReferenceCoordinate> CandidateFootprint { get; set; }

    [DataMember(Name = "output_tile", Order = 8)]
    public OrientationReferenceCoordinate OutputTile { get; set; }
}

[DataContract]
internal sealed class OrientationReferenceCoordinate
{
    [DataMember(Name = "x", Order = 1)] public int X { get; set; }
    [DataMember(Name = "y", Order = 2)] public int Y { get; set; }
    [DataMember(Name = "z", Order = 3)] public int? Z { get; set; }
}

internal static class OrientationAnalysisReferenceCodec
{
    private const string ReferenceSchema = "shapez2.orientation_analysis.reference.v1";
    private const string FullSchema = "shapez2.orientation_analysis.v3";
    private const string ExpectedTargetKey = "ExtractorPlacementInitiator";

    private static readonly string[] Orientations =
    {
        "NoRotate", "RotateCW", "Rotate180", "RotateCCW"
    };

    public static string Serialize(OrientationAnalysisDiagnostic diagnostic, string fullDigest)
    {
        OrientationAnalysisFullReference reference = BuildReference(diagnostic, fullDigest);
        return SerializeReference(reference);
    }

    private static string SerializeReference(OrientationAnalysisFullReference reference)
    {
        using MemoryStream stream = new MemoryStream();
        new DataContractJsonSerializer(typeof(OrientationAnalysisFullReference))
            .WriteObject(stream, reference);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static OrientationAnalysisFullReference Deserialize(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0)
        {
            throw new SerializationException("orientation reference is empty");
        }
        int offset = HasUtf8Bom(bytes) ? 3 : 0;
        using MemoryStream stream = new MemoryStream(bytes, offset, bytes.Length - offset, false);
        OrientationAnalysisFullReference reference =
            (OrientationAnalysisFullReference)new DataContractJsonSerializer(
            typeof(OrientationAnalysisFullReference)).ReadObject(stream);
        string supplied = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
        if (!string.Equals(supplied, SerializeReference(reference), StringComparison.Ordinal))
        {
            throw new SerializationException(
                "orientation reference is non-canonical or contains unsupported fields");
        }
        return reference;
    }

    public static bool TryValidate(
        OrientationAnalysisFullReference reference,
        string currentGameInstanceId,
        string actualFullDigest,
        out string expectedDefinition,
        out string failureReason)
    {
        expectedDefinition = null;
        failureReason = null;
        if (reference == null)
        {
            failureReason = "prior_orientation_reference_null";
            return false;
        }
        if (reference.SchemaVersion != ReferenceSchema ||
            reference.FullArtifactSchemaVersion != FullSchema)
        {
            failureReason = "prior_orientation_reference_schema_unsupported";
            return false;
        }
        if (reference.FullArtifactPath != "orientation_analysis.latest_full.json")
        {
            failureReason = "prior_orientation_reference_path_invalid";
            return false;
        }
        if (!IsSha256(reference.FullArtifactSha256) ||
            !string.Equals(reference.FullArtifactSha256, actualFullDigest, StringComparison.Ordinal))
        {
            failureReason = "prior_orientation_analysis_digest_mismatch";
            return false;
        }
        if (reference.Mode != OrientationAnalysisModeValues.FullOrientationProbe ||
            string.IsNullOrWhiteSpace(reference.CaptureId) ||
            !DateTime.TryParseExact(
                reference.RecordedAtUtc,
                "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out _) ||
            string.IsNullOrWhiteSpace(reference.StateRevision))
        {
            failureReason = "prior_orientation_reference_identity_invalid";
            return false;
        }
        if (!string.Equals(
                reference.GameInstanceId,
                currentGameInstanceId,
                StringComparison.Ordinal))
        {
            failureReason = "prior_orientation_analysis_game_instance_mismatch";
            return false;
        }
        if (reference.Target == null ||
            reference.Target.TargetKey != ExpectedTargetKey ||
            reference.Target.CoordinateSpace != "global_tile" ||
            !reference.Target.Z.HasValue)
        {
            failureReason = "prior_orientation_analysis_target_invalid";
            return false;
        }
        if (!reference.OrientationCoverageComplete ||
            !reference.PlacementLifecycleStarted ||
            !reference.PlacementProcessorsRun ||
            reference.OrientationResults == null ||
            reference.OrientationResults.Count != Orientations.Length)
        {
            failureReason = "prior_orientation_analysis_coverage_incomplete";
            return false;
        }
        if (!reference.MapStateEquivalent ||
            !reference.PlacementStateCleanedUp ||
            reference.MutationPerformed ||
            reference.Result != "analysed" ||
            string.IsNullOrWhiteSpace(reference.PreStateHash) ||
            reference.PreStateHash != reference.PostStateHash ||
            !reference.PrePlacedBuildingCount.HasValue ||
            reference.PrePlacedBuildingCount != reference.PostPlacedBuildingCount ||
            reference.PreScheduledActionCount != reference.PostScheduledActionCount ||
            reference.ExecutionEventObserved ||
            reference.RunnerActionFlagObserved ||
            reference.ActionSchedulingObserved)
        {
            failureReason = "prior_orientation_analysis_non_mutation_invalid";
            return false;
        }

        IReadOnlyList<OrientationReferenceCoordinate> expectedFootprint = null;
        HashSet<string> outputTiles = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < Orientations.Length; i++)
        {
            OrientationReferenceResult result = reference.OrientationResults[i];
            if (result == null ||
                result.CanonicalCommandValue != Orientations[i] ||
                result.CandidateRotation != Orientations[i] ||
                result.CandidateCount != 1 ||
                result.IslandCount != 0 ||
                !result.CandidateBelongsToExpectedGroup ||
                string.IsNullOrWhiteSpace(result.ConcreteDefinitionId) ||
                result.CandidateFootprint == null ||
                result.CandidateFootprint.Count == 0 ||
                result.OutputTile == null)
            {
                failureReason = "prior_orientation_analysis_result_invalid:" + Orientations[i];
                return false;
            }
            if (expectedFootprint == null)
            {
                expectedFootprint = result.CandidateFootprint;
                expectedDefinition = result.ConcreteDefinitionId;
            }
            else if (!CoordinatesEqual(expectedFootprint, result.CandidateFootprint) ||
                     expectedDefinition != result.ConcreteDefinitionId)
            {
                failureReason = "prior_orientation_analysis_candidate_inconsistent";
                return false;
            }
            outputTiles.Add(CoordinateKey(result.OutputTile));
        }
        if (outputTiles.Count != Orientations.Length)
        {
            failureReason = "prior_orientation_analysis_output_tiles_incomplete";
            return false;
        }
        return true;
    }

    public static string Sha256Hex(byte[] bytes)
    {
        using SHA256 sha = SHA256.Create();
        byte[] digest = sha.ComputeHash(bytes);
        StringBuilder result = new StringBuilder(digest.Length * 2);
        for (int i = 0; i < digest.Length; i++)
        {
            result.Append(digest[i].ToString("x2", CultureInfo.InvariantCulture));
        }
        return result.ToString();
    }

    private static OrientationAnalysisFullReference BuildReference(
        OrientationAnalysisDiagnostic diagnostic,
        string fullDigest)
    {
        List<OrientationReferenceResult> results = new List<OrientationReferenceResult>();
        if (diagnostic.OrientationResults != null)
        {
            for (int i = 0; i < diagnostic.OrientationResults.Count; i++)
            {
                OrientationAnalysisResult source = diagnostic.OrientationResults[i];
                List<OrientationReferenceCoordinate> footprint =
                    new List<OrientationReferenceCoordinate>();
                if (source?.CandidateFootprint != null)
                {
                    for (int j = 0; j < source.CandidateFootprint.Count; j++)
                    {
                        footprint.Add(Coordinate(source.CandidateFootprint[j]));
                    }
                }
                OrientationOutputRelationship relationship =
                    source?.DerivedOutputRelationships != null &&
                    source.DerivedOutputRelationships.Count == 1
                        ? source.DerivedOutputRelationships[0]
                        : null;
                results.Add(new OrientationReferenceResult
                {
                    CanonicalCommandValue = source?.CanonicalCommandValue,
                    CandidateRotation = source?.CandidateRotation,
                    CandidateCount = source?.CandidateCount ?? 0,
                    IslandCount = source?.IslandCount ?? 0,
                    ConcreteDefinitionId = source?.ConcreteDefinitionId,
                    CandidateBelongsToExpectedGroup =
                        source?.CandidateBelongsToExpectedGroup ?? false,
                    CandidateFootprint = footprint,
                    OutputTile = Coordinate(relationship?.OutputTile)
                });
            }
        }
        return new OrientationAnalysisFullReference
        {
            SchemaVersion = ReferenceSchema,
            FullArtifactPath = "orientation_analysis.latest_full.json",
            FullArtifactSchemaVersion = diagnostic.SchemaVersion,
            FullArtifactSha256 = fullDigest,
            CaptureId = diagnostic.CaptureId,
            Mode = diagnostic.Mode,
            RecordedAtUtc = diagnostic.RecordedAtUtc,
            GameInstanceId = diagnostic.GameInstanceId,
            StateRevision = diagnostic.StateRevision,
            Target = diagnostic.Target == null
                ? null
                : new OrientationReferenceTarget
                {
                    TargetKey = diagnostic.Target.TargetKey,
                    X = diagnostic.Target.X,
                    Y = diagnostic.Target.Y,
                    Z = diagnostic.Target.Z,
                    CoordinateSpace = diagnostic.Target.CoordinateSpace
                },
            OrientationCoverageComplete = diagnostic.OrientationCoverageComplete,
            PlacementLifecycleStarted = diagnostic.PlacementLifecycleStarted,
            PlacementProcessorsRun = diagnostic.PlacementProcessorsRun,
            MapStateEquivalent = diagnostic.MapStateEquivalent,
            PlacementStateCleanedUp = diagnostic.PlacementStateCleanedUp,
            MutationPerformed = diagnostic.MutationPerformed,
            PreStateHash = diagnostic.PreStateHash,
            PostStateHash = diagnostic.PostStateHash,
            PrePlacedBuildingCount = diagnostic.PrePlacedBuildingCount,
            PostPlacedBuildingCount = diagnostic.PostPlacedBuildingCount,
            PreScheduledActionCount = diagnostic.PreScheduledActionCount,
            PostScheduledActionCount = diagnostic.PostScheduledActionCount,
            ExecutionEventObserved = diagnostic.ValidExecutionEventObserved ||
                                     diagnostic.InvalidExecutionEventObserved ||
                                     diagnostic.FailedExecutionEventObserved,
            RunnerActionFlagObserved = diagnostic.RunnerActionFlagObserved,
            ActionSchedulingObserved = diagnostic.ActionSchedulingObserved,
            Result = diagnostic.Result,
            OrientationResults = results
        };
    }

    private static OrientationReferenceCoordinate Coordinate(SemanticCoordinate value)
    {
        return value == null
            ? null
            : new OrientationReferenceCoordinate { X = value.X, Y = value.Y, Z = value.Z };
    }

    private static bool CoordinatesEqual(
        IReadOnlyList<OrientationReferenceCoordinate> left,
        IReadOnlyList<OrientationReferenceCoordinate> right)
    {
        if (left == null || right == null || left.Count != right.Count)
        {
            return false;
        }
        for (int i = 0; i < left.Count; i++)
        {
            if (left[i]?.X != right[i]?.X ||
                left[i]?.Y != right[i]?.Y ||
                left[i]?.Z != right[i]?.Z)
            {
                return false;
            }
        }
        return true;
    }

    private static string CoordinateKey(OrientationReferenceCoordinate value)
    {
        return value.X.ToString(CultureInfo.InvariantCulture) + ":" +
               value.Y.ToString(CultureInfo.InvariantCulture) + ":" +
               (value.Z ?? 0).ToString(CultureInfo.InvariantCulture);
    }

    private static bool HasUtf8Bom(byte[] bytes)
    {
        return bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
    }

    private static bool IsSha256(string value)
    {
        if (value == null || value.Length != 64)
        {
            return false;
        }
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (!((character >= '0' && character <= '9') ||
                  (character >= 'a' && character <= 'f')))
            {
                return false;
            }
        }
        return true;
    }
}
