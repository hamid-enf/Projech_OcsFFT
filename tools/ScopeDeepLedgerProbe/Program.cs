using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Signals;
class Program
{
    static int failures;
    static void Check(bool ok, string name) { Console.WriteLine((ok?"PASS ":"FAIL ")+name); if(!ok) failures++; }
    static void Main()
    {
        var p=new LedgerHarness(8); double[] data; int[] seams;
        p.Feed(new double[]{0,1,2},false); p.Feed(new double[]{3,4},true);
        Check(p.Snapshot(out data,out seams) && data.Length==5 && seams.Length==1 && seams[0]==3,
            "known wire seam maps to the copied ring position");
        p.Feed(new double[]{5,6,7,8,9,10},false);
        Check(p.Snapshot(out data,out seams) && data.Length==8 && seams.Length==0,
            "a seam at or before the ring floor is no longer an interior discontinuity");
        var capped=new LedgerHarness(6000);
        for(int i=0;i<5000;i++) capped.Feed(new double[]{i},i!=0);
        Check(!capped.Snapshot(out data,out seams), "in-window discarded seam metadata fails closed");
        capped.Feed(new double[6000],false);
        Check(capped.Snapshot(out data,out seams) && seams.Length==0,
            "metadata truncation no longer matters once the discarded seams have left the ring");
        var concurrent=new LedgerHarness(512); bool done=false; Exception writerError=null;
        var start=new ManualResetEvent(false);
        var writer=new Thread(delegate() {
            try { start.WaitOne(); for(int i=0;i<25000;i++) concurrent.Feed(new double[]{i}, i>0 && i%17==0); }
            catch(Exception e) {writerError=e;} finally {Volatile.Write(ref done,true);}
        });
        writer.Start(); start.Set(); bool coherent=true; int snapshots=0;
        do
        {
            if(!concurrent.Snapshot(out data,out seams)){coherent=false; break;}
            var expected=new List<int>();
            for(int i=1;i<data.Length;i++) if(data[i]>0 && ((int)data[i])%17==0) expected.Add(i);
            if(expected.Count!=seams.Length){coherent=false;break;}
            for(int i=0;i<seams.Length;i++) if(seams[i]!=expected[i])coherent=false;
            snapshots++;
        } while(!Volatile.Read(ref done));
        writer.Join();
        Check(coherent && writerError==null && snapshots>0,
            "concurrent producer/snapshot copies map every seam to the same data generation");
        Environment.ExitCode=failures==0?0:1;
    }
}
