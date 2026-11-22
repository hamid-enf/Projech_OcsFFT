using System;using Enf.OcsFFT.Core.Signals;
class PairSpy : IPairedStreamTrigger {public double data,clock;bool has;public void Reset(){has=false;} public void SetData(double d){data=d;has=true;}public long Feed(long i,double c){if(!has)throw new InvalidOperationException();has=false;clock=c;return -1;}}
class Program {
 static int fail; static void Check(bool b,string msg){Console.WriteLine((b?"PASS ":"FAIL ")+msg);if(!b)fail++;}
 static WaveformRuleStream Edge(double level){return new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Edge,Level=level,Rising=true},10,0);}
 static long Run(IStreamTrigger t,double[] x){long hit=-1;for(int i=0;i<x.Length;i++){long h=t.Feed(i,x[i]);if(h>=0)hit=h;}return hit;}
 static WaveformRuleStream Dir(double l,double h,bool up){return new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Edge,Level=l,Hysteresis=h,Rising=up},10,0);}
 static void Main(){
 var spy=new PairSpy();var pair=new AcCoupledPairedStreamTrigger(spy,true,true,100);pair.SetData(1);pair.Feed(0,1);pair.SetData(double.NaN);pair.Feed(1,1);bool pairGap=double.IsNaN(spy.data)&&double.IsNaN(spy.clock);pair.SetData(1);pair.Feed(2,1);bool pairReseed=spy.data==0&&spy.clock==0;
 long w=Run(new WindowTrigger(0,1,WindowEvent.Enter),new[]{2.0,double.NaN,.5});
 long ac=Run(new AcCoupledStreamTrigger(new WindowTrigger(-.2,.2,WindowEvent.Exit),100),new[]{1.0,double.NaN,1.0});
 var seq=new SequenceTrigger(Edge(.5),Edge(1.5),1,10,0);long gap=Run(seq,new[]{0.0,1,double.NaN,1,2});
 var ec=new EventCountTrigger(Edge(.5),Edge(1.5),1,10,0,false);long count=Run(ec,new[]{0.0,1,double.NaN,1,2});
 var limit=new SequenceTrigger(Edge(.5),Edge(1.5),.15,10,0);long limitHit=Run(limit,new[]{0.0,1,1,2});
 var h=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Edge,Level=.5,Rising=true},10,.24);double[] wave={0,1,0,1,0,1};string hits="";for(int i=0;i<wave.Length;i++){if(h.Feed(i,wave[i])>=0)hits+=i;}
 var nt=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.NthEdge,Level=.5,Hysteresis=.25,NthEdge=1},10,0);long nh=Run(nt,new[]{.25,.75});string diag=TriggerFeasibility.Diagnose(new[]{.25,.75},10,6,.5,0,0,.25,0,0,0,1);
 double[] gx={.25,.25,.75,.5,0,0,.5,.25,-.75,-.25,0,.25};var gt=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Glitch,Level=0,Hysteresis=.25,MaxSeconds=.2,GlitchPolarityEnabled=true,Polarity=WaveformPolarity.Either},10,0);long gh=Run(gt,gx);string gd=TriggerFeasibility.Diagnose(gx,10,4,0,0,0,.25,0,.2,0,1);
 double[] ox={.75,.5,.25,0,-2};long order=Run(new SequenceTrigger(Dir(.75,.75,false),Dir(.25,.75,false),10,10,0),ox);long orderN=Run(new EventCountTrigger(Dir(.75,.75,false),Dir(.25,.75,false),1,10,0,false),ox);
 double[] hx={1,1.5,.5,-.5,1.25,1,.25,.5,-2,1.25,.25,-1,1.75,-1,-.25,.75,1.75,-2,.25,1.25,-1,2};var sq=new SequenceTrigger(Dir(.75,1,true),Dir(.25,1,true),10,10,.4);long last=-1;bool tooSoon=false;string sh="";for(int i=0;i<hx.Length;i++){long v=sq.Feed(i,hx[i]);if(v>=0){if(last>=0&&v-last<4)tooSoon=true;last=v;sh+=v+",";}}
 Console.WriteLine("glitch hit={0} diag={1}; backwards sequence={2} count={3}; timestamp holdoff hits={4}",gh,gd,order,orderN,sh);
 Console.WriteLine("window={0} ac={1} sequence-gap={2} count-gap={3} window-limit={4} holdoff-hits={5} nth-hit={6} diag={7}",w,ac,gap,count,limitHit,hits,nh,diag);
#if BASELINE
 Check(!pairGap,"baseline paired AC converts missing data to a finite sample");
 Check(gh>=0&&gd!=null&&gd.Contains("No Glitch"),"baseline diagnoses confirmed glitch as absent");Check(order==2&&orderN==2,"baseline accepts B stamped before A");Check(tooSoon,"baseline admits a B stamped inside holdoff");
 Check(w==2,"baseline window crosses across missing observation"); Check(ac==1,"baseline AC maps missing sample into a false exit");Check(gap==4&&count==4,"baseline combos retain A across missing observation");Check(limitHit==3,"baseline extends sequence time bound");Check(hits=="135","baseline shortens holdoff");Check(nh==1&&diag!=null,"baseline rejects valid exact hysteresis endpoints");
#else
 Check(pairGap&&pairReseed,"paired AC propagates gap and re-seeds both channels");
 Check(gh>=0&&gd==null,"diagnostic does not confuse confirmation and stamped widths");Check(order==-1&&orderN==-1,"B stamped before A is rejected");Check(!tooSoon,"stamped event must also clear holdoff");
 var decimalSeq=new SequenceTrigger(Edge(.5),Edge(1.5),.29,100,0);double[] decimalWave=new double[31];for(int j=1;j<30;j++)decimalWave[j]=1;decimalWave[30]=2;Check(Run(decimalSeq,decimalWave)==30,"decimal A-B window retains an exact sample boundary");
 var decimalHoldoff=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.Edge,Level=.5,Rising=true},100,.07);double[] hw={0,1,0,0,0,0,0,0,1};string decimalHits="";for(int j=0;j<hw.Length;j++)if(decimalHoldoff.Feed(j,hw[j])>=0)decimalHits+=j+",";Check(decimalHits=="1,8,","decimal holdoff permits an exact sample boundary");
 var w2=new WindowTrigger(0,1,WindowEvent.Enter);Check(Run(w2,new[]{2.0,double.NaN,.5,2,.5})==4,"window recovers on a later observed enter");
 var valid=new SequenceTrigger(Edge(.5),Edge(1.5),.2,10,0);Check(Run(valid,new[]{0.0,1,1,2})==3,"sequence accepts an exact-boundary B");
 var inside=new WaveformRuleStream(new WaveformRule{Kind=WaveformRuleKind.NthEdge,Level=.5,Hysteresis=.25,NthEdge=1},10,0);long insideHit=Run(inside,new[]{.49,.75});string insideDiag=TriggerFeasibility.Diagnose(new[]{.49,.75},10,6,.5,0,0,.25,0,0,0,1);Check(insideHit==1&&insideDiag==null,"a seed inside the band can reach the opposite arming boundary");
 Check(w==-1,"window seeds again after missing observation");Check(ac==-1,"AC gap cannot make a false exit");Check(gap==-1&&count==-1,"combos retire arm/count across missing observation");Check(limitHit==-1,"sequence cannot fire beyond time bound");Check(hits=="15","holdoff lasts at least the specified duration");Check(nh==1&&diag==null,"exact hysteresis endpoints are feasible");
#endif
 Environment.ExitCode=fail==0?0:1;
 }
}
