using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticCapacitancePoint
    {
        public double Position { get; }
        public double Gap { get; }
        public double Capacitance { get; }
        public double Slope { get; }
        public double Curvature { get; }
        public double CenteredSlope { get; }
        public double CenteredCurvature { get; }
        public double SlopeError => CenteredSlope-Slope;
        public double CurvatureError => CenteredCurvature-Curvature;
        public double Force { get; }
        public double CoenergyDerivative { get; }
        public double ForceError => CoenergyDerivative-Force;
        public double ForcePolarityDifference { get; }
        public double ChargePolaritySum { get; }
        public double BiasReciprocityDifference { get; }
        internal ElectrostaticCapacitancePoint(ElectrostaticModel m,double x,double bias)
        {
            m.RequirePosition(x);
            m.RequireVolts(bias);
            double room=m.V("maximumPosition")-Math.Abs(x);
            if(room<=0) throw new ArgumentException("Interior supported coordinate required for centered capacitance-law probes.");
            double dx=Math.Min(room*.2,Math.Max(1e-10,m.V("restGap")*1e-5));
            Position=x;
            Gap=m.Gap(x);
            Capacitance=m.Capacitance(x);
            Slope=m.CapacitanceSlope(x);
            Curvature=m.CapacitanceCurvature(x);
            CenteredSlope=(m.Capacitance(x+dx)-m.Capacitance(x-dx))/(2*dx);
            CenteredCurvature=(m.CapacitanceSlope(x+dx)-m.CapacitanceSlope(x-dx))/(2*dx);
            Force=m.Force(bias,x);
            CoenergyDerivative=.5*bias*bias*CenteredSlope;
            ForcePolarityDifference=m.Force(bias,x)-m.Force(-bias,x);
            ChargePolaritySum=m.Charge(bias,x)+m.Charge(-bias,x);
            BiasReciprocityDifference=m.ForceVoltageSlope(bias,x)-bias*Slope;
        }
    }
    public sealed class ElectrostaticCapacitanceReview
    {
        public IReadOnlyList<ElectrostaticCapacitancePoint> Points { get; }
        public double BiasVolts { get; }
        public ElectrostaticCapacitanceReview(ElectrostaticModel model,double bias,IEnumerable<double> positions)
        {
            if(model==null||positions==null) throw new ArgumentNullException();
            var values=positions.Take(1001).ToArray();
            if(values.Length<2||values.Length>1000||values.Distinct().Count()!=values.Length) throw new ArgumentException("Bounded explicit distinct capacitance-law coordinates required.");
            BiasVolts=bias;
            Points=Array.AsReadOnly(values.Select(x=>new ElectrostaticCapacitancePoint(model,x,bias)).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Declared electrostatic capacitance, coenergy-force and bias reciprocity identities\n");
            text.AppendLine("Bias "+N(BiasVolts)+" V; maximum Cprime analytic/centered difference "+N(Points.Max(p=>Math.Abs(p.SlopeError)))+" F/m; Csecond difference "+N(Points.Max(p=>Math.Abs(p.CurvatureError)))+" F/m²");
            text.AppendLine("Maximum coenergy derivative minus force "+N(Points.Max(p=>Math.Abs(p.ForceError)))+" N; force polarity-even difference "+N(Points.Max(p=>Math.Abs(p.ForcePolarityDifference)))+" N; charge polarity-odd sum "+N(Points.Max(p=>Math.Abs(p.ChargePolaritySum)))+" C");
            text.AppendLine("Maximum dForce/dVoltage minus dCharge/dPosition "+N(Points.Max(p=>Math.Abs(p.BiasReciprocityDifference)))+" N/V");
            text.AppendLine("Force is the positive derivative of electrical coenergy at fixed voltage, not the negative fixed-voltage stored-energy gradient with the voltage-source work omitted. The equivalent negative fixed-charge energy gradient gives the same physical attraction. Parasitic fixed capacitance stores charge but has zero displacement derivative. Algebraic parity and derivative checks inspect declared laws only; they do not validate permittivity, physical area, fringing, gas pressure, surface charging, electret behavior or manufacturer data.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("position_m,gap_m,C_F,Cprime_F_m,Csecond_F_m2,centered_Cprime,centered_Csecond,Cprime_error,Csecond_error,force_N,coenergy_derivative_N,force_error_N,force_parity_N,charge_parity_C,bias_reciprocity_N_V\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",N(p.Position),N(p.Gap),N(p.Capacitance),N(p.Slope),N(p.Curvature),N(p.CenteredSlope),N(p.CenteredCurvature),N(p.SlopeError),N(p.CurvatureError),N(p.Force),N(p.CoenergyDerivative),N(p.ForceError),N(p.ForcePolarityDifference),N(p.ChargePolaritySum),N(p.BiasReciprocityDifference)));
            return text.ToString();
        }
    }
}
