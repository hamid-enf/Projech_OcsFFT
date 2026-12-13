using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FilmRollVoltagePoint
    {
        public double ImposedInternalVolts { get; internal set; }
        public double ChargeCoulombs { get; internal set; }
        public double FieldEnergyJoules { get; internal set; }
        public double LocalFieldProxyVoltsPerMetre { get; internal set; }
    }
    public sealed class FilmRollFrequencyPoint
    {
        public double FrequencyHz { get; internal set; }
        public double ImposedCapacitiveRmsVolts { get; internal set; }
        public double IdealMainRmsCurrentAmps { get; internal set; }
        public double FoilLossWatts { get; internal set; }
        public double TerminationLossWatts { get; internal set; }
        public double SeriesResistanceOhms { get; internal set; }
        public double MainReactanceMagnitudeOhms { get; internal set; }
        public double MainSeriesLossTangent { get; internal set; }
    }
    public sealed class FilmRollTurnDesign
    {
        public int Turns { get; internal set; }
        public bool Supported { get; internal set; }
        public double? CapacitanceFarads { get; internal set; }
        public double? ResistanceOhms { get; internal set; }
        public double? OutsideRadiusMetres { get; internal set; }
        public string Limit { get; internal set; }
    }
    public sealed class FilmRollCharacteristic
    {
        public FilmRollGeometry Geometry { get; }
        public IReadOnlyList<FilmRollVoltagePoint> VoltagePoints { get; }
        public IReadOnlyList<FilmRollFrequencyPoint> FrequencyPoints { get; }
        public IReadOnlyList<FilmRollTurnDesign> TurnDesigns { get; }
        public string Report { get; }
        private FilmRollCharacteristic(PartTemplate template,PartValue value,double maximumVoltage,double rmsVoltage,int count)
        {
            if(template==null||value?.Passive?.FilmRoll==null||value.SourceDefinition!=null)
                throw new ArgumentException("Film characteristic requires a configured unsourced roll and physical template.");
            if(!double.IsFinite(maximumVoltage)||maximumVoltage<=0||maximumVoltage>1e4||!double.IsFinite(rmsVoltage)||rmsVoltage<0||rmsVoltage>1e4||count<3||count>513)
                throw new ArgumentException("Bounded finite imposed voltages and 3 .. 513 samples required; these numeric bounds are not device ratings.");
            var model=value.Passive.FilmRoll;
            model.ValidateDefinition(template.Definition.Value);
            model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]);
            Geometry=FilmRollGeometry.Create(model,template.Footprint);
            var voltage=new List<FilmRollVoltagePoint>();
            var frequencies=new List<FilmRollFrequencyPoint>();
            double capacitance=model.CapacitanceFarads(),resistance=model.ResistanceOhms();
            var band=model.Primary().FrequencyValidity;
            double maximum=band.Max.Value;
            double minimum=Math.Max(band.Min??double.Epsilon,maximum*.001);
            for(int i=0;i<count;i++)
            {
                double v=-maximumVoltage+2*maximumVoltage*i/(count-1);
                voltage.Add(new FilmRollVoltagePoint
                {
                    ImposedInternalVolts=v,
                    ChargeCoulombs=capacitance*v,
                    FieldEnergyJoules=.5*capacitance*v*v,
                    LocalFieldProxyVoltsPerMetre=v/model["filmThickness"].Typ
                });
                double frequency=i==0?minimum:i==count-1?maximum:Math.Exp(Math.Log(minimum)+(Math.Log(maximum)-Math.Log(minimum))*i/(count-1));
                model.CheckFrequency(frequency);
                double omega=2*Math.PI*frequency;
                double current=omega*capacitance*rmsVoltage;
                frequencies.Add(new FilmRollFrequencyPoint
                {
                    FrequencyHz=frequency,
                    ImposedCapacitiveRmsVolts=rmsVoltage,
                    IdealMainRmsCurrentAmps=current,
                    FoilLossWatts=current*current*model.FoilResistanceSum()/3,
                    TerminationLossWatts=current*current*model["terminationResistance"].Typ,
                    SeriesResistanceOhms=resistance,
                    MainReactanceMagnitudeOhms=1/(omega*capacitance),
                    MainSeriesLossTangent=omega*capacitance*resistance
                });
            }
            VoltagePoints=voltage.AsReadOnly();
            FrequencyPoints=frequencies.AsReadOnly();
            TurnDesigns=Designs(model,template.Footprint).AsReadOnly();
            var text=new StringBuilder(model.Describe());
            text.Append("First foil length ").Append(N(model.FirstElectrodeLength)).Append(" m; second foil length ").Append(N(model.SecondElectrodeLength)).AppendLine(" m");
            text.Append("Drawn first tab ").Append(N(Geometry.FirstTabLengthMetres)).Append(" m; second tab ").Append(N(Geometry.SecondTabLengthMetres)).AppendLine(" m");
            text.AppendLine("Tab geometry is shown for connectivity, not a resistance extraction: material/contact cross section is represented by the explicit termination resistance. No end spray or all-edge electrode short is inferred.");
            text.Append("Active dielectric volume ").Append(N(Geometry.ActiveDielectricVolumeMetres3)).Append(" m3; first/second foil volume ").Append(N(Geometry.FirstFoilVolumeMetres3)).Append(" / ").Append(N(Geometry.SecondFoilVolumeMetres3)).AppendLine(" m3");
            text.AppendLine("IMPOSED INTERNAL-VOLTAGE / MAIN-CAPACITIVE-CURRENT CHARACTERISTIC, NOT ACCEPTED CIRCUIT DATA. Q=C*V and energy=C*V^2/2 refer to the linear main field. V/d is a local thin-film field proxy, not a measured maximum edge field or breakdown margin. AC rows impose RMS voltage on the internal main capacitance; I=omega*C*Vrms and I^2*ESR exclude independent absorption/leakage/terminal parasitic currents. The connected circuit must solve those branches; this preview does not substitute a terminal waveform or ripple rating.");
            Report=text.ToString();
        }
        public static FilmRollCharacteristic Create(PartTemplate template,PartValue value,double maximumVoltage=10,double rmsVoltage=1,int count=81)
        {
            return new FilmRollCharacteristic(template,value,maximumVoltage,rmsVoltage,count);
        }
        private static List<FilmRollTurnDesign> Designs(FilmRollModel model,PartFootprint footprint)
        {
            var rows=new List<FilmRollTurnDesign>();
            var provenance=new Provenance(SourceKind.UserDefined,"Independent integer film-roll design alternative, not a time-varying capacitor or tolerance distribution");
            for(int offset=-4;offset<=4;offset++)
            {
                var row=new FilmRollTurnDesign {Turns=model.Turns+offset};
                try
                {
                    var design=model.With("turns",row.Turns,provenance);
                    design.ValidatePackage(footprint);
                    row.Supported=true;
                    row.CapacitanceFarads=design.CapacitanceFarads();
                    row.ResistanceOhms=design.ResistanceOhms();
                    row.OutsideRadiusMetres=design.OuterRadius;
                    row.Limit="Independent design with retained film/foil settings and frequency ceiling";
                }
                catch(ArgumentException ex) { row.Supported=false; row.Limit=ex.Message; }
                rows.Add(row);
            }
            return rows;
        }
        public string VoltageCsv()
        {
            var text=new StringBuilder("# imposed internal main field, not accepted circuit data\ninternal_V,charge_C,field_energy_J,thin_film_field_proxy_V_per_m\n");
            foreach(var p in VoltagePoints)
                text.Append(N(p.ImposedInternalVolts)).Append(',').Append(N(p.ChargeCoulombs)).Append(',').Append(N(p.FieldEnergyJoules)).Append(',').Append(N(p.LocalFieldProxyVoltsPerMetre)).AppendLine();
            return text.ToString();
        }
        public string FrequencyCsv()
        {
            var text=new StringBuilder("# imposed main-capacitive RMS voltage; no terminal loading, absorption or leakage current included\nfrequency_Hz,internal_main_Vrms,main_Irms_A,foil_loss_W,termination_loss_W,ESR_ohm,main_reactance_ohm,main_series_loss_tangent\n");
            foreach(var p in FrequencyPoints)
                text.Append(N(p.FrequencyHz)).Append(',').Append(N(p.ImposedCapacitiveRmsVolts)).Append(',').Append(N(p.IdealMainRmsCurrentAmps)).Append(',')
                    .Append(N(p.FoilLossWatts)).Append(',').Append(N(p.TerminationLossWatts)).Append(',').Append(N(p.SeriesResistanceOhms)).Append(',')
                    .Append(N(p.MainReactanceMagnitudeOhms)).Append(',').Append(N(p.MainSeriesLossTangent)).AppendLine();
            return text.ToString();
        }
        private static string N(double value)
        {
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite film-roll characteristic output refused.");
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
