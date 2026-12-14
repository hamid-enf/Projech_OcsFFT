using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class BrushMotorJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string MotorId { get; set; }
            public required string LoadId { get; set; }
            public required string BodyId { get; set; }
            public required List<RetainedPhysicalScalar> Motor { get; set; }
            public required List<RetainedPhysicalScalar> Load { get; set; }
            public required List<RetainedPhysicalScalar> Body { get; set; }
        }
        internal static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,MaxDepth=16,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        };
        public static string Write(BrushMotorConstruction construction)
        {
            if(construction==null) throw new ArgumentNullException(nameof(construction));
            var record=new Record {
                Version=1,Law=BrushMotorModel.Law,
                MotorId=construction.Model.Inputs.Id,
                LoadId=construction.Model.Load.Inputs.Id,
                BodyId=construction.Body.Inputs.Id,
                Motor=construction.Model.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList(),
                Load=construction.Model.Load.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList(),
                Body=construction.Body.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>262144) throw new ArgumentException("Complete motor construction exceeds interchange budget.");
            return text;
        }
        public static BrushMotorConstruction Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded complete motor construction required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                Unique(parsed.RootElement);
                Require(parsed.RootElement,"Version","Law","MotorId","LoadId","BodyId","Motor","Load","Body");
                foreach(string list in new[] {"Motor","Load","Body"}) CompleteScalars(parsed.RootElement.GetProperty(list));
                var record=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing motor construction.");
                if(record.Version!=1||record.Law!=BrushMotorModel.Law) throw new ArgumentException("Unknown actual electromechanical motor law/version.");
                var load=new MotorShaftLoad(record.LoadId,Scalars(record.Load,MotorShaftLoad.Rules));
                var model=new BrushMotorModel(record.MotorId,Scalars(record.Motor,BrushMotorModel.Rules),load);
                var body=new BrushMotorBody(record.BodyId,Scalars(record.Body,BrushMotorBody.Rules));
                return new BrushMotorConstruction(model,body);
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete motor construction; no partial field/shaft/body adoption.",error);
            }
        }
        internal static IEnumerable<ParameterSpec> Scalars(List<RetainedPhysicalScalar> values,IReadOnlyList<InstrumentedRule> rules)
        {
            if(values==null||values.Count!=rules.Count||values.Any(p=>p==null)||values.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=values.Count)
                throw new ArgumentException("Complete unique attributed motor/shaft/body coefficient inventory required.");
            foreach(var value in values)
            {
                var rule=rules.SingleOrDefault(r=>r.Key==value.Name)??throw new ArgumentException("Unknown coefficient: "+value.Name);
                yield return value.RequireExact(rule.Unit);
            }
        }
        internal static void CompleteScalars(JsonElement array)
        {
            if(array.ValueKind!=JsonValueKind.Array) throw new ArgumentException("Complete attributed coefficient array required.");
            foreach(var item in array.EnumerateArray())
                Require(item,"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent");
        }
        internal static void Require(JsonElement element,params string[] names)
        {
            if(element.ValueKind!=JsonValueKind.Object) throw new ArgumentException("Complete original object required.");
            foreach(string name in names)
                if(!element.TryGetProperty(name,out _)) throw new ArgumentException("Missing original motor field: "+name);
        }
        internal static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate motor field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var item in element.EnumerateArray()) Unique(item);
        }
    }
}
