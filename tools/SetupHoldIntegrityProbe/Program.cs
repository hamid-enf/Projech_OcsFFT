// Synthetic validity and discontinuity checks against actual Core.
using System;
using Enf.OcsFFT.Core.Signals;
internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok,string detail="")
    {Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name+" "+detail);if(ok)pass++;else fail++;}
    private static SetupHoldTrigger Engine(double setup=.003,double hold=.003)
    {return new SetupHoldTrigger(1000,setup,hold,.5,.5,0,TriggerEdge.Rising);}
    private static bool Throws(Action action) {try{action();return false;}catch(ArgumentException){return true;}}
    private static bool MissingThrows(SetupHoldFeed feed,long index,double clock)
    {try{feed.Feed(index,clock);return false;}catch(InvalidOperationException){return true;}}
    public static int Main()
    {
        var e=Engine();e.Feed(0,0,0);e.Feed(1,0,double.NaN);
        Check("unknown data cannot fabricate a simultaneous setup violation",e.Feed(2,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,double.NaN,1);
        Check("unknown clock cannot carry a data edge into the next setup window",e.Feed(2,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,1,0);e.Feed(2,1,double.NaN);
        Check("unknown data invalidates a pending hold window",e.Feed(3,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,0,double.PositiveInfinity);
        Check("infinite data is unknown rather than an observed edge",e.Feed(2,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,double.NegativeInfinity,1);
        Check("infinite clock is unknown rather than an observed edge",e.Feed(2,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,0,1);
        Check("a missing sample index cannot carry setup state across the gap",e.Feed(3,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,1,0);
        Check("a missing sample index invalidates pending hold",e.Feed(3,1,1)<0);
        e=Engine();e.Feed(0,0,0);e.Feed(1,0,double.NaN);e.Feed(2,0,0);e.Feed(3,0,1);
        Check("fresh observed setup edge reacquires after a gap",e.Feed(4,1,1)==4);
        e=Engine();e.Feed(0,0,0);e.Feed(1,1,0);long normalFire=e.Feed(2,1,1);
        Check("ordinary consecutive hold violation remains detected",normalFire==2 && e.Feed(3,1,1)<0); // one conviction
        var feed=new SetupHoldFeed(Engine());
        Check("paired adapter refuses a clock sample without fresh data",MissingThrows(feed,0,0));
        feed.SetData(0);feed.Feed(0,0);
        Check("paired adapter cannot reuse the previous data sample",MissingThrows(feed,1,1));
        feed.SetData(0);feed.Reset();
        Check("paired adapter Reset discards unconsumed data",MissingThrows(feed,0,0));
        Check("constructor refuses NaN and infinite durations",Throws(()=>Engine(double.NaN)) && Throws(()=>Engine(double.PositiveInfinity))
            && Throws(()=>Engine(.003,double.NaN)) && Throws(()=>Engine(.003,double.PositiveInfinity)));
        Check("constructor refuses non-finite thresholds and hysteresis",Throws(()=>new SetupHoldTrigger(1000,.003,.003,double.NaN,.5,0,TriggerEdge.Rising))
            && Throws(()=>new SetupHoldTrigger(1000,.003,.003,.5,double.PositiveInfinity,0,TriggerEdge.Rising))
            && Throws(()=>new SetupHoldTrigger(1000,.003,.003,.5,.5,double.NaN,TriggerEdge.Rising))
            && Throws(()=>new SetupHoldTrigger(1000,.003,.003,.5,.5,double.PositiveInfinity,TriggerEdge.Rising)));
        Check("constructor refuses unrepresentable duration in samples",Throws(()=>new SetupHoldTrigger(1e100,1e100,.003,.5,.5,0,TriggerEdge.Rising)));
        e=Engine(0,.003);e.Feed(long.MaxValue-2,0,0);e.Feed(long.MaxValue-1,1,0);
        Check("hold deadline saturates rather than overflowing near the last index",e.Feed(long.MaxValue,1,1)==long.MaxValue);
        Console.WriteLine("SETUP/HOLD INTEGRITY: "+pass+" passed / "+fail+" failed; synthetic only");return fail==0?0:1;
    }
}
