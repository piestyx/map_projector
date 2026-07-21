"""Static contract check for the companion's factual ordinary-gameplay boundary."""

from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
PROBE = (ROOT / "Learning" / "DeliveryObjectiveProbe.cs").read_text(encoding="utf-8")
WRITER = (ROOT / "Export" / "JsonWriter.cs").read_text(encoding="utf-8")


def require(fragment: str, source: str, reason: str) -> None:
    if fragment not in source:
        raise AssertionError(reason)


def forbid(fragment: str, source: str, reason: str) -> None:
    if fragment in source:
        raise AssertionError(reason)


require(
    "for (int rotationIndex = 0; rotationIndex < rotations.Length; rotationIndex++)",
    PROBE,
    "the factual probe must enumerate every native orientation",
)
require(
    "candidates.Add(new SquareExtractionCandidate",
    PROBE,
    "the factual probe must retain enumerated extractor configurations",
)
require(
    "candidates.Sort(CompareExtractionCandidates);",
    PROBE,
    "the exported fact order must remain canonical rather than incidental",
)
require(
    'json.AppendLine("      \\"candidates\\": [");',
    WRITER,
    "the writer must export the complete factual candidate array",
)

for forbidden in (
    "PopulateSquareDeliveryRoute(",
    "TryFindNativeValidatedSquareRoute(",
    "BuildBoundedSquareRouteCandidates(",
    "DeliveryRouteSelected",
    "DeliveryRouteSourceTarget",
    "DeliveryRouteSourceOrientation",
):
    forbid(
        forbidden,
        PROBE,
        f"ordinary observation must not perform strategic preselection: {forbidden}",
    )
    forbid(
        forbidden,
        WRITER,
        f"ordinary observation must not export a strategically selected result: {forbidden}",
    )

for forbidden_json_field in (
    '"delivery_route_selected"',
    '"delivery_route_source_target"',
    '"delivery_route_source_orientation"',
    '"delivery_route_points"',
):
    forbid(
        forbidden_json_field,
        WRITER,
        f"factual export leaked selected strategy: {forbidden_json_field}",
    )

print("companion factual-observation boundary: PASS")
