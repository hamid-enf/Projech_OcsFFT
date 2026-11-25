using System;
using System.Threading;
class ExportProgram
{
    static int failures;
    static void Check(bool ok,string name) { Console.WriteLine((ok?"PASS ":"FAIL ")+name); if(!ok) failures++; }
    static void Main()
    {
        var p=new ExportPane(); p.Feed(0,new double[]{1,2},false); p.Feed(0,new double[]{3,4},true);
        string[] names; string refusal; var selected=p.Collect(out names,out refusal);
#if BASELINE
        Check(selected.Length==1 && refusal==null && selected[0].Length==4,
            "baseline exports one uniform rolling series despite an internal wire seam");
#else
        Check(selected.Length==0 && refusal!=null && refusal.Contains("known gap"),
            "known rolling wire seam refuses uniform CSV/JSON/MAT/WAV selection");
        p=new ExportPane(); p.Feed(0,new double[]{1,2,3},false);
        selected=p.Collect(out names,out refusal);
        Check(selected.Length==1 && refusal==null && selected[0].Length==3,
            "single-channel rolling data without a detected seam can still be exported");
        p=new ExportPane(); for(int i=0;i<5000;i++)p.Feed(0,new double[]{i},i>0);
        selected=p.Collect(out names,out refusal);
        Check(selected.Length==0 && refusal!=null && refusal.Contains("ledger is incomplete"),
            "discarded in-window seam metadata refuses uniform export");
#endif
        var race=new ExportPane(); race.Feed(0,new double[]{1,2},false);
        Thread writer=null; var started=new ManualResetEvent(false); var done=new ManualResetEvent(false);
        race.ExportHook=delegate {
            writer=new Thread(delegate(){started.Set();race.Feed(1,new double[]{8,9},false);done.Set();});
            writer.Start(); started.WaitOne();
            // Baseline has no enclosing lock, so the exact interleaving is
            // forced. Patched code holds the producer's lock and must not wait.
            if(!Monitor.IsEntered(race.Gate)) done.WaitOne(3000);
        };
        selected=race.Collect(out names,out refusal); if(writer!=null)writer.Join();
#if BASELINE
        Check(selected.Length==2 && refusal==null,
            "baseline pair gate can pass one channel then export two unverified channels");
#else
        Check(selected.Length==1 && refusal==null,
            "pair-count check and snapshot are atomic against a newly populated channel");
        race.ExportHook=null; selected=race.Collect(out names,out refusal);
        Check(selected.Length==0 && refusal!=null && refusal.Contains("rolling channels"),
            "subsequent two-channel rolling export is refused as unverified");
#endif
        Environment.ExitCode=failures==0?0:1;
    }
}
