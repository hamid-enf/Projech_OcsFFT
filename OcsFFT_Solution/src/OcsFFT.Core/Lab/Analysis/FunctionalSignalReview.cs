using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalSignalPoint
    {
        public double Seconds { get; }
        public double Volts { get; }
        internal FunctionalSignalPoint(double seconds,double volts)
        {
            Seconds=seconds;
            Volts=volts;
        }
    }
    public sealed class FunctionalSignalHarmonic
    {
        public int Order { get; }
        public double Hertz { get; }
        public Complex PeakPhasor { get; }
        public double Rms => PeakPhasor.Magnitude/Math.Sqrt(2);
        internal FunctionalSignalHarmonic(int order,double hertz,Complex value)
        {
            Order=order;
            Hertz=hertz;
            PeakPhasor=value;
        }
    }
    public sealed class FunctionalSignalReview
    {
        public string PositiveNode { get; }
        public string NegativeNode { get; }
        public double Start { get; }
        public double End { get; }
        public double Mean { get; }
        public double Rms { get; }
        public double AcRms { get; }
        public double Minimum { get; }
        public double Maximum { get; }
        public double PeakToPeak => Maximum-Minimum;
        public double MaximumEndpointSlew { get; }
        public IReadOnlyList<FunctionalSignalPoint> Points { get; }
        public IReadOnlyList<FunctionalSignalHarmonic> Harmonics { get; }
        public double? RetainedHarmonicRatio { get; }
        public FunctionalSignalReview(PhysicalAssemblyRun run,string positive,string negative,double start,double end,double fundamental,int harmonicCount=8)
        {
            FunctionalReviewWindow.Signal(run,positive,negative,start,end);
            if(!double.IsFinite(fundamental)||fundamental<0||fundamental>1e8||harmonicCount<1||harmonicCount>32)
                throw new ArgumentException("Explicit bounded analysis frequency and harmonic inventory required.");
            PositiveNode=positive;
            NegativeNode=negative;
            Start=start;
            End=end;
            var points=new List<FunctionalSignalPoint>();
            var harmonics=new Complex[harmonicCount];
            double integral=0,minimum=double.PositiveInfinity,maximum=double.NegativeInfinity,slew=0;
            double origin=0;
            bool hasOrigin=false;
            double V(PhysicalAssemblySnapshot sample) => sample.NodeVolts[positive]-sample.NodeVolts[negative];
            for(int index=1;index<run.Samples.Count;index++)
            {
                var prior=run.Samples[index-1];
                var now=run.Samples[index];
                double a=Math.Max(start,prior.Seconds),b=Math.Min(end,now.Seconds);
                if(b<=a) continue;
                double dt=b-a,value=V(now);
                if(!hasOrigin)
                {
                    origin=value;
                    hasOrigin=true;
                }
                integral+=dt*(value-origin);
                minimum=Math.Min(minimum,value);
                maximum=Math.Max(maximum,value);
                slew=Math.Max(slew,Math.Abs((value-V(prior))/(now.Seconds-prior.Seconds)));
                if(points.Count==0) points.Add(new FunctionalSignalPoint(a,value));
                points.Add(new FunctionalSignalPoint(b,value));
            }
            if(points.Count<2) throw new ArgumentException("No represented interval in selected signal window.");
            double span=end-start;
            double meanOffset=integral/span;
            Mean=origin+meanOffset;
            double centeredSquare=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var prior=run.Samples[index-1];
                var now=run.Samples[index];
                double a=Math.Max(start,prior.Seconds),b=Math.Min(end,now.Seconds);
                if(b<=a) continue;
                double centered=(V(now)-origin)-meanOffset;
                centeredSquare+=(b-a)*centered*centered;
                for(int order=1;order<=harmonicCount;order++)
                {
                    double omega=2*Math.PI*fundamental*order;
                    if(omega==0) continue;
                    harmonics[order-1]+=centered*Kernel(omega,a,b);
                }
            }
            double variance=Math.Max(0,centeredSquare/span);
            AcRms=Math.Sqrt(variance);
            Rms=Math.Sqrt(Mean*Mean+variance);
            Minimum=minimum;
            Maximum=maximum;
            MaximumEndpointSlew=slew;
            Points=points.AsReadOnly();
            var result=new List<FunctionalSignalHarmonic>();
            for(int order=1;order<=harmonicCount;order++)
            {
                double omega=2*Math.PI*fundamental*order;
                Complex phasor=omega==0?Complex.Zero:2*harmonics[order-1]/span;
                result.Add(new FunctionalSignalHarmonic(order,order*fundamental,phasor));
            }
            Harmonics=result.AsReadOnly();
            if(fundamental>0&&result[0].PeakPhasor.Magnitude>1e-12)
                RetainedHarmonicRatio=Math.Sqrt(result.Skip(1).Sum(h=>h.PeakPhasor.Magnitude*h.PeakPhasor.Magnitude))/result[0].PeakPhasor.Magnitude;
        }
        private static Complex Kernel(double omega,double a,double b)
        {
            double halfPhase=omega*(b-a)*.5;
            double square=halfPhase*halfPhase;
            double sinc=Math.Abs(halfPhase)<1e-4?1-square/6+square*square/120:Math.Sin(halfPhase)/halfPhase;
            return (b-a)*sinc*Complex.Exp(-Complex.ImaginaryOne*omega*(a+b)*.5);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual differential signal finite-window measurements\n");
            text.AppendLine(PositiveNode+" minus "+NegativeNode+" from "+N(Start)+" to "+N(End)+" s");
            text.AppendLine("Mean = "+N(Mean)+" V; total RMS = "+N(Rms)+" V; mean-removed RMS = "+N(AcRms)+" V");
            text.AppendLine("Min/max = "+N(Minimum)+" / "+N(Maximum)+" V; ripple = "+N(PeakToPeak)+" Vpp");
            text.AppendLine("Maximum successive-endpoint difference / actual dt = "+N(MaximumEndpointSlew)+" V/s (not a hardware slew-rate qualification)");
            foreach(var h in Harmonics)
                text.AppendLine("Order "+h.Order+", "+N(h.Hertz)+" Hz: peak phasor "+N(h.PeakPhasor.Real)+" + j("+N(h.PeakPhasor.Imaginary)+") V, RMS "+N(h.Rms)+" V");
            text.AppendLine("Finite retained harmonic/fundamental amplitude ratio = "+(RetainedHarmonicRatio.HasValue?N(RetainedHarmonicRatio.Value):"Unavailable: zero analysis frequency or vanishing fundamental"));
            text.AppendLine("Integration uses accepted endpoint values held over their preceding accepted interval, matching BE receipt convention. Window-edge intervals are clipped, not re-solved or linearly interpolated. Harmonics integrate each held plateau exactly against exp(-jwt), after removing the finite-window mean. Nonintegral cycles, startup, load/reset events, quantization, staircase inputs and leakage can all affect the ratio. It is NOT a manufacturer THD/noise/alias rejection or steady-state frequency response measurement.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("seconds,differential_volts,positive_node,negative_node,convention\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",p.Seconds.ToString("G17",CultureInfo.InvariantCulture),p.Volts.ToString("G17",CultureInfo.InvariantCulture),
                    InstrumentationComplexSystem.Quote(PositiveNode),InstrumentationComplexSystem.Quote(NegativeNode),"accepted-interval-right-held"));
            return text.ToString();
        }
    }
    public sealed class FunctionalTransferReview
    {
        public FunctionalSignalReview Input { get; }
        public FunctionalSignalReview Output { get; }
        public Complex? FundamentalRatio { get; }
        public double? AcRmsRatio { get; }
        public FunctionalTransferReview(PhysicalAssemblyRun run,string input,string output,string reference,double start,double end,double hertz,int harmonics=8)
        {
            Input=new FunctionalSignalReview(run,input,reference,start,end,hertz,harmonics);
            Output=new FunctionalSignalReview(run,output,reference,start,end,hertz,harmonics);
            if(Input.Harmonics[0].PeakPhasor.Magnitude>1e-12)
                FundamentalRatio=Output.Harmonics[0].PeakPhasor/Input.Harmonics[0].PeakPhasor;
            if(Input.AcRms>1e-12) AcRmsRatio=Output.AcRms/Input.AcRms;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual two-signal finite-window comparison; this is not a separate linearized solve\n");
            if(FundamentalRatio.HasValue)
            {
                var ratio=FundamentalRatio.Value;
                text.AppendLine("Retained fundamental output/input = "+N(ratio.Real)+" + j("+N(ratio.Imaginary)+")");
                text.AppendLine("Magnitude = "+N(ratio.Magnitude)+"; phase = "+N(ratio.Phase*180/Math.PI)+" deg");
                if(ratio.Magnitude>0) text.AppendLine("Magnitude = "+N(20*Math.Log10(ratio.Magnitude))+" dB");
            }
            else text.AppendLine("Fundamental ratio unavailable: input fundamental vanishes or analysis frequency is zero.");
            text.AppendLine("AC RMS ratio = "+(AcRmsRatio.HasValue?N(AcRmsRatio.Value):"Unavailable: input AC RMS vanishes"));
            text.AppendLine("INPUT\n"+Input.Describe());
            text.AppendLine("OUTPUT\n"+Output.Describe());
            return text.ToString();
        }
    }
}
