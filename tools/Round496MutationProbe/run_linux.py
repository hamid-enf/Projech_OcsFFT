#!/usr/bin/env python3
"""Compile and execute isolated App method mutants; named assertion required."""
import argparse
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
CASES = [
    ('stats-no-reseed', 'MeasurementSuiteWindow.xaml.cs', 'MeasurementStatsProbe',
     'countAsCapture || restartWithCurrent', 'countAsCapture || (restartWithCurrent && countAsCapture)',
     'changed conditioning reanalyzes the displayed capture as N=1'),
    ('stats-double-seed', 'MeasurementSuiteWindow.xaml.cs', 'MeasurementStatsProbe',
     'if (countAsCapture || restartWithCurrent) AccumulateCaptureStatistics();',
     'if (countAsCapture) AccumulateCaptureStatistics(); if (restartWithCurrent) AccumulateCaptureStatistics();',
     'a different file identity starts a new population'),
    ('stats-undo-reset', 'MeasurementSuiteWindow.xaml.cs', 'MeasurementStatsProbe',
     'hadPopulation |= _statAccums[i].Count > 0;', 'hadPopulation = true;',
     'settings after explicit Reset do not repopulate the old capture'),
    ('stats-mix-settings', 'MeasurementSuiteWindow.xaml.cs', 'MeasurementStatsProbe',
     '                ResetAllStatAccumulators();\n            }\n            _statisticsContext = next;',
     '                /* leave stale population */\n            }\n            _statisticsContext = next;',
     'changed conditioning reanalyzes the displayed capture as N=1'),
    ('math-forward-a', 'MixedSignalWindow.xaml.cs', 'MsoMathWiringProbe',
     'bool invalidA = card.SourceASlot >= slot && card.SourceASlot < MsoUnifiedChart.TotalSlotCount;',
     'bool invalidA = false;', 'self dependency is rejected explicitly'),
    ('math-forward-b', 'MixedSignalWindow.xaml.cs', 'MsoMathWiringProbe',
     'bool invalidB = needsB && card.SourceBSlot >= slot && card.SourceBSlot < MsoUnifiedChart.TotalSlotCount;',
     'bool invalidB = false;', 'required B cannot use a later stage'),
    ('math-order', 'MixedSignalWindow.xaml.cs', 'MsoMathWiringProbe',
     'Array.Sort(ordered, delegate(MathCardState a, MathCardState b) { return a.MathIndex.CompareTo(b.MathIndex); });',
     '/* intentionally retain list insertion order */', 'M2 uses fresh M1 despite reverse insertion order'),
    ('math-options', 'MixedSignalWindow.xaml.cs', 'MsoMathWiringProbe',
     'if (_mathCards[i].Active && _mathCards[i].MathIndex < maxMathIndexExclusive)', 'if (_mathCards[i].Active && _mathCards[i].MathIndex <= maxMathIndexExclusive)',
     'operand chooser offers active lower stages but not self or later stages'),
]


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        p.error('out must be new and outside checkout')
    out.mkdir(parents=True)
    for name, relative, probe, old, new, witness in CASES:
        text = (APP / relative).read_text(encoding='utf-8-sig')
        if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous mutation anchor')
        case = out / name; case.mkdir(); mutant = case / relative
        mutant.write_text(text.replace(old, new, 1), encoding='utf-8')
        cmd = [sys.executable, str(ROOT / 'tools' / probe / 'run_linux.py'),
               '--dotnet', str(a.dotnet), '--csc', str(a.csc), '--core-dir', str(a.core_dir),
               '--out', str(case / 'run')]
        if probe == 'MeasurementStatsProbe':
            cmd += ['--refs', str(a.refs), '--source', str(mutant)]
        else:
            cmd += ['--runtime-dir', str(a.runtime_dir), '--app-source', str(mutant)]
        r = subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, timeout=120)
        (case / 'result.log').write_text(r.stdout + r.stderr, encoding='utf-8')
        if r.returncode != 1 or not any(x.startswith('[FAIL]') and witness in x for x in r.stdout.splitlines()):
            raise RuntimeError(name + ': no compiled named failure, exit ' + str(r.returncode) + '\n' + r.stdout + r.stderr)
        print('CAUGHT:', name, '->', witness, flush=True)
    print('R496 MUTANTS: %d/%d caught, each compiled with a named failure' % (len(CASES), len(CASES)))
    return 0


if __name__ == '__main__':
    try: sys.exit(main())
    except (OSError, RuntimeError, subprocess.TimeoutExpired) as exc:
        print('ERROR:', exc, file=sys.stderr); sys.exit(2)
