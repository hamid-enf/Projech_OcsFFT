using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DiscreteImpedancePoint
    {
        public double FrequencyHz { get; }
        public Complex? Ohms { get; }
        public bool OpenCircuit { get { return !Ohms.HasValue; } }
        public bool ShortCircuit { get { return Ohms.HasValue&&Ohms.Value==Complex.Zero; } }
        public double? MagnitudeOhms { get; }
        public double? PhaseDegrees { get; }
        internal DiscreteImpedancePoint(double frequency,Complex? ohms)
        {
            FrequencyHz=frequency;
            Ohms=ohms;
            if(ohms.HasValue)
            {
                double magnitude=ohms.Value.Magnitude;
                if(!double.IsFinite(magnitude)) throw new ArgumentException("Impedance magnitude overflow; no finite approximate point substituted.");
                MagnitudeOhms=magnitude;
                if(!ShortCircuit) PhaseDegrees=ohms.Value.Phase*180/Math.PI;
            }
        }
    }

    /// <summary>Direct analytic preview of the declared two-terminal passive
    /// equivalent. It is not an acquisition, circuit solve or validity proof.</summary>
    public static class DiscreteImpedancePreview
    {
        public static DiscreteImpedancePoint AtFrequency(PartValue value,double frequencyHz)
        {
            if(value?.Primary==null||value.Passive==null)
                throw new ArgumentException("A configured R/C/L primary and explicit equivalent are required.");
            if(!double.IsFinite(frequencyHz)||frequencyHz<0||frequencyHz>1e9)
                throw new ArgumentException("Preview frequency must be finite between DC and 1 GHz. Numerical bound is not physical bandwidth.");
            if(value.SourceDefinition?.Network!=null)
            {
                value.SourceDefinition.RequireUnmodifiedNetwork(value);
                return new DiscreteImpedancePoint(frequencyHz,PassiveNetworkFrequencyPoint.Evaluate(value.SourceDefinition.Network,frequencyHz).Ohms);
            }
            value.Passive.DoubleLayer?.ValidatePrimary(value.Primary);
            value.Passive.DoubleLayer?.CheckFrequency(frequencyHz);
            value.Passive.Oxide?.ValidatePrimary(value.Primary);
            value.Passive.Oxide?.CheckFrequency(frequencyHz);
            value.Passive.Layered?.ValidatePrimary(value.Primary);
            value.Passive.Layered?.CheckFrequency(frequencyHz);
            value.Passive.FilmRoll?.ValidatePrimary(value.Primary);
            value.Passive.FilmRoll?.CheckFrequency(frequencyHz);
            value.Passive.Construction?.ValidatePrimary(value.Primary);
            value.Passive.Construction?.CheckFrequency(frequencyHz);
            value.Passive.Winding?.ValidatePrimary(value.Primary);
            value.Passive.Winding?.CheckFrequency(frequencyHz);
            value.Passive.Tuning?.ValidatePrimary(value.Primary);
            var model=value.Passive;
            if(model.Thermal!=null||model.Temperature!=null||model.NonlinearStorage!=null)
                throw new ArgumentException("Preview does not silently linearize thermal, ambient or nonlinear storage laws. Use the actual biased circuit analysis for those models.");
            double primary=value.Primary.Typ;
            if(!double.IsFinite(primary)||primary<0||model.Kind!=ElementKind.Resistor&&primary==0)
                throw new ArgumentException("Invalid nominal primary for impedance preview.");
            double omega=2*Math.PI*frequencyHz;
            Complex? core=model.Kind==ElementKind.Resistor?new Complex(primary,0):
                model.Kind==ElementKind.Capacitor?Capacitor(primary,omega):new Complex(0,omega*primary);
            if(model.Ideal) return Point(frequencyHz,core);
            if(model["absorptionC"].Typ>0)
            {
                Complex? absorption=Series(new Complex(model["absorptionR"].Typ,0),Capacitor(model["absorptionC"].Typ,omega));
                core=Parallel(core,absorption);
            }
            if(model.LeakageAcrossPrimary&&model["parallelR"].Typ>0)
                core=Parallel(core,new Complex(model["parallelR"].Typ,0));
            Complex? result=Series(new Complex(model["seriesR"].Typ,omega*model["seriesL"].Typ),core);
            if(model["parallelC"].Typ>0)
                result=Parallel(result,Capacitor(model["parallelC"].Typ,omega));
            if(!model.LeakageAcrossPrimary&&model["parallelR"].Typ>0)
                result=Parallel(result,new Complex(model["parallelR"].Typ,0));
            return Point(frequencyHz,result);
        }
        private static DiscreteImpedancePoint Point(double frequency,Complex? value)
        {
            if(value.HasValue) Finite(value.Value);
            return new DiscreteImpedancePoint(frequency,value);
        }
        private static Complex? Capacitor(double capacitance,double omega)
        {
            if(omega==0) return null;
            double product=omega*capacitance;
            if(!double.IsFinite(product)||product<=0) throw new ArgumentException("Capacitor admittance overflow/underflow; preview withheld.");
            var z=new Complex(0,-1/product);
            Finite(z);
            return z;
        }
        private static Complex? Series(Complex? first,Complex? second)
        {
            if(!first.HasValue||!second.HasValue) return null;
            var result=first.Value+second.Value;
            Finite(result);
            return result;
        }
        private static Complex? Parallel(Complex? first,Complex? second)
        {
            if(!first.HasValue) return second;
            if(!second.HasValue) return first;
            if(first.Value==Complex.Zero||second.Value==Complex.Zero) return Complex.Zero;
            var admittance=Complex.One/first.Value+Complex.One/second.Value;
            Finite(admittance);
            if(admittance==Complex.Zero) return null;
            var result=Complex.One/admittance;
            Finite(result);
            return result;
        }
        private static void Finite(Complex value)
        {
            if(!double.IsFinite(value.Real)||!double.IsFinite(value.Imaginary))
                throw new ArgumentException("Nonfinite impedance arithmetic; no rounded/saturated substitute.");
        }
        public static string Describe(PartTemplate template,double frequencyHz)
        {
            if(template==null||template.IsSource||template.IsDiode)
                throw new ArgumentException("Choose an R/C/L technology for a linear two-terminal impedance preview.");
            var value=template.NewValue();
            var point=AtFrequency(value,frequencyHz);
            var text=new StringBuilder();
            text.AppendLine("DECLARED GENERIC EQUIVALENT — ANALYTIC IMPEDANCE PREVIEW");
            text.AppendLine(template.TechnologyName);
            text.Append("Frequency: ").Append(N(frequencyHz)).AppendLine(" Hz");
            text.Append("Terminal state: ").AppendLine(point.OpenCircuit?"open in this exact equivalent":point.ShortCircuit?"short in this exact equivalent":"finite complex impedance");
            if(point.Ohms.HasValue)
            {
                text.Append("Re(Z): ").Append(N(point.Ohms.Value.Real)).AppendLine(" ohm");
                text.Append("Im(Z): ").Append(N(point.Ohms.Value.Imaginary)).AppendLine(" ohm");
                text.Append("|Z|: ").Append(N(point.MagnitudeOhms.Value)).AppendLine(" ohm");
                text.Append("Phase: ").AppendLine(point.PhaseDegrees.HasValue?N(point.PhaseDegrees.Value)+" deg":"undefined for exact short");
            }
            text.AppendLine("Nominal coefficients at reference conditions only. This is not a measured impedance curve, a verified frequency-validity range, a current-limit recommendation, thermal/bias solve, tolerance propagation or manufacturer model. No actual circuit/source/probe/clock is changed.");
            text.AppendLine("Capacitor dielectric absorption is across the primary. Imported inner leakage is kept across primary; legacy/default leakage is across external terminals. Unknown electrical effects are not discovered by this calculation.");
            return text.ToString();
        }
        private static string N(double value)
        {
            return value.ToString("G17",CultureInfo.InvariantCulture);
        }
    }
}
