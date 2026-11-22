using System;
using Enf.OcsFFT.Core.Signals;
class Program {
 static int failures; static void Check(bool condition,string message){Console.WriteLine((condition?"PASS ":"FAIL ")+message);if(!condition)failures++;}
 static bool Near(double a,double b){return Math.Abs(a-b)<1e-12;}
 static void Main(){var t=ThresholdSet.Relative10_50_90(); var x=new double[]{0,1,0,1,0};
 double pos=ThresholdMath.PositiveWidth(x,1,0,4,t),neg=ThresholdMath.NegativeWidth(x,1,0,4,t),duty=ThresholdMath.DutyCycle(x,1,0,4,t);
 Console.WriteLine("[0,1,0,1,0]: positive={0:R}, negative={1:R}, duty={2:R}",pos,neg,duty);
#if BASELINE
 Check(Near(pos,3)&&double.IsNaN(neg)&&double.IsNaN(duty),"baseline skips adjacent crossing and joins separate pulses");
#else
 Check(Near(pos,1)&&Near(neg,1)&&Near(duty,.5),"adjacent one-sample high and low pulses retain all crossings");
 var y=new double[]{0,0,1,1,0,0,1,1,0};
 Check(Near(ThresholdMath.PositiveWidth(y,1,0,8,t),2)&&Near(ThresholdMath.NegativeWidth(y,1,0,8,t),2)&&Near(ThresholdMath.DutyCycle(y,1,0,8,t),.5),"two-sample high/low control");
 var z=new double[]{0,1,0}; Check(Near(ThresholdMath.PositiveWidth(z,1,0,2,t),1)&&double.IsNaN(ThresholdMath.NegativeWidth(z,1,0,2,t)),"last falling crossing is accepted but absent next rising crossing is unavailable");
 var absolute=ThresholdSet.Absolute(.1,.5,.9); Check(Near(ThresholdMath.PositiveWidth(x,10,0,4,absolute),.1)&&Near(ThresholdMath.NegativeWidth(x,10,0,4,absolute),.1),"absolute thresholds and scaled sample rate");
 var gate=new double[]{1,0,1,0,1,0}; Check(Near(ThresholdMath.PositiveWidth(gate,1,1,5,t),1)&&Near(ThresholdMath.NegativeWidth(gate,1,1,5,t),1),"nonzero gate start honors the first adjacent crossing");
#endif
 Environment.ExitCode=failures==0?0:1; }
}
