#!/usr/bin/env python3
"""Roslyn compiles legal model fixtures and rejects two genuine regressions."""
import argparse,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GOOD='''using System;
public sealed class Decoder { public Reply Decode() { return new Reply(); } }
public sealed class Reply { public int Error = 7; }
public sealed class Harness { public int Run(Action<int>[] listeners) {
 var result = new Decoder().Decode();
 foreach (Action<int> observer in listeners) { observer(result.Error); }
 return result.Error;
}
public void IfElse(Action<int>[] a, bool flag) { foreach (Action<int> observer in a) if (flag) observer(1); else observer(2); }
public void TryHandler(Action<int>[] a) { foreach (Action<int> observer in a) try { observer(1); } catch (Exception) { observer(2); } }
public void NestedFor(Action<int>[] a) { foreach (Action<int> observer in a) for (int i=0;i<2;i++) observer(i); }
}
'''
def main():
 p=argparse.ArgumentParser(description=__doc__)
 for n in ('dotnet','csc','refs','out'):p.add_argument('--'+n,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve()
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 out.mkdir(parents=True)
 cases=[('valid',GOOD,0,None),('member',GOOD.replace('return result.Error;','return result.Missing;'),1,'CS1061'),('call',GOOD.replace('observer(result.Error);','missing(result.Error);'),1,'CS0103'),('scope',GOOD.replace('return result.Error;','observer(result.Error); return result.Error;'),1,'CS0103')]
 for name,source,expected,diagnostic in cases:
  path=out/(name+'.cs');path.write_text(source);dll=out/(name+'.dll')
  cmd=[str(a.dotnet),str(a.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:library','-out:'+str(dll)]
  cmd+=['-r:'+str(a.refs/(r+'.dll')) for r in ('mscorlib','System','System.Core')]+[str(path)]
  r=subprocess.run(cmd,capture_output=True,text=True,cwd=ROOT);(out/(name+'.log')).write_text(r.stdout+r.stderr)
  if (r.returncode==0)!=(expected==0) or (diagnostic and diagnostic not in r.stdout+r.stderr):raise RuntimeError(name+': unexpected compiler outcome '+str(r.returncode)+' '+r.stdout+r.stderr)
  print('PASS compiler witness:',name,diagnostic or 'legal constructor result and foreach delegate')
 print('ROSLYN COMPILER WITNESSES: 4/4 (net472 metadata; not a Windows build)')
if __name__=='__main__':main()
