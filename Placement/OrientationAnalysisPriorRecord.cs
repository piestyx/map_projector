using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace mapproj;

internal sealed class VerifiedOrientationSource
{
    public OrientationSourceAnalysisReference Reference;
    public PlacementDiagnosticCell Target;
    public IReadOnlyList<OrientationSourceGeometryResult> GeometryResults;
    public string ExpectedConcreteDefinitionId;
}

internal sealed class OrientationSourceGeometryResult
{
    public string CanonicalCommandValue;
    public IReadOnlyList<SemanticCoordinate> CandidateFootprint;
    public SemanticCoordinate OutputTile;
}

public partial class Main
{
    private bool TryLoadVerifiedOrientationSource(
        string currentGameInstanceId,
        out VerifiedOrientationSource source,
        out string failureReason)
    {
        source = null;
        failureReason = "prior_verified_orientation_analysis_unavailable";
        if (string.IsNullOrWhiteSpace(LatestFullOrientationAnalysisPath) ||
            !File.Exists(LatestFullOrientationAnalysisPath))
        {
            failureReason = "prior_orientation_full_artifact_unavailable";
            return false;
        }
        if (string.IsNullOrWhiteSpace(LatestFullOrientationAnalysisReferencePath) ||
            !File.Exists(LatestFullOrientationAnalysisReferencePath))
        {
            failureReason = "prior_orientation_reference_unavailable";
            return false;
        }

        try
        {
            byte[] fullBytes = File.ReadAllBytes(LatestFullOrientationAnalysisPath);
            byte[] referenceBytes = File.ReadAllBytes(LatestFullOrientationAnalysisReferencePath);
            string digest = OrientationAnalysisReferenceCodec.Sha256Hex(fullBytes);
            OrientationAnalysisFullReference reference =
                OrientationAnalysisReferenceCodec.Deserialize(referenceBytes);
            if (!OrientationAnalysisReferenceCodec.TryValidate(
                    reference,
                    currentGameInstanceId,
                    digest,
                    out string expectedDefinition,
                    out failureReason))
            {
                return false;
            }

            List<OrientationSourceGeometryResult> geometry =
                new List<OrientationSourceGeometryResult>();
            for (int i = 0; i < reference.OrientationResults.Count; i++)
            {
                OrientationReferenceResult result = reference.OrientationResults[i];
                geometry.Add(new OrientationSourceGeometryResult
                {
                    CanonicalCommandValue = result.CanonicalCommandValue,
                    CandidateFootprint = ConvertCoordinates(result.CandidateFootprint),
                    OutputTile = ConvertCoordinate(result.OutputTile)
                });
            }

            source = new VerifiedOrientationSource
            {
                Reference = new OrientationSourceAnalysisReference
                {
                    Path = Path.GetFileName(LatestFullOrientationAnalysisPath),
                    Sha256 = digest,
                    SchemaVersion = reference.FullArtifactSchemaVersion,
                    CaptureId = reference.CaptureId,
                    RecordedAtUtc = reference.RecordedAtUtc,
                    GameInstanceId = reference.GameInstanceId,
                    StateRevision = reference.StateRevision
                },
                Target = new PlacementDiagnosticCell
                {
                    TargetKey = reference.Target.TargetKey,
                    X = reference.Target.X,
                    Y = reference.Target.Y,
                    Z = reference.Target.Z,
                    CoordinateSpace = reference.Target.CoordinateSpace
                },
                GeometryResults = geometry,
                ExpectedConcreteDefinitionId = expectedDefinition
            };
            failureReason = null;
            return true;
        }
        catch (Exception exception)
        {
            failureReason = "prior_orientation_reference_malformed:" +
                            exception.GetType().Name + ":" +
                            BoundedOrientationReadError(exception.Message);
            return false;
        }
    }

    private static IReadOnlyList<SemanticCoordinate> ConvertCoordinates(
        IReadOnlyList<OrientationReferenceCoordinate> values)
    {
        List<SemanticCoordinate> converted = new List<SemanticCoordinate>();
        for (int i = 0; i < values.Count; i++)
        {
            converted.Add(ConvertCoordinate(values[i]));
        }
        return converted;
    }

    private static SemanticCoordinate ConvertCoordinate(OrientationReferenceCoordinate value)
    {
        return value == null
            ? null
            : new SemanticCoordinate { X = value.X, Y = value.Y, Z = value.Z };
    }

    private static string BoundedOrientationReadError(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "message_unavailable";
        }
        StringBuilder bounded = new StringBuilder();
        for (int i = 0; i < value.Length && bounded.Length < 160; i++)
        {
            char character = value[i];
            bounded.Append(char.IsControl(character) ? ' ' : character);
        }
        return bounded.ToString().Trim();
    }
}
