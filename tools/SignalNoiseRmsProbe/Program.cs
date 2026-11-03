using System;
using System.Collections.Generic;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;

static class Program
{
    static int pass, fail;
    static readonly FieldInfo Flag=typeof(SignalRecipe).GetField("NoiseNormalizeOutputRms");
    static void Check(bool ok,string name,string detail="") { Console.WriteLine((ok?"[PASS] ":"[FAIL] ")+name+" "+detail);if(ok)pass++;else fail++; }
    static SignalRecipe Recipe(double cutoff,int seed,bool normalized)
    {
        var r=new SignalRecipe { Kind=SignalRecipeKind.NoiseBand, SampleRateHz=48000, NoiseRms=0.2,
            NoiseCutoffHz=cutoff, Seed=seed };
        if(Flag!=null) Flag.SetValue(r,normalized); return r;
    }
    static bool Equal(double[] a,double[] b) { if(a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true; }
    static double Rms(double[] x) { double sum=0;foreach(double v in x)sum+=v*v;return Math.Sqrt(sum/x.Length); }
    static double[] Join(params double[][] arr) {int n=0;foreach(var a in arr)n+=a.Length;var r=new double[n];int i=0;foreach(var a in arr){Array.Copy(a,0,r,i,a.Length);i+=a.Length;}return r;}
    static int Main()
    {
        var legacy=Recipe(480,42,false);
        double[] actualLegacy=SignalFactory.Create(legacy).Generate(4096);
        double[] oracleLegacy=new SignalGenerator(48000,new Tone[0],0.2,0,42).Generate(4096);
        double legacyAlpha=1-Math.Exp(-2*Math.PI*480/48000);double prior=oracleLegacy[0];
        for(int i=1;i<oracleLegacy.Length;i++){prior=prior+legacyAlpha*(oracleLegacy[i]-prior);oracleLegacy[i]=prior;}
        Check(Equal(actualLegacy,oracleLegacy),"legacy seeded output remains bit-identical to the old filter");
        Check(Flag!=null,"an explicit persisted output-RMS option exists");
        bool stat=Flag!=null;
        string details="";
        foreach(double fc in new[]{48.0,480.0,4800.0,24000.0}) foreach(int seed in new[]{1,42})
        {
            double rms=Rms(SignalFactory.Create(Recipe(fc,seed,true)).Generate(500000));
            double tolerance=fc==48?0.06:0.03;
            stat &= Math.Abs(rms-0.2) < tolerance*0.2;
            details += "fc="+fc+" seed="+seed+" rms="+rms.ToString("0.000000")+"; ";
        }
        Check(stat,"long finite windows approach requested RMS at four bandwidths and two seeds",details);
        var norm=Recipe(480,42,true);double[] whole=SignalFactory.Create(norm).Generate(5000);
        var chunks=SignalFactory.Create(norm);double[] split=Join(chunks.Generate(1),chunks.Generate(29),chunks.Generate(0),chunks.Generate(4970));
        chunks.Reset();bool reset=Equal(whole,chunks.Generate(5000));
        Check(Flag!=null && Equal(whole,split) && reset && chunks.SamplesEmitted==5000,
            "normalized stream is chunk-continuous and resets deterministically");
        double[] white=new SignalGenerator(48000,new Tone[0],0.2,0,42).Generate(1000);
        double[] full=SignalFactory.Create(Recipe(24000,42,true)).Generate(1000);
        Check(Flag!=null && Equal(white,full),"Nyquist/full-band option preserves exact white-noise stream");
        double alpha=1-Math.Exp(-2*Math.PI*480/48000);double factor=Math.Sqrt(alpha*(2-alpha));
        double[] first=SignalFactory.Create(norm).Generate(1000);bool oracle=Flag!=null && first[0]==white[0];
        for(int i=1;i<first.Length;i++) oracle &= Math.Abs(first[i]-(first[i-1]*(1-alpha)+white[i]*factor))<1e-14;
        Check(oracle,"output matches independent stationary one-pole recurrence from the first sample");
        Dictionary<string,object> oldDict=legacy.ToDict(); var oldLoaded=SignalRecipe.FromDict(oldDict);
        Dictionary<string,object> newDict=norm.ToDict(); var newLoaded=SignalRecipe.FromDict(newDict);
        Check(Flag!=null && !oldDict.ContainsKey("noise_normalize_output_rms") && !(bool)Flag.GetValue(oldLoaded)
            && newDict.ContainsKey("noise_normalize_output_rms") && (bool)Flag.GetValue(newLoaded),
            "legacy serialized recipes stay legacy and the new mode survives round-trip");
        var tiny=Recipe(double.Epsilon,1,true); var nan=Recipe(480,1,true); nan.NoiseRms=double.NaN;
        Check(Flag!=null && tiny.Validate()!=null && nan.Validate()!=null,
            "invalid RMS and an unrepresentable one-pole coefficient are refused");
        Console.WriteLine("SIGNAL NOISE RMS: "+pass+" passed / "+fail+" failed (synthetic; statistical, no WPF/board)");return fail==0?0:1;
    }
}
