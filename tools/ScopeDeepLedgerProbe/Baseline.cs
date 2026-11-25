using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
class Baseline
{
    static int Main()
    {
        var ring=new ScopeAcquisition.DeepRing(32); var seams=new Queue<long>(); long fed=0;
        ring.AddRange(new double[]{0,1}); fed+=2;
        seams.Enqueue(fed); ring.AddRange(new double[]{2,3}); fed+=2;
        double[] copied=ring.ToArray(); // old OnDeepMeasure snapshots BEFORE reading ledger/fed count
        ring.AddRange(new double[]{4,5}); fed+=2; // producer advances in between
        long offset=fed-copied.Length; int count=0;
        foreach(long seam in seams) if(seam-offset>0 && seam-offset<copied.Length) count++;
        Console.WriteLine("snapshot has 4 samples and a seam before index 2; old mapping returns {0} breaks",count);
        var iterator=seams.GetEnumerator(); iterator.MoveNext(); seams.Enqueue(fed);
        bool threw=false; try {iterator.MoveNext();} catch(InvalidOperationException){threw=true;}
        Console.WriteLine("concurrent queue modification invalidates old enumeration: {0}",threw);
        // Reproduce the baseline's exact cap/prune rules with a 6000-slot
        // ring: the oldest still-interior seam is silently discarded.
        var capRing=new ScopeAcquisition.DeepRing(6000); var capped=new Queue<long>(); long capFed=0;
        for(int i=0;i<5000;i++)
        {
            capRing.AddRange(new double[]{i});
            if(i>0) { capped.Enqueue(capFed); while(capped.Count>4096) capped.Dequeue(); }
            capFed++; long floor=capFed-capRing.Count;
            while(capped.Count>0 && capped.Peek()<=floor)capped.Dequeue();
        }
        bool lostInterior = capRing.Count==5000 && capped.Peek()>1;
        Console.WriteLine("cap discarded seam 1 although all 5000 samples remain: {0}; first recorded seam {1}",lostInterior,capped.Peek());
        return count==0 && threw && lostInterior ? 0 : 1;
    }
}
