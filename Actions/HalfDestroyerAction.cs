namespace mapproj;

public partial class Main
{
    private ActionResult ExecuteHalfDestroyer(
        ActionRequest request,
        GameSnapshot snapshot,
        RequestLedgerEntry ledger,
        string ledgerDirectory)
    {
        ActionResult result = NewResult(request);
        MachineSnapshot machine = snapshot.RelevantMachines.Find(item =>
            item.Kind == "half_destroyer" && item.Available &&
            item.PlacementInitiator == HalfDestroyerInitiatorId &&
            item.Connectors.Exists(connector => connector.Kind == "input") &&
            item.Connectors.Exists(connector => connector.Kind == "output") &&
            item.Footprint.Count > 0);
        if (machine == null)
            return Rejected(result, "half_destroyer_unavailable");
        return ExecuteSingleBuildingPlacement(
            request,
            HalfDestroyerInitiatorId,
            "half_destroyer",
            "native_half_destroyer_action_scheduled",
            ledger,
            ledgerDirectory);
    }
}
