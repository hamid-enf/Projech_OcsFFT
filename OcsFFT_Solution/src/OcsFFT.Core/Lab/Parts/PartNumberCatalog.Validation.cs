using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed partial class PartNumberCatalog
    {
        private static void ValidateMapping(List<PartCadPad> pads,List<PartCadConnection> connections,List<PartCadGate> gates)
        {
            if(pads.Count==0||gates.Count==0) throw new ArgumentException("Reference part needs explicit pads and symbol gates.");
            var padIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var pad in pads) if(!padIds.Add(pad.Number)) throw new ArgumentException("Duplicate CAD pad identity.");
            var gateIds=new HashSet<string>(StringComparer.Ordinal);
            var signals=new HashSet<string>(StringComparer.Ordinal);
            foreach(var gate in gates)
            {
                if(!gateIds.Add(gate.Name)) throw new ArgumentException("Duplicate gate identity.");
                foreach(var pin in gate.Pins)
                    if(!signals.Add(gate.Name+"|"+pin.Signal)) throw new ArgumentException("Duplicate pin within a symbol gate.");
            }
            var mappedPads=new HashSet<string>(StringComparer.Ordinal);
            var mappedSignals=new HashSet<string>(StringComparer.Ordinal);
            foreach(var c in connections)
            {
                if(!padIds.Contains(c.Pad)||!signals.Contains(c.Gate+"|"+c.Signal))
                    throw new ArgumentException("CAD connection refers to an absent pad or symbol pin.");
                if(!mappedPads.Add(c.Pad)||!mappedSignals.Add(c.Gate+"|"+c.Signal))
                    throw new ArgumentException("Reference format requires a one-to-one pad/pin map; ambiguous multi-pad mappings are not guessed.");
            }
            if(mappedPads.Count!=pads.Count||mappedSignals.Count!=signals.Count)
                throw new ArgumentException("Every imported pad and symbol pin must be explicitly connected in this reference format.");
        }
        private static List<PartCadLine> Lines(JsonElement parent,string key)
        {
            var lines=new List<PartCadLine>();
            foreach(var line in Array(parent,key,1024).EnumerateArray())
            {
                ExactObject(line,"x1Mm","y1Mm","x2Mm","y2Mm","widthMm","layer");
                lines.Add(new PartCadLine(Number(line,"x1Mm"),Number(line,"y1Mm"),Number(line,"x2Mm"),Number(line,"y2Mm"),Nonnegative(line,"widthMm"),Layer(line)));
            }
            return lines;
        }
        private static void ExactObject(JsonElement row,params string[] names)
        {
            if(row.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Catalog record must be a JSON object.");
            var allowed=new HashSet<string>(names,StringComparer.Ordinal);
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in row.EnumerateObject())
            {
                if(!allowed.Contains(property.Name)) throw new ArgumentException("Unknown catalog property cannot be silently ignored: "+property.Name);
                if(!seen.Add(property.Name)) throw new ArgumentException("Duplicate catalog JSON property: "+property.Name);
            }
            if(seen.Count!=allowed.Count) throw new ArgumentException("Catalog record is missing required explicit fields; no default geometry is inferred.");
        }
        private static int Layer(JsonElement row)
        {
            int value=row.GetProperty("layer").GetInt32();
            if(value<1||value>255) throw new ArgumentException("CAD layer is outside the supported source range.");
            return value;
        }
        private static JsonElement Array(JsonElement parent,string key,int maximum)
        {
            var array=parent.GetProperty(key);
            if(array.ValueKind!=JsonValueKind.Array||array.GetArrayLength()>maximum) throw new ArgumentException("Invalid or unbounded reference collection: "+key);
            return array;
        }
        private static string Text(JsonElement parent,string key,int maximum)
        {
            string value=parent.GetProperty(key).GetString();
            if(string.IsNullOrWhiteSpace(value)||value.Length>maximum) throw new ArgumentException("Missing or unbounded catalog text: "+key);
            foreach(char c in value) if(char.IsControl(c)) throw new ArgumentException("Catalog identifiers/text cannot contain control characters.");
            if((key=="manufacturer"||key=="partNumber"||key=="gate"||key=="signal"||key=="name")&&value.IndexOf('|')>=0)
                throw new ArgumentException("Catalog identity fields cannot contain the reserved composite-key separator.");
            return value;
        }
        private static string Https(JsonElement parent,string key)
        {
            string value=Text(parent,key,1000);
            if(!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!string.IsNullOrEmpty(uri.UserInfo))
                throw new ArgumentException("Evidence links must be explicit credential-free HTTPS URLs; loading never opens them.");
            return value;
        }
        private static double Number(JsonElement parent,string key)
        {
            double value=parent.GetProperty(key).GetDouble();
            if(!double.IsFinite(value)||Math.Abs(value)>10000) throw new ArgumentException("CAD coordinates/sizes must be finite millimetres within the preview budget.");
            return value;
        }
        private static double Positive(JsonElement parent,string key)
        {
            double value=Number(parent,key);
            if(value<=0) throw new ArgumentException("CAD pad sizes/radii must be positive.");
            return value;
        }
        private static double Nonnegative(JsonElement parent,string key)
        {
            double value=Number(parent,key);
            if(value<0) throw new ArgumentException("CAD stroke width cannot be negative.");
            return value;
        }
    }
}
