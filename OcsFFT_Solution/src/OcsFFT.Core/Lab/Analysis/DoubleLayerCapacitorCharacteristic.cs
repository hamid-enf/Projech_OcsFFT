using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DoubleLayerVoltagePoint
    {
        public double ImposedTerminalStorageVolts { get; internal set; }
        public double CompatibleSeriesChargeCoulombs { get; internal set; }
        public double ConditionalCellVolts { get; internal set; }
        public double ConditionalPositiveInterfaceVolts { get; internal set; }
        public double ConditionalNegativeInterfaceVolts { get; internal set; }
        public double StoredEnergyJoules { get; internal set; }
        public double SummedInterfaceEnergyJoules { get; internal set; }
        public double InternalLeakageAmps { get; internal set; }
        public bool ReversePolarity { get; internal set; }
    }
    public sealed class DoubleLayerFrequencyPoint
    {
        public double FrequencyHz { get; internal set; }
        public double ImposedStorageRmsVolts { get; internal set; }
        public double CapacitiveRmsAmps { get; internal set; }
        public double LeakageRmsAmps { get; internal set; }
        public double ConditionalSeriesRmsAmps { get; internal set; }
        public double AllCellsIonicLossWatts { get; internal set; }
        public double AllCellsCollectorLossWatts { get; internal set; }
        public double AllCellsContactLossWatts { get; internal set; }
        public double InternalLeakageLossWatts { get; internal set; }
    }
    public sealed class DoubleLayerDesignPoint
    {
        public int Turns { get; internal set; }
        public bool Supported { get; internal set; }
        public double? AggregateFarads { get; internal set; }
        public double? AggregateEsrOhms { get; internal set; }
        public double? AggregateLeakageOhms { get; internal set; }
        public string Interpretation { get; internal set; }
    }
    public sealed class DoubleLayerRelaxationPoint
    {
        public double TimeConstants { get; internal set; }
        public double ConditionalSeconds { get; internal set; }
        public double AggregateStorageVolts { get; internal set; }
        public double CompatibleSeriesChargeCoulombs { get; internal set; }
        public double StoredEnergyJoules { get; internal set; }
        public double IntegratedLeakageJoules { get; internal set; }
    }
    public sealed class DoubleLayerCapacitorCharacteristic
    {
        public DoubleLayerCapacitorGeometry Geometry { get; }
        public IReadOnlyList<DoubleLayerVoltagePoint> VoltagePoints { get; }
        public IReadOnlyList<DoubleLayerFrequencyPoint> FrequencyPoints { get; }
        public IReadOnlyList<DoubleLayerDesignPoint> Designs { get; }
        public IReadOnlyList<DoubleLayerRelaxationPoint> RelaxationPoints { get; }
        public string Report { get; }
        private DoubleLayerCapacitorCharacteristic(PartTemplate template,PartValue value,double maximum,double rms,int count)
        {
            if(template==null||value?.Passive?.DoubleLayer==null||value.SourceDefinition!=null) throw new ArgumentException("Explicit unsourced double-layer construction required.");
            if(!double.IsFinite(maximum)||maximum<=0||maximum>100||!double.IsFinite(rms)||rms<0||rms>10||count<3||count>513)
                throw new ArgumentException("Finite bounded imposed storage voltages and 3 .. 513 samples required; numeric limits are not safety ratings.");
            var model=value.Passive.DoubleLayer;
            model.ValidateDefinition(template.Definition.Value); model.ValidatePrimary(value.Primary);
            model.RequireResistance(value.Passive["seriesR"]); model.RequireLeakage(value.Passive["parallelR"]);
            Geometry=DoubleLayerCapacitorGeometry.Create(model,template.Footprint);
            var voltage=new List<DoubleLayerVoltagePoint>(); var frequency=new List<DoubleLayerFrequencyPoint>();
            var band=model.Primary().FrequencyValidity;
            double high=band.Max.Value,low=Math.Max(band.Min.Value,high*.001);
            for(int i=0;i<count;i++)
            {
                double v=-maximum+2*maximum*i/(count-1),q=model.CapacitanceFarads*v;
                double vp=q/model.PositiveInterfaceFarads,vn=q/model.NegativeInterfaceFarads;
                voltage.Add(new DoubleLayerVoltagePoint {
                    ImposedTerminalStorageVolts=v,CompatibleSeriesChargeCoulombs=q,ConditionalCellVolts=v/model.CellCount,
                    ConditionalPositiveInterfaceVolts=vp,ConditionalNegativeInterfaceVolts=vn,StoredEnergyJoules=.5*model.CapacitanceFarads*v*v,
                    SummedInterfaceEnergyJoules=model.CellCount*.5*(model.PositiveInterfaceFarads*vp*vp+model.NegativeInterfaceFarads*vn*vn),
                    InternalLeakageAmps=v/model.LeakageOhms,ReversePolarity=v<0
                });
                double f=i==0?low:i==count-1?high:Math.Exp(Math.Log(low)+(Math.Log(high)-Math.Log(low))*i/(count-1));
                model.CheckFrequency(f);
                double capacitive=2*Math.PI*f*model.CapacitanceFarads*rms,leak=rms/model.LeakageOhms,squared=capacitive*capacitive+leak*leak;
                frequency.Add(new DoubleLayerFrequencyPoint {
                    FrequencyHz=f,ImposedStorageRmsVolts=rms,CapacitiveRmsAmps=capacitive,LeakageRmsAmps=leak,
                    ConditionalSeriesRmsAmps=Math.Sqrt(squared),AllCellsIonicLossWatts=squared*model.CellCount*model.CellIonicResistance,
                    AllCellsCollectorLossWatts=squared*model.CellCount*model.CellCollectorResistance,
                    AllCellsContactLossWatts=squared*model.CellCount*model["contactResistance"].Typ,InternalLeakageLossWatts=rms*rms/model.LeakageOhms
                });
            }
            VoltagePoints=voltage.AsReadOnly(); FrequencyPoints=frequency.AsReadOnly();
            var designs=new List<DoubleLayerDesignPoint>();
            var provenance=new Provenance(SourceKind.UserDefined,"Independent complete-turn double-layer construction; not a moving winding or manufacturing uncertainty");
            for(int offset=-3;offset<=3;offset++)
            {
                var row=new DoubleLayerDesignPoint {Turns=model.Turns+offset};
                try
                {
                    var design=model.With("turns",row.Turns,provenance); design.ValidatePackage(template.Footprint);
                    row.Supported=true; row.AggregateFarads=design.CapacitanceFarads; row.AggregateEsrOhms=design.ResistanceOhms;
                    row.AggregateLeakageOhms=design.LeakageOhms; row.Interpretation="Independent matched-cell design with retained remaining settings";
                }
                catch(Exception ex) when(ex is ArgumentException||ex is InvalidOperationException) { row.Interpretation=ex.Message; }
                designs.Add(row);
            }
            Designs=designs.AsReadOnly();
            var relaxation=new List<DoubleLayerRelaxationPoint>();
            foreach(double ratio in new[] {0,.1,.25,.5,1,2,3,5,10})
            {
                double decay=Math.Exp(-ratio),v=maximum*decay;
                relaxation.Add(new DoubleLayerRelaxationPoint {
                    TimeConstants=ratio,ConditionalSeconds=ratio*model.RelaxationSeconds,AggregateStorageVolts=v,
                    CompatibleSeriesChargeCoulombs=model.CapacitanceFarads*v,StoredEnergyJoules=.5*model.CapacitanceFarads*v*v,
                    IntegratedLeakageJoules=.5*model.CapacitanceFarads*maximum*maximum*(1-decay*decay)
                });
            }
            RelaxationPoints=relaxation.AsReadOnly();
            var text=new StringBuilder(model.Describe());
            text.AppendLine(Geometry.DisplayConvention);
            text.Append("Per-cell collector/carbon/separator volume ").Append(N(Geometry.CollectorVolume)).Append(" / ").Append(N(Geometry.CarbonVolume)).Append(" / ").Append(N(Geometry.SeparatorVolume)).AppendLine(" m3");
            text.AppendLine("IMPOSED STORAGE-VOLTAGE CHARACTERISTICS, NOT ACCEPTED CIRCUIT STATES. Interface and equal-cell voltages are conditional identities of the homogeneous matched-cell model, not measurements of hidden electrolyte potential, balancing or individual cell safety. Reverse rows are mathematical extrapolation warnings, not validated operation.");
            text.AppendLine("AC rows impose RMS voltage on aggregate storage and its internal leakage. Their currents add in quadrature; independent absorption and terminal-shunt branches are excluded. Actual series current comes from the connected solver. Displayed per-cell losses assume the same series current in identical cells.");
            text.AppendLine("Isolated C/internal-leakage relaxation omits ESR redistribution, absorption and every external circuit. Its integrated leakage equals its own analytic stored-energy decrease, not the energy balance of the connected transient. No electrochemical window or lifetime is inferred.");
            Report=text.ToString();
        }
        public static DoubleLayerCapacitorCharacteristic Create(PartTemplate template,PartValue value,double maximumVoltage=1,double rmsVoltage=.1,int count=81)
        {
            return new DoubleLayerCapacitorCharacteristic(template,value,maximumVoltage,rmsVoltage,count);
        }
        public string VoltageCsv()
        {
            var text=new StringBuilder("# imposed aggregate storage voltage; conditional matched-cell/interface divisions are not hidden-state measurements\naggregate_V,series_charge_C,conditional_cell_V,conditional_positive_interface_V,conditional_negative_interface_V,field_J,summed_interface_J,internal_leakage_A,reverse_polarity\n");
            foreach(var p in VoltagePoints) text.Append(N(p.ImposedTerminalStorageVolts)).Append(',').Append(N(p.CompatibleSeriesChargeCoulombs)).Append(',')
                .Append(N(p.ConditionalCellVolts)).Append(',').Append(N(p.ConditionalPositiveInterfaceVolts)).Append(',').Append(N(p.ConditionalNegativeInterfaceVolts)).Append(',')
                .Append(N(p.StoredEnergyJoules)).Append(',').Append(N(p.SummedInterfaceEnergyJoules)).Append(',').Append(N(p.InternalLeakageAmps)).Append(',').Append(p.ReversePolarity?"true":"false").AppendLine();
            return text.ToString();
        }
        public string FrequencyCsv()
        {
            var text=new StringBuilder("# imposed aggregate C plus internal leakage; excludes independent absorption/terminal-shunt currents\nfrequency_Hz,aggregate_Vrms,capacitive_Arms,leakage_Arms,conditional_series_Arms,ionic_W,collector_W,contact_W,internal_leakage_W\n");
            foreach(var p in FrequencyPoints) text.Append(N(p.FrequencyHz)).Append(',').Append(N(p.ImposedStorageRmsVolts)).Append(',').Append(N(p.CapacitiveRmsAmps)).Append(',')
                .Append(N(p.LeakageRmsAmps)).Append(',').Append(N(p.ConditionalSeriesRmsAmps)).Append(',').Append(N(p.AllCellsIonicLossWatts)).Append(',')
                .Append(N(p.AllCellsCollectorLossWatts)).Append(',').Append(N(p.AllCellsContactLossWatts)).Append(',').Append(N(p.InternalLeakageLossWatts)).AppendLine();
            return text.ToString();
        }
        public string IndependentDesignCsv()
        {
            var text=new StringBuilder("# Independent matched-cell constructions; not motion, tolerances or measured manufacturing spread. Refused rows preserve their reason and have no invented numeric result.\nturns_per_collector,supported,aggregate_C_F,aggregate_ESR_ohm,aggregate_internal_leakage_ohm,interpretation\n");
            foreach(var row in Designs)
            {
                text.Append(row.Turns.ToString(CultureInfo.InvariantCulture)).Append(',');
                text.Append(row.Supported?"true":"false").Append(',');
                text.Append(row.AggregateFarads.HasValue?N(row.AggregateFarads.Value):"").Append(',');
                text.Append(row.AggregateEsrOhms.HasValue?N(row.AggregateEsrOhms.Value):"").Append(',');
                text.Append(row.AggregateLeakageOhms.HasValue?N(row.AggregateLeakageOhms.Value):"").Append(',');
                text.Append(CsvText(row.Interpretation)).AppendLine();
            }
            return text.ToString();
        }
        public string IsolatedRelaxationCsv()
        {
            var text=new StringBuilder("# Isolated aggregate C and internal leakage only; no ESR redistribution, absorption, external work or connected-network energy balance. Matched cells only.\ntime_constants,conditional_seconds,aggregate_storage_V,compatible_series_charge_C,stored_J,integrated_internal_leakage_J\n");
            foreach(var row in RelaxationPoints)
            {
                text.Append(N(row.TimeConstants)).Append(',');
                text.Append(N(row.ConditionalSeconds)).Append(',');
                text.Append(N(row.AggregateStorageVolts)).Append(',');
                text.Append(N(row.CompatibleSeriesChargeCoulombs)).Append(',');
                text.Append(N(row.StoredEnergyJoules)).Append(',');
                text.Append(N(row.IntegratedLeakageJoules)).AppendLine();
            }
            return text.ToString();
        }
        private static string CsvText(string text)
        {
            return "\""+(text??"").Replace("\"","\"\"").Replace("\r"," ").Replace("\n"," ")+"\"";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
