using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MotorDriveJson
    {
        public const string Law="actual-external-motor-drive-and-rigid-load-v1";
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Experiment { get; set; }
            public required string MotorConstruction { get; set; }
            public required List<RetainedPhysicalScalar> Drive { get; set; }
        }
        public static string Write(MotorDriveDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var record=new Record {
                Version=1,Law=Law,Experiment=design.Experiment.ToString(),
                MotorConstruction=BrushMotorJson.Write(design.Motor),
                Drive=design.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,BrushMotorJson.Options);
            if(text.Length>524288) throw new ArgumentException("Complete motor-drive design exceeds interchange budget.");
            return text;
        }
        public static MotorDriveDesign Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>524288) throw new ArgumentException("Bounded complete motor-drive design required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(parsed.RootElement);
                BrushMotorJson.Require(parsed.RootElement,"Version","Law","Experiment","MotorConstruction","Drive");
                BrushMotorJson.CompleteScalars(parsed.RootElement.GetProperty("Drive"));
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete motor-drive design.");
                if(record.Version!=1||record.Law!=Law) throw new ArgumentException("Unknown actual motor-drive law/version.");
                if(!Enum.GetNames<MotorDriveExperiment>().Contains(record.Experiment,StringComparer.Ordinal))
                    throw new ArgumentException("Known exact motor experiment token required; numeric aliases refused.");
                var experiment=Enum.Parse<MotorDriveExperiment>(record.Experiment,false);
                return new MotorDriveDesign(experiment,BrushMotorJson.Read(record.MotorConstruction),BrushMotorJson.Scalars(record.Drive,MotorDriveDesign.Rules));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete motor-drive design; no partial graph adoption.",error);
            }
        }
    }
}
