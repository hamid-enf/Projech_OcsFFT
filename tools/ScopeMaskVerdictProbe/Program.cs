using System;using Enf.OcsFFT.Core.Signals;
class Program{
 static int failures;static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)failures++;}
 static void Main(){var m=new WaveformMask(new[]{new MaskSegment{StartSeconds=10,EndSeconds=11,MinValue=0,MaxValue=1}});var r=m.Evaluate(new[]{4.0,4.0,4.0},1,0);Console.WriteLine("mask has {0} judged, {1} outside, Passed={2}",r.PassCount+r.FailCount,r.OutsideCount,r.Passed);
 Check(r.PassCount==0&&r.FailCount==0&&r.OutsideCount==3&&r.Passed,"legacy core mask verdict exposes the zero-evidence PASS that UI must qualify");
 var m2=new WaveformMask(new[]{new MaskSegment{StartSeconds=0,EndSeconds=2,MinValue=0,MaxValue=1}});var good=m2.Evaluate(new[]{0.5,0.5},1,0);var bad=m2.Evaluate(new[]{0.5,2.0},1,0);Check(good.Passed&&!bad.Passed&&good.PassCount==2&&bad.FailCount==1,"real finite in-mask pass/fail control");Environment.ExitCode=failures==0?0:1;
 }}
