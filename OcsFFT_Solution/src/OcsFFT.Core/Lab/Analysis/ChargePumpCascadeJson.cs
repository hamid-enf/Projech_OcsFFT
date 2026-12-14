using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ChargePumpCascadeJson
    {
        public const string Law="independent-actual-shared-energy-charge-pump-cascade-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required List<string> Stages { get; set; }
            public required RetainedPhysicalScalar EnableTie { get; set; }
        }
        public static string Write(ChargePumpCascadeDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var scalar=ParameterSpec.Exact("enableTieOhms","ohm",design.EnableTieOhms,design.EnableEvidence);
            var record=new Record {
                Version=1,
                Law=Law,
                Stages=design.Stages.Select(ChargePumpDesignJson.Write).ToList(),
                EnableTie=RetainedPhysicalScalar.Exact(scalar)
            };
            string text=JsonSerializer.Serialize(record,BrushMotorJson.Options);
            if(text.Length>1048576) throw new ArgumentException("Complete pump cascade exceeds strict interchange budget.");
            return text;
        }
        public static ChargePumpCascadeDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>1048576) throw new ArgumentException("Bounded complete attributed pump cascade required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(parsed.RootElement);
                BrushMotorJson.Require(parsed.RootElement,"Version","Law","Stages","EnableTie");
                BrushMotorJson.Require(parsed.RootElement.GetProperty("EnableTie"),"Name","Unit","Minimum","Selected","Maximum","Source","Reference","Page","Revision","UncertaintyPercent");
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete pump cascade.");
                if(record.Version!=1||record.Law!=Law||record.Stages==null||record.Stages.Count<2||record.Stages.Count>3||record.Stages.Any(s=>s==null))
                    throw new ArgumentException("Known cascade law/version and two or three complete independent stage records required.");
                var tie=record.EnableTie?.RequireExact("ohm")??throw new ArgumentException("Complete attributed finite enable tie required.");
                if(tie.Name!="enableTieOhms") throw new ArgumentException("Exact enable tie identity required; no unit/role guessing.");
                return new ChargePumpCascadeDesign(record.Stages.Select(ChargePumpDesignJson.Read),tie.Typ,tie.Provenance);
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed cascade law; partial independent stages are never silently filled with defaults.",error);
            }
        }
    }
}
