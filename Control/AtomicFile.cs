using System;
using System.IO;

namespace mapproj;

internal static class AtomicFile
{
    // Keep the temporary file on the same filesystem and out of *.json scans.
    public static void Write(string path, Action<Stream> write, bool durable = false, bool replace = true)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory ?? "", Path.GetRandomFileName());
        bool created = false;
        try
        {
            using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                write(stream);
                if (durable) stream.Flush(true);
            }
            if (replace && File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temporary);
        }
    }
}
