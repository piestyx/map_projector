using System.IO;
using System.Runtime.Serialization.Json;

namespace mapproj;

internal static class ActionReader
{
    public static ActionRequest Read(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return (ActionRequest)new DataContractJsonSerializer(typeof(ActionRequest)).ReadObject(stream);
    }
}

