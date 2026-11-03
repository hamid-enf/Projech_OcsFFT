// The factory is intentionally injected with a short finite source. The DAC
// planner is otherwise the real source; neither this fixture nor its DLL ships.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class PlannerInjection
{
    static int pass,fail;
    static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
    static SignalRecipe Tone(int seed)
    {
        var r=new SignalRecipe { SampleRateHz=48000, Seed=seed };
        r.Tones.Add(new ToneRecipe { FrequencyHz=1000,Amplitude=.5 });return r;
    }
    static bool Run(bool dual,bool seamless)
    {
        try
        {
            var r=Tone(dual?1:987654);
            if(dual) r.ChannelB=Tone(987654);
            var p=SignalLabDacPlanner.PlanWithMath(r,dual?SignalLabDacRoute.ChannelB:SignalLabDacRoute.ChannelA,
                SignalLabMathOp.Sum,64,3.3,false,seamless);
            return !p.Ok && p.Codes==null && p.Refusal.Contains("Source produced 3 of 64 requested table samples");
        }
        catch(Exception ex){Console.WriteLine("  escaped exception: "+ex.GetType().Name);return false;}
    }
    static int Main()
    {
        Check("short single table refused before raw indexing",Run(false,false));
        Check("short single table refused before seam processing",Run(false,true));
        Check("short paired table refused before raw indexing",Run(true,false));
        Check("short paired table refused before seam processing",Run(true,true));
        Console.WriteLine("PLANNER SHORT SOURCE INJECTION: "+pass+" passed / "+fail+" failed (synthetic factory; no WPF or DAC)");return fail==0?0:1;
    }
}
