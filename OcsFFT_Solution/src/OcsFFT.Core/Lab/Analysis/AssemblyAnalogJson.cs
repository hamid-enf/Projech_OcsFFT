using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class AssemblyAnalogJson
    {
        public sealed class PinRecord
        {
            public required string Id { get; set; }
            public required double[] Anchor { get; set; }
            public required double[] End { get; set; }
            public required double Radius { get; set; }
        }
        public sealed class PackageRecord
        {
            public required string Id { get; set; }
            public required double[] Dimensions { get; set; }
            public required string BodyMaterial { get; set; }
            public required string LeadMaterial { get; set; }
            public required EvidenceRecord Evidence { get; set; }
            public required List<PinRecord> Pins { get; set; }
        }
        public sealed class EvidenceRecord
        {
            public required string Kind { get; set; }
            public required string Reference { get; set; }
            public required string Page { get; set; }
            public required string Revision { get; set; }
            public required double? Uncertainty { get; set; }
        }
        public sealed class NamedValues
        {
            public required string Id { get; set; }
            public required string Style { get; set; }
            public required Dictionary<string,double> Values { get; set; }
            public required EvidenceRecord Evidence { get; set; }
        }
        public sealed class Record
        {
            public required int Version { get; set; }
            public required string Law { get; set; }
            public required string Family { get; set; }
            public required PackageRecord Package { get; set; }
            public required string Semiconductor { get; set; }
            public required string ContactSwitch { get; set; }
            public required string Transformer { get; set; }
            public required string Potentiometer { get; set; }
            public required NamedValues PotentiometerBody { get; set; }
            public required NamedValues Lamp { get; set; }
            public required NamedValues LampBody { get; set; }
            public required NamedValues Amplifier { get; set; }
            public required NamedValues DigitalPot { get; set; }
            public string Instrumentation { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string LinearPass { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string GeneralIc { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string ChargePump { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string DifferentialLink { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string OpticalCoupler { get; set; }
            [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
            public string Electrostatic { get; set; }
            public string Piezoelectric { get; set; }
            public string ElectrochemicalCell { get; set; }
            public string Photovoltaic { get; set; }
            public string ShuntReference { get; set; }
            public string MovingCoil { get; set; }
            public string Thermoelectric { get; set; }
            public string WeightedDac { get; set; }
            public string TrackHold { get; set; }
            public string Multiplexer { get; set; }
            public string Motor { get; set; }
        }
        private const string Law="retained-analog-construction-nodal-charge-v1";
        private static readonly JsonSerializerOptions Options=new JsonSerializerOptions {
            WriteIndented=true,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            MaxDepth=20
        };
        private static EvidenceRecord Evidence(Provenance p)
        {
            if(p==null) throw new ArgumentException("Explicit attributed analog source required for export.");
            var record=new EvidenceRecord {Kind=p.Source.ToString(),Reference=p.Reference,Page=p.PageOrFigure,Revision=p.Revision,Uncertainty=p.UncertaintyPct};
            Evidence(record);
            return record;
        }
        private static Provenance Evidence(EvidenceRecord p)
        {
            if(p==null||string.IsNullOrWhiteSpace(p.Reference)||p.Reference.Length>4000||p.Page?.Length>1000||p.Revision?.Length>1000)
                throw new ArgumentException("Bounded attributed analog evidence required.");
            if(p.Uncertainty.HasValue&&(!double.IsFinite(p.Uncertainty.Value)||p.Uncertainty.Value<0||p.Uncertainty.Value>100))
                throw new ArgumentException("Finite bounded uncertainty percentage required.");
            return new Provenance(Named<SourceKind>(p.Kind),p.Reference,p.Page,p.Uncertainty,p.Revision);
        }
        private static NamedValues Values(string id,string style,Provenance evidence,params (string key,double value)[] values)
        {
            return new NamedValues {Id=id,Style=style,Evidence=Evidence(evidence),Values=values.ToDictionary(p=>p.key,p=>p.value,StringComparer.Ordinal)};
        }
        private static void Inventory(NamedValues p,string style,params string[] keys)
        {
            if(p==null||p.Values==null||p.Values.Count!=keys.Length||keys.Any(k=>!p.Values.ContainsKey(k))||p.Values.Values.Any(v=>!double.IsFinite(v)))
                throw new ArgumentException("Complete exact distinct analog coefficient inventory required.");
            if(style!=null&&p.Style!=style) throw new ArgumentException("Unknown analog submodel law.");
            Evidence(p.Evidence);
        }
        private static T Named<T>(string text) where T:struct,Enum
        {
            if(!Enum.GetNames<T>().Contains(text,StringComparer.Ordinal)) throw new ArgumentException("Unknown named analog enum; numeric aliases refused.");
            return Enum.Parse<T>(text,false);
        }
        private static double[] Point(IsolatedPackagePoint p) => new[] {p.X,p.Y,p.Z};
        private static IsolatedPackagePoint Point(double[] p)
        {
            Tuple(p,3);
            return new IsolatedPackagePoint(p[0],p[1],p[2]);
        }
        private static void Tuple(double[] values,int count)
        {
            if(values==null||values.Length!=count||values.Any(v=>!double.IsFinite(v))) throw new ArgumentException("Complete finite SI coordinate tuple required.");
        }
        public static string Write(AssemblyAnalogConstruction a)
        {
            if(a==null) throw new ArgumentNullException(nameof(a));
            var p=a.Package;
            var record=new Record {
                Version=a.Electrostatic!=null?18:a.Piezoelectric!=null?17:a.ElectrochemicalCell!=null?16:a.Photovoltaic!=null?15:a.ShuntReference!=null?14:a.MovingCoil!=null?13:a.Thermoelectric!=null?12:a.WeightedDac!=null?11:a.TrackHold!=null?10:a.Multiplexer!=null?9:a.OpticalCoupler!=null?8:a.DifferentialLink!=null?7:a.ChargePump!=null?6:a.Motor!=null?5:a.GeneralIc!=null?4:a.LinearPass!=null?3:a.Instrumentation==null?1:2,Law=Law,Family=a.Family.ToString(),
                Package=new PackageRecord {
                    Id=p.Id,Dimensions=new[] {p.Length,p.Width,p.Height},BodyMaterial=p.BodyMaterial,LeadMaterial=p.LeadMaterial,Evidence=Evidence(p.Evidence),
                    Pins=p.Pins.Select(pin=>new PinRecord {Id=pin.Id,Anchor=Point(pin.Anchor),End=Point(pin.End),Radius=pin.Radius}).ToList()
                },
                Semiconductor=a.Semiconductor==null?null:DeviceExperimentJson.Write(a.Semiconductor),
                ContactSwitch=a.Switch?.ToJson(),
                Transformer=a.Transformer==null?null:TransformerConstructionJson.Write(a.Transformer),
                Potentiometer=a.Potentiometer==null?null:PotentiometerJson.Write(a.Potentiometer),
                PotentiometerBody=WritePotBody(a.PotentiometerBody),
                Lamp=WriteLamp(a.Lamp),
                LampBody=WriteLampBody(a.LampBody),
                Amplifier=WriteAmplifier(a.Amplifier),
                DigitalPot=WriteDigital(a.DigitalPot),
                Instrumentation=a.Instrumentation==null?null:ThreeStageInstrumentationJson.Write(a.Instrumentation),
                LinearPass=a.LinearPass==null?null:LinearPassJson.Write(a.LinearPass),
                GeneralIc=a.GeneralIc==null?null:GeneralIcJson.Write(a.GeneralIc),
                Electrostatic=a.Electrostatic==null?null:ElectrostaticJson.Write(a.Electrostatic),
                Piezoelectric=a.Piezoelectric==null?null:PiezoelectricJson.Write(a.Piezoelectric),
                ElectrochemicalCell=a.ElectrochemicalCell==null?null:ElectrochemicalCellJson.Write(a.ElectrochemicalCell),
                Photovoltaic=a.Photovoltaic==null?null:PhotovoltaicJson.Write(a.Photovoltaic),
                ShuntReference=a.ShuntReference==null?null:ShuntReferenceJson.Write(a.ShuntReference),
                MovingCoil=a.MovingCoil==null?null:MovingCoilJson.Write(a.MovingCoil),
                Thermoelectric=a.Thermoelectric==null?null:ThermoelectricJson.Write(a.Thermoelectric),
                WeightedDac=a.WeightedDac==null?null:WeightedDacJson.Write(a.WeightedDac),
                TrackHold=a.TrackHold==null?null:TrackHoldJson.Write(a.TrackHold),
                Multiplexer=a.Multiplexer==null?null:MuxJson.Write(a.Multiplexer),
                OpticalCoupler=a.OpticalCoupler==null?null:OpticalCouplerJson.Write(a.OpticalCoupler),
                DifferentialLink=a.DifferentialLink==null?null:DifferentialLinkJson.Write(a.DifferentialLink),
                ChargePump=a.ChargePump==null?null:ChargePumpJson.Write(a.ChargePump),
                Motor=a.Motor==null?null:BrushMotorJson.Write(a.Motor)
            };
            string text=JsonSerializer.Serialize(record,Options);
            if(text.Length>524288) throw new ArgumentException("Analog construction exceeds strict interchange size budget.");
            return text;
        }
        private static NamedValues WritePotBody(PotentiometerPackage p)
        {
            if(p==null) return null;
            return Values(p.Id,p.Style.ToString(),p.Provenance,
                ("length",p.Length),("width",p.Width),("height",p.Height),("actuatorHeight",p.ActuatorHeight),
                ("actuatorWidth",p.ActuatorWidth),("travel",p.Travel),("sweepRadians",p.SweepRadians));
        }
        private static NamedValues WriteLamp(IncandescentLampModel m)
        {
            if(m==null) return null;
            return Values(m.Id,"linear-resistivity-gray-radiation",m.Provenance,
                ("referenceOhms",m.ReferenceOhms),("referenceKelvin",m.ReferenceKelvin),("alpha",m.AlphaPerKelvin),
                ("capacity",m.HeatCapacityJoulesPerKelvin),("conduction",m.ConductionWattsPerKelvin),("area",m.FilamentAreaSquareMetres),
                ("emissivity",m.Emissivity),("minimumKelvin",m.MinimumKelvin),("maximumKelvin",m.MaximumKelvin),
                ("maximumAmps",m.MaximumAbsAmps),("transmission",m.EnvelopeTransmission));
        }
        private static NamedValues WriteLampBody(LampPackage p)
        {
            if(p==null) return null;
            return Values(p.Id,"explicit-envelope-base-display-filament",p.Provenance,
                ("bulbRadius",p.BulbRadius),("bulbHeight",p.BulbHeight),("baseRadius",p.BaseRadius),("baseHeight",p.BaseHeight),
                ("filamentSpan",p.FilamentSpan),("coilRadius",p.FilamentCoilRadius),("wireRadius",p.WireRadius),("displayTurns",p.DisplayCoilTurns));
        }
        private static NamedValues WriteAmplifier(OperationalAmplifierModel m)
        {
            if(m==null) return null;
            return Values(m.Id,"single-pole-current-compliance",m.Provenance,
                ("gain",m.DcOpenLoopGain),("pole",m.DominantPoleHz),("slew",m.SlewVoltsPerSecond),("outputOhms",m.OutputOhms),
                ("outputLimit",m.OutputLimitAmps),("inputOhms",m.InputDifferentialOhms),("offset",m.InputOffsetVolts),("quiescent",m.QuiescentAmps),
                ("minimumSupply",m.MinimumSupplyVolts),("maximumSupply",m.MaximumSupplyVolts),("outputHeadroom",m.OutputHeadroomVolts),("inputHeadroom",m.InputHeadroomVolts));
        }
        public static AssemblyAnalogConstruction Read(string text)
        {
            if(string.IsNullOrWhiteSpace(text)||text.Length>524288) throw new ArgumentException("Bounded nonempty analog interchange document required.");
            try
            {
                using(var parsed=JsonDocument.Parse(text,new JsonDocumentOptions {MaxDepth=20})) Unique(parsed.RootElement);
                var r=JsonSerializer.Deserialize<Record>(text,Options)??throw new ArgumentException("Missing analog record.");
                if((r.Version!=1&&r.Version!=2&&r.Version!=3&&r.Version!=4&&r.Version!=5&&r.Version!=6&&r.Version!=7&&r.Version!=8&&r.Version!=9&&r.Version!=10&&r.Version!=11&&r.Version!=12&&r.Version!=13&&r.Version!=14&&r.Version!=15&&r.Version!=16&&r.Version!=17&&r.Version!=18)||r.Law!=Law) throw new ArgumentException("Unknown analog interchange law/version.");
                if(r.Package==null||r.Package.Pins==null||r.Package.Pins.Count>32||r.Package.Pins.Any(p=>p==null)) throw new ArgumentException("Complete bounded physical inventory required.");
                if((r.Version==18)!=(r.Electrostatic!=null)) throw new ArgumentException("Variable-gap electrostatic transducer requires nested format eighteen.");
                if((r.Version==17)!=(r.Piezoelectric!=null)) throw new ArgumentException("Reciprocal lossy piezoelectric transducer requires nested format seventeen.");
                if((r.Version==16)!=(r.ElectrochemicalCell!=null)) throw new ArgumentException("Finite-charge two-polarization cell requires nested format sixteen.");
                if((r.Version==15)!=(r.Photovoltaic!=null)) throw new ArgumentException("Independent carrier/depletion photovoltaic junction requires nested format fifteen.");
                if((r.Version==14)!=(r.ShuntReference!=null)) throw new ArgumentException("Independent depletion shunt reference requires nested format fourteen.");
                if((r.Version==13)!=(r.MovingCoil!=null)) throw new ArgumentException("Independent moving-coil transducer requires nested format thirteen.");
                if((r.Version==12)!=(r.Thermoelectric!=null)) throw new ArgumentException("Independent reciprocal module requires nested format twelve.");
                if((r.Version==11)!=(r.WeightedDac!=null)) throw new ArgumentException("Independent five-gate weighted DAC requires nested analog format eleven.");
                if((r.Version==10)!=(r.TrackHold!=null)) throw new ArgumentException("Independent dielectric track/hold requires nested analog format ten.");
                if((r.Version==9)!=(r.Multiplexer!=null)) throw new ArgumentException("Independent gate-charge mux requires complete nested analog format nine.");
                if((r.Version==8)!=(r.OpticalCoupler!=null)) throw new ArgumentException("Independent optical coupler requires complete nested analog format eight.");
                if((r.Version==7)!=(r.DifferentialLink!=null)) throw new ArgumentException("Independent differential link requires complete nested analog format seven.");
                if((r.Version==6)!=(r.ChargePump!=null)) throw new ArgumentException("Independent autonomous charge pump requires complete nested analog format six.");
                if((r.Version==5)!=(r.Motor!=null)) throw new ArgumentException("Motor shaft/field/thermal state requires nested analog format five; no downgrade may discard it.");
                if((r.Version==4)!=(r.GeneralIc!=null)) throw new ArgumentException("General IC hybrid state requires nested analog format four; no version downgrade may drop it.");
                if((r.Version==3)!=(r.LinearPass!=null)) throw new ArgumentException("Independent pass regulator requires nested analog format three; version downgrade cannot discard behavior.");
                if((r.Version==2)!=(r.Instrumentation!=null)) throw new ArgumentException("Three-stage instrumentation requires nested analog format two; a macro must not masquerade as its older unrelated law.");
                var p=r.Package;
                Tuple(p.Dimensions,3);
                var package=new AssemblyAnalogEnvelope(p.Id,p.Dimensions[0],p.Dimensions[1],p.Dimensions[2],p.BodyMaterial,p.LeadMaterial,Evidence(p.Evidence),
                    p.Pins.Select(pin=>new AssemblyAnalogPin(pin.Id,Point(pin.Anchor),Point(pin.End),pin.Radius)));
                return new AssemblyAnalogConstruction(Named<AssemblyAnalogFamily>(r.Family),package,
                    semiconductor:r.Semiconductor==null?null:DeviceExperimentJson.Read(r.Semiconductor),
                    contactSwitch:r.ContactSwitch==null?null:SwitchExperimentDocument.FromJson(r.ContactSwitch),
                    transformer:r.Transformer==null?null:TransformerConstructionJson.Read(r.Transformer),
                    potentiometer:r.Potentiometer==null?null:PotentiometerJson.Read(r.Potentiometer),
                    potentiometerBody:ReadPotBody(r.PotentiometerBody),lamp:ReadLamp(r.Lamp),lampBody:ReadLampBody(r.LampBody),amplifier:ReadAmplifier(r.Amplifier),digitalPot:ReadDigital(r.DigitalPot),instrumentation:r.Instrumentation==null?null:ThreeStageInstrumentationJson.Read(r.Instrumentation),linearPass:r.LinearPass==null?null:LinearPassJson.Read(r.LinearPass),generalIc:r.GeneralIc==null?null:GeneralIcJson.Read(r.GeneralIc),motor:r.Motor==null?null:BrushMotorJson.Read(r.Motor),chargePump:r.ChargePump==null?null:ChargePumpJson.Read(r.ChargePump),differentialLink:r.DifferentialLink==null?null:DifferentialLinkJson.Read(r.DifferentialLink),opticalCoupler:r.OpticalCoupler==null?null:OpticalCouplerJson.Read(r.OpticalCoupler),multiplexer:r.Multiplexer==null?null:MuxJson.Read(r.Multiplexer),trackHold:r.TrackHold==null?null:TrackHoldJson.Read(r.TrackHold),weightedDac:r.WeightedDac==null?null:WeightedDacJson.Read(r.WeightedDac),thermoelectric:r.Thermoelectric==null?null:ThermoelectricJson.Read(r.Thermoelectric),movingCoil:r.MovingCoil==null?null:MovingCoilJson.Read(r.MovingCoil),shuntReference:r.ShuntReference==null?null:ShuntReferenceJson.Read(r.ShuntReference),photovoltaic:r.Photovoltaic==null?null:PhotovoltaicJson.Read(r.Photovoltaic),electrochemicalCell:r.ElectrochemicalCell==null?null:ElectrochemicalCellJson.Read(r.ElectrochemicalCell),piezoelectric:r.Piezoelectric==null?null:PiezoelectricJson.Read(r.Piezoelectric),electrostatic:r.Electrostatic==null?null:ElectrostaticJson.Read(r.Electrostatic));
            }
            catch(JsonException ex) { throw new ArgumentException("Malformed or incomplete analog interchange JSON.",ex); }
        }
        private static PotentiometerPackage ReadPotBody(NamedValues p)
        {
            if(p==null) return null;
            Inventory(p,null,"length","width","height","actuatorHeight","actuatorWidth","travel","sweepRadians");
            var v=p.Values;
            return new PotentiometerPackage(p.Id,Named<PotentiometerBodyStyle>(p.Style),v["length"],v["width"],v["height"],v["actuatorHeight"],v["actuatorWidth"],v["travel"],v["sweepRadians"],Evidence(p.Evidence));
        }
        private static IncandescentLampModel ReadLamp(NamedValues p)
        {
            if(p==null) return null;
            Inventory(p,"linear-resistivity-gray-radiation","referenceOhms","referenceKelvin","alpha","capacity","conduction","area","emissivity","minimumKelvin","maximumKelvin","maximumAmps","transmission");
            var v=p.Values;
            return new IncandescentLampModel(p.Id,v["referenceOhms"],v["referenceKelvin"],v["alpha"],v["capacity"],v["conduction"],v["area"],v["emissivity"],v["minimumKelvin"],v["maximumKelvin"],v["maximumAmps"],v["transmission"],Evidence(p.Evidence));
        }
        private static LampPackage ReadLampBody(NamedValues p)
        {
            if(p==null) return null;
            Inventory(p,"explicit-envelope-base-display-filament","bulbRadius","bulbHeight","baseRadius","baseHeight","filamentSpan","coilRadius","wireRadius","displayTurns");
            var v=p.Values;
            if(v["displayTurns"]!=Math.Truncate(v["displayTurns"])||v["displayTurns"]<1||v["displayTurns"]>32) throw new ArgumentException("Integer bounded display-coil inventory required.");
            return new LampPackage(p.Id,v["bulbRadius"],v["bulbHeight"],v["baseRadius"],v["baseHeight"],v["filamentSpan"],v["coilRadius"],v["wireRadius"],(int)v["displayTurns"],Evidence(p.Evidence));
        }
        private static OperationalAmplifierModel ReadAmplifier(NamedValues p)
        {
            if(p==null) return null;
            Inventory(p,"single-pole-current-compliance","gain","pole","slew","outputOhms","outputLimit","inputOhms","offset","quiescent","minimumSupply","maximumSupply","outputHeadroom","inputHeadroom");
            var v=p.Values;
            return new OperationalAmplifierModel(p.Id,v["gain"],v["pole"],v["slew"],v["outputOhms"],v["outputLimit"],v["inputOhms"],v["offset"],v["quiescent"],v["minimumSupply"],v["maximumSupply"],v["outputHeadroom"],v["inputHeadroom"],Evidence(p.Evidence));
        }
        private static NamedValues WriteDigital(DigitalPotentiometerSpecification m)
        {
            if(m==null) return null;
            return Values(m.Id,"toy-spi-volatile-register",m.Provenance,
                ("codes",m.Codes),("powerOn",m.PowerOnCode),("track",m.TrackOhms),("wiper",m.WiperOhms),("end",m.EndOhms),("off",m.OffOhms),
                ("minimumSupply",m.MinimumSupplyVolts),("maximumSupply",m.MaximumSupplyVolts),("quiescent",m.QuiescentAmps),
                ("maximumAmps",m.MaximumAnalogAmps),("maximumWatts",m.MaximumTrackWatts),("halfPeriod",m.MinimumClockHalfPeriodSeconds),("setup",m.DataSetupSeconds));
        }
        private static DigitalPotentiometerSpecification ReadDigital(NamedValues p)
        {
            if(p==null) return null;
            Inventory(p,"toy-spi-volatile-register","codes","powerOn","track","wiper","end","off","minimumSupply","maximumSupply","quiescent","maximumAmps","maximumWatts","halfPeriod","setup");
            var v=p.Values;
            if(v["codes"]!=Math.Truncate(v["codes"])||v["powerOn"]!=Math.Truncate(v["powerOn"])||v["codes"]<16||v["codes"]>256||v["powerOn"]<0||v["powerOn"]>=v["codes"])
                throw new ArgumentException("Integer bounded digital register inventory required.");
            return new DigitalPotentiometerSpecification(p.Id,(int)v["codes"],(int)v["powerOn"],v["track"],v["wiper"],v["end"],v["off"],
                v["minimumSupply"],v["maximumSupply"],v["quiescent"],v["maximumAmps"],v["maximumWatts"],v["halfPeriod"],v["setup"],Evidence(p.Evidence));
        }
        private static void Unique(JsonElement element)
        {
            if(element.ValueKind==JsonValueKind.Object)
            {
                var names=new HashSet<string>(StringComparer.Ordinal);
                foreach(var property in element.EnumerateObject())
                {
                    if(!names.Add(property.Name)) throw new ArgumentException("Duplicate analog JSON field: "+property.Name);
                    Unique(property.Value);
                }
            }
            else if(element.ValueKind==JsonValueKind.Array)
                foreach(var child in element.EnumerateArray()) Unique(child);
        }
    }
}
