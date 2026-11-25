#!/usr/bin/env python3
"""Run extracted native XY snapshot with modeled mirror state; no WPF/device."""
import argparse,os,subprocess,tempfile,sys,shutil,json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'));from check_scope_stub import extract_method
p=argparse.ArgumentParser()
for x in ('dotnet','csc','runtime-dir','core-dir'):p.add_argument('--'+x,required=True)
p.add_argument('--native-lib-dir',default='');p.add_argument('--baseline',action='store_true');a=p.parse_args();path='OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs';s=subprocess.check_output(['git','show','53aee46:'+path],cwd=ROOT).decode('utf-8-sig') if a.baseline else (ROOT/path).read_text(encoding='utf-8-sig')
methods=extract_method(s,'private bool SnapshotXyPair(')
if not a.baseline:methods+='\n'+extract_method(s,'private bool XyRangeHasGapLocked(')+'\n'+extract_method(s,'private void ReadMirrorTileLocked(')
code=r'''using System;using System.Collections.Generic;
class H {const int LineCount=2,MirrorTileSize=64;struct MirrorEpoch{public long Start;public double X0,Dx;} object[] _mirrorGates={new object(),new object()};bool[] _gridUniform={true,true},_gridLinear={false,false};double[] _gridDx={1,1};long[] _gridTotal={8,8},_mirrorStart={0,0},_mirrorHead={0,0};double[][] _mirrorY={new double[8],new double[8]};List<MirrorEpoch>[] _mirrorEpochs={new List<MirrorEpoch>(),new List<MirrorEpoch>()};double[][] _mirrorTileMin=new double[2][],_mirrorTileMax=new double[2][];bool[][] _mirrorTileHas=new bool[2][],_mirrorTileGap=new bool[2][],_mirrorTileDirty=new bool[2][];public int LastXyGuardBits;
 public H(){for(int j=0;j<2;j++){_mirrorEpochs[j].Add(new MirrorEpoch{Start=0,Dx=1});for(int i=0;i<8;i++)_mirrorY[j][i]=i;}}
 public void Gap(){_mirrorY[0][3]=double.NaN;_mirrorEpochs[0].Add(new MirrorEpoch{Start=4,Dx=1});}
 public void MixedRates(){_gridDx[0]=_gridDx[1]=2;_mirrorEpochs[0].Add(new MirrorEpoch{Start=4,Dx=2});_mirrorEpochs[1].Add(new MirrorEpoch{Start=6,Dx=2});}
 public bool Run(int budget,out double[] x,out double[] y){double rate;return SnapshotXyPair(0,1,8,budget,out x,out y,out rate,false);}
 public void LargeGap(bool wrap){for(int j=0;j<2;j++){_mirrorY[j]=new double[256];_gridTotal[j]=256;_mirrorHead[j]=wrap?250:0;for(int i=0;i<256;i++)_mirrorY[j][(int)((_mirrorHead[j]+i)%256)]=i;}_mirrorY[0][(int)((_mirrorHead[0]+64)%256)]=double.NaN;}
 public bool LargeRun(out double[] x,out double[] y){double rate;return SnapshotXyPair(0,1,256,2,out x,out y,out rate,false);}
 /*METHODS*/ }
class P{static int Main(){double[] x,y;var normal=new H();if(!normal.Run(4,out x,out y)||x.Length!=4||x[0]!=0||x[3]!=6)return 1;var gap=new H();gap.Gap();if(!gap.Run(4,out x,out y))return 2;Console.WriteLine("gap at index 3 between strided XY points: first={0}, count={1}",x[0],x.Length);
#if BASELINE
 if(x.Length!=4||x[0]!=0||x[1]!=2||x[2]!=4)return 3;
#else
 if(x[0]!=4||x.Length!=4)return 3;
#endif
 var rates=new H();rates.MixedRates();if(!rates.Run(8,out x,out y))return 4;Console.WriteLine("channel rate transitions at indices 4 and 6: first XY index={0}, count={1}",x[0],x.Length);
#if BASELINE
 if(x[0]!=0||x.Length!=8)return 5;
#else
 if(x[0]!=6||x.Length!=2)return 5;
#endif
 for(int w=0;w<2;w++){var large=new H();large.LargeGap(w==1);if(!large.LargeRun(out x,out y))return 6;Console.WriteLine("strided 256-slot pair, gap at 64, wrapped={0}: second endpoint={1}",w==1,x[1]);
#if BASELINE
 if(x[1]!=128)return 7;
#else
 if(!double.IsNaN(x[1])||!double.IsNaN(y[1]))return 7;
#endif
 }
 return 0;}}
'''.replace('/*METHODS*/',methods)
rt=Path(a.runtime_dir);core=Path(a.core_dir)/'Enf.OcsFFT.Core.dll';env=dict(os.environ,DOTNET_SYSTEM_GLOBALIZATION_INVARIANT='1');env['LD_LIBRARY_PATH']=a.native_lib_dir+(':'+env['LD_LIBRARY_PATH'] if env.get('LD_LIBRARY_PATH') else '')
with tempfile.TemporaryDirectory(prefix='scope-xy-epoch-') as d:
 out=Path(d);shutil.copyfile(core,out/core.name);(out/'P.cs').write_text(code);(out/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1','framework':{'name':'Microsoft.NETCore.App','version':rt.name}}}))
 cmd=[a.dotnet,a.csc,'-nologo','-nowarn:0649','-nostdlib+','-target:exe','-out:'+str(out/'probe.dll'),'-r:'+str(core)]+(['-define:BASELINE'] if a.baseline else [])+['-r:'+str(x) for x in rt.glob('*.dll')]+[str(out/'P.cs')];subprocess.run(cmd,env=env,check=True);subprocess.run([a.dotnet,str(out/'probe.dll')],env=env,check=True)
