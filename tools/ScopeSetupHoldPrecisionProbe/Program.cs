using System;using Enf.OcsFFT.Core.Signals;
class Program {
 static int f;static void Check(bool b,string n){Console.WriteLine((b?"PASS ":"FAIL ")+n);if(!b)f++;}
 static long HoldHit(double delay){var t=new SetupHoldTrigger(10,0,delay,.5,.5,0,TriggerEdge.Rising); t.Feed(0,0,0);t.Feed(1,1,0);t.Feed(2,1,0);return t.Feed(3,1,1);}
 static int Fires(double holdoff,long start){var t=new SetupHoldFeed(new SetupHoldTrigger(10,.2,0,.5,.5,0,TriggerEdge.Rising),holdoff);double[] x={0,1,0,1};int count=0;for(int i=0;i<4;i++){t.SetData(x[i]);if(t.Feed(start+i,x[i])>=0)count++;}return count;}
 static long DecimalHold(){var t=new SetupHoldTrigger(100,0,.29,.5,.5,0,TriggerEdge.Rising);t.Feed(0,0,0);t.Feed(1,1,0);for(int i=2;i<30;i++)t.Feed(i,1,0);return t.Feed(30,1,1);}
 static void Main(){var t=new SetupHoldTrigger(10,.2,0,.5,.5,0,TriggerEdge.Rising);t.Feed(0,0,0);long level=t.Feed(1,.5,.5);long hold=HoldHit(.15);int overflow=Fires(double.MaxValue,0);int sum=Fires(1,long.MaxValue-4);Console.WriteLine("at-level edge={0}; 0.15s hold fires at 0.2s: {1}; overflow holdoff counts={2}, deadline overflow counts={3}",level,hold,overflow,sum);
#if BASELINE_PREVIOUS
 Check(DecimalHold()==-1,"previous hold rounding correction lost an exact decimal boundary");
#elif BASELINE
Check(level==-1,"baseline ignores exact threshold crossing");Check(hold==3,"baseline extends a 1.5-sample hold window to two samples");Check(overflow==2&&sum==2,"baseline overflowing holdoff and deadline both disable suppression");
#else
 Check(DecimalHold()==30,"exact decimal hold boundary survives floating point rounding");Check(level==1,"at-level clock and data crossings are recognized");Check(hold==-1,"hold time does not extend beyond the configured duration");Check(HoldHit(.2)==3,"exact hold boundary is inclusive");Check(overflow==1&&sum==1,"large holdoff and deadline saturate rather than wrapping");
 var h=new SetupHoldTrigger(10,0,.15,.5,.5,0,TriggerEdge.Rising);h.Feed(0,0,0);h.Feed(1,1,0);Check(h.Feed(2,1,1)==2,"transition within hold window still fires");
#endif
 Environment.ExitCode=f==0?0:1;}
}
