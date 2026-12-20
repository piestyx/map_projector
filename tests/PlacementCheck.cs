using System;
using System.IO;
using System.Reflection;
using Core.Events;

// Exercise the built DLL and Shapez event implementation without invoking a game action.
internal static class PlacementCheck
{
    private sealed class Runner
    {
        public bool Confirmed { get; set; }
        public MultiRegisterEvent OnExecuteValidPlacement { get; } = new MultiRegisterEvent();
        public string Outcome;
        public int Calls;

        public object ExecutePlacementAction()
        {
            if (!Confirmed) throw new Exception("Missing placement confirmation");
            Calls++;
            if (Outcome == "accepted") OnExecuteValidPlacement.Invoke();
            if (Outcome == "interrupted") throw new InvalidOperationException("Interrupted");
            // Shapez can return a non-null action even when scheduling fails.
            return Outcome == "unaffordable" ? null : new object();
        }
    }

    private static object New(string name) =>
        Activator.CreateInstance(typeof(mapproj.Main).Assembly.GetType("mapproj." + name, true));

    public static void Main()
    {
        MethodInfo schedule = typeof(mapproj.Main).GetMethod(
            "TrySchedulePlacement", BindingFlags.NonPublic | BindingFlags.Static);
        var runner = new Runner();
        using var valid = runner.OnExecuteValidPlacement;
        int calls = 0;
        foreach (string outcome in new[] { "missing", "accepted", "unaffordable", "refused", "interrupted", "accepted" })
        {
            var ledger = New("RequestLedgerEntry");
            ledger.GetType().GetField("RequestId").SetValue(ledger, "action-" + outcome);
            var result = New("ActionResult");
            runner.Confirmed = false;
            runner.Outcome = outcome;
            object target = outcome == "missing" ? new object() : runner;
            bool scheduled = false, interrupted = false;
            try
            {
                scheduled = (bool)schedule.Invoke(null, new[] { target, runner, ledger, "ledger", result });
            }
            catch (TargetInvocationException ex) when (ex.GetBaseException().Message == "Interrupted")
            {
                interrupted = true;
            }
            if (outcome != "missing") calls++;
            if (runner.Calls != calls || valid.RegisterCount != 0 ||
                scheduled != (outcome == "accepted") || interrupted != (outcome == "interrupted"))
                throw new Exception("Incorrect execution or leaked event handler for " + outcome);
            if (scheduled || interrupted) continue;
            string disposition = (string)result.GetType().GetField("Disposition").GetValue(result);
            if (disposition != (outcome == "refused" ? "uncertain" : "rejected"))
                throw new Exception("Unexpected disposition for " + outcome);
        }
        Console.WriteLine("Native placement event checks passed.");
    }
}
