#!/usr/bin/env python3
"""Run isolated, compiled behavioral mutations. Setup errors never count as kills."""
import argparse
import hashlib
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs'
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs'
CHART=ROOT/'OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs'

CORE_MUTATIONS=[
    ('differentiate-no-rate', 'diff * fs : a[i] * fs - a[i - 1] * fs', 'diff : a[i] - a[i - 1]', 'physical derivative uses sample rate and backward differences'),
    ('differentiate-reverse', 'double diff = a[i] - a[i - 1];\n                        y[i] = IsFinite(diff)', 'double diff = a[i - 1] - a[i];\n                        y[i] = IsFinite(diff)', 'physical derivative uses sample rate and backward differences'),
    ('differentiate-first-zero', 'y[0] = y[1];\n                    break;\n                }\n\n                case MsoMathOp.IntegralSeconds', 'y[0] = 0.0;\n                    break;\n                }\n\n                case MsoMathOp.IntegralSeconds', 'physical derivative uses sample rate and backward differences'),
    ('differentiate-singleton', 'if (n < 2) return Unavailable("A derivative needs at least two samples.");', 'if (n < 2) break;', 'a single sample has no derivative interval'),
    ('integrate-rate', 'acc += avg / fs;', 'acc += avg * fs;', 'physical integral uses zero origin and trapezoids in seconds'),
    ('integrate-start', 'double acc = 0.0;\n                    y[0] = 0.0;\n                    for (int i = 1; i < n; i++)', 'double acc = 0.0;\n                    y[0] = 1.0;\n                    for (int i = 1; i < n; i++)', 'physical integral uses zero origin and trapezoids in seconds'),
    ('integrate-rectangle', 'double diff = a[i] - a[i - 1];\n                        double avg = IsFinite(diff) ? a[i - 1] + diff * 0.5\n                            : a[i - 1] * 0.5 + a[i] * 0.5;', 'double avg = a[i];', 'physical integral uses zero origin and trapezoids in seconds'),
    ('integrate-remove-dc', 'acc += avg / fs;', 'acc += (avg - 1.0) / fs;', 'physical integral uses zero origin and trapezoids in seconds'),
    ('overflow-correlation', '((cov / Math.Sqrt(varY)) / Math.Sqrt(varA))', '(cov / Math.Sqrt(varY * varA))', 'correlation avoids overflow of variance product'),
    ('precision-summary', 'vppY.ToString("G6", CultureInfo.InvariantCulture)', 'vppY.ToString("0.###", CultureInfo.InvariantCulture)', 'small nonzero span is not formatted as zero'),
    ('constant-correlation', '(correlationAvailable ? corr.ToString("0.00", CultureInfo.InvariantCulture) : "n/a")', 'corr.ToString("0.00", CultureInfo.InvariantCulture)', 'constant input does not present zero as a measured correlation'),
    ('multiply-dimension', 'case MsoMathOp.Multiply: units = "[A]*[B]";', 'case MsoMathOp.Multiply: units = "V";', 'multiply does not label product volts or compare incompatible units'),
]

UI_MUTATIONS=[
    ('force-voltage', 'chart', '_cursorReferenceIsVoltage = isVoltage;', '_cursorReferenceIsVoltage = true;', 'math reference cannot be queried as measured volts'),
    ('math-as-voltage-api', 'chart', 'if (_cursorReferenceIsVoltage) return TryGetCursorValues(out v1Volts, out v2Volts);\n            v1Volts = v2Volts = 0.0;\n            return false;', 'return TryGetCursorValues(out v1Volts, out v2Volts);', 'math reference cannot be queried as measured volts'),
    ('cursor-offset-lost', 'chart', 'first = (d1 - _cursorRefYPosDiv) * _cursorRefVoltsPerDiv;', 'first = d1 * _cursorRefVoltsPerDiv;', 'math cursor retains numerical coordinate conversion'),
    ('math-midline-volts', 'chart', '? value.ToString("G6", CultureInfo.InvariantCulture) + " a.u."', '? FormatMidVoltsTag(value)', 'math midline is not mislabeled volts'),
    ('math-scale-volts', 'app', 'return value.ToString("G6", CultureInfo.InvariantCulture) + " a.u.";', 'return value.ToString("G6", CultureInfo.InvariantCulture) + " V";', 'math scale uses generic round-trippable units'),
    ('math-scale-no-unit-parse', 'app', 'text.EndsWith("a.u.", StringComparison.OrdinalIgnoreCase)', 'text.EndsWith("other", StringComparison.OrdinalIgnoreCase)', 'math scale uses generic round-trippable units'),
    ('legacy-ops-misleading', 'app', '"Difference (display-scaled)",', '"Derivative",', 'legacy menu identifies display-scaled operators'),
    ('new-op-missing-units', 'app', '"dA/dt ([A]/s)",', '"dA/dt",', 'new menu offers source-relative per-second and integral operators'),
    ('cursor-sync-force-voltage', 'app', 'slot < MsoUnifiedChart.AnalogCount);\n            UpdateCursorDockReadout();', 'true);\n            UpdateCursorDockReadout();', 'math reference cannot be queried as measured volts'),
    ('dock-force-volts', 'app', 'string unit = MsoChart.CursorReferenceIsVoltage ? " V" : " a.u.";', 'string unit = " V";', 'dock math cursor labels generic units'),
    ('chart-round-zero', 'chart', 'v1.ToString("G6", CultureInfo.InvariantCulture) + unit + "  Y2="', 'v1.ToString("0.###", CultureInfo.InvariantCulture) + unit + "  Y2="', 'small nonzero cursor values do not print as zero'),
    ('no-consent', 'app', 'if (MessageBox.Show(this,\n                    "Math/Peeler dimensions', 'if (cardState.EvaluatedSamples.Length == 0 && MessageBox.Show(this,\n                    "Math/Peeler dimensions', 'cancelled unit reinterpretation never opens Arb'),
    ('wrong-arb-rate', 'app', 'double fs = _capture.SampleRateHz;\n            string mName', 'double fs = 2.0 * _capture.SampleRateHz;\n            string mName', 'explicit consent transfers exact samples at the captured rate'),
]

# Model the former fabricated fallback while leaving the warning in place;
# the missing-capture check must fail by behavior, not by a thrown exception.
GUARD='''if (_capture == null || double.IsNaN(_capture.SampleRateHz)
                || double.IsInfinity(_capture.SampleRateHz) || !(_capture.SampleRateHz > 0.0))
            {
                StatusText.Text = "Cannot send Math/Peeler values without the capture's finite sample rate.";
                return;
            }'''
UI_MUTATIONS += [('fabricated-fs', 'app', GUARD, '', 'no capture never fabricates an Arb sample rate')]


def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet','csc','runtime-dir','out'): p.add_argument('--'+flag,type=Path,required=True)
    a=p.parse_args(); out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    tracked=[CORE,APP,CHART,HERE/'Program.cs',HERE/'UiFixture.cs']
    hashes=[sha(f) for f in tracked]
    common=['--dotnet',str(a.dotnet),'--csc',str(a.csc),'--runtime-dir',str(a.runtime_dir)]
    originals={key:path.read_text(encoding='utf-8-sig') for key,path in [('core',CORE),('app',APP),('chart',CHART)]}
    def call(cmd, log):
        result=subprocess.run(cmd,cwd=ROOT,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=90)
        log.write_text(result.stdout)
        return result
    for kind in ('core','ui'):
        run=HERE/('run_core.py' if kind=='core' else 'run_ui.py')
        r=call([sys.executable,str(run)]+common+['--out',str(out/('control-'+kind))],out/('control-'+kind+'.log'))
        if r.returncode!=0: raise RuntimeError('control '+kind+' failed; see log')
    killed=0
    for kind, mutations in [('core',CORE_MUTATIONS),('ui',UI_MUTATIONS)]:
        for item in mutations:
            if kind=='core': name,old,new,witness=item; where='core'
            else: name,where,old,new,witness=item
            source=originals[where]
            if source.count(old)!=1: raise RuntimeError('ambiguous/missing mutation '+name)
            modified=source.replace(old,new,1)
            # The old fallback must be a valid rate even with no capture;
            # substitute it at the assignment as well as removing the guard.
            if name=='fabricated-fs':
                target='double fs = _capture.SampleRateHz;\n            string mName'
                if modified.count(target)!=1: raise RuntimeError('missing rate assignment')
                modified=modified.replace(target,'double fs = (_capture != null && _capture.SampleRateHz > 0.0) ? _capture.SampleRateHz : 200000.0;\n            string mName',1)
            src=out/(name+'.cs'); src.write_text(modified,encoding='utf-8')
            run=HERE/('run_core.py' if kind=='core' else 'run_ui.py')
            args=[sys.executable,str(run)]+common+['--out',str(out/name),'--'+where+'-source',str(src)]
            r=call(args,out/(name+'.log'))
            dll=out/name/('MsoPhysicalMath.dll' if kind=='core' else 'MsoMathUi.dll')
            if r.returncode!=1 or not dll.exists() or ('FAIL '+witness) not in r.stdout:
                raise RuntimeError('mutation not killed by named behavior: '+name+'; see log')
            killed+=1; print('KILLED '+name,flush=True)
    if [sha(f) for f in tracked]!=hashes: raise RuntimeError('checkout sources changed during mutation run')
    print('MSO MUTATIONS: %d/%d named behavioral witnesses; compile/setup errors excluded' % (killed,len(CORE_MUTATIONS)+len(UI_MUTATIONS)))


if __name__=='__main__': main()
