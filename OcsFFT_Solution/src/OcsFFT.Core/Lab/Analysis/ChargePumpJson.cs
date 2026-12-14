using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ChargePumpJson
    {
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Id { get; set; }
            public required string Mode { get; set; }
            public required List<RetainedPhysicalScalar> Coefficients { get; set; }
        }
        public static string Write(ChargePumpModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var record=new Record {
                Version=1,
                Law=ChargePumpModel.Law,
                Id=model.Id,
                Mode=model.Mode.ToString(),
                Coefficients=model.Inputs.Export().Select(RetainedPhysicalScalar.Exact).ToList()
            };
            string text=JsonSerializer.Serialize(record,BrushMotorJson.Options);
            if(text.Length>262144) throw new ArgumentException("Complete pump model exceeds bounded interchange budget.");
            return text;
        }
        public static ChargePumpModel Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>262144) throw new ArgumentException("Bounded complete autonomous pump model required.");
            try
            {
                using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=16});
                BrushMotorJson.Unique(parsed.RootElement);
                BrushMotorJson.Require(parsed.RootElement,"Version","Law","Id","Mode","Coefficients");
                BrushMotorJson.CompleteScalars(parsed.RootElement.GetProperty("Coefficients"));
                var record=JsonSerializer.Deserialize<Record>(text,BrushMotorJson.Options)??throw new ArgumentException("Missing complete pump model.");
                if(record.Version!=1||record.Law!=ChargePumpModel.Law) throw new ArgumentException("Known exact independent autonomous pump law/version required.");
                if(!Enum.TryParse<ChargePumpMode>(record.Mode,false,out var mode)||!Enum.IsDefined(mode)||record.Mode!=mode.ToString())
                    throw new ArgumentException("Named exact pump topology required; numeric enum aliases refused.");
                return new ChargePumpModel(record.Id,mode,BrushMotorJson.Scalars(record.Coefficients,ChargePumpModel.Rules));
            }
            catch(JsonException error)
            {
                throw new ArgumentException("Malformed complete pump law; partial or duplicate inventories are not adopted.",error);
            }
        }
    }
}
