// Actual SequenceSource with simple independently specified sources. Synthetic
// only; neither WPF nor DAC/physical synchronization is exercised.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Enf.OcsFFT.Core.Signals;
internal static class SequenceIntegrityProbe
{
    static int pass,fail;
    static void Check(string n,Func<bool> f){bool ok=false;try{ok=f();}catch(Exception e){Console.WriteLine("  "+e.GetType().Name+": "+e.Message);}Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
    sealed class Ramp : ISampleSource
    {
        public double SampleRateHz{get{return 1000;}} public long SamplesEmitted{get;private set;}
        public int Calls,Resets;public int Limit=int.MaxValue;public bool Dry;
        public void Reset(){SamplesEmitted=0;Resets++;}
        public double[] Generate(int n){Calls++;if(Dry)return new double[0];int size=(int)Math.Min(n,Math.Max(0L,(long)Limit-SamplesEmitted));var a=new double[size];for(int i=0;i<size;i++)a[i]=SamplesEmitted++;return a;}
    }
    sealed class Bad : ISampleSource
    {
        public double SampleRateHz{get{return 1000;}}public long SamplesEmitted{get;private set;}
        public int Mode,Calls;public bool FailReset;
        public void Reset(){if(FailReset)throw new InvalidOperationException("reset failed");SamplesEmitted=0;}
        public double[] Generate(int n){Calls++;if(Mode==1)return null;if(Mode==2)return new double[n+1];if(Mode==3)throw new InvalidOperationException("bad source");SamplesEmitted+=n;return new double[n];}
    }
    static bool Equal(double[] a,params double[] b){if(a==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
    static bool Throws(Action a){try{a();return false;}catch(Exception){return true;}}
    static SequenceSource Source(Ramp r){return new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,3),SequenceStep.Wait(1,-1)});}
    static bool Repeats(){var r=new Ramp();var s=Source(r);var x=s.Generate(10);return Equal(x,0,1,2,3,4,5,6,7,8,-1)&&r.Resets==2&&s.SamplesEmitted==10;}
    static bool Reentry(){var r=new Ramp();var s=Source(r);var x=s.Generate(13);return Equal(x,0,1,2,3,4,5,6,7,8,-1,0,1,2)&&s.SamplesEmitted==13;}
    static bool Jump(){var r=new Ramp();var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1),SequenceStep.Jump(0,2),SequenceStep.Wait(4,-9)});return Equal(s.Generate(11),0,1,2,0,1,2,0,1,2,-9,-9)&&r.Resets==3;}
    static bool Trigger(){var r=new Ramp();var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1),SequenceStep.Wait(2,-1)},SequenceAdvanceMode.Trigger);
      var a=s.Generate(5);if(!Equal(a,0,1,2,2,2)||s.SamplesEmitted!=5||!s.WaitingForTrigger)return false;
      s.SoftwareTrigger();var b=s.Generate(4);return Equal(b,-1,-1,-1,-1)&&s.SamplesEmitted==9&&s.WaitingForTrigger;}
    static bool Chunked(){var a=Source(new Ramp());var b=Source(new Ramp());var whole=a.Generate(1000);var result=new List<double>();var random=new Random(517);while(result.Count<1000){int n=Math.Min(1000-result.Count,random.Next(1,31));result.AddRange(b.Generate(n));}return Equal(whole,result.ToArray())&&a.SamplesEmitted==b.SamplesEmitted;}
    static bool Short(){var r=new Ramp{Limit=2};var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1),SequenceStep.Wait(5,-1)});return Equal(s.Generate(7),0,1,-1,-1,-1,-1,-1);}
    static bool Dry(){var r=new Ramp{Dry=true};var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1)});bool refused=false;var t=new Thread(()=>{try{s.Generate(1);}catch(InvalidOperationException){refused=true;}catch(Exception){}});t.IsBackground=true;t.Start();if(!t.Join(700)||!refused)return false;return s.CurrentStepIndex==0&&!s.CurrentSync&&!s.CurrentMarker&&Throws(()=>s.Generate(1));}
    static bool Counter(){var r=new Ramp();var s=Source(r);var f=typeof(SequenceSource).GetField("<SamplesEmitted>k__BackingField",BindingFlags.Instance|BindingFlags.NonPublic);if(f==null)return false;f.SetValue(s,long.MaxValue);int before=r.Calls;return Throws(()=>s.Generate(1))&&r.Calls==before&&s.SamplesEmitted==long.MaxValue;}
    static bool BadSource(int mode){var b=new Bad{Mode=mode};var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(b,3,1)});
      bool first=false;try{s.Generate(2);}catch(InvalidOperationException ex){first=mode==3||ex.Message.Contains("null or oversized");}catch(Exception){}if(!first)return false;
      int before=b.Calls;if(s.Generate(0).Length!=0||!Throws(()=>s.Generate(2))||b.Calls!=before)return false;b.Mode=0;s.Reset();return s.Generate(2).Length==2&&s.SamplesEmitted==2;}
    static bool PartialFailure(){var r=new Ramp();var b=new Bad{Mode=3};var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1),SequenceStep.Waveform(b,3,1)});
      if(!Throws(()=>s.Generate(5))||r.SamplesEmitted!=3||s.SamplesEmitted!=0)return false;int before=b.Calls;
      if(!Throws(()=>s.Generate(1))||b.Calls!=before)return false;b.Mode=0;s.Reset();return Equal(s.Generate(5),0,1,2,0,0)&&s.SamplesEmitted==5;}
    static bool ResetDuringHold(){var r=new Ramp();var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(r,3,1),SequenceStep.Wait(2,-1)},SequenceAdvanceMode.Trigger);
      s.Generate(5);s.SoftwareTrigger();s.Reset();return s.SamplesEmitted==0&&Equal(s.Generate(3),0,1,2)&&s.WaitingForTrigger;}
    static bool BadReset(){var b=new Bad{Mode=1};var s=new SequenceSource(1000,new List<SequenceStep>{SequenceStep.Waveform(b,3,1)});if(!Throws(()=>s.Generate(2)))return false;b.Mode=0;b.FailReset=true;if(!Throws(()=>s.Reset()))return false;int before=b.Calls;if(!Throws(()=>s.Generate(2))||b.Calls!=before)return false;b.FailReset=false;s.Reset();return s.Generate(2).Length==2;}
    static bool Replay(){var s=Source(new Ramp());var a=s.Generate(31);s.Reset();return s.SamplesEmitted==0&&Equal(a,s.Generate(31));}
    static bool Noop(){var r=new Ramp();var s=Source(r);int before=r.Calls;return s.Generate(0).Length==0&&s.SamplesEmitted==0&&r.Calls==before&&Throws(()=>s.Generate(-1))&&s.SamplesEmitted==0;}
    static int Main(){
      Check("waveform repeats are phase-continuous within a step",Repeats);
      Check("loop entry resets its waveform source",Reentry);
      Check("jump entry resets rather than continuing old phase",Jump);
      Check("trigger-held samples count including a partially filled call",Trigger);
      Check("random chunk splits preserve the sequence",Chunked);
      Check("short waveform advances without padding the step",Short);
      Check("permanently dry automatic source refuses instead of looping",Dry);
      Check("sample counter exhaustion refuses before reading the source",Counter);
      Check("null source result faults until explicit reset",()=>BadSource(1));
      Check("oversized source result faults until explicit reset",()=>BadSource(2));
      Check("source exception faults until explicit reset",()=>BadSource(3));
      Check("partial failed call returns nothing and blocks until reset",PartialFailure);
      Check("reset during trigger hold replays from the first sample",ResetDuringHold);
      Check("failed source reset cannot clear the sequence fault",BadReset);
      Check("successful reset replays the beginning",Replay);
      Check("zero and negative counts do not consume source",Noop);
      Console.WriteLine("SEQUENCE INTEGRITY: "+pass+" passed / "+fail+" failed (synthetic only; no DAC/WPF)");return fail==0?0:1;
    }
}
