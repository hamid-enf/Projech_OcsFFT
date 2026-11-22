using System;using Enf.OcsFFT.Core.Signals;
class Program{
 static int failures;static void Check(bool c,string s){Console.WriteLine((c?"PASS ":"FAIL ")+s);if(!c)failures++;}
 static void Main(){var rule=new WaveformRule{Kind=WaveformRuleKind.Edge,Level=.5,Rising=true};var x=new double[]{0,double.NaN,1,0,1};var t=new WaveformRuleStream(rule,1,0);int n=0;long first=-1,last=-1;for(int i=0;i<x.Length;i++){var h=t.Feed(i,x[i]);if(h>=0){if(n==0)first=h;last=h;n++;}}
 bool refused=false;int count=-1;try{count=WaveformRules.FindAll(x,1,rule,0,4).Count;}catch(ArgumentException){refused=true;}
 Console.WriteLine("stream first={0}, count={1}, last={2}; array count={3}, refused={4}",first,n,last,count,refused);
#if BASELINE
 Check(first==1&&n==2,"baseline stream invents an edge across NaN");Check(!refused&&count==2,"baseline array search invents an edge across NaN");
#else
 Check(first==4&&last==4&&n==1,"stream restarts after the unknown sample");Check(refused,"array search refuses a gate containing an unknown sample");
 var clean=WaveformRules.FindAll(new double[]{0,1,0,1},1,rule,0,3);Check(clean.Count==2,"finite array edge search still works");
 var held=new WaveformRuleStream(rule,1,5);double[] holdX={0,1,double.NaN,0,1,0,0,1};int seen=0;long lastHeld=-1;for(int i=0;i<holdX.Length;i++){long v=held.Feed(i,holdX[i]);if(v>=0){seen++;lastHeld=v;}}Check(seen==2&&lastHeld==7,"gap reset preserves holdoff on the same monotonic index clock");
#endif
 Environment.ExitCode=failures==0?0:1;
 }}
