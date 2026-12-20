namespace mapproj;

public partial class Main
{
    private ActionResult ExecuteMiniMiner(
        ActionRequest request,
        GameSnapshot snapshot,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        Coordinate coordinate = request.Parameters.Coordinate;
        if (!IsPlaceableExtractorTile(snapshot, coordinate))
            return Rejected(result, "extractor_tile_not_placeable");
        return ExecuteSingleBuildingPlacement(
            request,
            MiniMinerInitiatorId,
            "mini_miner",
            "native_mini_miner_action_scheduled",
            ledger,
            ledgerDirectory);
    }

    internal static bool IsPlaceableExtractorTile(
        GameSnapshot snapshot,
        Coordinate coordinate)
    {
        if (snapshot?.Tiles == null || coordinate == null) return false;
        return snapshot.Tiles.Exists(item => item != null &&
            item.IsPlaceableExtractorAt(coordinate));
    }

    private static ActionResult NewResult(ActionRequest request) => new ActionResult
    {
        RequestId = request.RequestId,
        Action = request.Action,
        Disposition = "failed",
        Reason = "native_action_failed"
    };

    private static ActionResult Rejected(ActionResult result, string reason)
    {
        result.Disposition = "rejected";
        result.Reason = reason;
        return result;
    }
}
