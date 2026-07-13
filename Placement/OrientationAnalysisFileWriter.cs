using System;
using System.IO;
using System.Text;

namespace mapproj;

public partial class Main
{
    private void WriteOrientationAnalysis(OrientationAnalysisDiagnostic diagnostic)
    {
        try
        {
            string json = OrientationAnalysisJson.Serialize(diagnostic);
            byte[] fullBytes = Encoding.UTF8.GetBytes(json);
            WriteOrientationBytesAtomically(OrientationAnalysisPath, fullBytes);
            if (string.Equals(
                    diagnostic.Mode,
                    OrientationAnalysisModeValues.FullOrientationProbe,
                    StringComparison.Ordinal) &&
                diagnostic.OrientationCoverageComplete &&
                string.Equals(diagnostic.Result, "analysed", StringComparison.Ordinal) &&
                !diagnostic.MutationPerformed)
            {
                WriteOrientationBytesAtomically(LatestFullOrientationAnalysisPath, fullBytes);
                string digest = OrientationAnalysisReferenceCodec.Sha256Hex(fullBytes);
                string reference = OrientationAnalysisReferenceCodec.Serialize(diagnostic, digest);
                WriteOrientationBytesAtomically(
                    LatestFullOrientationAnalysisReferencePath,
                    Encoding.UTF8.GetBytes(reference));
            }
            Logger.Info?.Log($"map_projector orientation analysis written: {OrientationAnalysisPath}");
        }
        catch (Exception ex)
        {
            AddDiagnosticError($"orientation_analysis_write_failed:{ex.GetType().Name}:{ex.Message}");
            Logger.Error?.Log($"map_projector orientation analysis write failed: {ex}");
        }
    }

    private static void WriteOrientationBytesAtomically(string path, byte[] bytes)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        if (File.Exists(path))
        {
            File.Replace(temporary, path, null);
        }
        else
        {
            File.Move(temporary, path);
        }
    }
}
