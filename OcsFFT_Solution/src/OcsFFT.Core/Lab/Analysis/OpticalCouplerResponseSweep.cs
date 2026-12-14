using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerResponsePoint
    {
        public double Hertz { get; }
        public double LedSiemens { get; }
        public Complex OpticalJoulesPerVolt { get; }
        public Complex ControlledAmpsPerVolt { get; }
        public Complex TotalCollectorAmpsPerVolt { get; }
        public Complex ReverseAnodeAmpsPerCollectorVolt { get; }
        public double MatrixGaugeResidual { get; }
        public double ControlledMagnitude => Complex.Abs(ControlledAmpsPerVolt);
        public double ControlledPhaseDegrees => Math.Atan2(ControlledAmpsPerVolt.Imaginary,ControlledAmpsPerVolt.Real)*180/Math.PI;
        internal OpticalCouplerResponsePoint(OpticalCouplerLocalResponse p)
        {
            Hertz=p.Hertz;
            LedSiemens=p.LedIncrementalSiemens;
            OpticalJoulesPerVolt=p.OpticalJoulesPerInputVolt;
            ControlledAmpsPerVolt=p.ControlledOutputAmpsPerInputVolt;
            TotalCollectorAmpsPerVolt=p.Entry("C","A");
            ReverseAnodeAmpsPerCollectorVolt=p.Entry("A","C");
            MatrixGaugeResidual=Math.Max(p.MaximumRowSum,p.MaximumColumnSum);
        }
    }
    public sealed class OpticalCouplerResponseSweep
    {
        public IReadOnlyList<OpticalCouplerResponsePoint> Rows { get; }
        public OpticalCouplerResponseSweep(PhysicalAssemblyRun run,string component,int endpoint,double firstHertz,double lastHertz,int count)
        {
            if(!double.IsFinite(firstHertz)||!double.IsFinite(lastHertz)||firstHertz<=0||lastHertz<=firstHertz||lastHertz>1e10) throw new ArgumentException("Explicit ordered separate optical response frequency range required.");
            if(count<2||count>512) throw new ArgumentException("Two to 512 separate response points required.");
            double a=Math.Log(firstHertz),b=Math.Log(lastHertz);
            var rows=new List<OpticalCouplerResponsePoint>();
            for(int index=0;index<count;index++)
            {
                double hz=index==0?firstHertz:index==count-1?lastHertz:Math.Exp(a+(b-a)*index/(count-1));
                rows.Add(new OpticalCouplerResponsePoint(new OpticalCouplerLocalResponse(run,component,endpoint,hz)));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("SEPARATE fixed-temperature optical small-signal response sweep\n");
            foreach(var row in Rows)
                text.AppendLine(N(row.Hertz)+" Hz | controlled detector-current/input-voltage magnitude "+N(row.ControlledMagnitude)+" A/V | phase "+N(row.ControlledPhaseDegrees)+" degrees | full forward matrix entry "+N(row.TotalCollectorAmpsPerVolt.Real)+" + j"+N(row.TotalCollectorAmpsPerVolt.Imaginary)+" S");
            text.AppendLine("The controlled optical derivative excludes direct cross-barrier leakage/displacement. The full forward matrix entry includes both, while the reverse entry exposes direct electrical barrier feedthrough without inventing reverse light emission. All unused incremental port voltages are explicitly held at zero for these matrix entries. Temperatures are fixed and optical energy responds with the declared residence pole. This separate local sweep is not the live externally loaded gain, time-domain FFT, settled operating point, CTR or manufacturer bandwidth; no dB threshold is declared a guaranteed cutoff.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("hertz,led_S,optical_real_J_per_V,optical_imag_J_per_V,controlled_real_S,controlled_imag_S,controlled_magnitude_S,controlled_phase_deg,total_forward_real_S,total_forward_imag_S,reverse_real_S,reverse_imag_S,matrix_gauge_S\n");
            foreach(var p in Rows)
                text.AppendLine(string.Join(",",N(p.Hertz),N(p.LedSiemens),N(p.OpticalJoulesPerVolt.Real),N(p.OpticalJoulesPerVolt.Imaginary),N(p.ControlledAmpsPerVolt.Real),N(p.ControlledAmpsPerVolt.Imaginary),N(p.ControlledMagnitude),N(p.ControlledPhaseDegrees),N(p.TotalCollectorAmpsPerVolt.Real),N(p.TotalCollectorAmpsPerVolt.Imaginary),N(p.ReverseAnodeAmpsPerCollectorVolt.Real),N(p.ReverseAnodeAmpsPerCollectorVolt.Imaginary),N(p.MatrixGaugeResidual)));
            return text.ToString();
        }
    }
}
