namespace mapproj;

internal sealed class HarnessLog
{
    public void Log(string message) { }
}

internal static class Logger
{
    public static HarnessLog Info { get; } = new HarnessLog();
    public static HarnessLog Error { get; } = new HarnessLog();
}

public partial class Main
{
    private readonly string OrientationAnalysisPath;
    private readonly string LatestFullOrientationAnalysisPath;
    private readonly string LatestFullOrientationAnalysisReferencePath;

    internal Main(string directory)
    {
        OrientationAnalysisPath = System.IO.Path.Combine(
            directory,
            "orientation_analysis.json");
        LatestFullOrientationAnalysisPath = System.IO.Path.Combine(
            directory,
            "orientation_analysis.latest_full.json");
        LatestFullOrientationAnalysisReferencePath = System.IO.Path.Combine(
            directory,
            "orientation_analysis.latest_full_reference.json");
    }

    internal void WriteForTest(OrientationAnalysisDiagnostic diagnostic)
    {
        WriteOrientationAnalysis(diagnostic);
    }

    internal bool ReadForTest(
        string gameInstanceId,
        out VerifiedOrientationSource source,
        out string failureReason)
    {
        return TryLoadVerifiedOrientationSource(gameInstanceId, out source, out failureReason);
    }

    internal string FullPathForTest => LatestFullOrientationAnalysisPath;
    internal string ReferencePathForTest => LatestFullOrientationAnalysisReferencePath;

    private void AddDiagnosticError(string message) { }
}

internal sealed class SemanticCoordinate
{
    public int X;
    public int Y;
    public int? Z;
}

internal sealed class PlacementDiagnosticCell
{
    public string TargetKey;
    public int X;
    public int Y;
    public int? Z;
    public string CoordinateSpace;
}
