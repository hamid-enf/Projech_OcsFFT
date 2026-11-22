#!/usr/bin/env python3
"""Execute extracted scope panel methods with real Core, simulated controls; not WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');p.add_argument('--deskew-baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show',('8b25da3' if a.baseline else 'b38a56e')+':'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline or a.deskew_baseline else (ROOT/path).read_text(encoding='utf-8-sig')
# Source wiring establishes the UI paths, separately from simulated execution.
assert 'UpdateStatsPanel();' in extract_method(s, 'private void UpdateCursorReadout()')
assert 'MeterWindowCached(ch' in extract_method(s, 'private void UpdateStatsPanel()')
assert 'MeterWindow(ch, out t, out s, out r)' in extract_method(s, 'private double[] MeterWindowCached(')
if not a.baseline:
 assert 'MeterWindowRate(idx) < MeasurementRateHz()' in extract_method(s, 'private bool TrySampleRawPinVoltsForCal(')
 assert 'MeterWindowRate(0) < MeasurementRateHz()' in extract_method(s, 'private void OnAutoTrimPa4FromCh1(')
sigs=['private bool TryGetGateSeconds(out', 'private bool TryGetGateSeconds(double', 'private double[] MeterWindow(int ch, out double t0, out double spanSeconds, out double effectiveRate)']
methods='\n'.join(extract_method(s,x) for x in sigs)
if not a.baseline:
 for sig in ('private bool MeterTailIsContinuous(',): methods+='\n'+extract_method(s,sig)
header=r'''using System; using System.IO; using System.Collections.Generic; using Enf.OcsFFT.Core.Signals;
class Check {public bool? IsChecked;}
class Harness { public double[] _chanSkew={0,0};
 public double _activeSampleRate=1000, acquiredRate=500, _cursorTimeA=0.02, _cursorTimeB=0.04, _lastWindowT0=0,_lastWindowSpanSeconds=1,_liveViewWidthSeconds=.1,_rollingWindowSeconds=.1,_displayGroupCenterSeconds=0;
 public Check CursorsVerticalCheck=new Check {IsChecked=false};
 public bool _running=true,_triggerMode=false,_displayHold=false,_viewLocked=false; public double _liveViewOffsetSeconds=0; public int DisplayMode=0;
 public double[][] _deepWindow=new double[2][],_meterExactScratch,_meterStridedExactOut,_meterStridedScratch;
 public ScopeAcquisition.DeepRing[] _deepBuffer={new ScopeAcquisition.DeepRing(200000),new ScopeAcquisition.DeepRing(200000)};
 public readonly object _deepContinuityGate=new object(); public long[] _deepFedTotalR65=new long[2],_deepDroppedSeamR65={-1,-1}; public Queue<long>[] _deepSeamsR65={new Queue<long>(),new Queue<long>()};
 public object _deepWindowFileSamples=null; public long _deepWindowFileStart=0; public double _deepWindowFileRate=500; public bool IsLazyFileCapture=false;
 void ValidateFileMathWindow(object owner,double[] w,object source,long start,double rate,bool lazy){}
 public int[] _frozenPre=new int[2],_frozenDrawnStart=new int[2]; public object _loadedCapture=null;
 const int MeterWindowMaxSamples=65536;
 public double xpos=0; double XPosSeconds(int ch){return xpos;} double MeasurementRateHz(){return acquiredRate;} double StaticWindowRateHz(){return acquiredRate;}
 bool TryGetLiveEdgeX(out double t){t=1;return true;}
 public void Feed(double[] data){_deepBuffer[0].AddRange(data);_deepFedTotalR65[0]+=data.Length;}
 public bool Gate(double t,double span,out double a,out double b){return TryGetGateSeconds(t,span,out a,out b);}
 public double[] Window(out double t,out double span,out double r){return MeterWindow(0,out t,out span,out r);}
'''
program=r'''
 static int Main(){var h=new Harness(); double a,b,t,span,r;
 bool gate=h.Gate(0,.1,out a,out b); Console.WriteLine("disabled cursors gate={0}, bounds={1}..{2}",gate,a,b);
 double[] v=new double[100];for(int i=0;i<v.Length;i++)v[i]=i;h.Feed(v);var w=h.Window(out t,out span,out r); double rollingT=t, rollingR=r;
 Console.WriteLine("rolling acquired rate=500, width=.1, samples={0} rate={1} t0={2}",w.Length,r,t);
 var g=new Harness();g._activeSampleRate=100000;g.acquiredRate=100000;g._liveViewWidthSeconds=.65537;double[] q=new double[65537];for(int i=0;i<q.Length;i++)q[i]=i;g.Feed(q);var z=g.Window(out t,out span,out r);double strideT=t,strideRate=r;Console.WriteLine("strided want=65537 first={0}, last={1}, t0={2}, rate={3}",z[0],z[z.Length-1],t,r);
 var alias=new Harness();alias._activeSampleRate=100000;alias.acquiredRate=100000;alias._liveViewWidthSeconds=.65537;double[] tone=new double[65537];for(int i=0;i<tone.Length;i++)tone[i]=(i%2==0)?0:10;alias.Feed(tone);var sampled=alias.Window(out t,out span,out r);var sampledStats=MeasurementMath.Statistics(sampled,0,sampled.Length-1);var fullStats=MeasurementMath.Statistics(tone,0,tone.Length-1);Console.WriteLine("long alternating waveform: sampled max={0}, mean={1}; full max={2}, mean={3}",sampledStats.Max,sampledStats.Mean,fullStats.Max,fullStats.Mean);
 var vpos=new Harness();vpos._running=false;vpos._triggerMode=true;vpos.acquiredRate=1000;vpos._deepWindow[0]=new double[100];vpos._lastWindowT0=-.05;vpos._lastWindowSpanSeconds=.1;vpos._frozenPre[0]=50;vpos.xpos=.02;vpos.Window(out t,out span,out r);double origin=t;Console.WriteLine("static X-position origin={0}",origin);vpos._chanSkew[0]=.005;vpos.Window(out t,out span,out r);double skewOrigin=t;Console.WriteLine("static origin with 5 ms deskew={0}",skewOrigin);
 var pan=new Harness();pan.Feed(v);pan._liveViewOffsetSeconds=.01;var panWindow=pan.Window(out t,out span,out r);Console.WriteLine("historical page returns newest tail={0}",panWindow!=null);
 var gap=new Harness();gap.Feed(v);gap._deepSeamsR65[0].Enqueue(75);var gapWindow=gap.Window(out t,out span,out r);Console.WriteLine("declared tail seam meter available={0}",gapWindow!=null);
 var f=new Harness();f._running=false;f._triggerMode=true;f.acquiredRate=500;f._deepWindow[0]=new double[50];f._lastWindowT0=-.2;f._lastWindowSpanSeconds=.4;f._frozenPre[0]=25;f.xpos=.01;f.Window(out t,out span,out r);double staticT=t, staticRate=r;Console.WriteLine("static per-channel origin={0}, rate={1}, span={2}",t,r,span);
'''
program+=r'''#if BASELINE
 if(!gate||w.Length!=100||r==0 || panWindow==null||gapWindow==null||Math.Abs(origin+.05)>1e-9||sampledStats.Max!=0||fullStats.Max!=10)return 1;
#else
 #if DESKEW_BASELINE
 if(Math.Abs(skewOrigin+.03)>1e-9)return 7;
#else
 if(Math.Abs(skewOrigin+.025)>1e-9)return 7;
#endif
 if(panWindow!=null||gapWindow!=null||Math.Abs(origin+.03)>1e-9||sampledStats.Max!=0||fullStats.Max!=10)return 6;
 if(gate||Math.Abs(a)>1e-9||Math.Abs(b-.1)>1e-9||w.Length!=50||Math.Abs(rollingR-500)>1e-9||Math.Abs(rollingT-.902)>1e-9)return 1;
 if(Math.Abs(strideT-.34464)>1e-9 || strideRate!=50000 || Math.Abs(staticT+.04)>1e-9 || staticRate!=500)return 2;
 h.xpos=.01; if(h.Window(out t,out span,out r)!=null)return 4; h.xpos=0; h._liveViewOffsetSeconds=.01; if(h.Window(out t,out span,out r)!=null)return 5; h._liveViewOffsetSeconds=0;
 h._deepSeamsR65[0].Enqueue(75); if(h.Window(out t,out span,out r)!=null)return 3;
#endif
 return 0;}}
'''
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='panel-gate-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(header+methods+'\n}\nclass Program {\n'+program);(out/'probe.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"netcoreapp3.1","framework":{"name":"Microsoft.NETCore.App","version":"'+rt.name+'"}}}')
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+(['-define:DESKEW_BASELINE'] if a.deskew_baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
