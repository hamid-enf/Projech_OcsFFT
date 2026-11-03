// Actual SignalLevelBound + real synthetic SignalFactory; no hardware.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
    private static int passed,failed;
    private static void Check(string n, Func<bool> f)
    { bool ok=false;try{ok=f();}catch(Exception e){Console.WriteLine("  "+e.GetType().Name+": "+e.Message);}Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)passed++;else failed++; }
    private static SignalRecipe Tone(double amp,double dc=0)
    { var r=new SignalRecipe{Kind=SignalRecipeKind.Tones,SampleRateHz=10000,DcOffset=dc};r.Tones.Add(new ToneRecipe{FrequencyHz=100,Amplitude=amp});return r; }
    private static SignalRecipe Mod(SignalRecipeKind kind,double carrier,double mod,double control)
    { return new SignalRecipe{Kind=kind,SampleRateHz=10000,CarrierHz=1000,CarrierAmplitude=carrier,Depth=control,SumWeight=control,
        MarkHz=1500,DeviationHz=100,PhaseDeviationDeg=30,FskTonesHz=new double[]{1000,1500,2000},Modulator=Tone(mod)}; }
    private static bool Bound(SignalRecipe r,double expected)
    { double b;return SignalLevelBound.TryPanelBound(r,out b) && b>=expected && b-expected <= Math.Max(1e-12,Math.Abs(expected)*1e-12); }
    private static bool Unknown(SignalRecipe r)
    { double b;return !SignalLevelBound.TryPanelBound(r,out b); }
    private static bool Covers(SignalRecipe r)
    {
        double b;if(!SignalLevelBound.TryPanelBound(r,out b))return false;
        var x=SignalFactory.Create(r).Generate(2048);
        foreach(double v in x) if(double.IsNaN(v)||double.IsInfinity(v)||Math.Abs(v)>b) return false;
        return true;
    }
    private static bool RandomOracle()
    {
        var rng=new Random(538); int n=0;
        for(int i=0;i<600;i++)
        {
            double a=(rng.NextDouble()*2-1)*4, m=(rng.NextDouble()*2-1)*3, d=(rng.NextDouble()*2-1)*1.5;
            var mod=Mod(SignalRecipeKind.Am,a,m,d);mod.Modulator.DcOffset=(rng.NextDouble()*2-1)*2;
            mod.Modulator.Tones[0].Shape=(WaveShape)(i%4);
            if(!Covers(mod))return false; n++;
            var dsb=Mod(SignalRecipeKind.DsbSc,a,m,0); if(!Covers(dsb))return false; n++;
            var sum=Mod(SignalRecipeKind.Sum,a,m,Math.Abs(d)); if(!Covers(sum))return false; n++;
        }
        Console.WriteLine("independent deterministic actual-wave oracle: "+n+" recipes");return n==1800;
    }
    private static bool Rms(SignalRecipe r,double expected)
    { double v;return SignalLevelBound.TryEffectiveRms(r,out v)&&Math.Abs(v-expected)<=Math.Max(1e-9,Math.Abs(expected)*1e-9); }
    private static bool NoRms(SignalRecipe r)
    { double v;return !SignalLevelBound.TryEffectiveRms(r,out v); }
    private static bool RmsMatchesWave(SignalRecipe r,double tolerance)
    {
        double v;if(!SignalLevelBound.TryEffectiveRms(r,out v))return false;
        var x=SignalFactory.Create(r).Generate(20000);
        double sum=0.0;foreach(double s in x) sum+=s*s;
        double observed=Math.Sqrt(sum/x.Length);
        Console.WriteLine("  rms closed form "+v.ToString("F6")+" vs generated "+observed.ToString("F6"));
        return Math.Abs(observed-v)<=Math.Max(1e-12,v*tolerance);
    }
    private static int Main()
    {
        Check("AM accounts for carrier, depth and modulator",()=>Bound(Mod(SignalRecipeKind.Am,3,1,.5),4.5));
        Check("AM accounts for signed depth and DC",()=>{var r=Mod(SignalRecipeKind.Am,-2,-3,-.5);r.Modulator.DcOffset=1;return Bound(r,6);});
        Check("DSB includes modulator magnitude",()=>Bound(Mod(SignalRecipeKind.DsbSc,2,3,0),6));
        Check("sum includes weighted modulator",()=>Bound(Mod(SignalRecipeKind.Sum,1,3,2),7));
        Check("tone bound includes DC and absolute amplitudes",()=>{var r=Tone(-2,.5);r.Tones.Add(new ToneRecipe{FrequencyHz=200,Amplitude=1});return Bound(r,3.5);});
        Check("arbitrary table maximum is used",()=>Bound(new SignalRecipe{Kind=SignalRecipeKind.Arbitrary,Table=new double[]{2,-3}},3));
        Check("sweep bound includes offset and maximum amplitude",()=>Bound(new SignalRecipe{Kind=SignalRecipeKind.Sweep,SweepTarget=SweepTarget.Amplitude,SweepAmplitudeStart=1,SweepAmplitudeEnd=3,DcOffset=-.5},3.5));
        Check("overflowing sweep interpolation is unknown",()=>Unknown(new SignalRecipe{Kind=SignalRecipeKind.Sweep,SweepTarget=SweepTarget.Amplitude,SweepAmplitudeStart=1.7e308,SweepAmplitudeEnd=-1.7e308}));
        Check("sampled sweep stays inside its outward bound",()=>Covers(new SignalRecipe{Kind=SignalRecipeKind.Sweep,SampleRateHz=10000,SweepTarget=SweepTarget.Amplitude,SweepStartHz=1000,SweepEndHz=1000,SweepAmplitudeStart=1,SweepAmplitudeEnd=3,SweepPeriodSec=.1,DcOffset=-.5}));
        Check("FM bound is carrier not an assumed modulator bound",()=>Bound(Mod(SignalRecipeKind.Fm,-3,1,0),3));
        Check("PM and keying bound carrier",()=>Bound(Mod(SignalRecipeKind.Pm,2,1,0),2)&&Bound(Mod(SignalRecipeKind.Fsk,2,1,0),2)&&Bound(Mod(SignalRecipeKind.Ask,2,1,.5),2));
        Check("zero carrier retains exact zero bound",()=>Bound(Mod(SignalRecipeKind.Am,0,1,.5),0));
        Check("unknown noise is not guessed",()=>{var r=Mod(SignalRecipeKind.Am,1,1,.5);r.Modulator.NoiseRms=.1;return Unknown(r);});
        Check("unknown modulator kind is not guessed",()=>{var r=Mod(SignalRecipeKind.Am,1,1,.5);r.Modulator.Kind=SignalRecipeKind.NoiseBand;return Unknown(r);});
        Check("nonfinite modulator is not guessed",()=>{var r=Mod(SignalRecipeKind.Am,1,double.NaN,.5);return Unknown(r);});
        Check("empty and nonfinite tables are unknown",()=>Unknown(new SignalRecipe{Kind=SignalRecipeKind.Arbitrary,Table=new double[0]})&&Unknown(new SignalRecipe{Kind=SignalRecipeKind.Arbitrary,Table=new double[]{0,double.PositiveInfinity}}));
        Check("parent noise and imperfections are unknown",()=>{var r=Tone(1);r.NoiseSigmaVolts=.1;return Unknown(r);});
        Check("stacked and disabled base are unknown",()=>{var r=Tone(1);r.Layers.Add(new SignalLayerRecipe{Recipe=Tone(1)});var s=Tone(1);s.BaseEnabled=false;return Unknown(r)&&Unknown(s);});
        Check("channel B and IQ are not claimed",()=>{var r=Tone(1);r.ChannelB=Tone(1);return Unknown(r)&&Unknown(new SignalRecipe{Kind=SignalRecipeKind.Iq,CarrierAmplitude=1,Modulator=Tone(1)});});
        Check("invalid ASK depth is unknown",()=>Unknown(Mod(SignalRecipeKind.Ask,2,1,1.5)));
        Check("overflow bound is unknown not infinity",()=>Unknown(Mod(SignalRecipeKind.Am,double.MaxValue,1,2)));
        Check("positive underflow is rounded outward",()=>{var r=Mod(SignalRecipeKind.DsbSc,double.Epsilon,.5,0);double b;return SignalLevelBound.TryPanelBound(r,out b)&&b>=double.Epsilon;});
        Check("actual synthetic waves stay inside bounds",()=>Covers(Mod(SignalRecipeKind.Am,2,1,.5))&&Covers(Mod(SignalRecipeKind.Fm,2,1,0))&&Covers(Mod(SignalRecipeKind.Pm,2,1,0)));
        Check("AM effective RMS matches the closed form",()=>Rms(Mod(SignalRecipeKind.Am,3,1,.5),3.0/Math.Sqrt(2.0)*Math.Sqrt(1.0+0.25*0.5)));
        Check("DSB effective RMS uses the modulator as the depth",()=>Rms(Mod(SignalRecipeKind.DsbSc,2,3,0),3.0));
        Check("sum effective RMS adds powers",()=>Rms(Mod(SignalRecipeKind.Sum,1,3,2),Math.Sqrt(0.5+18.0)));
        Check("single sine tone RMS with and without DC",()=>Rms(Tone(1),1.0/Math.Sqrt(2.0))&&Rms(Tone(1,.5),Math.Sqrt(0.25+0.5)));
        Check("constant-envelope FM keeps A over root two",()=>Rms(Mod(SignalRecipeKind.Fm,2,1,0),2.0/Math.Sqrt(2.0)));
        Check("effective RMS never exceeds the conservative bound",()=>{double v,b;var r=Mod(SignalRecipeKind.Am,3,1,.5);return SignalLevelBound.TryEffectiveRms(r,out v)&&SignalLevelBound.TryPanelBound(r,out b)&&v<=b;});
        Check("non-sine, multi-tone, table and noisy panels stay unknown",()=>{
            var duty=Mod(SignalRecipeKind.Am,1,1,.5);duty.Modulator.Tones[0].Duty=.25;
            var square=Mod(SignalRecipeKind.Am,1,1,.5);square.Modulator.Tones[0].Shape=WaveShape.Square;
            var two=Mod(SignalRecipeKind.Am,1,1,.5);two.Modulator.Tones.Add(new ToneRecipe{FrequencyHz=300,Amplitude=1});
            var noisy=Mod(SignalRecipeKind.Am,1,1,.5);noisy.Modulator.NoiseRms=.1;
            var table=new SignalRecipe{Kind=SignalRecipeKind.Arbitrary,Table=new double[]{1,-1}};
            return NoRms(duty)&&NoRms(square)&&NoRms(two)&&NoRms(noisy)&&NoRms(table);
        });
        Check("closed form matches the generated wave (AM/DSB/Sum/tone/FM)",()=>RmsMatchesWave(Mod(SignalRecipeKind.Am,3,1,.5),.01)&&RmsMatchesWave(Mod(SignalRecipeKind.DsbSc,2,3,0),.01)&&RmsMatchesWave(Mod(SignalRecipeKind.Sum,1,3,2),.01)&&RmsMatchesWave(Tone(1,.5),.01)&&RmsMatchesWave(Mod(SignalRecipeKind.Fm,2,1,0),.01));
        Check("deterministic 1800-recipe containment oracle",RandomOracle);
        Console.WriteLine("SIGNAL LEVEL BOUND: "+passed+" passed / "+failed+" failed; synthetic only");return failed==0?0:1;
    }
}
