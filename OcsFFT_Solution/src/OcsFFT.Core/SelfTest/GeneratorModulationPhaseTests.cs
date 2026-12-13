using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core
{
    internal static class GeneratorModulationPhaseTests
    {
        private static GeneratorSettings Settings(GeneratorMode mode,double depth=.5,double deviation=.1)
        { return new GeneratorSettings(GeneratorWaveform.Sine,mode,GeneratorLoadDisplay.HighImpedance,
            1,1,0,0,50,1,50,10,.01,1e6,depth,deviation,5,true,false,new[]{-1.0,1.0}); }
        private static bool Refuses(Action action)
        { try { action(); return false; } catch(ArgumentOutOfRangeException) { return true; } }
        internal static void Run()
        {
            var am=Settings(GeneratorMode.AM);
            var fm=Settings(GeneratorMode.FM);
            SelfTestHost.Check(Refuses(()=>am.SourceVolts(1e7))&&Refuses(()=>fm.SourceVolts(1e7)),
                "source phase: AM/FM fast modulation has its own resolution refusal even while slow carrier cycles remain representable");
            SelfTestHost.Check(double.IsFinite(Settings(GeneratorMode.AM,depth:0).SourceVolts(1e7))
                &&double.IsFinite(Settings(GeneratorMode.FM,deviation:0).SourceVolts(1e7)),
                "source phase: zero-depth/deviation modulation does not impose an irrelevant high-frequency phase limit");
            double t=.25/1e6;
            double cycles=GeneratorPhaseMath.FmIntegratedCycles(1,.1,1e6,t);
            double expected=t+.1/(2*Math.PI*1e6);
            SelfTestHost.Check(Math.Abs(cycles-expected)<1e-20,
                "source FM phase: bounded half-angle expression agrees with analytic integrated phase at a modulation quarter cycle");
            double tiny=1e-15;
            double tinyPhase=GeneratorPhaseMath.FmIntegratedCycles(1,.1,1e6,tiny);
            double increment=tinyPhase-tiny;
            SelfTestHost.Check(increment>0&&Math.Abs(increment/(.1*Math.PI*1e6*tiny*tiny)-1)<1e-6,
                "source FM phase: very small modulation phase retains the quadratic integral instead of cancelling one-minus-cosine to zero");
            double first=am.SourceVolts(2.000000125);
            am.SourceVolts(.1);
            am.SourceVolts(100);
            SelfTestHost.Check(first==am.SourceVolts(2.000000125),
                "source modulation: reduction remains pure random-access math, independent of prior evaluations or render order");
            double startHz=1000,endHz=1000.000001,duration=1e6;
            double integrated=GeneratorPhaseMath.IntegratedLogSweepCycles(startHz,endHz,duration,duration);
            double expectedSweep=startHz*duration+(endHz-startHz)*duration*.5;
            SelfTestHost.Check(Math.Abs(integrated-expectedSweep)<3e-7&&integrated-startHz*duration>.49,
                "source log sweep: tiny per-second log slope over a long sweep does not silently discard an observable half-cycle of accumulated phase");
            double descending=GeneratorPhaseMath.IntegratedLogSweepCycles(endHz,startHz,duration,duration);
            SelfTestHost.Check(Math.Abs(descending-integrated)<3e-7
                &&GeneratorPhaseMath.IntegratedLogSweepCycles(1000,1000,2,4)==2000,
                "source log sweep: reverse endpoint symmetry and equal-frequency limit remain stable");
            double fast=GeneratorPhaseMath.IntegratedLogSweepCycles(10,1000,.25,1);
            double slow=GeneratorPhaseMath.IntegratedLogSweepCycles(10,1000,250,1000);
            SelfTestHost.Check(Math.Abs(slow/1000-fast)<1e-12,
                "source log sweep: scaling elapsed and sweep duration changes integrated cycles proportionally, not the waveform's frequency law");
            SelfTestHost.Check(Refuses(()=>GeneratorPhaseMath.ReducedCycles(double.PositiveInfinity,"fixture")),
                "source phase: infinite integrated phase cannot be reduced into a plausible finite waveform");
        }
    }
}
