using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DifferentialBusDesignJson
    {
        public const string Law="independent-two-board-lumped-differential-bus-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Experiment { get; set; }
            public required string Local { get; set; }
            public required string Remote { get; set; }
            public required List<RetainedPhysicalScalar> Circuit { get; set; }
        }
        public static string Write(DifferentialBusDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            string text=JsonSerializer.Serialize(new Record {
                Version=1,
                Law=Law,
                Experiment=design.Experiment.ToString(),
                Local=DifferentialLinkJson.Write(design.Local),
                Remote=DifferentialLinkJson.Write(design.Remote),
                Circuit=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            },BrushMotorJson.Options);
            if(text.Length>524288) throw new ArgumentException("Complete differential bus circuit assumptions exceed strict interchange budget.");
            return text;
        }
        public static DifferentialBusDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>524288) throw new ArgumentException("Bounded complete independent differential bus circuit design required.");
            try
            {
                using var json=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(json.RootElement);
                BrushMotorJson.Require(json.RootElement,"Version","Law","Experiment","Local","Remote","Circuit");
                BrushMotorJson.CompleteScalars(json.RootElement.GetProperty("Circuit"));
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete differential bus circuit assumptions.");
                if(record.Version!=1||record.Law!=Law) throw new ArgumentException("Unknown complete differential bus circuit law/version.");
                if(!Enum.TryParse<DifferentialBusExperiment>(record.Experiment,false,out var experiment)||!Enum.IsDefined(experiment)||record.Experiment!=experiment.ToString())
                    throw new ArgumentException("Exact named independent differential bus experiment required.");
                var local=DifferentialLinkJson.Read(record.Local);
                var remote=DifferentialLinkJson.Read(record.Remote);
                return new DifferentialBusDesign(local,remote,experiment,BrushMotorJson.Scalars(record.Circuit,DifferentialBusDesign.Rules));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete differential bus circuit assumptions; no partial adoption.",error);
            }
        }
    }
}
