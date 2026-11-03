// Product Core contract; analytic sample/phase oracle only, not hardware or WPF.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
internal static class SignalSpectrumContractProbe
{
    static int pass, fail;
    static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    static bool Safe(Func<bool> f){try{return f();}catch(Exception ex){Console.WriteLine("  Exception: "+ex.Message);return false;}}
    static bool Refused(Action f){try{f();return false;}catch(ArgumentException){return true;}}
    static bool RefusedWithMessage(Action f,string text){try{f();return false;}catch(ArgumentException ex){return ex.Message.Contains(text);}}
    static List<double> L(params double[] values){return new List<double>(values);}
    static double[] Synth(double fs,int n,double[] f,double[] a,double[] p){return SpectrumSynthesizer.Synthesize(fs,n,L(f),L(a),L(p));}
    static bool Close(double a,double b,double tol=1e-12){return Math.Abs(a-b)<tol;}
    static double Oracle(double fs,int i,double[] f,double[] a,double[] p)
    {double x=0;for(int k=0;k<f.Length;k++)x+=a[k]*Math.Cos(2*Math.PI*f[k]*i/fs+p[k]*Math.PI/180);return x;}
    static bool ExactLines()
    {
        double[] f={5.25,11}, a={0.7,0.23}, p={30,-120};var y=Synth(64,64,f,a,p);
        for(int i=0;i<y.Length;i++)if(!Close(y[i],Oracle(64,i,f,a,p),1e-11))return false;
        return true;
    }
    static bool Boundary(bool coherent)
    {
        double[] f=coherent?new double[]{5,11}:new double[]{5.25,11};
        double[] a={1,.2},p={30,50};var y=Synth(64,64,f,a,p);
        // Compare the *hypothetical next sample*, not final sample to first.
        double after=Oracle(64,64,f,a,p), delta=Math.Abs(y[0]-after);
        return coherent ? delta<1e-11 : delta>.5;
    }
    static SignalRecipe Tone()
    {
        var r=new SignalRecipe { SampleRateHz=48000 };
        r.Tones.Add(new ToneRecipe { FrequencyHz=1000, Amplitude=.5 });return r;
    }
    static bool RouteSingle()
    {
        var r=Tone();
        var a=SignalLabDacPlanner.PlanWithMath(r,SignalLabDacRoute.ChannelA,SignalLabMathOp.Sum,64,3.3,false,false);
        var b=SignalLabDacPlanner.PlanWithMath(r,SignalLabDacRoute.ChannelB,SignalLabMathOp.Sum,64,3.3,false,false);
        var sum=SignalLabDacPlanner.PlanWithMath(r,SignalLabDacRoute.SumAB,SignalLabMathOp.Sum,64,3.3,false,false);
        return a.Ok && !b.Ok && !sum.Ok && b.Refusal.Contains("requires Channel B") && r.ChannelB==null;
    }
    static bool RouteIq()
    {
        var r=new SignalRecipe{Kind=SignalRecipeKind.Iq,SampleRateHz=48000,CarrierAmplitude=1,SymbolRateHz=1000,IqOrder=4};
        var b=SignalLabDacPlanner.PlanWithMath(r,SignalLabDacRoute.ChannelB,SignalLabMathOp.Sum,64,3.3,false,false);
        return r.ChannelB==null && b.Ok && b.PinVolts.Length==b.EffectivePoints;
    }
    public static int Main()
    {
        Check("exact non-bin line samples match independent formula",Safe(ExactLines));
        Check("coherent multi-line phase repeats at hypothetical next sample",Safe(()=>Boundary(true)));
        Check("non-coherent line disagrees at hypothetical next sample",Safe(()=>Boundary(false)));
        Check("sample rate, list shape and Nyquist refused",Safe(()=>Refused(()=>Synth(0,4,new[]{1.0},new[]{1.0},new[]{0.0})) &&
            Refused(()=>Synth(64,4,new[]{1.0,2.0},new[]{1.0},new[]{0.0})) && Refused(()=>Synth(64,4,new[]{32.0},new[]{1.0},new[]{0.0}))));
        Check("NaN frequency refused",Safe(()=>Refused(()=>Synth(64,4,new[]{double.NaN},new[]{1.0},new[]{0.0}))));
        Check("NaN amplitude refused",Safe(()=>Refused(()=>Synth(64,4,new[]{1.0},new[]{double.NaN},new[]{0.0}))));
        Check("NaN phase refused",Safe(()=>Refused(()=>Synth(64,4,new[]{1.0},new[]{1.0},new[]{double.NaN}))));
        Check("positive infinite amplitude refused",Safe(()=>RefusedWithMessage(()=>Synth(64,4,new[]{1.0},new[]{double.PositiveInfinity},new[]{0.0}),"Spectral line 0 amplitude must be finite")));
        Check("infinite phase refused",Safe(()=>Refused(()=>Synth(64,4,new[]{1.0},new[]{1.0},new[]{double.NegativeInfinity}))));
        Check("finite amplitude sum overflow refused",Safe(()=>Refused(()=>Synth(64,4,new[]{1.0,2.0},new[]{double.MaxValue,double.MaxValue},new[]{0.0,0.0}))));
        Check("very large finite rate and phase do not overflow intermediates",Safe(()=> {var y=Synth(double.MaxValue,4,new[]{double.MaxValue/4},new[]{1.0},new[]{double.MaxValue});foreach(double x in y)if(double.IsNaN(x)||double.IsInfinity(x))return false;return true;}));
        Check("PWM emits only 0/1 with expected duty",Safe(()=> {var p=new PwmGenerator(64,1,.25);var y=p.Generate(64);int ones=0;foreach(double x in y){if(x==1)ones++;else if(x!=0)return false;}return ones==16;}));
        Check("Pulse high/low are adjustable, not fixed unipolar",Safe(()=> {var p=new PulseSource(64,1,.5,0,0,0,2,-1);var y=p.Generate(64);bool high=false,low=false;foreach(double x in y){if(x==2)high=true;else if(x==-1)low=true;else return false;}return high&&low;}));
        Check("single-channel planner refuses B and math, A still works",Safe(RouteSingle));
        Check("IQ B route needs no extra ChannelB recipe",Safe(RouteIq));
        Console.WriteLine("SIGNAL SPECTRUM CONTRACT: "+pass+" passed / "+fail+" failed (analytic synthetic; no hardware or WPF)");return fail==0?0:1;
    }
}
