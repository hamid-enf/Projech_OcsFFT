using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class LayeredVoltagePoint
    {
        public double ImposedInternalVolts { get; internal set; }
        public double FieldProxyVoltsPerMetre { get; internal set; }
        public double DifferentialFarads { get; internal set; }
        public double ChargeCoulombs { get; internal set; }
        public double FieldEnergyJoules { get; internal set; }
        public double ChargeDividedByVoltageFarads { get; internal set; }
    }
    public sealed class LayeredAcPoint
    {
        public double FrequencyHz { get; internal set; }
        public double InternalBiasVolts { get; internal set; }
        public double MainDifferentialFarads { get; internal set; }
        public double ImposedInfinitesimalRmsVolts { get; internal set; }
        public double TangentCurrentRmsAmps { get; internal set; }
        public double SheetLossWatts { get; internal set; }
        public double ContactLossWatts { get; internal set; }
    }
    public sealed class LayeredGapDesign
    {
        public int Gaps { get; internal set; }
        public bool Supported { get; internal set; }
        public double? ReferenceFarads { get; internal set; }
        public double? ReferenceOhms { get; internal set; }
        public double? ThicknessMetres { get; internal set; }
        public string Interpretation { get; internal set; }
    }
    public sealed class LayeredCapacitorCharacteristic
    {
        public LayeredCapacitorGeometry Geometry { get; }
        public IReadOnlyList<LayeredVoltagePoint> VoltagePoints { get; }
        public IReadOnlyList<LayeredAcPoint> AcPoints { get; }
        public IReadOnlyList<LayeredGapDesign> GapDesigns { get; }
        public string Report { get; }
        public double AmbientCelsius { get; }
        private LayeredCapacitorCharacteristic(PartTemplate template,PartValue value,double ambient,double maximumVoltage,double bias,double rms,int count)
        {
            if(template==null||value?.Passive?.Layered==null||value.SourceDefinition!=null) throw new ArgumentException("Explicit unsourced layered construction required.");
            if(!double.IsFinite(maximumVoltage)||maximumVoltage<=0||maximumVoltage>1e4||!double.IsFinite(bias)||!double.IsFinite(rms)||rms<0||rms>1||count<3||count>513)
                throw new ArgumentException("Finite bounded imposed voltage/tangent probe and 3 .. 513 samples required; these are not ratings.");
            var passive=value.Passive;
            var model=passive.Layered;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            model.RequireMaterial(passive.Temperature,passive.NonlinearStorage);
            model.RequireResistance(passive["seriesR"]);
            model.CheckAmbient(ambient);
            Geometry=LayeredCapacitorGeometry.Create(model,template.Footprint);
            AmbientCelsius=ambient;
            var primary=passive.Temperature?.AtAmbient(value.Primary,ambient)??value.Primary;
            var storage=passive.NonlinearStorage;
            storage?.ValidateState(maximumVoltage);
            storage?.ValidateState(bias);
            double c=primary.Typ;
            double differential=storage?.Differential(c,bias)??c;
            var voltage=new List<LayeredVoltagePoint>();
            var ac=new List<LayeredAcPoint>();
            var band=primary.FrequencyValidity;
            double high=band.Max.Value,low=Math.Max(band.Min.Value,high*.001);
            for(int i=0;i<count;i++)
            {
                double v=-maximumVoltage+2*maximumVoltage*i/(count-1);
                double charge=storage?.Storage(c,v)??c*v;
                double cd=storage?.Differential(c,v)??c;
                voltage.Add(new LayeredVoltagePoint
                {
                    ImposedInternalVolts=v,FieldProxyVoltsPerMetre=v/model["dielectricThickness"].Typ,
                    DifferentialFarads=cd,ChargeCoulombs=charge,FieldEnergyJoules=storage?.Energy(c,v)??.5*c*v*v,
                    ChargeDividedByVoltageFarads=v==0?cd:charge/v
                });
                double f=i==0?low:i==count-1?high:Math.Exp(Math.Log(low)+(Math.Log(high)-Math.Log(low))*i/(count-1));
                model.CheckFrequency(f);
                double current=2*Math.PI*f*differential*rms;
                ac.Add(new LayeredAcPoint
                {
                    FrequencyHz=f,InternalBiasVolts=bias,MainDifferentialFarads=differential,ImposedInfinitesimalRmsVolts=rms,
                    TangentCurrentRmsAmps=current,SheetLossWatts=current*current*model.ElectrodeLossOhms,
                    ContactLossWatts=current*current*model["contactResistance"].Typ
                });
            }
            VoltagePoints=voltage.AsReadOnly();
            AcPoints=ac.AsReadOnly();
            GapDesigns=Designs(model,template.Footprint).AsReadOnly();
            var text=new StringBuilder(model.Describe());
            text.Append("Imposed ambient ").Append(N(ambient)).Append(" C; reference-at-ambient C ").Append(N(c)).AppendLine(" F");
            text.Append("Active dielectric volume ").Append(N(Geometry.DielectricVolume)).Append(" m3; electrode volume ").Append(N(Geometry.ElectrodeVolume)).AppendLine(" m3");
            text.AppendLine("IMPOSED INTERNAL FIELD CHARACTERISTICS, NOT ACCEPTED CIRCUIT DATA. Differential dQ/dV and Q/V are different observables for a nonlinear dielectric. Energy integrates V*dQ, not one-half of differential capacitance times voltage squared. Field is the uniform-gap V/d proxy, not peak edge field or a safe-voltage margin.");
            text.AppendLine("AC rows are a local tangent normalized to an imposed infinitesimal RMS probe at the stated internal bias. A finite large signal is not solved by scaling these rows. Sheet/contact I-squared-R uses only this main tangent current; connected leakage, absorption, lead inductance and their currents remain in the actual equivalent network.");
            text.AppendLine("Neighboring integer gap rows are separate independent designs with the same remaining settings, not a moving layer count or manufactured tolerance. Geometry and materials are fixed during each run.");
            Report=text.ToString();
        }
        public static LayeredCapacitorCharacteristic Create(PartTemplate template,PartValue value,double ambient=25,double maximumVoltage=1,double bias=0,double rms=.001,int count=81)
        {
            return new LayeredCapacitorCharacteristic(template,value,ambient,maximumVoltage,bias,rms,count);
        }
        private static List<LayeredGapDesign> Designs(LayeredCapacitorModel model,PartFootprint footprint)
        {
            var rows=new List<LayeredGapDesign>();
            var provenance=new Provenance(SourceKind.UserDefined,"Independent complete-gap design alternative; original circuit unchanged");
            for(int offset=-3;offset<=3;offset++)
            {
                var row=new LayeredGapDesign {Gaps=model.Gaps+offset};
                try
                {
                    var candidate=model.With("gaps",row.Gaps,provenance);
                    candidate.ValidatePackage(footprint);
                    row.Supported=true;
                    row.ReferenceFarads=candidate.CapacitanceFarads;
                    row.ReferenceOhms=candidate.ResistanceOhms;
                    row.ThicknessMetres=candidate.StackThickness;
                    row.Interpretation="Independent legal package/material design";
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { row.Interpretation=ex.Message; }
                rows.Add(row);
            }
            return rows;
        }
        public string VoltageCsv()
        {
            var text=new StringBuilder("# imposed internal voltage; no accepted trajectory or breakdown qualification\ninternal_V,conditional_field_V_per_m,differential_F,charge_C,field_energy_J,Q_divided_by_V_F\n");
            foreach(var row in VoltagePoints)
                text.Append(N(row.ImposedInternalVolts)).Append(',').Append(N(row.FieldProxyVoltsPerMetre)).Append(',').Append(N(row.DifferentialFarads)).Append(',')
                    .Append(N(row.ChargeCoulombs)).Append(',').Append(N(row.FieldEnergyJoules)).Append(',').Append(N(row.ChargeDividedByVoltageFarads)).AppendLine();
            return text.ToString();
        }
        public string AcCsv()
        {
            var text=new StringBuilder("# imposed infinitesimal main-field tangent; excludes independent parasitic branch currents\nfrequency_Hz,internal_bias_V,differential_F,probe_Vrms,main_tangent_Arms,sheet_loss_W,contact_loss_W\n");
            foreach(var row in AcPoints)
                text.Append(N(row.FrequencyHz)).Append(',').Append(N(row.InternalBiasVolts)).Append(',').Append(N(row.MainDifferentialFarads)).Append(',')
                    .Append(N(row.ImposedInfinitesimalRmsVolts)).Append(',').Append(N(row.TangentCurrentRmsAmps)).Append(',').Append(N(row.SheetLossWatts)).Append(',').Append(N(row.ContactLossWatts)).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
