using System;
using System.Threading;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Capture;
class Program
{
    static int failures;
    static void Check(bool condition, string name) { Console.WriteLine((condition ? "PASS " : "FAIL ")+name); if(!condition)failures++; }
    static AutoSetPlan Plan(double[] data, int a, int b, double fs)
    { return AutoSet.Plan(data,a,b,fs,new[]{.1,.5,1.0},new[]{.001,.01,.1},10,8); }
    static void Main()
    {
        var s = new ScanHarness(10000);
        for(int i=0;i<40;i++) s.Feed(new double[]{0,1},i>0);
        double[] data; int a,b; double fs;
        bool ok=s.Read(true,out data,out a,out b,out fs);
        var plan=ok ? Plan(data,a,b,fs) : null;
#if BASELINE
        Check(plan!=null && plan.Periodic && Math.Abs(plan.MeasuredHz-500)<1e-8,
            "baseline sews forty separate two-sample epochs into a fictitious 500 Hz signal");
#else
        Check(plan!=null && b-a+1==2 && !plan.Periodic,
            "seam-aware scan retains only the latest epoch and does not invent a period");
        s.Feed(new double[]{0},true);
        s.Window(new double[]{0,1,0,1,0,1});
        ok=s.Read(true,out data,out a,out b,out fs);
        Check(!ok,"a one-sample latest epoch does not fall back to an older window");
        s.Feed(new double[]{1,0,1,0,1},false);
        ok=s.Read(true,out data,out a,out b,out fs);
        Check(ok && b-a+1==6 && data[0]==0 && data[5]==1,
            "the newest epoch becomes usable without losing its first sample");
        var wrapped=new ScanHarness(8);
        wrapped.Feed(new double[]{0,1,2,3},false);
        wrapped.Feed(new double[]{4,5,6,7,8,9,10,11},true);
        ok=wrapped.Read(true,out data,out a,out b,out fs);
        Check(ok && b-a+1==8 && data[0]==4 && data[7]==11,
            "seam exactly at ring floor and wrapped copy keep the whole latest epoch");
        var capped=new ScanHarness(6000);
        for(int i=0;i<5000;i++) capped.Feed(new double[]{i},i>0);
        capped.Feed(new double[]{5000,5001},false);
        ok=capped.Read(true,out data,out a,out b,out fs);
        Check(ok && b-a+1==3 && data[0]==4999 && data[2]==5001,
            "latest epoch remains correctly bounded when old seam entries were capped");
        var concurrent=new ScanHarness(512); bool done=false, coherent=true; int checkedScans=0;
        var writer=new Thread(delegate() {
            for(int i=0;i<12000;i++) concurrent.Feed(new double[]{i},i>0 && i%17==0);
            Volatile.Write(ref done,true);
        });
        writer.Start();
        do {
            if(concurrent.Read(true,out data,out a,out b,out fs)) {
                int first=(int)data[a], last=(int)data[b];
                if(first>last || last-first != b-a || (first/17 != last/17)) coherent=false;
                checkedScans++;
            }
        } while(!Volatile.Read(ref done));
        writer.Join();
        Check(coherent && checkedScans>0,"concurrent appends cannot shift the selected ring/ledger epoch");
        var longRun=new ScanHarness(100000); longRun.Feed(new double[90000],false);
        ok=longRun.Read(false,out data,out a,out b,out fs);
        Check(ok && b-a+1==65536 && fs==1000,"fallback ring respects full-rate tail limit");
#endif
        var fileValues=new double[80]; var gaps=new CaptureGap[39];
        for(int i=0;i<40;i++) {fileValues[2*i]=0; fileValues[2*i+1]=1; if(i>0)gaps[i-1]=new CaptureGap(2*i,3);}
        var file=new CaptureData {Samples=fileValues, SampleRateHz=1000, Gaps=gaps, GapsTotalMissing=117};
        var f=new ScanHarness(100); f.Feed(new double[]{0,1,0,1,0,1},false); f.File(file,fileValues,0,fileValues.Length);
        ok=f.Read(false,out data,out a,out b,out fs);
        plan=ok ? Plan(data,a,b,fs) : null;
#if BASELINE
        Check(plan!=null && plan.Periodic && Math.Abs(plan.MeasuredHz-500)<1e-8,
            "baseline file scan also sews recorded gaps into a fictitious 500 Hz signal");
        file.GapsTruncated=true; ok=f.Read(false,out data,out a,out b,out fs);
        Check(ok,"baseline file scan ignores an explicitly truncated gap ledger");
#else
        Check(plan!=null && b-a+1==2 && !plan.Periodic,
            "file scan uses last contiguous span instead of crossing recorded seams");
        file.GapsTruncated=true; ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"truncated file gap ledger refuses analysis instead of falling back to the ring");
        file.GapsTruncated=false; file.Recovered=true; ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"checksum-unverified recovered file refuses frequency planning");
        file.Recovered=false; file.GapsTotalMissing=0; ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"inconsistent file ledger refuses frequency planning");
        file.GapsTotalMissing=117; file.Samples=(double[])fileValues.Clone(); ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"a replaced file owner cannot reuse the preceding window");
        var lazy=new CaptureData {Samples=null,SampleRateHz=1000,Gaps=new[]{new CaptureGap(12,3)},GapsTotalMissing=3};
        var lazyWindow=new double[]{0,1,0,1,0,1};
        f.File(lazy,lazyWindow,10,20); ok=f.Read(false,out data,out a,out b,out fs);
        Check(ok && a==2 && b==5 && fs==1000,"lazy file window maps its seam from the correct retained-file offset");
        lazy.Gaps=new[]{new CaptureGap(10,3)}; ok=f.Read(false,out data,out a,out b,out fs);
        Check(ok && a==0 && b==5,"seam at the selected file-window edge does not discard valid samples");
        f.File(lazy,lazyWindow,18,20);ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"out-of-range file window is refused");
        var longFile=new double[70000];
        var c=new CaptureData {Samples=longFile,SampleRateHz=1000,Gaps=new[]{new CaptureGap(4464,1)},GapsTotalMissing=1};
        f.File(c,longFile,0,longFile.Length); ok=f.Read(false,out data,out a,out b,out fs);
        Check(ok && a==4464 && b==69999,"a file seam at the bounded tail start is not treated as interior");
        c.Gaps=new[]{new CaptureGap(69999,1)};ok=f.Read(false,out data,out a,out b,out fs);
        Check(!ok,"one sample after the last file seam is insufficient for an Auto-set scan");
#endif
        Environment.ExitCode=failures==0?0:1;
    }
}
