#!/usr/bin/env python3
"""Run extracted FFT panel UI methods and real hub with synthetic feeds; not WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args()
path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.LiveFft.cs'
s=subprocess.check_output(['git','show','8b66db4:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
worker=extract_method(s,'private void TriggerScopeLiveFftCompute()')
if a.baseline: assert '.SnapshotLatest(buf)' in worker and '.LastChunkLength' in worker
else: assert '.SnapshotLatestForMeasurement(buf, h, out copiedEnd)' in worker and 'ch, copiedEnd, snap' in worker and 'waiting for a coherent FFT window' in worker
sigs=['private void RenderScopeFftPreview(', 'private void RefreshScopeFftTabUi()', 'private void UpdateChannelMetricText(', 'private static string FormatFftFreq(']
if not a.baseline:sigs.append('private static string FormatFftQuantity(')
methods='\n'.join(extract_method(s,x) for x in sigs)
code=r'''using System;using System.Globalization;using Enf.OcsFFT.App.Services;using Enf.OcsFFT.Core.Signals;
namespace Enf.OcsFFT.Transport {public sealed class EnfDevice {}}
enum Visibility{Visible,Collapsed} class TextBlock{public string Text;} class Combo{public int SelectedIndex=0;} class Banner{public Visibility Visibility;}
class Chart {public bool line; public double lo,hi;public Visibility Visibility;public void BeginUpdate(){}public void EndUpdate(){}public void ClearAll(){line=false;}public void ClearLine(int i){if(i==0)line=false;}public void SetLineData(int i,double[] d,double r,int cap){if(i==0)line=true;}public void SetAxisAutoRange(bool x,bool y){} public void SetXRange(double a,double b){}public void SetYRange(double a,double b){lo=a;hi=b;}}
class Harness {public int _optionsTab=4;public Chart ScopeFftPreviewChart=new Chart();public Combo FftScopePreviewChannelCombo=new Combo();public Banner ScopeFftRenderPausedBanner=new Banner();public TextBlock FftScopeCh1MetricsText=new TextBlock(),FftScopeCh2MetricsText=new TextBlock();void UpdateScopeFftStatusLine(ScopeTapHub.LiveFftConfig c,ScopeTapRunHeader h){}static string FormatTrigVolt(double x){return x.ToString("0.######",CultureInfo.InvariantCulture);}public void Refresh(){RefreshScopeFftTabUi();}public string Freq(double n){return FormatFftFreq(n);} /*METHODS*/ }
class Program {
 static double[] Fill(int n,double x){var v=new double[n];for(int i=0;i<n;i++)v[i]=x;return v;}
 static int Main(){ScopeTapProducer prod;ScopeTapHub.RunStarted(1,1024,"triggered",16,AcquisitionProvenance.Default,out prod,new[]{"A"});using(var tap=ScopeTapHub.Subscribe()){
 var ch=ScopeTapHub.Channels[0];ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Fill(512,1),null);int observed=ch.LastChunkLength;
 ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Fill(64,2),null);var buf=new double[observed];long end;
#if BASELINE
 int n=ch.SnapshotLatest(buf);
#else
 int n=ch.SnapshotLatestForMeasurement(buf,ScopeTapHub.Current,out end);
#endif
 Console.WriteLine("racing 512 then 64 triggered samples: copied={0}, first={1}, last={2}",n,buf[0],buf[n-1]);
#if BASELINE
 if(n!=512||buf[0]!=1||buf[n-1]!=2)return 1;
#else
 if(n!=64||buf[0]!=2||buf[n-1]!=2)return 1;
#endif
 ScopeTapHub.TryFeedTriggeredWindow(true,prod,new object(),0,Fill(8,3),null);buf=new double[512];
#if BASELINE
 n=ch.SnapshotLatest(buf);
#else
 n=ch.SnapshotLatestForMeasurement(buf,ScopeTapHub.Current,out end);
#endif
 Console.WriteLine("short AUTO/triggered window of 8: copied={0}, first={1}, last={2}",n,buf[0],buf[n-1]);
#if BASELINE
 if(n!=512||buf[0]!=1||buf[n-1]!=3)return 5;
#else
 if(n!=8||buf[0]!=3||buf[n-1]!=3)return 5;
#endif
 ScopeTapHub.RunStarted(1,1024,"rolling",16,AcquisitionProvenance.Default,out prod,new[]{"A"});var front=new ScopeChannel();ScopeTapHub.TryFeedChunk(prod,0,Fill(512,1),front);front.Configure(10,ChannelCoupling.DC,false,false);ScopeTapHub.TryFeedChunk(prod,0,Fill(64,2),front);buf=new double[512];
#if BASELINE
 n=ch.SnapshotLatest(buf);
#else
 n=ch.SnapshotLatestForMeasurement(buf,ScopeTapHub.Current,out end);
#endif
 Console.WriteLine("rolling front-end change: copied={0}, first={1}, last={2}",n,buf[0],buf[n-1]);
#if BASELINE
 if(n!=512||buf[0]!=1)return 2;
#else
 if(n!=64||buf[0]!=2)return 2;
#endif
 var cfg=ScopeTapHub.UpdateLiveFftConfig(c=>{c.Enabled=true;c.RenderCharts=true;c.ComputeCh1=true;return c;},"test");var snap=new ScopeTapHub.LiveFftChannelSnapshot{Valid=true,SampleRateHz=1024,BinWidthHz=.001,FundamentalHz=.002,FundamentalDb=-160,FundamentalAmplitudeV=.0000001,RmsV=.0000001,DcOffsetV=.0000002,NoiseFloorDb=-220,SpectrumDb=new[]{55.0,-160.0,-220.0}};ScopeTapHub.PublishLiveFftSnapshot(0,snap,ScopeTapHub.Current,cfg.Version);var h=new Harness();h.Refresh();string text=h.FftScopeCh1MetricsText.Text;Console.WriteLine("metric={0}; frequency={1}; range={2}..{3}",text.Replace('\n','|'),h.Freq(.002),h.ScopeFftPreviewChart.lo,h.ScopeFftPreviewChart.hi);
#if BASELINE
 if(!text.Contains("(0)")||h.Freq(.002)!="0 Hz"||h.ScopeFftPreviewChart.lo!=-200||h.ScopeFftPreviewChart.hi!= -100)return 3;
#else
 if(!text.Contains("1E-07 A")||!h.Freq(.002).Contains("0.002")||h.ScopeFftPreviewChart.lo > -220||h.ScopeFftPreviewChart.hi<55)return 3;
#endif
 cfg=ScopeTapHub.UpdateLiveFftConfig(c=>{c.Enabled=false;return c;},"test");h.Refresh();Console.WriteLine("after disable: old line remains={0}",h.ScopeFftPreviewChart.line);
#if BASELINE
 if(!h.ScopeFftPreviewChart.line)return 4;
#else
 if(h.ScopeFftPreviewChart.line)return 4;
#endif
 }return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-live-fft-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'),str(out/'P.cs')]
 subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
