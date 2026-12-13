using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class DiodeModel
    {
        public JunctionExtension Extension { get; }
        private double JunctionCurrent(double voltage,out double conductance)
        {
            if(Extension?.SymmetricBreakdown==true) return SymmetricClampCurrent(voltage,out conductance);
            double current=ForwardJunctionCurrent(voltage,out conductance);
            if(Extension==null) return current;
            current-=Extension.Photocurrent.Typ;
            if(Extension.HasBreakdown&&voltage<0)
            {
                double knee=Extension.BreakdownAt(TemperatureKelvin,ReferenceTemperatureKelvin);
                double scale=Extension.BreakdownSlope.Typ;
                double exponential=ExtendedExponential((-voltage-knee)/scale,out double derivative);
                double baseline=ExtendedExponential(-knee/scale,out _);
                current-=Extension.BreakdownCurrent.Typ*(exponential-baseline);
                conductance+=Extension.BreakdownCurrent.Typ*derivative/scale;
            }
            if(!double.IsFinite(current)||!double.IsFinite(conductance)||conductance<0)
                throw new InvalidOperationException("Extended junction conduction exceeds finite monotone model support.");
            return current;
        }
        private double SymmetricClampCurrent(double voltage,out double conductance)
        {
            double knee=Extension.BreakdownAt(TemperatureKelvin,ReferenceTemperatureKelvin);
            double scale=Extension.BreakdownSlope.Typ;
            double exponential=ExtendedExponential((Math.Abs(voltage)-knee)/scale,out double derivative);
            double baseline=ExtendedExponential(-knee/scale,out _);
            double magnitude=Extension.BreakdownCurrent.Typ*(exponential-baseline);
            conductance=Extension.BreakdownCurrent.Typ*derivative/scale;
            double current=voltage<0?-magnitude:voltage>0?magnitude:0;
            if(!double.IsFinite(current)||!double.IsFinite(conductance))
                throw new InvalidOperationException("Symmetric clamp conduction exceeds finite model support.");
            return current;
        }
        private static double ExtendedExponential(double exponent,out double derivative)
        {
            // C1 continuation is explicit, not a clipped current. Its slope
            // remains the analytic derivative used by Newton and AC biasing.
            const double limit=40;
            if(exponent<=limit)
            {
                double exponential=Math.Exp(exponent);
                derivative=exponential;
                return exponential;
            }
            double atLimit=Math.Exp(limit);
            derivative=atLimit;
            double result=atLimit*(1+exponent-limit);
            if(!double.IsFinite(result)) throw new InvalidOperationException("Breakdown exponential continuation overflow.");
            return result;
        }
        private double ExtendedCurrent(double voltage,out double conductance)
        {
            if(!double.IsFinite(voltage)) throw new ArgumentException("Terminal voltage must be finite.");
            double resistance=SeriesResistance?.Typ??0;
            if(resistance==0) return JunctionCurrent(voltage,out conductance);
            // Solve in junction voltage, not a hard-coded PN current bracket.
            // This admits reverse avalanche current and illuminated zero bias.
            double span=Math.Max(1,Math.Abs(voltage)*.1+Extension.Photocurrent.Typ*resistance);
            double low=voltage-span,high=voltage+span;
            double fLow=TerminalResidual(low,voltage,resistance,out _);
            double fHigh=TerminalResidual(high,voltage,resistance,out _);
            int expanded=0;
            while((fLow>0||fHigh<0)&&expanded++<80)
            {
                span*=2;
                low=voltage-span; high=voltage+span;
                fLow=TerminalResidual(low,voltage,resistance,out _);
                fHigh=TerminalResidual(high,voltage,resistance,out _);
            }
            if(!double.IsFinite(fLow)||!double.IsFinite(fHigh)||fLow>0||fHigh<0)
                throw new InvalidOperationException("Cannot bracket the extended junction terminal root.");
            double junction=Math.Clamp(voltage,low,high);
            bool converged=false;
            for(int iteration=0;iteration<160;iteration++)
            {
                double residual=TerminalResidual(junction,voltage,resistance,out double derivative);
                double tolerance=1e-13*Math.Max(1,Math.Abs(voltage));
                if(Math.Abs(residual)<=tolerance) { converged=true; break; }
                if(residual>0) high=junction; else low=junction;
                double trial=junction-residual/derivative;
                if(!double.IsFinite(trial)||trial<=low||trial>=high) trial=low+(high-low)*.5;
                junction=trial;
            }
            if(!converged) throw new InvalidOperationException("Extended junction series-resistance solve did not converge; no guessed terminal current published.");
            double current=JunctionCurrent(junction,out double junctionConductance);
            conductance=junctionConductance/(1+resistance*junctionConductance);
            if(!double.IsFinite(current)||!double.IsFinite(conductance))
                throw new InvalidOperationException("Extended terminal law produced nonfinite current/conductance.");
            return current;
        }
        private double TerminalResidual(double junction,double terminal,double resistance,out double derivative)
        {
            double current=JunctionCurrent(junction,out double g);
            derivative=1+resistance*g;
            double result=junction+resistance*current-terminal;
            if(!double.IsFinite(result)||!double.IsFinite(derivative)||derivative<=0)
                throw new InvalidOperationException("Extended junction terminal root arithmetic overflow.");
            return result;
        }
    }
}
