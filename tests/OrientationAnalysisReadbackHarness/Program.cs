using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace mapproj;

internal static class Program
{
    private const string GameInstance = "game-instance-test-map-1";

    public static int Main()
    {
        try
        {
            OrientationAnalysisDiagnostic diagnostic = BuildDiagnostic();
            string directory = Path.Combine(
                Path.GetTempPath(),
                "mapproj-orientation-readback-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            Main writerAndReader = new Main(directory);
            writerAndReader.WriteForTest(diagnostic);
            byte[] writtenFullBytes = File.ReadAllBytes(writerAndReader.FullPathForTest);
            Require(
                !(writtenFullBytes.Length >= 3 &&
                  writtenFullBytes[0] == 0xef &&
                  writtenFullBytes[1] == 0xbb &&
                  writtenFullBytes[2] == 0xbf),
                "actual file writer emitted a UTF-8 BOM");
            Require(
                writerAndReader.ReadForTest(
                    GameInstance,
                    out VerifiedOrientationSource verified,
                    out string readFailure),
                "actual writer output was rejected by prior reader: " + readFailure);
            Require(verified.Target.X == -49 && verified.Target.Y == 5,
                "actual writer-to-reader target was not preserved");
            Require(verified.GeometryResults.Count == 4,
                "actual writer-to-reader output tiles were not preserved");

            string fullJson = OrientationAnalysisJson.Serialize(diagnostic);
            byte[] fullBytes = Encoding.UTF8.GetBytes(fullJson);
            Require(
                !(fullBytes.Length >= 3 &&
                  fullBytes[0] == 0xef &&
                  fullBytes[1] == 0xbb &&
                  fullBytes[2] == 0xbf),
                "writer emitted a UTF-8 BOM");

            string digest = OrientationAnalysisReferenceCodec.Sha256Hex(fullBytes);
            byte[] referenceBytes = Encoding.UTF8.GetBytes(
                OrientationAnalysisReferenceCodec.Serialize(diagnostic, digest));
            OrientationAnalysisFullReference reference =
                OrientationAnalysisReferenceCodec.Deserialize(referenceBytes);
            RequireValid(reference, digest, GameInstance);

            string trimmed = fullJson.TrimEnd();
            byte[] fullWithAdditionalField = Encoding.UTF8.GetBytes(
                trimmed.Substring(0, trimmed.Length - 1) +
                ",\"future_full_field\":{\"ignored\":true}}\n");
            string extendedDigest = OrientationAnalysisReferenceCodec.Sha256Hex(
                fullWithAdditionalField);
            reference.FullArtifactSha256 = extendedDigest;
            RequireValid(reference, extendedDigest, GameInstance);

            reference.Target = null;
            RequireRejected(
                reference,
                extendedDigest,
                GameInstance,
                "prior_orientation_analysis_target_invalid");
            reference = ReadReference(diagnostic, fullBytes);
            reference.OrientationCoverageComplete = false;
            RequireRejected(
                reference,
                digest,
                GameInstance,
                "prior_orientation_analysis_coverage_incomplete");
            reference = ReadReference(diagnostic, fullBytes);
            RequireRejected(
                reference,
                new string('0', 64),
                GameInstance,
                "prior_orientation_analysis_digest_mismatch");
            RequireRejected(
                reference,
                digest,
                "different-game-instance",
                "prior_orientation_analysis_game_instance_mismatch");

            byte[] bomReference = new byte[referenceBytes.Length + 3];
            bomReference[0] = 0xef;
            bomReference[1] = 0xbb;
            bomReference[2] = 0xbf;
            Array.Copy(referenceBytes, 0, bomReference, 3, referenceBytes.Length);
            RequireValid(
                OrientationAnalysisReferenceCodec.Deserialize(bomReference),
                digest,
                GameInstance);

            string referenceJson = Encoding.UTF8.GetString(referenceBytes);
            string unknownReference = referenceJson.Substring(0, referenceJson.Length - 1) +
                                      ",\"unsupported\":true}";
            RequireThrows(
                () => OrientationAnalysisReferenceCodec.Deserialize(
                    Encoding.UTF8.GetBytes(unknownReference)),
                "unsupported reference field was accepted");

            Directory.Delete(directory, true);
            Console.WriteLine("orientation read-back harness: 9 passed");
            return 0;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("orientation read-back harness failed: " + exception.Message);
            return 1;
        }
    }

    private static OrientationAnalysisFullReference ReadReference(
        OrientationAnalysisDiagnostic diagnostic,
        byte[] fullBytes)
    {
        string digest = OrientationAnalysisReferenceCodec.Sha256Hex(fullBytes);
        return OrientationAnalysisReferenceCodec.Deserialize(
            Encoding.UTF8.GetBytes(
                OrientationAnalysisReferenceCodec.Serialize(diagnostic, digest)));
    }

    private static void RequireValid(
        OrientationAnalysisFullReference reference,
        string digest,
        string gameInstance)
    {
        Require(
            OrientationAnalysisReferenceCodec.TryValidate(
                reference,
                gameInstance,
                digest,
                out string definition,
                out string reason),
            "valid reference rejected: " + reason);
        Require(
            definition == "ExtractorDefaultInternalVariant",
            "concrete Mini-Miner definition was not preserved");
    }

    private static void RequireRejected(
        OrientationAnalysisFullReference reference,
        string digest,
        string gameInstance,
        string expectedReason)
    {
        Require(
            !OrientationAnalysisReferenceCodec.TryValidate(
                reference,
                gameInstance,
                digest,
                out _,
                out string reason),
            "invalid reference was accepted");
        Require(reason == expectedReason, "unexpected rejection: " + reason);
    }

    private static OrientationAnalysisDiagnostic BuildDiagnostic()
    {
        SemanticCoordinate target = Coordinate(-49, 5);
        string[] names = { "NoRotate", "RotateCW", "Rotate180", "RotateCCW" };
        string[] directions = { "East", "South", "West", "North" };
        SemanticCoordinate[] outputs =
        {
            Coordinate(-48, 5),
            Coordinate(-49, 6),
            Coordinate(-50, 5),
            Coordinate(-49, 4)
        };
        List<OrientationAnalysisResult> results = new List<OrientationAnalysisResult>();
        for (int i = 0; i < names.Length; i++)
        {
            results.Add(new OrientationAnalysisResult
            {
                CanonicalCommandValue = names[i],
                PlacementLifecycleStartRotation = names[i],
                InputPreferredRotation = names[i],
                NativeRotationValue = names[i],
                LineStartPivot = new OrientationLinePivot
                {
                    Coordinate = target,
                    Direction = directions[i]
                },
                LineEndPivot = new OrientationLinePivot
                {
                    Coordinate = target,
                    Direction = directions[i]
                },
                CandidateCount = 1,
                IslandCount = 0,
                ConcreteDefinitionId = "ExtractorDefaultInternalVariant",
                CandidateBelongsToExpectedGroup = true,
                CandidatePosition = target,
                CandidateRotation = names[i],
                Allowability = "ValidPlacement",
                AllowabilityValue = 3,
                WillBePlaced = true,
                CanAfford = true,
                CanAffordBlueprintCost = true,
                CanFitChunkLimit = true,
                ProcessorErrors = Array.Empty<string>(),
                CandidateFootprint = new[] { target },
                NativeOutputs = new[]
                {
                    new OrientationNativeOutput
                    {
                        ConnectorType = "BuildingItemOutput",
                        PivotCoordinate = target,
                        Direction = directions[i]
                    }
                },
                DerivedOutputRelationships = new[]
                {
                    new OrientationOutputRelationship { OutputTile = outputs[i] }
                },
                NearbyOccupiedTiles = Array.Empty<SemanticCoordinate>(),
                DirectionalGeometrySummaries =
                    Array.Empty<OrientationDirectionalGeometrySummary>(),
                ExtractorPlacementValid = true,
                RejectionReasons = Array.Empty<string>()
            });
        }
        return new OrientationAnalysisDiagnostic
        {
            SchemaVersion = "shapez2.orientation_analysis.v3",
            CaptureId = "orientation-capture-test",
            Mode = OrientationAnalysisModeValues.FullOrientationProbe,
            RecordedAtUtc = "2026-07-13T12:00:00.000Z",
            GameVersion = "test",
            ModVersion = "0.0.1",
            ProbeVersion = "0.0.3",
            StateSchemaVersion = "1.6",
            GameInstanceId = GameInstance,
            StateRevision = "17",
            TutorialStep = "tutorial.TSExtractorBelts_2_PlaceExtractors",
            Target = new PlacementDiagnosticCell
            {
                TargetKey = "ExtractorPlacementInitiator",
                X = target.X,
                Y = target.Y,
                Z = target.Z,
                CoordinateSpace = "global_tile"
            },
            TargetSource = "current_highlight",
            HighlightedTargets = Array.Empty<PlacementDiagnosticCell>(),
            OrientationsProbed = names,
            OrientationCoverageComplete = true,
            PlacementLifecycleStarted = true,
            PlacementProcessorsRun = true,
            ProcessorTypes = Array.Empty<string>(),
            CurrentOutputRelationships = Array.Empty<OrientationCurrentOutputRelationship>(),
            OrientationResults = results,
            PreStateHash = new string('a', 64),
            PostStateHash = new string('a', 64),
            PrePlacedBuildingCount = 0,
            PostPlacedBuildingCount = 0,
            PreScheduledActionCount = 0,
            PostScheduledActionCount = 0,
            MapStateEquivalent = true,
            PlacementStateCleanedUp = true,
            MutationPerformed = false,
            Result = "analysed",
            RejectionReasons = Array.Empty<string>(),
            Limitations = Array.Empty<string>()
        };
    }

    private static SemanticCoordinate Coordinate(int x, int y)
    {
        return new SemanticCoordinate { X = x, Y = y, Z = 0 };
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void RequireThrows(Action action, string message)
    {
        try
        {
            action();
        }
        catch (System.Runtime.Serialization.SerializationException)
        {
            return;
        }
        throw new InvalidOperationException(message);
    }
}
