using System;
using System.IO;
using System.Runtime.Serialization.Json;
using mapproj;

if (args.Length != 1) throw new ArgumentException("expected one command JSON path");
string raw = File.ReadAllText(args[0]);
StrictCommandEnvelope.Validate(raw);
using FileStream stream = File.OpenRead(args[0]);
NativePlacementCommand command =
    (NativePlacementCommand)new DataContractJsonSerializer(typeof(NativePlacementCommand))
        .ReadObject(stream);
StrictCommandEnvelope.ValidateValues(command);
Console.WriteLine(command.CommandType + " " + command.Orientation + " validated");
