using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
class Probe
{
    static int failures;
    static void Check(bool ok, string name)
    { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failures++; }
    static bool Matches(RunningMeasurements m, IList<double> record, int first)
    {
        int count=0; double sum=0, sq=0, min=double.PositiveInfinity, max=double.NegativeInfinity;
        for(int i=first; i<record.Count; i++)
        {
            double v=record[i]; if(double.IsNaN(v)||double.IsInfinity(v)) continue;
            count++; sum+=v; sq+=v*v; if(v<min)min=v; if(v>max)max=v;
        }
        if(count==0) return m.Count==0 && m.Mean==0 && m.Rms==0 && m.Min==0 && m.Max==0;
        return m.Count==count && Math.Abs(m.Mean-sum/count)<1e-10
            && Math.Abs(m.Rms-Math.Sqrt(sq/count))<1e-10 && m.Min==min && m.Max==max;
    }
    static void Main()
    {
        var meter=new RunningMeasurements(); meter.SetRecordWindow(4);
        meter.Add(new double[] {5,7,9,11});
        meter.Add(new double[] {double.NaN,double.NaN,double.PositiveInfinity,double.NaN});
        Check(meter.Count==0 && meter.Mean==0 && meter.Vpp==0, "missing slots evict the exact window's old finite values");
        meter.Add(new double[] {1});
        Check(meter.Count==1 && meter.Mean==1 && meter.Min==1 && meter.Max==1, "one post-gap value is the only measured value");
        var rng=new Random(1241); var history=new List<double>(); int width=7;
        meter=new RunningMeasurements(); meter.SetRecordWindow(width); bool ok=true;
        for(int i=0;i<2000;i++)
        {
            if(i%137==0) { width=1+rng.Next(16); meter.SetRecordWindow(width); if(history.Count>width)history.RemoveRange(0,history.Count-width); }
            double v=i%11==0 ? double.NaN : i%37==0 ? double.NegativeInfinity : rng.Next(-10,11);
            meter.Add(new double[]{v}); history.Add(v); if(history.Count>width)history.RemoveAt(0);
            if(!Matches(meter,history,0)){ ok=false; break; }
        }
        Check(ok,"random exact windows and resizes match a finite-only oracle with slot-based eviction");
        var big=new RunningMeasurements(); big.SetRecordWindow(9000);
        var timeline=new List<double>();
        for(int i=0;i<31000;i++) timeline.Add(i%7==0 ? double.NaN : i%137==0 ? double.PositiveInfinity : i%31-15);
        int fed=0; ok=true;
        while(fed<timeline.Count)
        {
            int n=Math.Min(537,timeline.Count-fed);
            double[] chunk=timeline.GetRange(fed,n).ToArray(); big.Add(chunk); fed+=n;
            int start=fed>9000 ? ((fed-9000)/1024)*1024 : 0;
            if(!Matches(big,timeline.GetRange(0,fed),start)) {ok=false;break;}
        }
        Check(ok,"segmented windows match a whole-segment slot/finite oracle across evictions");
        big.SetRecordWindow(8500);
        int afterShrink = ((timeline.Count-8500)/1024)*1024;
        Check(Matches(big,timeline,afterShrink), "segment-to-segment shrink evicts the same complete time segments");
        big.SetRecordWindow(12000);
        Check(Matches(big,timeline,afterShrink), "segment-to-segment growth preserves retained finite segment counts");
        var allHoles=new double[16000]; for(int i=0;i<allHoles.Length;i++)allHoles[i]=double.NaN;
        big.Add(allHoles);
        Check(big.Count==0 && big.Mean==0 && big.Rms==0 && big.Vpp==0,
            "segmented record eventually evicts old finite values across missing slots");
        var reshaped=new RunningMeasurements(); reshaped.SetRecordWindow(4);
        reshaped.Add(new double[]{1,double.NaN,3,double.PositiveInfinity});
        reshaped.SetRecordWindow(3);
        Check(reshaped.Count==1 && reshaped.Mean==3 && reshaped.Min==3 && reshaped.Max==3,
            "exact resize preserves finite values and missing slots in their original order");
        reshaped.SetRecordWindow(9000);
        reshaped.Add(new double[]{5,double.NaN,7}); reshaped.SetRecordWindow(10000);
        Check(reshaped.Count==3 && reshaped.Mean==5 && reshaped.Min==3 && reshaped.Max==7,
            "exact-to-segment and segment-to-segment resize preserve finite counts and extrema");
        reshaped.SetRecordWindow(2);
        Check(reshaped.Count==0, "segment-to-exact resize retains its documented restart behavior");
        reshaped.Add(new double[]{double.NaN,4}); reshaped.ResetRecord();
        reshaped.Add(new double[]{double.NaN,8});
        Check(reshaped.Count==1 && reshaped.Mean==8, "ResetRecord preserves configured window and clears its gap counters");
        Environment.ExitCode=failures==0?0:1;
    }
}
