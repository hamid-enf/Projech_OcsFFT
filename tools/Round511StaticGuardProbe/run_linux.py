#!/usr/bin/env python3
"""Cross-check R511's historical guards with Roslyn and negative controls."""
import argparse
import importlib.util
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools'))
import static_checks as s
import verify_checkout as checkout

# Each legal/illegal snippet is independently compiled, then checked by the
# same real static checker on this temporary file. CS0136 and CS0128 remain
# mandatory; equality/assignment in a return is not a local declaration.
CASES = (
 ('return-equality', '''class T { bool M(int n,int fmt) { switch(n) { case 0:return fmt == 3; case 1:return fmt == 7; default:return false; } } }''', None),
 ('return-assignment', '''class T { int M(int n,int fmt) { switch(n) { case 0:return fmt = 3; case 1:return fmt = 7; default:return fmt; } } }''', None),
 ('braced-reuse', '''class T { int M(int n) { switch(n) { case 0: { int x=3; return x; } case 1: { int x=7; return x; } default: return 0; } } }''', None),
 ('loop-scopes', '''class T { int M(int n) { switch(n) { case 0: for(int x=0;x<1;x++) {} return 0; case 1: for(int x=0;x<2;x++) {} return 1; default: return 2; } } }''', None),
 ('top-vs-braced', '''class T { int M(int n) { switch(n) { case 0: int x=3; return x; case 1: { int x=7; return x; } default: return 0; } } }''', 'CS0136'),
 ('braced-vs-top', '''class T { int M(int n) { switch(n) { case 0: { int x=3; return x; } case 1: int x=7; return x; default: return 0; } } }''', 'CS0136'),
 ('top-vs-top', '''class T { int M(int n) { switch(n) { case 0: int x=3; return x; case 1: int x=7; return x; default: return 0; } } }''', 'CS0128'),
)

def main():
    ap=argparse.ArgumentParser(description=__doc__)
    for key in ('dotnet','csc','refs','out'): ap.add_argument('--'+key, type=Path, required=True)
    args=ap.parse_args(); out=args.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: ap.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    old_iter=s.iter_files
    try:
        for name, text, error in CASES:
            path=out/(name+'.cs'); path.write_text(text,encoding='utf-8')
            cmd=[str(args.dotnet),str(args.csc),'-nologo','-noconfig','-nostdlib+','-langversion:7.3','-target:library','-out:'+str(out/(name+'.dll'))]
            cmd+=['-r:'+str(args.refs/(x+'.dll')) for x in ('mscorlib','System','System.Core')]+[str(path)]
            run=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=30)
            (out/(name+'.compiler.log')).write_text(run.stdout+run.stderr)
            if (run.returncode==0)!=(error is None) or (error and error not in run.stdout+run.stderr):
                raise RuntimeError(name+': unexpected compiler result: '+run.stdout+run.stderr)
            s.iter_files=lambda *_args, p=path: [str(p)]
            problems=s.check_switch_local_collisions()
            if bool(problems)!=(error is not None): raise RuntimeError(name+': guard/compiler disagree: '+repr(problems))
            print('PASS switch compiler+guard:',name,error or 'legal')
    finally:
        s.iter_files=old_iter

    editor_path=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs'
    meter_path=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
    editor=editor_path.read_text(encoding='utf-8-sig')
    warning=' V ceiling; before physical gain/offset, not measured)'
    if editor.count(warning)!=1: raise RuntimeError('pin warning anchor changed')
    original_read=s.read_text
    def with_removed(target,needle):
        def replacement(path):
            data=original_read(path)
            return data.replace(needle.encode('utf-8'),b'REMOVED') if Path(path)==target else data
        return replacement
    try:
        s.read_text=with_removed(editor_path,warning)
        if not s.check_r282ah_round(): raise RuntimeError('old pin-truth guard accepted removal')
    finally: s.read_text=original_read
    spec=importlib.util.spec_from_file_location('mirror_r282t',ROOT/'tools/mirrors/mirror_r282t.py')
    mirror=importlib.util.module_from_spec(spec); spec.loader.exec_module(mirror)
    old_src=mirror.src
    mirror.src=lambda rel: old_src(rel).replace(warning,'REMOVED') if str(rel).endswith('ArbWaveEditorWindow.xaml.cs') else old_src(rel)
    mirror.law_c_full_scale()
    if not any(not ok and name.startswith('C2:') for ok,name,_ in mirror.CHECKS):
        raise RuntimeError('mirror did not catch removed pin warning')
    print('PASS pin-truth warning negative controls: 2/2')

    markers=('ScopeTapHub.Subscribe()', 'CaptureFile.LoadUnified(',
      'IeeePulseMetrics.Analyze(_samples, _sampleRateHz, _thresholds, refMode)',
      'IeeePulseMetrics.Analyze(_samples, _sampleRateHz, gateStart, gateEnd, _thresholds, refMode)')
    original_checkout_read=checkout.read
    for marker in markers:
        needle=marker.encode()
        try:
            s.read_text=with_removed(meter_path,marker)
            problems=s.check_r176_r177_real_streams()
            if not any(marker in x for x in problems): raise RuntimeError('R177 guard missed '+marker)
        finally: s.read_text=original_read
        def altered(path, token=marker):
            text=original_checkout_read(path)
            return text.replace(token,'REMOVED') if text is not None and Path(path)==meter_path else text
        checkout.read=altered
        try:
            report=checkout.check(str(ROOT))
            if not any(row[0]=='R177' and row[2]=='MISSING' and row[1].endswith('MeasurementSuiteWindow.xaml.cs') for row in report['markers']):
                raise RuntimeError('checkout verifier missed '+marker)
        finally: checkout.read=original_checkout_read
    print('PASS R177 input/full/gated-analysis negative controls: 8/8')
    if s.check_r168_checkout_verifier(): raise RuntimeError('checkout stale-control regression')
    print('PASS R168 stale-checkout fixture and safe advice')
    print('R511 STATIC GUARD: 7/7 compiler+guard, 10/10 mutation controls; fixture synthetic (not Windows/board)')

if __name__=='__main__': main()
