using System;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferencePoleReview
    {
        public ShuntReferenceLinearization Local { get; }
        public double Quadratic { get; }
        public double Linear { get; }
        public double Constant { get; }
        public Complex FirstPole { get; }
        public Complex SecondPole { get; }
        public Complex FirstResidual { get; }
        public Complex SecondResidual { get; }
        public bool StrictlyLeftHalfPlane => FirstPole.Real<0&&SecondPole.Real<0;
        public double FrozenVoltageThermalConductance { get; }
        public double FixedTemperatureElectricalRate { get; }
        public ShuntReferencePoleReview(ShuntReferenceLinearization local)
        {
            Local=local??throw new ArgumentNullException(nameof(local));
            var m=local.Model;
            double a=local.LeadSiemens+local.JunctionSiemens;
            double b=local.CurrentKelvinSlope-local.LeadCurrentKelvinSlope;
            double c=-local.HeatJunctionSlope;
            double d=m.V("ambientConductance")-local.HeatKelvinSlope;
            double capacitance=local.JunctionFarads,capacity=m.V("thermalCapacity");
            Quadratic=capacitance*capacity;
            Linear=a*capacity+d*capacitance;
            Constant=a*d-b*c;
            if(Quadratic<=0||!double.IsFinite(Quadratic)||!double.IsFinite(Linear)||!double.IsFinite(Constant)) throw new ArgumentException("Finite positive local electrical/thermal storage required.");
            Complex root=Complex.Sqrt(new Complex(Linear*Linear-4*Quadratic*Constant,0));
            Complex numerator=-Linear+(Linear>=0?-root:root);
            FirstPole=numerator/(2*Quadratic);
            SecondPole=FirstPole.Magnitude>1e-30?Constant/(Quadratic*FirstPole):(-Linear-root)/(2*Quadratic);
            FirstResidual=(Quadratic*FirstPole+Linear)*FirstPole+Constant;
            SecondResidual=(Quadratic*SecondPole+Linear)*SecondPole+Constant;
            FrozenVoltageThermalConductance=d-c*b/a;
            FixedTemperatureElectricalRate=a/capacitance;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            string C(Complex v) => N(v.Real)+" + j("+N(v.Imaginary)+")";
            var text=new StringBuilder("Local fixed-terminal avalanche/depletion/thermal pole inventory\n");
            text.AppendLine("Determinant polynomial a*s²+b*s+c: "+N(Quadratic)+" ; "+N(Linear)+" ; "+N(Constant));
            text.AppendLine("Poles "+C(FirstPole)+" / "+C(SecondPole)+" 1/s; both strictly left half-plane: "+StrictlyLeftHalfPlane);
            text.AppendLine("Polynomial residuals "+C(FirstResidual)+" / "+C(SecondResidual));
            text.AppendLine("Quasistatic-junction effective thermal conductance "+N(FrozenVoltageThermalConductance)+" W/K; fixed-temperature junction rate "+N(FixedTemperatureElectricalRate)+" 1/s");
            text.AppendLine("Terminal voltage perturbation is held zero. External source impedance, output reservoir, load and pin capacitance are therefore absent from these two internal poles. The actual retained point may be moving and need not satisfy equilibrium. Left-half-plane frozen poles do not prove global nonlinear or network stability, a valid datasheet loop response, temperature safety, numerical timestep adequacy or experimental agreement. Near repeated roots can make pole extraction ill-conditioned even with a small polynomial residual.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pole,real_per_s,imag_per_s,polynomial_residual_real,polynomial_residual_imag\n");
            text.AppendLine(string.Join(",",1,N(FirstPole.Real),N(FirstPole.Imaginary),N(FirstResidual.Real),N(FirstResidual.Imaginary)));
            text.AppendLine(string.Join(",",2,N(SecondPole.Real),N(SecondPole.Imaginary),N(SecondResidual.Real),N(SecondResidual.Imaginary)));
            return text.ToString();
        }
    }
}
