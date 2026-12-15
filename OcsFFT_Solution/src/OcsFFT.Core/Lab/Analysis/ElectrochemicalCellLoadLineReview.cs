using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellLoadLinePoint
    {
        public double DeliveredAmps { get; }
        public double Volts { get; }
        public double Fast { get; }
        public double Slow { get; }
        public double TerminalEnteringAmps { get; }
        public double OutputWatts => -Volts*TerminalEnteringAmps;
        public double ChemicalPower { get; }
        public double HeatWatts { get; }
        public double FractionRate { get; }
        public double PowerIdentity => OutputWatts-ChemicalPower+HeatWatts;
        public bool Supported { get; }
        internal ElectrochemicalCellLoadLinePoint(ElectrochemicalCellModel m,double fraction,double kelvin,double amps)
        {
            m.RequireFraction(fraction);
            m.RequireKelvin(kelvin);
            if(!double.IsFinite(amps)) throw new ArgumentException("Finite explicit delivered-current probe required.");
            DeliveredAmps=amps;
            Fast=m.V("fastOhms")*amps;
            Slow=m.V("slowOhms")*amps;
            double ocv=m.OpenCircuitVolts(fraction),r=m.SeriesResistance(kelvin);
            Volts=ocv-Fast-Slow-r*amps;
            TerminalEnteringAmps=-amps+Volts/m.V("pinLeakOhms");
            FractionRate=-amps/m.V("capacityCoulombs");
            ChemicalPower=ocv*amps;
            HeatWatts=(r+m.V("fastOhms")+m.V("slowOhms"))*amps*amps+Volts*Volts/m.V("pinLeakOhms");
            Supported=Math.Abs(amps)<=m.V("maximumAmps")&&Math.Abs(TerminalEnteringAmps)<=m.V("maximumAmps")&&Math.Abs(Volts)<=m.V("maximumVolts")&&Math.Abs(Fast)<=m.V("maximumPolarization")&&Math.Abs(Slow)<=m.V("maximumPolarization");
        }
    }
    public sealed class ElectrochemicalCellLoadLineReview
    {
        public double Fraction { get; }
        public double Kelvin { get; }
        public IReadOnlyList<ElectrochemicalCellLoadLinePoint> Points { get; }
        public ElectrochemicalCellLoadLineReview(ElectrochemicalCellModel model,double fraction,double kelvin,IEnumerable<double> currents)
        {
            if(model==null||currents==null) throw new ArgumentNullException();
            var values=currents.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded distinct explicit signed delivered-current probes required.");
            Fraction=fraction;
            Kelvin=kelvin;
            Points=Array.AsReadOnly(values.Select(i=>new ElectrochemicalCellLoadLinePoint(model,fraction,kelvin,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Frozen-charge relaxed-polarization cell load-line projection\n");
            text.AppendLine("Charge fraction "+N(Fraction)+"; die "+N(Kelvin)+" K; supported projections "+Points.Count(p=>p.Supported)+" / "+Points.Count);
            text.AppendLine("Maximum algebraic electrical/chemical/heat power identity "+N(Points.Max(p=>Math.Abs(p.PowerIdentity)))+" W");
            text.AppendLine("Fast/slow polarization is set to Rbranch*I for an explicitly imposed current, while chemical fraction is frozen only for the curve construction. Any nonzero current still implies the reported fraction drift: this is not a true stationary DC battery equilibrium. Terminal insulation leakage remains separate. Unsupported projections are flagged, not installed or clipped. No maximum-power tracker, charger current limit, measured C-rate curve, capacity fade, thermal balance or safe-current rating is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("delivered_A,terminal_V,fast_V,slow_V,terminal_entering_A,output_W,chemical_release_W,heat_W,fraction_rate_per_s,power_identity_W,supported\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.DeliveredAmps),N(p.Volts),N(p.Fast),N(p.Slow),N(p.TerminalEnteringAmps),N(p.OutputWatts),N(p.ChemicalPower),N(p.HeatWatts),N(p.FractionRate),N(p.PowerIdentity),p.Supported));
            return text.ToString();
        }
    }
}
