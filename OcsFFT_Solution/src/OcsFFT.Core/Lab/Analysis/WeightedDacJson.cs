using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class WeightedDacJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required List<RetainedPhysicalScalar> Coefficients { get; set; }
        }
        public static string Write(WeightedDacModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var record=new Record {
                Version=1,
                Law=WeightedDacModel.Law,
                Id=model.Id,
                Coefficients=model.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,BrushMotorJson.Options);
            if(text.Length>262144) throw new ArgumentException("Complete weighted DAC model exceeds bounded interchange budget.");
            return text;
        }
        public static WeightedDacModel Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded complete weighted DAC model required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(parsed.RootElement);
                BrushMotorJson.Require(parsed.RootElement,"Version","Law","Id","Coefficients");
                BrushMotorJson.CompleteScalars(parsed.RootElement.GetProperty("Coefficients"));
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete weighted DAC model.");
                if(record.Version!=1||record.Law!=WeightedDacModel.Law) throw new ArgumentException("Known exact independent weighted DAC law/version required.");
                return new WeightedDacModel(record.Id,BrushMotorJson.Scalars(record.Coefficients,WeightedDacModel.Rules));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete weighted DAC law; partial or duplicate inventories are not adopted.",error);
            }
        }
    }
}
