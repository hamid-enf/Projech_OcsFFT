using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceCurvePoint
    {
        public double Volts { get; }
        public double Kelvin { get; }
        public double Knee { get; }
        public double Avalanche { get; }
        public double Forward { get; }
        public double Leakage { get; }
        public double Current => Avalanche+Forward+Leakage;
        public double Conductance { get; }
        public double Capacitance { get; }
        public double Heat => Volts*Current;
        public double EquivalentTerminal { get; }
        public double LeadHeat { get; }
        public double LeadOhms { get; }
        public double CurrentKelvinSlope { get; }
        internal ShuntReferenceCurvePoint(ShuntReferenceModel m,double volts,double kelvin)
        {
            m.RequireJunction(volts);
            m.RequireKelvin(kelvin);
            Volts=volts;
            Kelvin=kelvin;
            Knee=m.Knee(kelvin);
            Avalanche=m.Avalanche(volts,kelvin);
            Forward=m.Forward(volts,kelvin);
            Leakage=volts/m.V("junctionLeakOhms");
            Conductance=m.Conductance(volts,kelvin);
            Capacitance=m.Capacitance(volts);
            LeadOhms=m.LeadResistance(kelvin);
            EquivalentTerminal=volts+LeadOhms*Current;
            LeadHeat=LeadOhms*Current*Current;
            double y=Math.Max(0,volts-Knee),s=m.V("kneeRounding");
            double gav=m.V("avalancheSiemens")*y*(y+2*s)/((y+s)*(y+s));
            double vt=m.ThermalVoltage(kelvin);
            double f=volts<0?-m.V("forwardAmps")*Math.Exp(-volts/vt)*volts/(vt*kelvin):0;
            CurrentKelvinSlope=-gav*m.V("kneeSlope")+f;
        }
    }
    public sealed class ShuntReferenceCurveReview
    {
        public IReadOnlyList<ShuntReferenceCurvePoint> Points { get; }
        public ShuntReferenceCurveReview(ShuntReferenceModel model,IEnumerable<double> voltages,IEnumerable<double> temperatures)
        {
            if(model==null||voltages==null||temperatures==null) throw new ArgumentNullException();
            var v=voltages.Take(201).ToArray();
            var t=temperatures.Take(51).ToArray();
            if(v.Length<2||v.Length>200||t.Length<1||t.Length>50||v.Distinct().Count()!=v.Length||t.Distinct().Count()!=t.Length) throw new ArgumentException("Bounded distinct explicit junction/thermal probes required.");
            Points=Array.AsReadOnly(t.SelectMany(k=>v.Select(x=>new ShuntReferenceCurvePoint(model,x,k))).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared avalanche-shunt conductive and depletion-law surface\n");
            foreach(var group in Points.GroupBy(p=>p.Kelvin))
            {
                text.AppendLine("Die "+N(group.Key)+" K; knee "+N(group.First().Knee)+" V; lead "+N(group.First().LeadOhms)+" ohm");
                text.AppendLine("Junction probe range "+N(group.Min(p=>p.Volts))+" .. "+N(group.Max(p=>p.Volts))+" V; current range "+N(group.Min(p=>p.Current))+" .. "+N(group.Max(p=>p.Current))+" A");
                text.AppendLine("Minimum differential conductance "+N(group.Min(p=>p.Conductance))+" S; minimum conductive dissipation "+N(group.Min(p=>p.Heat))+" W");
            }
            text.AppendLine("Voltage arguments are internal junction voltages. Equivalent terminal voltage includes only the static lead drop and may lie outside declared terminal support; it is an explanatory projection, not a supported operating point. Junction heat is nonnegative in both polarities. Zero-bias forward branch joins continuously in current but its one-sided conductance differs by Is/(n*kT/q). Probe surfaces are assumptions, not measured curves or manufactured reference tolerances.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("junction_V,die_K,knee_V,avalanche_A,forward_A,leak_A,conductive_A,differential_S,depletion_F,junction_heat_W,lead_ohm,equivalent_static_terminal_V,lead_heat_W,current_kelvin_slope_A_per_K\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Volts),N(p.Kelvin),N(p.Knee),N(p.Avalanche),N(p.Forward),N(p.Leakage),N(p.Current),N(p.Conductance),N(p.Capacitance),N(p.Heat),N(p.LeadOhms),N(p.EquivalentTerminal),N(p.LeadHeat),N(p.CurrentKelvinSlope)));
            return text.ToString();
        }
    }
}
