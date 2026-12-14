using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitPowerTerm
    {
        public string Element { get; }
        public Complex Volts { get; }
        public Complex Amps { get; }
        public Complex Power => .5*Volts*Complex.Conjugate(Amps);
        public double AnalyticReal { get; }
        public double AnalyticReactive { get; }
        public double RealResidual => Power.Real-AnalyticReal;
        public double ReactiveResidual => Power.Imaginary-AnalyticReactive;
        internal IcCircuitPowerTerm(IcCircuitElement element,Complex voltage,double omega)
        {
            Element=element.Id;
            Volts=voltage;
            switch(element.Kind)
            {
                case IcCircuitElementKind.Resistor:
                    Amps=voltage/element.Coefficient;
                    AnalyticReal=.5*voltage.Magnitude*voltage.Magnitude/element.Coefficient;
                    break;
                case IcCircuitElementKind.Capacitor:
                    Amps=new Complex(0,omega*element.Coefficient)*voltage;
                    AnalyticReactive=-.5*omega*element.Coefficient*voltage.Magnitude*voltage.Magnitude;
                    break;
                case IcCircuitElementKind.BiasCurrent:
                    Amps=Complex.Zero;
                    break;
                default:
                    throw new ArgumentException("Exact frozen passive-equivalent element required.");
            }
        }
    }
    public sealed class IcCircuitPassivity
    {
        public IReadOnlyList<IcCircuitPowerTerm> Terms { get; }
        public Complex PortPower { get; }
        public Complex BranchPower { get; }
        public Complex TellegenResidual => PortPower-BranchPower;
        public double AnalyticHeat => Terms.Sum(p=>p.AnalyticReal);
        public double AnalyticReactive => Terms.Sum(p=>p.AnalyticReactive);
        public double Hertz { get; }
        public IcCircuitPassivity(IcCircuitGraph graph,double hertz,IReadOnlyDictionary<string,Complex> explicitPeakVolts)
        {
            if(graph==null||explicitPeakVolts==null) throw new ArgumentNullException();
            var y=new IcCircuitAdmittance(graph,hertz);
            var currents=y.Currents(explicitPeakVolts);
            Terms=Array.AsReadOnly(graph.Elements.Select(e=>new IcCircuitPowerTerm(e,explicitPeakVolts[e.From]-explicitPeakVolts[e.To],2*Math.PI*hertz)).ToArray());
            PortPower=graph.Pins.Aggregate(Complex.Zero,(sum,p)=>sum+.5*explicitPeakVolts[p]*Complex.Conjugate(currents[p]));
            BranchPower=Terms.Aggregate(Complex.Zero,(sum,p)=>sum+p.Power);
            Hertz=hertz;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Separate frozen-equivalent branch/port complex-power identity\n");
            text.AppendLine("Frequency "+N(Hertz)+" Hz; all-port real/reactive power "+N(PortPower.Real)+" / "+N(PortPower.Imaginary)+" W/var");
            text.AppendLine("Explicit resistor real sum "+N(AnalyticHeat)+" W; capacitor reactive sum "+N(AnalyticReactive)+" var");
            text.AppendLine("Complex Tellegen residual "+N(TellegenResidual.Real)+" + j"+N(TellegenResidual.Imaginary)+" VA");
            foreach(var term in Terms) text.AppendLine(term.Element+" | real "+N(term.Power.Real)+" W | reactive "+N(term.Power.Imaginary)+" var | formula residual "+N(term.RealResidual)+" / "+N(term.ReactiveResidual));
            text.AppendLine("For positive fixed R and nonnegative C the symmetric frozen-equivalent network has nonnegative real power for every imposed terminal phasor vector. This sample verifies the explicit quadratic identity for the caller vector, not all-vector numerical eigenvalue certification. Capacitor reactive power is negative under exp(+j*omega*t) and current-into-device convention. Bias incremental current is zero. This passive projection does NOT imply passivity of the physical biased IC, its nonlinear differential response, sampled switching controller or electrothermal loop. Peak phasors use the factor one half; actual transient heat/BE receipts remain untouched.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,peak_V_real,peak_V_imag,peak_A_real,peak_A_imag,real_W,reactive_var,analytic_real_W,analytic_reactive_var\n");
            foreach(var p in Terms) text.AppendLine(string.Join(",",p.Element,N(p.Volts.Real),N(p.Volts.Imaginary),N(p.Amps.Real),N(p.Amps.Imaginary),N(p.Power.Real),N(p.Power.Imaginary),N(p.AnalyticReal),N(p.AnalyticReactive)));
            return text.ToString();
        }
    }
}
