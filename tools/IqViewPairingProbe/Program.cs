// Actual IqSignal views with deterministic synthetic reads; not a DAC,
// hardware-timing, WPF or physical coherence test.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;
internal static class IqViewPairingProbe
{
    static int pass,fail;
    static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    static bool Safe(Func<bool> f){try{return f();}catch(Exception){return false;}}
    static bool Reject(Action f){try{f();return false;}catch(InvalidOperationException){return true;}}
    // The side/length checks are also protected by the independent history
    // check. Message assertions test their diagnostic specificity, not a
    // claim that removing either guard alone would admit corrupted samples.
    static bool RejectWith(Action f,string fragment)
    {try{f();return false;}catch(InvalidOperationException ex){return ex.Message.IndexOf(fragment,StringComparison.Ordinal)>=0;}}
    static bool Same(double[] a,double[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    static IqSignal New(){return new IqSignal(48000,16,4500,17,.8);}
    static bool Unequal(bool iFirst)
    {
        var e=New();var i=e.IChannel;var q=e.QChannel;var first=iFirst?i:q;var second=iFirst?q:i;
        var reference=New();var ri=reference.IChannel;var rq=reference.QChannel;
        double[] a=first.Generate(11);long beforeFirst=first.SamplesEmitted,beforeSecond=second.SamplesEmitted;
        bool refused=RejectWith(()=>second.Generate(7),"same pending block length") && first.SamplesEmitted==beforeFirst && second.SamplesEmitted==beforeSecond;
        double[] b=second.Generate(11);double[] r0=ri.Generate(11),r1=rq.Generate(11);
        return refused && Same(a,iFirst?r0:r1) && Same(b,iFirst?r1:r0) && first.SamplesEmitted==11 && second.SamplesEmitted==11;
    }
    static bool Repeated(bool iFirst)
    {
        var e=New();var i=e.IChannel;var q=e.QChannel;var first=iFirst?i:q;var second=iFirst?q:i;
        var reference=New();var ri=reference.IChannel;var rq=reference.QChannel;
        double[] a=first.Generate(13);bool rejected=RejectWith(()=>first.Generate(13),"other IQ view") && first.SamplesEmitted==13 && second.SamplesEmitted==0;
        double[] b=second.Generate(13),r0=ri.Generate(13),r1=rq.Generate(13);
        return rejected && Same(a,iFirst?r0:r1) && Same(b,iFirst?r1:r0);
    }
    static bool Solo(bool useI)
    {
        var a=New();var b=New();ISampleSource x=useI?a.IChannel:a.QChannel,y=useI?b.IChannel:b.QChannel;
        foreach(int n in new[]{1,4,7,50,3})if(!Same(x.Generate(n),y.Generate(n)))return false;
        return x.SamplesEmitted==65 && y.SamplesEmitted==65;
    }
    static bool LateSingle(bool iFirst)
    {
        var e=New();ISampleSource first=iFirst?e.IChannel:e.QChannel;double[] a=first.Generate(11);
        ISampleSource second=iFirst?e.QChannel:e.IChannel;double[] b=second.Generate(11);
        var r=New();var ri=r.IChannel;var rq=r.QChannel;var x=ri.Generate(11);var y=rq.Generate(11);
        return Same(a,iFirst?x:y)&&Same(b,iFirst?y:x);
    }
    static bool LateMany(bool iFirst)
    {
        var e=New();ISampleSource first=iFirst?e.IChannel:e.QChannel;first.Generate(6);first.Generate(7);
        ISampleSource second=iFirst?e.QChannel:e.IChannel;
        bool rejected=Reject(()=>second.Generate(7)) && first.SamplesEmitted==13 && second.SamplesEmitted==0;
        first.Reset();if(first.SamplesEmitted!=0 || second.SamplesEmitted!=0)return false;
        var a=first.Generate(7);var b=second.Generate(7);var r=New();var ri=r.IChannel;var rq=r.QChannel;
        var x=ri.Generate(7);var y=rq.Generate(7);return rejected && Same(a,iFirst?x:y) && Same(b,iFirst?y:x);
    }
    static bool Zero()
    {
        var e=New();var i=e.IChannel;var q=e.QChannel;var a=i.Generate(7);
        if(i.Generate(0).Length!=0 || q.Generate(0).Length!=0 || i.SamplesEmitted!=7 || q.SamplesEmitted!=0)return false;
        var b=q.Generate(7);var r=New();var ri=r.IChannel;var rq=r.QChannel;return Same(a,ri.Generate(7)) && Same(b,rq.Generate(7));
    }
    static bool CounterExhausted(bool useI)
    {
        var e=New();ISampleSource view=useI?e.IChannel:e.QChannel;
        var f=typeof(IqSignal).GetField(useI?"_iEmitted":"_qEmitted",BindingFlags.Instance|BindingFlags.NonPublic);
        if(f==null)return false;f.SetValue(e,long.MaxValue);
        return Reject(()=>view.Generate(1)) && view.SamplesEmitted==long.MaxValue;
    }
    static bool Replay()
    {
        var e=New();var i=e.IChannel;var q=e.QChannel;var a=i.Generate(1001);var b=q.Generate(1001);
        i.Generate(7);q.Reset();return i.SamplesEmitted==0 && q.SamplesEmitted==0 && Same(a,i.Generate(1001)) && Same(b,q.Generate(1001));
    }
    static bool Randomized()
    {
        var rng=new Random(514);
        foreach(int order in new[]{4,16,64})
        {
            var e=new IqSignal(48000,order,4500,17,.8);var i=e.IChannel;var q=e.QChannel;
            var r=new IqSignal(48000,order,4500,17,.8);var ri=r.IChannel;var rq=r.QChannel;
            long total=0;
            for(int tick=0;tick<1000;tick++)
            {
                int n=rng.Next(1,25);bool iFirst=rng.Next(2)==0;ISampleSource first=iFirst?i:q,second=iFirst?q:i;
                var a=first.Generate(n);long aCount=first.SamplesEmitted,bCount=second.SamplesEmitted;
                if(!Reject(()=>first.Generate(n)) || !Reject(()=>second.Generate(n+1))
                    || first.SamplesEmitted!=aCount || second.SamplesEmitted!=bCount)return false;
                var b=second.Generate(n);var x=ri.Generate(n);var y=rq.Generate(n);total+=n;
                if(!Same(a,iFirst?x:y)||!Same(b,iFirst?y:x)||i.SamplesEmitted!=total||q.SamplesEmitted!=total)return false;
            }
        }
        return true;
    }
    static int Main()
    {
        Check("I-first count mismatch refuses without advancing and correct retry pairs",Safe(()=>Unequal(true)));
        Check("Q-first count mismatch refuses without advancing and correct retry pairs",Safe(()=>Unequal(false)));
        Check("repeated I read cannot overwrite unconsumed Q",Safe(()=>Repeated(true)));
        Check("repeated Q read cannot overwrite unconsumed I",Safe(()=>Repeated(false)));
        Check("standalone I retains independent historical stream",Safe(()=>Solo(true)));
        Check("standalone Q retains independent historical stream",Safe(()=>Solo(false)));
        Check("late Q joins one complete cached I chunk",Safe(()=>LateSingle(true)));
        Check("late I joins one complete cached Q chunk",Safe(()=>LateSingle(false)));
        Check("late Q after multiple solo I chunks requires reset",Safe(()=>LateMany(true)));
        Check("late I after multiple solo Q chunks requires reset",Safe(()=>LateMany(false)));
        Check("zero-length requests do not discard a pending twin",Safe(Zero));
        Check("I sample counter exhaustion refuses without wrapping",Safe(()=>CounterExhausted(true)));
        Check("Q sample counter exhaustion refuses without wrapping",Safe(()=>CounterExhausted(false)));
        Check("reset from either view replays seed and clears the pending pair",Safe(Replay));
        Check("3000 random I/Q ticks refuse wrong order and lengths without consuming",Safe(Randomized));
        Console.WriteLine("IQ VIEW PAIRING: "+pass+" passed / "+fail+" failed (synthetic; no physical DAC proof)");return fail==0?0:1;
    }
}
