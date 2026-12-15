using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class AssemblyAnalogEvidenceRow
    {
        public string Component { get; }
        public string Inventory { get; }
        public string Key { get; }
        public string Unit { get; }
        public double? Value { get; }
        public string Meaning { get; }
        public Provenance Source { get; }
        public AssemblyAnalogEvidenceRow(string component,string inventory,string key,string unit,double? value,string meaning,Provenance source)
        {
            if(value.HasValue&&!double.IsFinite(value.Value)) throw new ArgumentException("Finite evidence value required.");
            Component=component;
            Inventory=inventory;
            Key=key;
            Unit=unit;
            Value=value;
            Meaning=meaning;
            Source=source??throw new ArgumentNullException(nameof(source));
        }
    }
    public static class AssemblyAnalogEvidence
    {
        public static IReadOnlyList<AssemblyAnalogEvidenceRow> Rows(AssemblyComponent p)
        {
            var a=p?.Analog??throw new ArgumentException("Analog construction required.");
            var rows=new List<AssemblyAnalogEvidenceRow>();
            void Add(string inventory,string key,string unit,double? value,string meaning,Provenance source)
                => rows.Add(new AssemblyAnalogEvidenceRow(p.Id,inventory,key,unit,value,meaning,source));
            void Parameter(ParameterSpec value,string meaning)
                => Add("electrical",value.Name,value.Unit,value.Typ,meaning,value.Provenance);
            if(a.TrackHold!=null)
            {
                foreach(var value in a.TrackHold.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.TrackHoldModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","finite-gate-dielectric-track-hold","",null,a.TrackHold.Describe(),a.Package.Evidence);
            }
            if(a.Electrostatic!=null)
            {
                foreach(var value in a.Electrostatic.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrostaticModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","reciprocal-charge-force-electrostatic","",null,a.Electrostatic.Describe(),a.Package.Evidence);
            }
            if(a.Piezoelectric!=null)
            {
                foreach(var value in a.Piezoelectric.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.PiezoelectricModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","reciprocal-charge-force-piezoelectric","",null,a.Piezoelectric.Describe(),a.Package.Evidence);
            }
            if(a.ElectrochemicalCell!=null)
            {
                foreach(var value in a.ElectrochemicalCell.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrochemicalCellModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","finite-charge-two-polarization-cell","",null,a.ElectrochemicalCell.Describe(),a.Package.Evidence);
            }
            if(a.Photovoltaic!=null)
            {
                foreach(var value in a.Photovoltaic.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.PhotovoltaicModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","carrier-depletion-photovoltaic","",null,a.Photovoltaic.Describe(),a.Package.Evidence);
            }
            if(a.ShuntReference!=null)
            {
                foreach(var value in a.ShuntReference.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ShuntReferenceModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","depletion-avalanche-shunt-reference","",null,a.ShuntReference.Describe(),a.Package.Evidence);
            }
            if(a.MovingCoil!=null)
            {
                foreach(var value in a.MovingCoil.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.MovingCoilModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","reciprocal-moving-coil","",null,a.MovingCoil.Describe(),a.Package.Evidence);
            }
            if(a.Thermoelectric!=null)
            {
                foreach(var value in a.Thermoelectric.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ThermoelectricModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","reciprocal-two-face-thermoelectric","",null,a.Thermoelectric.Describe(),a.Package.Evidence);
            }
            if(a.WeightedDac!=null)
            {
                foreach(var value in a.WeightedDac.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.WeightedDacModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","finite-five-gate-weighted-dac","",null,a.WeightedDac.Describe(),a.Package.Evidence);
            }
            if(a.Multiplexer!=null)
            {
                foreach(var value in a.Multiplexer.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.AnalogMultiplexerModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","finite-gate-analog-mux","",null,a.Multiplexer.Describe(),a.Package.Evidence);
            }
            if(a.OpticalCoupler!=null)
            {
                foreach(var value in a.OpticalCoupler.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.OpticalCouplerModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","two-die-optical-coupler","",null,a.OpticalCoupler.Describe(),a.Package.Evidence);
            }
            if(a.DifferentialLink!=null)
            {
                foreach(var value in a.DifferentialLink.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.DifferentialLinkModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","differential-link","",null,a.DifferentialLink.Describe(),a.Package.Evidence);
            }
            if(a.ChargePump!=null)
            {
                foreach(var value in a.ChargePump.Inputs.Export())
                    Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","autonomous-charge-pump","",null,a.ChargePump.Describe(),a.Package.Evidence);
            }
            if(a.Motor!=null)
            {
                foreach(var value in a.Motor.Model.Inputs.Export())
                    Parameter(value,BrushMotorModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                foreach(var value in a.Motor.Model.Load.Inputs.Export())
                    Add("shaft-load",value.Name,value.Unit,value.Typ,MotorShaftLoad.Rules.Single(r=>r.Key==value.Name).Meaning,value.Provenance);
                foreach(var value in a.Motor.Body.Inputs.Export())
                    Add("motor-body",value.Name,value.Unit,value.Typ,BrushMotorBody.Rules.Single(r=>r.Key==value.Name).Meaning,value.Provenance);
                Add("model-contract","brush-motor","",null,a.Motor.Model.Describe(),a.Package.Evidence);
            }
            if(a.GeneralIc!=null)
            {
                foreach(var value in a.GeneralIc.Inputs.Export()) Parameter(value,a.GeneralIc.EffectiveRules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","general-ic","",null,a.GeneralIc.Describe(),a.Package.Evidence);
            }
            if(a.LinearPass!=null)
            {
                foreach(var value in a.LinearPass.Inputs.Export()) Parameter(value,Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassIcModel.Rules.Single(r=>r.Key==value.Name).Meaning);
                Add("model-contract","linear-pass","",null,a.LinearPass.Describe(),a.Package.Evidence);
            }
            var body=a.Package;
            Add("physical","body-material","",null,body.BodyMaterial,body.Evidence);
            Add("physical","lead-material","",null,body.LeadMaterial,body.Evidence);
            Add("physical","length","m",body.Length,"Independent external body length",body.Evidence);
            Add("physical","width","m",body.Width,"Independent external body width",body.Evidence);
            Add("physical","height","m",body.Height,"Independent external body height",body.Evidence);
            foreach(var pin in body.Pins)
            {
                Add("physical",pin.Id+".anchor-x","m",pin.Anchor.X,"Body lead anchor",body.Evidence);
                Add("physical",pin.Id+".anchor-y","m",pin.Anchor.Y,"Body lead anchor",body.Evidence);
                Add("physical",pin.Id+".anchor-z","m",pin.Anchor.Z,"Body lead anchor",body.Evidence);
                Add("physical",pin.Id+".end-x","m",pin.End.X,"Exposed electrical endpoint on node "+p.Node(pin.Id),body.Evidence);
                Add("physical",pin.Id+".end-y","m",pin.End.Y,"Exposed electrical endpoint on node "+p.Node(pin.Id),body.Evidence);
                Add("physical",pin.Id+".end-z","m",pin.End.Z,"Exposed electrical endpoint on node "+p.Node(pin.Id),body.Evidence);
                Add("physical",pin.Id+".lead-radius","m",pin.Radius,"Declared lead geometry; not a resistance inference",body.Evidence);
            }
            if(a.Instrumentation!=null)
            {
                foreach(var parameter in a.Instrumentation.Inputs.Export())
                    Parameter(parameter,ThreeStageInstrumentationModel.Rules.Single(r=>r.Key==parameter.Name).Meaning);
                Add("model-contract","law","",null,ThreeStageInstrumentationModel.Law,body.Evidence);
                Add("model-contract","independent-stage-contract","",null,a.Instrumentation.Describe(),body.Evidence);
            }
            if(a.Semiconductor!=null)
            {
                foreach(var parameter in a.Semiconductor.Model.Parameters) Parameter(parameter,"Retained constitutive coefficient; not a manufacturer min/typ/max limit");
                var package=a.Semiconductor.Package;
                Add("physical","tab-terminal-index","1",package.TabTerminalIndex,"Null means no declared electrical tab terminal",package.Provenance);
                Add("physical","tab-width","m",package.TabWidthMetres,"Independent tab width",package.Provenance);
                Add("physical","tab-height","m",package.TabHeightMetres,"Independent tab extension",package.Provenance);
                Add("physical","tab-thickness","m",package.TabThicknessMetres,"Independent tab thickness",package.Provenance);
            }
            if(a.Transformer!=null)
                foreach(var parameter in a.Transformer.Parameters) Parameter(parameter,"Retained construction coefficient; winding temperature is imposed, saturation refused");
            if(a.Switch!=null)
            {
                foreach(var parameter in a.Switch.Assembly.Electrical.Parameters) Parameter(parameter,"Prescribed contact/actuation law; not an arc, wear or force solve");
                foreach(var edge in a.Switch.Plan.Edges)
                    Add("prescribed-event",edge.Id,"s",edge.Seconds,edge.RouteId+" closed-after="+edge.ClosedAfter+" bounce="+edge.IsBounce,a.Switch.Assembly.Physical.Provenance);
            }
            if(a.Potentiometer!=null)
            {
                foreach(var parameter in a.Potentiometer.Parameters) Parameter(parameter,"Independent manual track/contact law");
                var b=a.PotentiometerBody;
                Add("physical","actuator-height","m",b.ActuatorHeight,"Separate moving shaft/slider height",b.Provenance);
                Add("physical","actuator-width","m",b.ActuatorWidth,"Separate moving shaft/slider width",b.Provenance);
                Add("physical","travel","m",b.Travel,"Prescribed slider travel, no force integration",b.Provenance);
                Add("physical","sweep","rad",b.SweepRadians,"Prescribed rotary sweep",b.Provenance);
            }
            if(a.Lamp!=null)
            {
                var m=a.Lamp;
                void M(string key,string unit,double value,string meaning) => Add("electrothermal",key,unit,value,meaning,m.Provenance);
                M("reference-resistance","ohm",m.ReferenceOhms,"Filament resistance at reference temperature");
                M("reference-temperature","K",m.ReferenceKelvin,"Electrical reference temperature");
                M("alpha","1/K",m.AlphaPerKelvin,"Explicit linear resistivity law");
                M("capacity","J/K",m.HeatCapacityJoulesPerKelvin,"Lumped constant filament heat capacity");
                M("support-conduction","W/K",m.ConductionWattsPerKelvin,"Linear support loss coefficient");
                M("radiating-area","m2",m.FilamentAreaSquareMetres,"Electrical/thermal area; not inferred from display coil");
                M("emissivity","1",m.Emissivity,"Gray-body approximation");
                M("minimum-temperature","K",m.MinimumKelvin,"Model boundary, not safety rating");
                M("maximum-temperature","K",m.MaximumKelvin,"Model boundary, no evaporation law");
                M("maximum-current","A",m.MaximumAbsAmps,"Model boundary, no fuse/melting substitution");
                M("transmission","1",m.EnvelopeTransmission,"Gray radiation transmission, not calibrated luminous efficacy");
                var b=a.LampBody;
                void B(string key,string unit,double value) => Add("physical",key,unit,value,"Independent display geometry; not a thermal coefficient",b.Provenance);
                B("bulb-radius","m",b.BulbRadius);
                B("bulb-height","m",b.BulbHeight);
                B("base-radius","m",b.BaseRadius);
                B("base-height","m",b.BaseHeight);
                B("filament-span","m",b.FilamentSpan);
                B("coil-radius","m",b.FilamentCoilRadius);
                B("wire-radius","m",b.WireRadius);
                B("display-turns","1",b.DisplayCoilTurns);
            }
            if(a.Amplifier!=null)
            {
                var m=a.Amplifier;
                void M(string key,string unit,double value) => Add("electrical",key,unit,value,"General single-pole macro coefficient; not instrumentation/high-speed substitution",m.Provenance);
                M("open-loop-gain","1",m.DcOpenLoopGain);
                M("pole","Hz",m.DominantPoleHz);
                M("slew","V/s",m.SlewVoltsPerSecond);
                M("output-resistance","ohm",m.OutputOhms);
                M("output-compliance","A",m.OutputLimitAmps);
                M("differential-input-resistance","ohm",m.InputDifferentialOhms);
                M("offset","V",m.InputOffsetVolts);
                M("quiescent-current","A",m.QuiescentAmps);
                M("minimum-supply","V",m.MinimumSupplyVolts);
                M("maximum-supply","V",m.MaximumSupplyVolts);
                M("output-headroom","V",m.OutputHeadroomVolts);
                M("input-headroom","V",m.InputHeadroomVolts);
            }
            if(a.DigitalPot!=null)
            {
                var m=a.DigitalPot;
                void M(string key,string unit,double value) => Add("digital-ic",key,unit,value,"Educational volatile IC; explicit toy SPI protocol, not a manufacturer command set",m.Provenance);
                M("codes","1",m.Codes);
                M("power-on-code","1",m.PowerOnCode);
                M("track","ohm",m.TrackOhms);
                M("contact","ohm",m.WiperOhms);
                M("end","ohm",m.EndOhms);
                M("off","ohm",m.OffOhms);
                M("minimum-supply","V",m.MinimumSupplyVolts);
                M("maximum-supply","V",m.MaximumSupplyVolts);
                M("quiescent","A",m.QuiescentAmps);
                M("maximum-analog-current","A",m.MaximumAnalogAmps);
                M("maximum-track-power","W",m.MaximumTrackWatts);
                M("minimum-clock-half-period","s",m.MinimumClockHalfPeriodSeconds);
                M("data-setup","s",m.DataSetupSeconds);
            }
            foreach(var drive in new[] {p.Drive,p.Environment})
                if(drive.Timeline!=null)
                    foreach(var edge in drive.Timeline.Edges) Add("source-timeline","edge-after-"+edge.Seconds.ToString("G17",CultureInfo.InvariantCulture),"model-specific SI",edge.ValueAfter,"Explicit scheduled right-sided source value",drive.Evidence);
            return rows.AsReadOnly();
        }
        public static string Csv(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var text=new StringBuilder("component,inventory,key,unit,exact_assumption,meaning,source_kind,reference,page,revision,uncertainty_percent\n");
            foreach(var part in document.Components.Where(p=>p.Analog!=null))
                foreach(var row in Rows(part))
                {
                    string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
                    string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
                    var fields=new[] {row.Component,row.Inventory,row.Key,row.Unit,N(row.Value),row.Meaning,row.Source.Source.ToString(),row.Source.Reference,row.Source.PageOrFigure,row.Source.Revision,N(row.Source.UncertaintyPct)};
                    text.AppendLine(string.Join(",",fields.Select(Q)));
                }
            return text.ToString();
        }
        public static string Describe(AssemblyComponent part)
        {
            var text=new StringBuilder(part.Id+" / "+part.FamilyName+"\n");
            foreach(string pin in AssemblyAnalogGeometry.DescribePins(part.Analog)) text.AppendLine(pin);
            foreach(var row in Rows(part))
                text.Append(row.Inventory).Append(" | ").Append(row.Key).Append(" = ").Append(row.Value?.ToString("G9",CultureInfo.InvariantCulture)??"Unknown/not numeric").Append(' ').Append(row.Unit).Append(" | ").Append(row.Meaning).Append(" | ").AppendLine(row.Source.ToString());
            return text.ToString();
        }
    }
}
