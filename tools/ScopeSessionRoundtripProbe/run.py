#!/usr/bin/env python3
"""Baseline/current session slices with control stubs; no WPF or Framework serialization."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','53aee46:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
build=extract_method(s,'private SessionDocument BuildSessionDocument(');restore=extract_method(s,'private void ApplySessionConfig(')
def part(t,start,end):return t[t.index(start):t.index(end,t.index(start))]
rate=part(restore,'if (config.ContainsKey("rate"))','if (config.ContainsKey("autoscale"))')
math=part(restore,'if (config.ContainsKey("math.active"))','// R190 (the R187 debt ledger)') if not a.baseline else part(restore,'if (config.ContainsKey("math.active") &&','// R190 (the R187 debt ledger)')
mask=part(restore,'object maskEventRows;','if (config.ContainsKey("mask.enable"))')
methods='\n'.join(extract_method(s,x) for x in ('private static void RestoreChannelConfig(', 'private static double CfgDouble(', 'private static bool CfgBool(', 'private static string CfgString('))
if a.baseline:
 for key in ('display.xy.x','display.persistence.decay','trig.sh.setup','trig.sh.datachannel'):assert key not in build and key not in restore
 saves='';loads=''
else:
 methods+='\n'+extract_method(s,'private static void RestoreSessionSelection(')
 saves='\n'.join(line for line in build.splitlines() if any('config["'+x+'"]' in line for x in ('display.xy.x','display.xy.y','display.persistence.decay','trig.sh.datachannel','trig.sh.datalevel','trig.sh.setup','trig.sh.hold')))
 loads='\n'.join(line for line in restore.splitlines() if any('"'+x+'"' in line for x in ('display.xy.x','display.xy.y','display.persistence.decay','trig.sh.datachannel','trig.sh.datalevel','trig.sh.setup','trig.sh.hold')))
code=r'''using System;using System.Collections.Generic;using System.Globalization;
class RoutedEventArgs:EventArgs{}class ComboBox{public int SelectedIndex;public List<int> Items=new List<int>{0,1,2};}class CheckBox{public bool? IsChecked;}class Slider{public double Value;}class TextBox{public string Text="";}class MaskEventLog{public int count;public static MaskEventLog FromConfigRows(object x){return (MaskEventLog)x;}}class Harness{
 static readonly double[] RateLadderValues={1e4,5e4,1e5,2e5,5e5,1e6,2.5e6,5e6,1e7,2.5e7,5e7,1e8,2.5e8,5e8,1e9,2.5e9,5e9,1e10};const int RateLadderLegacyIndexShift=5;public double rate;void SetRateDial(double x){rate=x;}
 public ComboBox XyXCombo=new ComboBox(),XyYCombo=new ComboBox(),PersistDecayCombo=new ComboBox(),ShDataChannelCombo=new ComboBox();public TextBox ShDataLevelBox=new TextBox(),ShSetupBox=new TextBox(),ShHoldBox=new TextBox(),ConfigHint=new TextBox();public string _mathFormula="active";public MaskEventLog _maskEvents=new MaskEventLog{count=3};public int feed;void UpdateMaskActionFeed(){feed++;}void OnMathApply(object x,RoutedEventArgs e){_mathFormula="applied";}void OnMathOff(object x,RoutedEventArgs e){_mathFormula=null;}
 public void Save(Dictionary<string,object> config){/*SAVE*/}public void Load(Dictionary<string,object> config){/*LOAD*/}public void Rate(Dictionary<string,object> config){/*RATE*/}public void MathLoad(Dictionary<string,object> config){/*MATH*/}public void MaskLoad(Dictionary<string,object> config){/*MASK*/}public void Channel(Dictionary<string,object> config,CheckBox check,Slider v,Slider p){RestoreChannelConfig(config,1,check,v,p);}/*METHODS*/ }
class P{static int Main(){var h=new Harness();h.Rate(new Dictionary<string,object>{{"session_schema",2},{"rate",7.5}});Console.WriteLine("schema 2 continuous 7.5 Hz restores {0} Hz",h.rate);
#if BASELINE
 if(h.rate!=2.5e8)return 1;
#else
 if(h.rate!=7.5)return 1;
#endif
 h.Rate(new Dictionary<string,object>{{"rate",7}});if(h.rate!=2.5e8)return 2;
 var c=new CheckBox{IsChecked=true};var v=new Slider{Value=3};var pos=new Slider{Value=2};h.Channel(new Dictionary<string,object>{{"ch1.vdiv",4}},c,v,pos);Console.WriteLine("partial channel vdiv-only: enabled={0}, vdiv={1}, pos={2}",c.IsChecked,v.Value,pos.Value);
#if BASELINE
 if(v.Value!=3)return 3;
#else
 if(v.Value!=4||pos.Value!=2||c.IsChecked!=true)return 3;
#endif
 h.MathLoad(new Dictionary<string,object>{{"math.active",false}});Console.WriteLine("session math off leaves active={0}",h._mathFormula!=null);
#if BASELINE
 if(h._mathFormula==null)return 4;
#else
 if(h._mathFormula!=null)return 4;
#endif
 h.MaskLoad(new Dictionary<string,object>{{"mask.enable",false}});Console.WriteLine("empty saved mask log retains prior events={0}",h._maskEvents.count);
#if BASELINE
 if(h._maskEvents.count!=3)return 5;
#else
 if(h._maskEvents.count!=0||h.feed!=1)return 5;
#endif
 var from=new Harness();from.XyXCombo.SelectedIndex=1;from.XyYCombo.SelectedIndex=0;from.PersistDecayCombo.SelectedIndex=2;from.ShDataChannelCombo.SelectedIndex=0;from.ShDataLevelBox.Text="1.23456789";from.ShSetupBox.Text="2E-8";from.ShHoldBox.Text="9E-8";var cfg=new Dictionary<string,object>();from.Save(cfg);var to=new Harness();to.XyXCombo.SelectedIndex=0;to.XyYCombo.SelectedIndex=1;to.PersistDecayCombo.SelectedIndex=1;to.ShDataChannelCombo.SelectedIndex=1;to.ShDataLevelBox.Text="0.5";to.ShSetupBox.Text="1E-5";to.ShHoldBox.Text="1E-5";to.Load(cfg);Console.WriteLine("saved XY sources/decay: {0},{1}/{2}; setup-hold: ch={3}, level={4}, setup={5}, hold={6}",to.XyXCombo.SelectedIndex,to.XyYCombo.SelectedIndex,to.PersistDecayCombo.SelectedIndex,to.ShDataChannelCombo.SelectedIndex,to.ShDataLevelBox.Text,to.ShSetupBox.Text,to.ShHoldBox.Text);
#if BASELINE
 if(to.XyXCombo.SelectedIndex!=0||to.PersistDecayCombo.SelectedIndex!=1||to.ShDataChannelCombo.SelectedIndex!=1)return 6;
#else
 if(to.XyXCombo.SelectedIndex!=1||to.XyYCombo.SelectedIndex!=0||to.PersistDecayCombo.SelectedIndex!=2||to.ShDataChannelCombo.SelectedIndex!=0||to.ShDataLevelBox.Text!="1.23456789"||to.ShSetupBox.Text!="2E-8"||to.ShHoldBox.Text!="9E-8")return 6;
 var old=new Harness();old.Load(new Dictionary<string,object>{{"display.xy.x",99},{"trig.sh.datachannel",1.5}});if(old.XyXCombo.SelectedIndex!=0||old.ShDataChannelCombo.SelectedIndex!=0)return 7;
#endif
 return 0;}}
'''
for key,val in [('SAVE',saves),('LOAD',loads),('RATE',rate),('MATH',math),('MASK',mask),('METHODS',methods)]:code=code.replace('/*'+key+'*/',val)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-roundtrip-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
