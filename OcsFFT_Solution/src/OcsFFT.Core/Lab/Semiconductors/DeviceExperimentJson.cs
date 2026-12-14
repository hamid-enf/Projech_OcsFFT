using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public static class DeviceExperimentJson
    {
        private static JsonSerializerOptions Options => new JsonSerializerOptions {
            WriteIndented=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=20
        };
        public sealed class EvidenceRecord
        {
            public required string Source { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? UncertaintyPct { get; set; }
        }
        public sealed class CoefficientRecord
        {
            public required string Key { get; set; }
            public required string Unit { get; set; }
            public required double Value { get; set; }
            public required double? ValidityMinimum { get; set; }
            public required double? ValidityMaximum { get; set; }
            public required EvidenceRecord Evidence { get; set; }
        }
        public sealed class ModelRecord
        {
            public required string Id { get; set; }
            public required string Name { get; set; }
            public required string Family { get; set; }
            public required string Polarity { get; set; }
            public required List<CoefficientRecord> Coefficients { get; set; }
        }
        public sealed class PinRecord
        {
            public required string Label { get; set; }
            public required int TerminalIndex { get; set; }
            public required double[] Anchor { get; set; }
            public required double[] End { get; set; }
            public required double Width { get; set; }
            public required double Thickness { get; set; }
        }
        public sealed class PackageRecord
        {
            public required string Id { get; set; }
            public required string Style { get; set; }
            public required string Material { get; set; }
            public required double Width { get; set; }
            public required double Depth { get; set; }
            public required double Height { get; set; }
            public required double TabWidth { get; set; }
            public required double TabHeight { get; set; }
            public required double TabThickness { get; set; }
            public required int? TabTerminalIndex { get; set; }
            public required EvidenceRecord Evidence { get; set; }
            public required List<PinRecord> Pins { get; set; }
        }
        public sealed class FixtureRecord
        {
            public required double Supply { get; set; }
            public required double LoadResistance { get; set; }
            public required double ControlResistance { get; set; }
            public required double ReturnResistance { get; set; }
            public required double OutputCapacitance { get; set; }
            public required double BleederResistance { get; set; }
            public required double Low { get; set; }
            public required double High { get; set; }
            public required double On { get; set; }
            public required double Rise { get; set; }
            public required double Off { get; set; }
            public required double Fall { get; set; }
            public required double MaximumStep { get; set; }
            public required double MinimumStep { get; set; }
            public required double Duration { get; set; }
            public required double ResidualTolerance { get; set; }
            public required double VoltageTolerance { get; set; }
            public required double NewtonVoltageStep { get; set; }
            public required int NewtonIterations { get; set; }
            public required int Backtracks { get; set; }
            public required int AcceptedSteps { get; set; }
        }
        public sealed class ExperimentRecord
        {
            public required int SchemaVersion { get; set; }
            public required string Law { get; set; }
            public required ModelRecord Model { get; set; }
            public required PackageRecord Package { get; set; }
            public required FixtureRecord Fixture { get; set; }
        }
        public static string Write(DeviceExperiment experiment)
        {
            if(experiment==null) throw new ArgumentNullException(nameof(experiment));
            var m=experiment.Model;
            var p=experiment.Package;
            var f=experiment.Fixture;
            var s=f.Solve;
            var record=new ExperimentRecord {
                SchemaVersion=1,Law="three-terminal-isothermal-charge-be-v1",
                Model=new ModelRecord {
                    Id=m.Id,Name=m.Name,Family=m.Family.ToString(),Polarity=m.Polarity.ToString(),
                    Coefficients=m.Parameters.Select(c=>new CoefficientRecord {
                        Key=c.Name,Unit=c.Unit,Value=c.Typ,ValidityMinimum=c.Validity?.Min,ValidityMaximum=c.Validity?.Max,Evidence=Evidence(c.Provenance)
                    }).ToList()
                },
                Package=new PackageRecord {
                    Id=p.Id,Style=p.Style.ToString(),Material=p.Material.ToString(),Width=p.WidthMetres,Depth=p.DepthMetres,Height=p.HeightMetres,
                    TabWidth=p.TabWidthMetres,TabHeight=p.TabHeightMetres,TabThickness=p.TabThicknessMetres,TabTerminalIndex=p.TabTerminalIndex,Evidence=Evidence(p.Provenance),
                    Pins=p.Pins.Select(pin=>new PinRecord {
                        Label=pin.Label,TerminalIndex=pin.TerminalIndex,Anchor=Point(pin.Anchor),End=Point(pin.End),Width=pin.WidthMetres,Thickness=pin.ThicknessMetres
                    }).ToList()
                },
                Fixture=new FixtureRecord {
                    Supply=f.SupplyVolts,LoadResistance=f.LoadResistanceOhms,ControlResistance=f.ControlResistanceOhms,ReturnResistance=f.ReturnResistanceOhms,
                    OutputCapacitance=f.OutputCapacitanceFarads,BleederResistance=f.OutputBleederOhms,Low=f.InputLowVolts,High=f.InputHighVolts,
                    On=f.TurnOnSeconds,Rise=f.RiseSeconds,Off=f.TurnOffSeconds,Fall=f.FallSeconds,MaximumStep=s.MaximumStepSeconds,MinimumStep=s.MinimumStepSeconds,
                    Duration=s.DurationSeconds,ResidualTolerance=s.ResidualToleranceAmps,NewtonVoltageStep=s.MaximumNewtonVoltageStep,
                    NewtonIterations=s.MaximumNewtonIterations,Backtracks=s.MaximumBacktracks,AcceptedSteps=s.MaximumAcceptedSteps,VoltageTolerance=s.VoltageToleranceVolts
                }
            };
            return JsonSerializer.Serialize(record,Options);
        }
        public static DeviceExperiment Read(string json)
        {
            if(json==null||json.Length>262144) throw new ArgumentException("Device document exceeds bounded input budget.");
            using(var parsed=JsonDocument.Parse(json,new JsonDocumentOptions {MaxDepth=20})) CheckFields(parsed.RootElement);
            var record=JsonSerializer.Deserialize<ExperimentRecord>(json,Options)??throw new ArgumentException("Explicit device document required.");
            if(record.SchemaVersion!=1||record.Law!="three-terminal-isothermal-charge-be-v1") throw new ArgumentException("Unknown device experiment schema or constitutive law.");
            var m=record.Model??throw new ArgumentException("Explicit model object required.");
            if(m.Coefficients==null||m.Coefficients.Count>32||m.Coefficients.Any(c=>c==null)) throw new ArgumentException("Bounded explicit coefficient inventory required.");
            var parameters=m.Coefficients.Select(c=> {
                var parameter=ParameterSpec.Exact(c.Key,c.Unit,c.Value,ReadEvidence(c.Evidence));
                if(c.ValidityMinimum.HasValue||c.ValidityMaximum.HasValue)
                {
                    if(c.ValidityMinimum.HasValue&&!double.IsFinite(c.ValidityMinimum.Value)||c.ValidityMaximum.HasValue&&!double.IsFinite(c.ValidityMaximum.Value))
                        throw new ArgumentException("Finite optional validity bounds required.");
                    parameter.ValidWithin(c.ValidityMinimum,c.ValidityMaximum);
                }
                return parameter;
            }).ToList();
            var model=new DeviceDefinition(m.Id,m.Name,Named<DeviceFamily>(m.Family),Named<DevicePolarity>(m.Polarity),parameters);
            var p=record.Package??throw new ArgumentException("Explicit package object required.");
            if(p.Pins==null||p.Pins.Count!=3||p.Pins.Any(pin=>pin==null)) throw new ArgumentException("Complete pin geometry required.");
            var pins=p.Pins.Select(pin=>new DevicePhysicalPin(pin.Label,pin.TerminalIndex,ReadPoint(pin.Anchor),ReadPoint(pin.End),pin.Width,pin.Thickness));
            var package=new DevicePhysicalPackage(p.Id,Named<DeviceBodyStyle>(p.Style),Named<DeviceBodyMaterial>(p.Material),p.Width,p.Depth,p.Height,
                p.TabWidth,p.TabHeight,p.TabThickness,p.TabTerminalIndex,pins,ReadEvidence(p.Evidence));
            var f=record.Fixture??throw new ArgumentException("Explicit fixture object required.");
            var solve=new DeviceSolveOptions(f.MaximumStep,f.Duration,f.MinimumStep,f.ResidualTolerance,f.NewtonVoltageStep,f.NewtonIterations,f.Backtracks,f.AcceptedSteps,f.VoltageTolerance);
            var fixture=new DeviceFixtureSettings(f.Supply,f.LoadResistance,f.ControlResistance,f.ReturnResistance,f.OutputCapacitance,f.BleederResistance,
                f.Low,f.High,f.On,f.Rise,f.Off,f.Fall,solve);
            return new DeviceExperiment(model,package,fixture);
        }
        private static EvidenceRecord Evidence(Provenance p)
        {
            return new EvidenceRecord {Source=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,UncertaintyPct=p.UncertaintyPct};
        }
        private static Provenance ReadEvidence(EvidenceRecord p)
        {
            if(p==null||string.IsNullOrWhiteSpace(p.Reference)||p.Reference.Length>4096||p.Page==null||p.Revision==null||p.Page.Length>4096||p.Revision.Length>4096)
                throw new ArgumentException("Bounded explicit provenance required.");
            if(p.UncertaintyPct.HasValue) DeviceRules.Range(p.UncertaintyPct.Value,"uncertainty",0,1e6);
            return new Provenance(Named<SourceKind>(p.Source),p.Reference,p.Page,p.UncertaintyPct,p.Revision);
        }
        private static double[] Point(DevicePhysicalPoint p) => new[] {p.X,p.Y,p.Z};
        private static DevicePhysicalPoint ReadPoint(double[] point)
        {
            if(point==null||point.Length!=3) throw new ArgumentException("Explicit three-coordinate SI point required.");
            return new DevicePhysicalPoint(point[0],point[1],point[2]);
        }
        private static T Named<T>(string value) where T:struct,Enum
        {
            if(!Enum.TryParse<T>(value,false,out var result)||result.ToString()!=value||!Enum.IsDefined(typeof(T),result)) throw new ArgumentException("Explicit named enumeration required.");
            return result;
        }
        private static void CheckFields(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var field in element.EnumerateObject())
                {
                    if(!names.Add(field.Name)) throw new ArgumentException("Duplicate device JSON property: "+field.Name);
                    CheckFields(field.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
            {
                if(element.GetArrayLength()>256) throw new ArgumentException("Device JSON array exceeds budget.");
                foreach(var item in element.EnumerateArray()) CheckFields(item);
            }
        }
    }
}
