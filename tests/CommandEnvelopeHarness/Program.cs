using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using mapproj;

if (args.Length == 1 && args[0] == "--guided-belt-identity-test")
{
    HashSet<string> family = new HashSet<string>(StringComparer.Ordinal)
    {
        "BeltDefaultLeftInternalVariantMirrored",
        "Splitter1To2LInternalVariantMirrored"
    };
    Require(GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "BeltDefaultLeftInternalVariantMirrored",
        "Splitter1To2LInternalVariantMirrored",
        "-34:6:0",
        "-34:6:0",
        "RotateCCW",
        "RotateCCW",
        family), "legitimate native belt-to-splitter identity was rejected");
    Require(!GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "BeltDefaultLeftInternalVariantMirrored",
        "PipeDefaultInternalVariant",
        "-34:6:0",
        "-34:6:0",
        "RotateCCW",
        "RotateCCW",
        family), "unrelated definition was accepted");
    Require(!GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "BeltDefaultLeftInternalVariantMirrored",
        "Splitter1To2LInternalVariantMirrored",
        "-34:6:0",
        "-34:7:0",
        "RotateCCW",
        "RotateCCW",
        family), "altered position was accepted");
    Require(!GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "BeltDefaultLeftInternalVariantMirrored",
        "Splitter1To2LInternalVariantMirrored",
        "-34:6:0",
        "-34:6:0",
        "RotateCCW",
        "NoRotate",
        family), "altered rotation was accepted");
    HashSet<string> mergeFamily = new HashSet<string>(StringComparer.Ordinal)
    {
        "BeltDefaultLeftInternalVariantMirrored",
        "Merger2To1LInternalVariantMirrored",
        "Merger2To1LInternalVariant"
    };
    Require(GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "BeltDefaultLeftInternalVariantMirrored",
        "BeltDefaultLeftInternalVariantMirrored",
        "-30:6:0",
        "-30:6:0",
        "NoRotate",
        "NoRotate",
        mergeFamily), "merge source transform was rejected");
    Require(GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "Merger2To1LInternalVariantMirrored",
        "Merger2To1LInternalVariantMirrored",
        "-30:7:0",
        "-30:7:0",
        "RotateCW",
        "RotateCW",
        mergeFamily), "merge middle transform was rejected");
    Require(GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "Merger2To1LInternalVariant",
        "Merger2To1LInternalVariant",
        "-30:8:0",
        "-30:8:0",
        "NoRotate",
        "NoRotate",
        mergeFamily), "merge terminal transform was rejected");
    Require(!GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "Merger2To1LInternalVariantMirrored",
        "Merger2To1LInternalVariantMirrored",
        "-30:7:0",
        "-30:7:0",
        "RotateCW",
        "Rotate180",
        mergeFamily), "altered merge-cell rotation was accepted");
    Require(!GuidedBeltDefinitionIdentity.MatchesNativeEntry(
        "Merger2To1LInternalVariant",
        "Merger2To1LInternalVariant",
        "-30:8:0",
        "-30:7:0",
        "NoRotate",
        "NoRotate",
        mergeFamily), "reordered merge-cell coordinate was accepted");
    Console.WriteLine("guided belt definition identity validated");
    return;
}
if (args.Length == 1 && args[0] == "--rotator-input-identity-test")
{
    Require(NativePlacementInputIdentity.IsRotatorAreaInput(
        "AreaPlacementInput`2",
        new[]
        {
            "Game.Core.Coordinates.GlobalTileTransform",
            "Game.Core.Coordinates.GlobalTileCoordinate"
        }), "registered Rotator area input was rejected");
    Require(!NativePlacementInputIdentity.IsRotatorAreaInput(
        "LinePlacementInput`3",
        new[]
        {
            "Game.Core.Coordinates.GlobalTileCoordinate",
            "TileDirection",
            "Game.Core.Coordinates.GlobalTilePivot"
        }), "extractor line input was accepted for a Rotator");
    Require(!NativePlacementInputIdentity.IsRotatorAreaInput(
        "AreaPlacementInput`2",
        new[]
        {
            "Game.Core.Coordinates.GlobalChunkTransform",
            "Game.Core.Coordinates.GlobalChunkCoordinate"
        }), "island area input was accepted for a Rotator");
    Console.WriteLine("Rotator native area input identity validated");
    return;
}
if (args.Length != 1) throw new ArgumentException("expected one command JSON path");
string raw = File.ReadAllText(args[0]);
StrictCommandEnvelope.Validate(raw);
using FileStream stream = File.OpenRead(args[0]);
NativePlacementCommand command =
    (NativePlacementCommand)new DataContractJsonSerializer(typeof(NativePlacementCommand))
        .ReadObject(stream);
StrictCommandEnvelope.ValidateValues(command);
Console.WriteLine(command.CommandType + " " + command.Orientation + " validated");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
