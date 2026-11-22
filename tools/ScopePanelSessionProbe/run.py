#!/usr/bin/env python3
"""Session restore slices and real autoset planner with simulated controls, not WPF."""
import argparse,os,subprocess,tempfile,sys,shutil,re,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
s=subprocess.check_output(['git','show','0d9d15b:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
build=extract_method(s,'private SessionDocument BuildSessionDocument(');restore=extract_method(s,'private void ApplySessionConfig(')
results=build[build.index('double fs = MeasurementRateHz();'):build.index('            return document;')];
section=restore[restore.index('if (config.ContainsKey("math.formula"))'):restore.index('if (config.ContainsKey("math.active")')]
hyst=re.search(r'if \(config.ContainsKey\("trig.hyst"\)\).*?;',restore,re.S).group()
auto=extract_method(s,'private void OnFullAutoSet(');assignment=re.search(r'TrigLevelBox.Text = plan.TriggerLevel.ToString\([^;]+;',auto).group()
methods='\n'.join(extract_method(s,x) for x in ('private static double CfgDouble(', 'private static bool CfgBool(', 'private static string CfgString(', 'private static string FormatTrigVolt('))
if a.baseline:
 assert 'ch1.quantity' not in build and 'ch1.quantity' not in restore
 save='';load=''
else:
 for sig in ('private static void SaveSessionQuantity(', 'private static void RestoreSessionQuantity('): methods+='\n'+extract_method(s,sig)
 save='SaveSessionQuantity(config,"ch1.quantity",Ch1QuantityCombo);';load='RestoreSessionQuantity(config,"ch1.quantity",Ch1QuantityCombo);'
 assert restore.index('RestoreSessionQuantity(config, "ch1.quantity"') < restore.index('if (config.ContainsKey("ch1.scale"))')
code=r'''using System;using System.Collections.Generic;using System.Globalization;using Enf.OcsFFT.Core.Signals;
namespace System.Windows.Controls {class ComboBox {int index;public Action<int> Changed;public int SelectedIndex {get{return index;}set{if(index!=value){index=value;if(Changed!=null)Changed(value);}}}}}
usingplaceholder
class SessionResult{public string Name,Channel,Unit;public double Value;}class SessionDocument{public List<SessionResult> Results=new List<SessionResult>();}class RunningMeasurements{public int Count=1;public double Vpp=2,Mean=1,Rms=1;public double FrequencyHz(double fs){return 10;}}
class Box{public string Text;}class Check{public bool? IsChecked;}class Slider{public double Value;}class Chart{public bool IsOverviewVisible;}
class Harness {
 public RunningMeasurements[] _measurements={new RunningMeasurements()};double MeasurementRateHz(){return 100;}string ChannelUnit(int ch){return Ch1QuantityCombo.SelectedIndex==1?"A":"V";}string DisplayDataUnit(int ch){return ChannelUnit(ch);}public SessionDocument Results(){var document=new SessionDocument();/*RESULTS*/return document;}
 public System.Windows.Controls.ComboBox Ch1QuantityCombo=new System.Windows.Controls.ComboBox(),AdcResolutionCombo=new System.Windows.Controls.ComboBox();
 public Box TrigHystBox=new Box(),TrigLevelBox=new Box(),MathFormulaBox=new Box(),Ch1ExtScale=new Box{Text="1"},Ch1ExtOffset=new Box{Text="0"};
 public Check OverviewCheck=new Check{IsChecked=false};public Slider MathVdiv=new Slider(),MathPosition=new Slider(),MathXPos=new Slider();public Chart ScopeChart=new Chart();public bool _hideChartRender;void SetHideChartRender(bool x){_hideChartRender=x;}double MathVdivOf(){return 1;}
 public Harness(){Ch1QuantityCombo.Changed=(i)=>{Ch1ExtScale.Text=i==1?"0.2":"1";Ch1ExtOffset.Text="0";};}
 public void Save(Dictionary<string,object> config){/*SAVE*/ config["ch1.scale"]=double.Parse(Ch1ExtScale.Text,CultureInfo.InvariantCulture);config["ch1.offset"]=double.Parse(Ch1ExtOffset.Text,CultureInfo.InvariantCulture);}
 public void LoadQuantity(Dictionary<string,object> config){/*LOAD*/ if(config.ContainsKey("ch1.scale"))Ch1ExtScale.Text=CfgDouble(config,"ch1.scale",1).ToString("R",CultureInfo.InvariantCulture);if(config.ContainsKey("ch1.offset"))Ch1ExtOffset.Text=CfgDouble(config,"ch1.offset",0).ToString("R",CultureInfo.InvariantCulture);}
 public void LoadHyst(Dictionary<string,object> config){/*HYST*/}public void LoadPartial(Dictionary<string,object> config){/*PARTIAL*/}public void SetAuto(AutoSetPlan plan){/*AUTO*/}public string Fit(double n){return FormatTrigVolt(n);}
 /*METHODS*/ }
class Program {static int Main(){var source=new Harness();source.Ch1QuantityCombo.SelectedIndex=1;source.Ch1ExtScale.Text="0.4";source.Ch1ExtOffset.Text="-0.03";var cfg=new Dictionary<string,object>();source.Save(cfg);var target=new Harness();target.LoadQuantity(cfg);Console.WriteLine("saved current channel => restored index={0}, scale={1}, offset={2}",target.Ch1QuantityCombo.SelectedIndex,target.Ch1ExtScale.Text,target.Ch1ExtOffset.Text);
 var exported=source.Results();Console.WriteLine("current channel session Vpp unit={0}",exported.Results[0].Unit);
#if BASELINE
 if(exported.Results[0].Unit!="V")return 8;
#else
 if(exported.Results[0].Unit!="A"||exported.Results[3].Unit!="Hz")return 8;
#endif
 var old=new Harness();old.Ch1QuantityCombo.SelectedIndex=1;old.LoadQuantity(new Dictionary<string,object>());if(old.Ch1QuantityCombo.SelectedIndex!=1)return 7;
 var partial=new Dictionary<string,object>{{"adc.resolution",12},{"chart.overview",true},{"chart.hide_render",true},{"math.vdiv",4.0},{"math.pos.div",2.0}};target.LoadPartial(partial);Console.WriteLine("partial session no formula: ADC index={0}, overview={1}, hidden={2}, math scale={3}, pos={4}",target.AdcResolutionCombo.SelectedIndex,target.OverviewCheck.IsChecked,target._hideChartRender,target.MathVdiv.Value,target.MathPosition.Value);
 target.LoadHyst(new Dictionary<string,object>{{"trig.hyst",0.00001}});double[] x=new double[512];for(int i=0;i<x.Length;i++)x[i]=i%32<16?0.00001:0.00003;var plan=AutoSet.Plan(x,0,511,1000,new[]{.001,.01,1.0},new[]{.001,.01,1.0},10,8);if(!plan.TriggerUsable)throw new Exception("fixture did not arm autoset");target.SetAuto(plan);Console.WriteLine("hysteresis text={0}; autoset actual level={1:R}, text={2}; fit 1e-7={3}",target.TrigHystBox.Text,plan.TriggerLevel,target.TrigLevelBox.Text,target.Fit(1e-7));
#if BASELINE
 if(target.Ch1QuantityCombo.SelectedIndex!=0||target.AdcResolutionCombo.SelectedIndex!=0||target.OverviewCheck.IsChecked!=false||target.TrigHystBox.Text!="0"||target.TrigLevelBox.Text!="0"||target.Fit(1e-7)!="0")return 1;
#else
 if(target.Ch1QuantityCombo.SelectedIndex!=1||target.Ch1ExtScale.Text!="0.4"||target.Ch1ExtOffset.Text!="-0.03"||target.AdcResolutionCombo.SelectedIndex!=2||target.OverviewCheck.IsChecked!=true||!target._hideChartRender||target.MathVdiv.Value!=4||target.MathPosition.Value!=2)return 2;
 if(double.Parse(target.TrigHystBox.Text,CultureInfo.InvariantCulture)!=.00001||double.Parse(target.TrigLevelBox.Text,CultureInfo.InvariantCulture)!=plan.TriggerLevel||double.Parse(target.Fit(1e-7),CultureInfo.InvariantCulture)!=1e-7)return 3;
#endif
 return 0;}}
'''.replace('usingplaceholder','using System.Windows.Controls;').replace('/*RESULTS*/',results).replace('/*METHODS*/',methods).replace('/*SAVE*/',save).replace('/*LOAD*/',load).replace('/*HYST*/',hyst).replace('/*PARTIAL*/',section).replace('/*AUTO*/',assignment)
# using directives must precede namespace declarations
code=code.replace('namespace System.Windows.Controls {class ComboBox {int index;public Action<int> Changed;public int SelectedIndex {get{return index;}set{if(index!=value){index=value;if(Changed!=null)Changed(value);}}}}}\nusing System.Windows.Controls;', 'using System.Windows.Controls;\nnamespace System.Windows.Controls {class ComboBox {int index;public Action<int> Changed;public int SelectedIndex {get{return index;}set{if(index!=value){index=value;if(Changed!=null)Changed(value);}}}}}')
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-session-panel-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
