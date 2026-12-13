using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OxideVoltagePoint
    {
        public double ImposedInternalVolts { get; internal set; }
        public bool ReversePolarity { get; internal set; }
        public double ChargeCoulombs { get; internal set; }
        public double FieldEnergyJoules { get; internal set; }
        public double OxideFieldProxy { get; internal set; }
        public double LeakageAmps { get; internal set; }
        public double LeakageWatts { get; internal set; }
    }
    public sealed class OxideFrequencyPoint
    {
        public double FrequencyHz { get; internal set; }
        public double ImposedMainRmsVolts { get; internal set; }
        public double MainCapacitiveRmsAmps { get; internal set; }
        public double InternalLeakageRmsAmps { get; internal set; }
        public double ConditionalSeriesRmsAmps { get; internal set; }
        public double TransportLossWatts { get; internal set; }
        public double CollectorLossWatts { get; internal set; }
        public double ContactLossWatts { get; internal set; }
        public double OxideLeakageLossWatts { get; internal set; }
    }
    public sealed class OxideDesignPoint
    {
        public string Parameter { get; internal set; }
        public double Multiplier { get; internal set; }
        public bool Supported { get; internal set; }
        public double? CapacitanceFarads { get; internal set; }
        public double? ResistanceOhms { get; internal set; }
        public double? LeakageOhms { get; internal set; }
        public string Limit { get; internal set; }
    }
    public sealed class OxideRelaxationPoint
    {
        public double ConditionalSeconds { get; internal set; }
        public double TimeConstants { get; internal set; }
        public double InternalVoltage { get; internal set; }
        public double StoredChargeCoulombs { get; internal set; }
        public double StoredEnergyJoules { get; internal set; }
        public double InstantaneousLeakageWatts { get; internal set; }
        public double IntegratedLeakageEnergyJoules { get; internal set; }
    }
    public sealed class OxideCapacitorCharacteristic
    {
        public OxideCapacitorGeometry Geometry { get; }
        public IReadOnlyList<OxideVoltagePoint> VoltagePoints { get; }
        public IReadOnlyList<OxideFrequencyPoint> FrequencyPoints { get; }
        public IReadOnlyList<OxideDesignPoint> Designs { get; }
        public IReadOnlyList<OxideRelaxationPoint> RelaxationPoints { get; }
        public string Report { get; }
        private OxideCapacitorCharacteristic(PartTemplate template,PartValue value,double maximum,double rms,int count)
        {
            if(template==null||value?.Passive?.Oxide==null||value.SourceDefinition!=null) throw new ArgumentException("Configured unsourced oxide capacitor required.");
            if(!double.IsFinite(maximum)||maximum<=0||maximum>1000||!double.IsFinite(rms)||rms<0||rms>100||count<3||count>513)
                throw new ArgumentException("Bounded finite imposed voltages and 3 .. 513 samples required; numeric limits are not safety ratings.");
            var model=value.Passive.Oxide;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]); model.RequireLeakage(value.Passive["parallelR"]);
            Geometry=OxideCapacitorGeometry.Create(model,template.Footprint);
            var voltage=new List<OxideVoltagePoint>(); var frequencies=new List<OxideFrequencyPoint>();
            var band=model.Primary().FrequencyValidity;
            double high=band.Max.Value,low=Math.Max(band.Min.Value,high*.001);
            for(int i=0;i<count;i++)
            {
                double v=-maximum+2*maximum*i/(count-1);
                voltage.Add(new OxideVoltagePoint {
                    ImposedInternalVolts=v,ReversePolarity=v<0,ChargeCoulombs=model.CapacitanceFarads*v,
                    FieldEnergyJoules=.5*model.CapacitanceFarads*v*v,OxideFieldProxy=v/model["oxideThickness"].Typ,
                    LeakageAmps=v/model.LeakageOhms,LeakageWatts=v*v/model.LeakageOhms
                });
                double f=i==0?low:i==count-1?high:Math.Exp(Math.Log(low)+(Math.Log(high)-Math.Log(low))*i/(count-1));
                model.CheckFrequency(f);
                double capacitive=2*Math.PI*f*model.CapacitanceFarads*rms,leak=rms/model.LeakageOhms;
                double squared=capacitive*capacitive+leak*leak;
                frequencies.Add(new OxideFrequencyPoint {
                    FrequencyHz=f,ImposedMainRmsVolts=rms,MainCapacitiveRmsAmps=capacitive,InternalLeakageRmsAmps=leak,
                    ConditionalSeriesRmsAmps=Math.Sqrt(squared),TransportLossWatts=squared*model.TransportResistance,
                    CollectorLossWatts=squared*model.CollectorResistance,ContactLossWatts=squared*model["contactResistance"].Typ,
                    OxideLeakageLossWatts=rms*rms/model.LeakageOhms
                });
            }
            VoltagePoints=voltage.AsReadOnly(); FrequencyPoints=frequencies.AsReadOnly();
            Designs=Alternatives(model,template.Footprint).AsReadOnly();
            var relaxation=new List<OxideRelaxationPoint>();
            foreach(double ratio in new[] {0,.1,.25,.5,1,2,3,5,10})
            {
                double decay=Math.Exp(-ratio),v=maximum*decay;
                relaxation.Add(new OxideRelaxationPoint {
                    ConditionalSeconds=ratio*model.IsolatedOxideTimeConstantSeconds,TimeConstants=ratio,InternalVoltage=v,
                    StoredChargeCoulombs=model.CapacitanceFarads*v,StoredEnergyJoules=.5*model.CapacitanceFarads*v*v,
                    InstantaneousLeakageWatts=v*v/model.LeakageOhms,
                    IntegratedLeakageEnergyJoules=.5*model.CapacitanceFarads*maximum*maximum*(1-decay*decay)
                });
            }
            RelaxationPoints=relaxation.AsReadOnly();
            var text=new StringBuilder(model.Describe());
            text.AppendLine(Geometry.DisplayConvention);
            text.Append("Effective oxide volume ").Append(N(Geometry.ApproximateOxideVolume)).Append(" m3; conducting-phase volume proxy ").Append(N(Geometry.EffectiveConductingVolume)).AppendLine(" m3");
            text.AppendLine("IMPOSED INTERNAL-VOLTAGE CHARACTERISTIC, NOT ACCEPTED CIRCUIT DATA. Negative rows explicitly show only the linear mathematical extrapolation and observed reverse polarity; they do not validate reverse operation or simulate formation/damage. V/d is a uniform oxide field proxy, not measured maximum pore-edge field.");
            text.AppendLine("AC rows impose RMS voltage across internal C and oxide leakage. Capacitive and leakage currents are quadrature components; their squared magnitudes add for conditional series I-squared-R. Independent absorption/terminal-shunt branches are excluded. Actual connected-circuit series current must be read from its accepted branch, not replaced by this imposed preview.");
            text.AppendLine("Design multipliers perturb one retained material/geometry input at a time while preserving all other settings and guards. They are separate static designs, not a manufactured tolerance distribution or a moving electrochemical state.");
            text.AppendLine("ISOLATED MAIN C / OXIDE-LEAKAGE RELAXATION: V(t)=Vinitial*exp(-t/(Roxide*C)). Tau=epsilon0*epsilonR*oxideResistivity, independent of active area/thickness under this homogeneous linear leakage law. This conditional analytic table omits absorption, ESR redistribution, terminal branches and every external circuit. Its integrated leakage energy is not a balance of the connected simulation or a lifetime prediction.");
            Report=text.ToString();
        }
        public static OxideCapacitorCharacteristic Create(PartTemplate template,PartValue value,double maximumVoltage=1,double rmsVoltage=.1,int count=81)
        {
            return new OxideCapacitorCharacteristic(template,value,maximumVoltage,rmsVoltage,count);
        }
        private static List<OxideDesignPoint> Alternatives(OxideCapacitorModel model,PartFootprint footprint)
        {
            var rows=new List<OxideDesignPoint>();
            var provenance=new Provenance(SourceKind.UserDefined,"Independent effective oxide design perturbation, not a temporal pore/formation model");
            foreach(string key in new[] {"oxideThickness",model.IsPellet?"surfaceDensity":"surfaceEnhancement","transportResistivity"})
                foreach(double scale in new[] {.8,1,1.2})
                {
                    var row=new OxideDesignPoint {Parameter=key,Multiplier=scale};
                    try
                    {
                        var candidate=model.With(key,model[key].Typ*scale,provenance); candidate.ValidatePackage(footprint);
                        row.Supported=true; row.CapacitanceFarads=candidate.CapacitanceFarads;
                        row.ResistanceOhms=candidate.ResistanceOhms; row.LeakageOhms=candidate.LeakageOhms;
                        row.Limit="Independent legal construction/material design";
                    }
                    catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { row.Limit=ex.Message; }
                    rows.Add(row);
                }
            return rows;
        }
        public string VoltageCsv()
        {
            var text=new StringBuilder("# imposed internal voltage; negative rows are not validated reverse operation\ninternal_V,reverse_polarity,charge_C,field_J,conditional_field_V_per_m,leakage_A,leakage_W\n");
            foreach(var p in VoltagePoints) text.Append(N(p.ImposedInternalVolts)).Append(',').Append(p.ReversePolarity?"true":"false").Append(',')
                .Append(N(p.ChargeCoulombs)).Append(',').Append(N(p.FieldEnergyJoules)).Append(',').Append(N(p.OxideFieldProxy)).Append(',').Append(N(p.LeakageAmps)).Append(',').Append(N(p.LeakageWatts)).AppendLine();
            return text.ToString();
        }
        public string FrequencyCsv()
        {
            var text=new StringBuilder("# imposed C plus internal leakage; excludes independent absorption/terminal-shunt currents\nfrequency_Hz,internal_Vrms,capacitive_Arms,leakage_Arms,conditional_series_Arms,transport_W,collector_W,contact_W,oxide_leakage_W\n");
            foreach(var p in FrequencyPoints) text.Append(N(p.FrequencyHz)).Append(',').Append(N(p.ImposedMainRmsVolts)).Append(',').Append(N(p.MainCapacitiveRmsAmps)).Append(',')
                .Append(N(p.InternalLeakageRmsAmps)).Append(',').Append(N(p.ConditionalSeriesRmsAmps)).Append(',').Append(N(p.TransportLossWatts)).Append(',')
                .Append(N(p.CollectorLossWatts)).Append(',').Append(N(p.ContactLossWatts)).Append(',').Append(N(p.OxideLeakageLossWatts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
