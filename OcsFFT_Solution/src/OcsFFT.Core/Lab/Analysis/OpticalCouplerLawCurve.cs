using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerLedLawPoint
    {
        public double JunctionVolts { get; }
        public double TerminalVolts { get; }
        public double ConductionAmps { get; }
        public double SemiconductorAmps { get; }
        public double SeriesHeat { get; }
        public double ShuntHeat { get; }
        public double EmittedWatts { get; }
        public double TotalHeat { get; }
        public double DifferentialTerminalSiemens { get; }
        public double WorkRateClosure => TerminalVolts*ConductionAmps-TotalHeat-EmittedWatts;
        internal OpticalCouplerLedLawPoint(OpticalCouplerModel m,double junction,double kelvin)
        {
            JunctionVolts=junction;
            SemiconductorAmps=m.SemiconductorCurrent(junction,kelvin);
            ConductionAmps=m.JunctionCurrent(junction,kelvin);
            TerminalVolts=junction+m.V("ledSeriesOhms")*ConductionAmps;
            SeriesHeat=m.V("ledSeriesOhms")*ConductionAmps*ConductionAmps;
            ShuntHeat=junction*junction/m.V("ledShuntOhms");
            EmittedWatts=m.EmittedWatts(junction,kelvin);
            TotalHeat=TerminalVolts*ConductionAmps-EmittedWatts;
            double gj=m.SaturationCurrent(kelvin)*Math.Exp(junction/m.ThermalVolts(kelvin))/m.ThermalVolts(kelvin)+1/m.V("ledShuntOhms");
            DifferentialTerminalSiemens=gj/(1+m.V("ledSeriesOhms")*gj);
        }
    }
    public sealed class OpticalCouplerLawCurve
    {
        public double Kelvin { get; }
        public string ModelId { get; }
        public IReadOnlyList<OpticalCouplerLedLawPoint> Points { get; }
        public OpticalCouplerLawCurve(OpticalCouplerModel model,double kelvin,double minimumJunction,double maximumJunction,int count)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            model.RequireKelvin(kelvin);
            if(!double.IsFinite(minimumJunction)||!double.IsFinite(maximumJunction)||minimumJunction>=maximumJunction||minimumJunction<model.V("minimumJunctionVolts")||maximumJunction>model.V("maximumJunctionVolts")) throw new ArgumentException("Explicit ordered supported LED junction-voltage sample range required.");
            if(maximumJunction/model.ThermalVolts(kelvin)>40) throw new ArgumentException("Model-law sample cannot use trial-only exponential continuation.");
            if(count<2||count>2048) throw new ArgumentException("Two to 2048 separate educational model-law samples required.");
            Kelvin=kelvin;
            ModelId=model.Id;
            var rows=new List<OpticalCouplerLedLawPoint>();
            for(int index=0;index<count;index++)
            {
                double junction=minimumJunction+(maximumJunction-minimumJunction)*index/(count-1);
                var p=new OpticalCouplerLedLawPoint(model,junction,kelvin);
                if(Math.Abs(p.ConductionAmps)>model.V("maximumCurrent")||Math.Abs(p.TerminalVolts)>model.V("maximumLedVolts")) throw new ArgumentException("Requested whole LED law curve exceeds declared current/terminal support; reduce explicit range rather than silently clipping points.");
                rows.Add(p);
            }
            Points=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(ModelId+" SEPARATE educational LED constitutive law samples\n");
            text.AppendLine("Explicit fixed temperature "+N(Kelvin)+" K; actual samples "+Points.Count+"; junction range "+N(Points[0].JunctionVolts)+" .. "+N(Points.Last().JunctionVolts)+" V");
            text.AppendLine("Maximum terminal conduction magnitude "+N(Points.Max(p=>Math.Abs(p.ConductionAmps)))+" A; maximum algebraic work-rate closure "+N(Points.Max(p=>Math.Abs(p.WorkRateClosure)))+" W");
            text.AppendLine("Each point parameterizes the actual junction exponential/shunt law, adds internal series voltage drop and partitions forward semiconductor work into emitted light and die heat. Reverse leakage does not emit light. Differential terminal conductance includes internal series resistance. Capacitance/displacement, optical reservoir dynamics, detector bias, external sources and die heating do not respond in this separately fixed-temperature curve. These are not measured device data, transient receipts, fitted manufacturer IV curves, guaranteed LED forward drop or spectral/quantum-efficiency evidence.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("fixed_kelvin,junction_V,terminal_V,conduction_A,semiconductor_A,series_heat_W,shunt_heat_W,emitted_W,total_heat_W,differential_terminal_S,work_rate_closure_W\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(Kelvin),N(p.JunctionVolts),N(p.TerminalVolts),N(p.ConductionAmps),N(p.SemiconductorAmps),N(p.SeriesHeat),N(p.ShuntHeat),N(p.EmittedWatts),N(p.TotalHeat),N(p.DifferentialTerminalSiemens),N(p.WorkRateClosure)));
            return text.ToString();
        }
    }
}
