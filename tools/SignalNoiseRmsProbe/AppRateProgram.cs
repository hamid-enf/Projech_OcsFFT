using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
class Program
{
    // ACTUAL_APP_RATE_METHOD
    static int pass,fail;
    static void Check(bool ok,string name) { Console.WriteLine((ok?"[PASS] ":"[FAIL] ")+name); if(ok)pass++;else fail++; }
    static SignalRecipe Noise(double cutoff) { return new SignalRecipe { Kind=SignalRecipeKind.NoiseBand,SampleRateHz=48000,
        NoiseRms=0.2,NoiseCutoffHz=cutoff,Seed=42,NoiseNormalizeOutputRms=true }; }
    static bool Equal(double[] a,double[] b) {for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    static int Main()
    {
        var full=Noise(24000); PropagateChannelSampleRate(full,48000);
        Check(full.NoiseCutoffHz==24000 && SignalFactory.Create(full) is SignalGenerator
            && Equal(SignalFactory.Create(full).Generate(1024),new SignalGenerator(48000,new Tone[0],0.2,0,42).Generate(1024)),
            "Nyquist cutoff remains white and produces the exact seeded stream after UI propagation");
        var over=Noise(100000);PropagateChannelSampleRate(over,10000);
        Check(over.NoiseCutoffHz==100000 && over.SampleRateHz==10000 && SignalFactory.Create(over) is SignalGenerator,
            "a new sample rate does not silently rewrite a full-band user cutoff");
        var root=new SignalRecipe { Kind=SignalRecipeKind.Tones,SampleRateHz=48000,Modulator=Noise(24000),
            Steps=new List<SequenceStepRecipe> {new SequenceStepRecipe {Recipe=Noise(30000)}},
            Layers=new List<SignalLayerRecipe> {new SignalLayerRecipe {Recipe=Noise(480)}}};
        PropagateChannelSampleRate(root,32000);
        Check(root.Modulator.NoiseCutoffHz==24000 && root.Modulator.SampleRateHz==32000
            && root.Steps[0].Recipe.NoiseCutoffHz==30000 && root.Steps[0].Recipe.SampleRateHz==32000
            && root.Layers[0].Recipe.NoiseCutoffHz==480 && root.Layers[0].Recipe.SampleRateHz==32000,
            "nested noise cutoffs are preserved while sample rate propagates through modulators steps and layers");
        Console.WriteLine("SIGNAL LAB NOISE RATE WIRING: "+pass+" passed / "+fail+" failed (real extracted method; not WPF)");
        return fail==0?0:1;
    }
}
