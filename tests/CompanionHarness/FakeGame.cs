namespace mapproj;

// Compile the real poll, validation, dispatch and recovery code without Unity.
public partial class Main
{
    private readonly string InterfaceRoot;
    private readonly string ActionRoot;
    private readonly string LegacyBridgeRoot;
    private const int ExportTick = 0;
    internal GameSnapshot Current = new GameSnapshot { GameAvailable = true };
    internal int Executions;
    internal Action<ActionRequest> BeforeExecution;
    internal bool ThrowAfterStart;
    internal readonly FakeLog Logger = new FakeLog();

    internal Main(string root)
    {
        InterfaceRoot = root;
        ActionRoot = Path.Combine(root, "actions");
        LegacyBridgeRoot = Path.Combine(root, "command_bridge");
    }

    internal void Poll() => ProcessNextAction();
    private GameSnapshot ReadGameSnapshot(int tick, DateTime now) => Current;

    private ActionResult ExecuteMiniMiner(ActionRequest request, GameSnapshot snapshot,
        RequestLedgerEntry ledger, string directory) => Execute(request, ledger, directory);
    private ActionResult ExecuteHalfDestroyer(ActionRequest request, GameSnapshot snapshot,
        RequestLedgerEntry ledger, string directory) => Execute(request, ledger, directory);
    private ActionResult ExecuteConveyorRoute(ActionRequest request, GameSnapshot snapshot,
        RequestLedgerEntry ledger, string directory) => Execute(request, ledger, directory);
    private ActionResult ExecuteDeleteBuilding(ActionRequest request,
        RequestLedgerEntry ledger, string directory) => Execute(request, ledger, directory);

    private ActionResult Execute(ActionRequest request, RequestLedgerEntry ledger, string directory)
    {
        BeforeExecution?.Invoke(request);
        var result = new ActionResult { RequestId = request.RequestId, Action = request.Action };
        if (!CanExecute(request, result)) return result;
        MarkExecuting(ledger, directory);
        Executions++;
        if (ThrowAfterStart) throw new FormatException("simulated native failure");
        return new ActionResult
        {
            RequestId = request.RequestId, Action = request.Action,
            Disposition = "completed", Reason = "scheduled", AffectedEntityCount = 1,
            AffectedCoordinates = new List<Coordinate> { request.Parameters.Coordinate }
        };
    }

    internal sealed class FakeLog
    {
        public FakeLog Error => this;
        public FakeLog Warning => this;
        public List<string> Messages = new List<string>();
        public void Log(string text) => Messages.Add(text);
    }
}
