using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    // Analytic signal-processing fixtures only. These do not assert a solved circuit.
    internal static class FunctionalSignalBoundaryTests
    {
        private static PhysicalAssemblyRun Trace(double[] times,double[] positive,double[] negative=null)
        {
            if(times.Length!=positive.Length||negative!=null&&negative.Length!=times.Length)
                throw new ArgumentException("Fixture arrays must have equal lengths.");
            var builder=new AssemblyRecipeBuilder("functional.signal.boundary");
            builder.Node("p").Node("n");
            builder.Primitive("p-load",AssemblyPrimitive.Resistor,"p","0",1000,-.02,0);
            builder.Primitive("n-load",AssemblyPrimitive.Resistor,"n","0",1000,.02,0);
            var graph=builder.Build(.001,1);
            var layout=new AssemblyUnknownLayout(graph);
            var samples=new List<PhysicalAssemblySnapshot>();
            for(int index=0;index<times.Length;index++)
            {
                var vector=layout.Initial();
                vector[layout.Index("node.p")]=positive[index];
                vector[layout.Index("node.n")]=negative?[index]??0;
                samples.Add(new PhysicalAssemblySnapshot(layout,times[index],vector,new AssemblyMemory(),null,0));
            }
            return new PhysicalAssemblyRun(graph,layout,.001,samples);
        }
        private static FunctionalSignalReview Review(PhysicalAssemblyRun run,double start=0,double end=1,double frequency=1,int harmonics=8)
        {
            return new FunctionalSignalReview(run,"p","n",start,end,frequency,harmonics);
        }
        private static void Near(double actual,double expected,double absolute,string message)
        {
            SelfTestHost.Check(double.IsFinite(actual)&&Math.Abs(actual-expected)<=absolute,
                "signal boundary: "+message+"; actual="+actual+" expected="+expected);
        }
        private static void Refuse(Action action,string message)
        {
            SelfTestHost.CheckThrows<ArgumentException>(action,"signal boundary refusal: "+message);
        }
        public static void Run()
        {
            DcSignal();
            RightHeldConvention();
            WeightedPlateaus();
            TinyRippleOnLargeDc();
            NonIntegralWindowOffsetInvariance();
            DifferentialReference();
            ReversedPolarity();
            ClippedIntervals();
            ZeroFrequency();
            HarmonicInventory();
            TransferRatios();
            VanishingTransfer();
            InvalidTimeWindows();
            InvalidFrequencies();
            InvalidNodes();
            MalformedClock();
            NonfiniteVoltages();
            PrefixInsideWindow();
            PulseEqualities();
            PulseDwellAndGray();
            PulsePeriods();
            PulseRefusals();
            SharedWindowRefusals();
        }
        private static void DcSignal()
        {
            var run=Trace(new[] {0.0,.25,.75,1.0},new[] {-800.0,3,3,3});
            var review=Review(run);
            Near(review.Mean,3,0,"DC mean ignores initial assumption as an interval value");
            Near(review.Rms,3,0,"DC total RMS is magnitude");
            Near(review.AcRms,0,0,"constant retained interval values have zero AC RMS");
            Near(review.Minimum,3,0,"initial endpoint does not fabricate interval minimum");
            Near(review.Maximum,3,0,"constant interval maximum");
            Near(review.PeakToPeak,0,0,"constant waveform has zero ripple");
            SelfTestHost.Check(review.Harmonics.All(h=>h.PeakPhasor==Complex.Zero),
                "DC mean removal gives exactly zero harmonic phasors");
            SelfTestHost.Check(!review.RetainedHarmonicRatio.HasValue,"DC has no invented distortion ratio");
        }
        private static void RightHeldConvention()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {99.0,1,-1});
            var review=Review(run);
            Near(review.Mean,0,0,"equal positive/negative held intervals have zero mean");
            Near(review.Rms,1,0,"square waveform total RMS");
            Near(review.AcRms,1,0,"zero-mean waveform AC RMS");
            Near(review.Harmonics[0].PeakPhasor.Real,0,1e-14,"square-wave cosine component");
            Near(review.Harmonics[0].PeakPhasor.Imaginary,-4/Math.PI,1e-14,"analytic sine-square fundamental");
            Near(review.Harmonics[1].PeakPhasor.Magnitude,0,1e-14,"symmetric square even harmonic vanishes");
            Near(review.Harmonics[2].PeakPhasor.Imaginary,-4/(3*Math.PI),1e-14,"analytic third harmonic");
            Near(review.Points[0].Volts,1,0,"first plotted plateau is accepted endpoint value");
            Near(review.Points[0].Seconds,0,0,"first plateau starts at window boundary");
        }
        private static void WeightedPlateaus()
        {
            var run=Trace(new[] {0.0,.25,1.0},new[] {0.0,2,4});
            var review=Review(run);
            Near(review.Mean,3.5,0,"mean is weighted by actual intervals, not endpoint count");
            Near(review.Rms,Math.Sqrt(13),1e-14,"weighted total second moment");
            Near(review.AcRms,Math.Sqrt(.75),1e-14,"weighted centered second moment");
            Near(review.Minimum,2,0,"weighted waveform lower plateau");
            Near(review.Maximum,4,0,"weighted waveform upper plateau");
            Near(review.MaximumEndpointSlew,8,1e-14,"slew uses complete accepted endpoint differences");
            SelfTestHost.Check(review.Points.Count==3,"one initial window point plus two accepted intervals");
        }
        private static void TinyRippleOnLargeDc()
        {
            double ripple=Math.ScaleB(1,-20);
            var run=Trace(new[] {0.0,.5,1.0},new[] {900.0,900+ripple,900-ripple});
            var review=Review(run);
            Near(review.Mean,900,0,"symmetric exactly represented ripple keeps independent DC mean");
            Near(review.AcRms,ripple,ripple*1e-12,"tiny AC is not lost by subtracting two large second moments");
            Near(review.PeakToPeak,2*ripple,0,"tiny ripple retains extrema");
            Near(review.Harmonics[0].PeakPhasor.Imaginary,-4*ripple/Math.PI,ripple*1e-12,
                "tiny harmonic is integrated after centering, not by subtracting large DC phasors");
            SelfTestHost.Check(review.Rms>=review.AcRms,"large DC total RMS remains above ripple RMS");
            SelfTestHost.Check(review.RetainedHarmonicRatio.HasValue,"represented nonvanishing ripple has harmonic ratio");
        }
        private static void NonIntegralWindowOffsetInvariance()
        {
            var baseRun=Trace(new[] {0.0,.2,.6,1.0},new[] {0.0,.25,-.5,.75});
            var offsetRun=Trace(new[] {0.0,.2,.6,1.0},new[] {700.0,700.25,699.5,700.75});
            var baseline=Review(baseRun,.1,.9,1.3);
            var shifted=Review(offsetRun,.1,.9,1.3);
            Near(shifted.Mean-baseline.Mean,700,1e-12,"DC translation changes only finite-window mean");
            Near(shifted.AcRms,baseline.AcRms,1e-13,"nonintegral-cycle AC RMS remains DC invariant");
            Near(shifted.PeakToPeak,baseline.PeakToPeak,0,"DC translation preserves ripple extrema");
            for(int index=0;index<baseline.Harmonics.Count;index++)
            {
                Near((shifted.Harmonics[index].PeakPhasor-baseline.Harmonics[index].PeakPhasor).Magnitude,
                    0,1e-13,"DC translation preserves centered finite-window harmonic "+index);
            }
        }
        private static void DifferentialReference()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,5,7},new[] {0.0,4,8});
            var review=Review(run);
            Near(review.Mean,0,0,"mean uses positive minus negative node");
            Near(review.AcRms,1,0,"differential common mode does not contribute ripple");
            Near(review.Minimum,-1,0,"negative differential endpoint retained");
            Near(review.Maximum,1,0,"positive differential endpoint retained");
            SelfTestHost.Check(review.PositiveNode=="p"&&review.NegativeNode=="n","node identities retained");
            var zero=new FunctionalSignalReview(run,"p","p",0,1,1);
            Near(zero.Mean,0,0,"same-node differential is a legitimate zero signal");
            Near(zero.AcRms,0,0,"same-node comparison has no AC ripple");
        }
        private static void ReversedPolarity()
        {
            var run=Trace(new[] {0.0,.3,1.0},new[] {0.0,1,3});
            var forward=Review(run);
            var reverse=new FunctionalSignalReview(run,"n","p",0,1,1);
            Near(reverse.Mean,-forward.Mean,1e-14,"swapped terminals reverse mean sign");
            Near(reverse.Rms,forward.Rms,1e-14,"swapped terminals preserve total RMS");
            Near(reverse.AcRms,forward.AcRms,1e-14,"swapped terminals preserve centered RMS");
            Near(reverse.Minimum,-forward.Maximum,0,"swapped minimum is negative old maximum");
            Near(reverse.Maximum,-forward.Minimum,0,"swapped maximum is negative old minimum");
            Near((reverse.Harmonics[0].PeakPhasor+forward.Harmonics[0].PeakPhasor).Magnitude,
                0,1e-14,"swapped terminals reverse complex harmonic");
        }
        private static void ClippedIntervals()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            var review=Review(run,.25,.75);
            Near(review.Start,.25,0,"clipped start retained");
            Near(review.End,.75,0,"clipped end retained");
            Near(review.Mean,0,0,"clipped equal plateau portions retain zero mean");
            Near(review.AcRms,1,0,"clipping does not interpolate plateau values");
            Near(review.Points[0].Seconds,.25,0,"point inventory begins at clipped start");
            Near(review.Points.Last().Seconds,.75,0,"point inventory ends at clipped end");
            var single=Review(run,.1,.4);
            Near(single.Mean,1,0,"window entirely inside one interval uses accepted right value");
            Near(single.AcRms,0,0,"single clipped plateau has no invented transition");
        }
        private static void ZeroFrequency()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            var review=Review(run,frequency:0);
            Near(review.AcRms,1,0,"zero analysis frequency does not disable time-domain RMS");
            SelfTestHost.Check(review.Harmonics.All(h=>h.Hertz==0&&h.PeakPhasor==Complex.Zero),
                "zero frequency explicitly marks every harmonic phasor zero");
            SelfTestHost.Check(!review.RetainedHarmonicRatio.HasValue,"zero frequency has no fabricated harmonic ratio");
            SelfTestHost.Check(review.Describe().Contains("Unavailable",StringComparison.Ordinal),
                "description exposes unavailable harmonic ratio");
        }
        private static void HarmonicInventory()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            var one=Review(run,harmonics:1);
            SelfTestHost.Check(one.Harmonics.Count==1,"minimum requested harmonic count retained");
            Near(one.RetainedHarmonicRatio.Value,0,0,"one-harmonic inventory has zero retained overtone sum");
            var full=Review(run,frequency:2,harmonics:32);
            SelfTestHost.Check(full.Harmonics.Count==32,"maximum requested harmonic count retained");
            for(int index=0;index<full.Harmonics.Count;index++)
            {
                SelfTestHost.Check(full.Harmonics[index].Order==index+1,"ordered harmonic index "+index);
                Near(full.Harmonics[index].Hertz,2*(index+1),0,"independently requested frequency multiplication");
            }
        }
        private static void TransferRatios()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,2,-2},new[] {0.0,1,-1});
            var transfer=new FunctionalTransferReview(run,"n","p","0",0,1,1);
            Near(transfer.AcRmsRatio.Value,2,1e-14,"AC RMS gain uses actual two-node signals");
            Near(transfer.FundamentalRatio.Value.Real,2,1e-14,"complex gain magnitude for scaled waveform");
            Near(transfer.FundamentalRatio.Value.Imaginary,0,1e-14,"scaled waveform has no invented phase shift");
            SelfTestHost.Check(transfer.Input.PositiveNode=="n","input review keeps input identity");
            SelfTestHost.Check(transfer.Output.PositiveNode=="p","output review keeps output identity");
            SelfTestHost.Check(transfer.Describe().Contains("not a separate linearized solve",StringComparison.Ordinal),
                "transfer description does not claim an independent AC solve");
        }
        private static void VanishingTransfer()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,2,-2},new[] {0.0,1,1});
            var transfer=new FunctionalTransferReview(run,"n","p","0",0,1,1);
            SelfTestHost.Check(!transfer.FundamentalRatio.HasValue,"constant input has no finite fundamental gain");
            SelfTestHost.Check(!transfer.AcRmsRatio.HasValue,"constant input has no finite AC RMS gain");
            Near(transfer.Input.AcRms,0,0,"input DC is not treated as AC denominator");
            Near(transfer.Output.AcRms,2,0,"undefined transfer does not erase observed output ripple");
        }
        private static void InvalidTimeWindows()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            Refuse(()=>Review(run,-.1,1),"negative start");
            Refuse(()=>Review(run,0,1.1),"end beyond accepted trajectory");
            Refuse(()=>Review(run,.5,.5),"zero duration");
            Refuse(()=>Review(run,.75,.25),"reversed duration");
            Refuse(()=>Review(run,double.NaN,1),"NaN start");
            Refuse(()=>Review(run,0,double.NaN),"NaN end");
            Refuse(()=>Review(run,double.NegativeInfinity,1),"infinite start");
            Refuse(()=>Review(run,0,double.PositiveInfinity),"infinite end");
            Refuse(()=>Review(null),"missing trajectory");
        }
        private static void InvalidFrequencies()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            Refuse(()=>Review(run,frequency:-1),"negative frequency");
            Refuse(()=>Review(run,frequency:double.NaN),"NaN frequency");
            Refuse(()=>Review(run,frequency:double.PositiveInfinity),"infinite frequency");
            Refuse(()=>Review(run,frequency:1e8+1),"frequency above retained bound");
            Refuse(()=>Review(run,harmonics:0),"empty harmonic inventory");
            Refuse(()=>Review(run,harmonics:33),"unbounded harmonic inventory");
        }
        private static void InvalidNodes()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            Refuse(()=>new FunctionalSignalReview(run,"missing","n",0,1,1),"unknown positive node");
            Refuse(()=>new FunctionalSignalReview(run,"p","missing",0,1,1),"unknown negative node");
            Refuse(()=>new FunctionalSignalReview(run,"P","n",0,1,1),"node matching remains ordinal");
            Refuse(()=>new FunctionalSignalReview(run,null,"n",0,1,1),"null node");
            Refuse(()=>new FunctionalSignalReview(run,"p"," ",0,1,1),"blank reference node");
        }
        private static void MalformedClock()
        {
            Refuse(()=>Review(Trace(new[] {0.0,.5,.5,1.0},new[] {0.0,1,2,3})),"duplicate endpoint clock");
            Refuse(()=>Review(Trace(new[] {0.0,.7,.5,1.0},new[] {0.0,1,2,3})),"reversed interior clock");
            Refuse(()=>Review(Trace(new[] {0.0,double.NaN,1.0},new[] {0.0,1,2})),"NaN interior clock");
            Refuse(()=>Review(Trace(new[] {0.0,double.PositiveInfinity,1.0},new[] {0.0,1,2})),"infinite interior clock");
            Refuse(()=>Review(Trace(new[] {-.1,.5,1.0},new[] {0.0,1,2})),"negative retained endpoint");
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.1},new[] {0.0,1,2})),"retained endpoint after document duration");
            Refuse(()=>Review(Trace(new[] {0.0},new[] {0.0})),"initial-only history");
            Refuse(()=>Review(Trace(Array.Empty<double>(),Array.Empty<double>())),"empty history");
        }
        private static void NonfiniteVoltages()
        {
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.0},new[] {0.0,double.NaN,1})),"NaN positive potential");
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.0},new[] {0.0,1,double.PositiveInfinity})),"infinite positive potential");
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.0},new[] {0.0,1,2},new[] {0.0,double.NaN,0})),"NaN reference potential");
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.0},new[] {0.0,1,2},new[] {0.0,0,double.NegativeInfinity})),"infinite reference potential");
            Refuse(()=>Review(Trace(new[] {0.0,.5,1.0},new[] {0.0,double.MaxValue,0},new[] {0.0,-double.MaxValue,0})),
                "finite endpoints whose subtraction overflows");
        }
        private static void PrefixInsideWindow()
        {
            var run=Trace(new[] {.25,.5,.75},new[] {0.0,2,4});
            Refuse(()=>Review(run,0,.75),"review cannot invent an unretained prefix");
            Refuse(()=>Review(run,.25,1),"review cannot extrapolate beyond last accepted time");
            var review=Review(run,.25,.75);
            Near(review.Mean,3,0,"valid incomplete retained window remains inspectable");
            Near(review.AcRms,1,0,"valid prefix uses only its represented intervals");
            SelfTestHost.Check(!run.IsComplete,"fixture deliberately remains an incomplete retained trajectory");
        }
        private static void PulseEqualities()
        {
            var run=Trace(new[] {0.0,.25,.5,.75,1.0},new[] {0.0,2,1,0,2});
            var pulses=new FunctionalPulseReview(run,"p","n",0,4,0,2,false);
            SelfTestHost.Check(pulses.Crossings.Count==3,"explicit high/low equalities and held gray produce three transitions");
            SelfTestHost.Check(pulses.Crossings[0].Rising,"high equality enters high state");
            SelfTestHost.Check(!pulses.Crossings[1].Rising,"low equality enters low state");
            Near(pulses.Crossings[1].AfterSeconds,.75,0,"gray state held until accepted low equality");
            Near(pulses.HighSeconds,.5,0,"prior-state high dwell remains distinct from right-held signal RMS");
            Near(pulses.LowSeconds,.5,0,"prior-state low dwell closes retained span");
            Near(pulses.GraySeconds,.25,0,"gray exposure uses accepted endpoint voltage");
            Near(pulses.MeanRisingPeriod.Value,.75,0,"period uses accepted rising endpoint brackets");
        }
        private static void PulseDwellAndGray()
        {
            var run=Trace(new[] {0.0,.2,.6,1.0},new[] {0.0,1,1,1});
            var low=new FunctionalPulseReview(run,"p","n",0,3,0,2,false);
            var high=new FunctionalPulseReview(run,"p","n",0,3,0,2,true);
            Near(low.LowSeconds,1,0,"gray waveform retains explicit initially low state");
            Near(high.HighSeconds,1,0,"same gray waveform retains explicit initially high state");
            Near(low.GraySeconds,1,0,"gray exposure is independent of retained threshold state");
            Near(high.GraySeconds,1,0,"high initial state does not alter gray exposure");
            SelfTestHost.Check(low.Crossings.Count==0&&high.Crossings.Count==0,"gray values cannot invent crossings");
            SelfTestHost.Check(low.Spans[0].LeftCensored&&low.Spans[0].RightCensored,"whole gray-only low span is censored both sides");
            SelfTestHost.Check(!low.EstimatedHertz.HasValue,"no transitions do not imply a zero-frequency measurement");
        }
        private static void PulsePeriods()
        {
            var run=Trace(new[] {0.0,.2,.4,.6,.8,1.0},new[] {0.0,3,0,3,0,3});
            var pulses=new FunctionalPulseReview(run,"p","n",0,5,1,2,false);
            SelfTestHost.Check(pulses.Crossings.Count==5,"all accepted alternating transitions retained");
            Near(pulses.MeanRisingPeriod.Value,.4,1e-14,"mean of retained rising periods");
            Near(pulses.MinimumRisingPeriod.Value,.4,1e-14,"minimum retained rising period");
            Near(pulses.MaximumRisingPeriod.Value,.4,1e-14,"maximum retained rising period");
            Near(pulses.EstimatedHertz.Value,2.5,1e-13,"frequency is reciprocal of mean period");
            Near(pulses.HighSeconds+pulses.LowSeconds,1,1e-14,"dwell partitions full selected window");
            SelfTestHost.Check(pulses.Crossings.All(c=>c.Width>0),"every crossing retains a positive bracket, not a localized event");
            SelfTestHost.Check(pulses.Csv().Contains("bracket_width_seconds",StringComparison.Ordinal),"pulse export retains bracket uncertainty field");
        }
        private static void SharedWindowRefusals()
        {
            var duplicate=Trace(new[] {0.0,.5,.5},new[] {0.0,1,2});
            Refuse(()=>new FunctionalThermalReview(duplicate,0,2),"thermal review cannot integrate zero dt");
            Refuse(()=>new FunctionalCircuitSupportReview(duplicate,0,2),"support review cannot accept duplicate clock");
            Refuse(()=>new FunctionalCircuitReceipts(duplicate,0,2),"energy review cannot divide by zero dt");
            var reverse=Trace(new[] {0.0,.75,.5},new[] {0.0,1,2});
            Refuse(()=>new FunctionalThermalReview(reverse,0,2),"thermal review cannot integrate negative dt");
            Refuse(()=>new FunctionalCircuitSupportReview(reverse,0,2),"support review cannot accept reversed clock");
            Refuse(()=>new FunctionalCircuitReceipts(reverse,0,2),"energy review cannot integrate reversed clock");
            var bad=Trace(new[] {0.0,double.NaN,1.0},new[] {0.0,1,2});
            Refuse(()=>new FunctionalThermalReview(bad,0,2),"thermal review refuses nonfinite clock");
            Refuse(()=>new FunctionalCircuitSupportReview(bad,0,2),"support review refuses nonfinite clock");
            Refuse(()=>new FunctionalCircuitReceipts(bad,0,2),"energy review refuses nonfinite clock");
            Refuse(()=>new FunctionalThermalReview(null,0,1),"thermal review requires trajectory");
            Refuse(()=>new FunctionalCircuitSupportReview(null,0,1),"support review requires trajectory");
            Refuse(()=>new FunctionalCircuitReceipts(null,0,1),"energy review requires trajectory");
            var valid=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,2});
            Refuse(()=>new FunctionalThermalReview(valid,1,1),"thermal review requires nonempty index window");
            Refuse(()=>new FunctionalCircuitSupportReview(valid,2,1),"support review requires ordered indices");
            Refuse(()=>new FunctionalCircuitReceipts(valid,0,3),"energy review refuses out-of-range index");
            FunctionalReviewWindow.Endpoints(valid,1,2);
            SelfTestHost.Check(valid.Samples[1].Seconds==.5,
                "shared window inspection never mutates retained endpoint times");
        }
        private static void PulseRefusals()
        {
            var run=Trace(new[] {0.0,.5,1.0},new[] {0.0,1,-1});
            Refuse(()=>new FunctionalPulseReview(run,"p","n",-1,2,0,1,false),"negative endpoint index");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",1,1,0,1,false),"zero endpoint span");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",0,3,0,1,false),"last index beyond history");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",0,2,1,1,false),"equal pulse thresholds");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",0,2,2,1,false),"reversed pulse thresholds");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",0,2,double.NaN,1,false),"NaN pulse threshold");
            Refuse(()=>new FunctionalPulseReview(run,"p","n",0,2,0,double.PositiveInfinity,false),"infinite pulse threshold");
            var duplicate=Trace(new[] {0.0,.5,.5},new[] {0.0,1,-1});
            Refuse(()=>new FunctionalPulseReview(duplicate,"p","n",0,2,0,1,false),"pulse review refuses duplicate clock");
            var bad=Trace(new[] {0.0,.5,1.0},new[] {0.0,double.NaN,1});
            Refuse(()=>new FunctionalPulseReview(bad,"p","n",0,2,0,1,false),"pulse review refuses nonfinite signal");
        }
    }
}
