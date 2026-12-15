using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticStaticPoint
    {
        public double Position { get; }
        public double Volts { get; }
        public double Force { get; }
        public double Spring { get; }
        public double Imbalance { get; }
        public double EffectiveStiffness { get; }
        public bool LocallyStable => EffectiveStiffness>0;
        public double Charge { get; }
        public double Gap { get; }
        public double Capacitance { get; }
        public double RequiredOpposingForce => Force-Spring;
        internal ElectrostaticStaticPoint(ElectrostaticModel m,double volts,double x,double opposing)
        {
            m.RequireVolts(volts);
            m.RequirePosition(x);
            m.RequireForce(opposing);
            Position=x;
            Volts=volts;
            Force=m.Force(volts,x);
            Spring=m.SpringForce(x);
            Imbalance=Spring-Force+opposing;
            EffectiveStiffness=m.EffectiveStiffness(volts,x);
            Charge=m.Charge(volts,x);
            Gap=m.Gap(x);
            Capacitance=m.Capacitance(x);
        }
    }
    public sealed class ElectrostaticStaticReview
    {
        public IReadOnlyList<ElectrostaticStaticPoint> Points { get; }
        public double BiasVolts { get; }
        public double OpposingForce { get; }
        public ElectrostaticStaticReview(ElectrostaticModel model,double biasVolts,double opposingForce,IEnumerable<double> positions)
        {
            if(model==null||positions==null) throw new ArgumentNullException();
            var values=positions.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Distinct explicit bounded electrostatic displacement grid required.");
            BiasVolts=biasVolts;
            OpposingForce=opposingForce;
            Points=Array.AsReadOnly(values.Select(x=>new ElectrostaticStaticPoint(model,biasVolts,x,opposingForce)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared ideal-voltage electrostatic force landscape; no root continuation or transient solve\n");
            text.AppendLine("Bias "+N(BiasVolts)+" V; opposing force "+N(OpposingForce)+" N; effective-stiffness range "+N(Points.Min(p=>p.EffectiveStiffness))+" .. "+N(Points.Max(p=>p.EffectiveStiffness))+" N/m");
            text.AppendLine("At each explicit position the report evaluates spring minus electric attraction plus opposing force. A local root is not inferred merely from a small sampled residual. Positive local stiffness only classifies the ideal-voltage tangent at that coordinate; equilibrium also requires zero imbalance. Negative stiffness is retained in the landscape, not hidden by clipping or an assumed stable branch. Actual finite-source and charge-controlled boundaries differ. No pull-in landing, contact, stiction, dielectric breakdown, fringing correction or safe operating voltage is modeled. Display plate area is independent of the declared capacitance.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("position_m,bias_V,gap_m,capacitance_F,charge_C,attraction_N,spring_N,force_imbalance_N,effective_stiffness_N_m,positive_tangent,required_opposing_force_N\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Position),N(p.Volts),N(p.Gap),N(p.Capacitance),N(p.Charge),N(p.Force),N(p.Spring),N(p.Imbalance),N(p.EffectiveStiffness),p.LocallyStable,N(p.RequiredOpposingForce)));
            return text.ToString();
        }
    }
}
