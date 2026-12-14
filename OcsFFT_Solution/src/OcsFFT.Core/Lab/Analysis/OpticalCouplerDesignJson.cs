using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class OpticalCouplerDesignJson
    {
        public const string Law="independent-two-die-optical-circuit-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Experiment { get; set; }
            public required string Model { get; set; }
            public required List<RetainedPhysicalScalar> Circuit { get; set; }
        }
        public static string Write(OpticalCouplerDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            string text=JsonSerializer.Serialize(new Record {
                Version=1,
                Law=Law,
                Experiment=design.Experiment.ToString(),
                Model=OpticalCouplerJson.Write(design.Model),
                Circuit=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            },BrushMotorJson.Options);
            if(text.Length>524288) throw new ArgumentException("Complete optical coupler circuit assumptions exceed strict interchange budget.");
            return text;
        }
        public static OpticalCouplerDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>524288) throw new ArgumentException("Bounded complete independent optical coupler circuit design required.");
            try
            {
                using var json=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(json.RootElement);
                BrushMotorJson.Require(json.RootElement,"Version","Law","Experiment","Model","Circuit");
                BrushMotorJson.CompleteScalars(json.RootElement.GetProperty("Circuit"));
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete optical coupler circuit assumptions.");
                if(record.Version!=1||record.Law!=Law) throw new ArgumentException("Unknown complete optical coupler circuit law/version.");
                if(!Enum.TryParse<OpticalCouplerExperiment>(record.Experiment,false,out var experiment)||!Enum.IsDefined(experiment)||record.Experiment!=experiment.ToString())
                    throw new ArgumentException("Exact named independent optical coupler experiment required.");
                var model=OpticalCouplerJson.Read(record.Model);
                return new OpticalCouplerDesign(model,experiment,BrushMotorJson.Scalars(record.Circuit,OpticalCouplerDesign.Rules));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete optical coupler circuit assumptions; no partial adoption.",error);
            }
        }
    }
}
