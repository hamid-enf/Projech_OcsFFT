#!/usr/bin/env python3
"""Compile isolated DAC clock mutants; require the named synthetic tests to fail.

No compilation error, missing anchor, or unrelated assertion counts as caught.
All generated sources and binaries stay outside the checkout.
"""
import argparse
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals'

# name, source, exactly-once replacement, probe, named failing assertion
CASES = [
    ('no wider register search', 'DacClock.cs',
     'if (bestD < 0 || below < bestErr || above < bestErr)',
     'if (bestD < -1 && (below < bestErr || above < bestErr))',
     'DacClockProbe', 'nearest factorable divider may lie outside plus/minus two'),
    ('nonzero model error called exact', 'DacClock.cs',
     'plan.Path = bestF == targetHz ? "exact" : "approx";',
     'plan.Path = bestErr <= 1e-9 * targetHz ? "exact" : "approx";',
     'DacClockProbe', 'a nonzero model frequency error is never labeled exact'),
    ('unchecked selector divider cast', 'DacClock.cs',
     'if (!(dIdeal >= 1) || double.IsInfinity(dIdeal) || dIdeal > int.MaxValue - 8)',
     'if (!(dIdeal >= 1))',
     'DacClockProbe', 'selector cannot wrap an unreachable divider into a false plan'),
    ('cap forced above hardware maximum', 'DacClock.cs',
     'int cap = Math.Min(maxPoints, NdtrMax);', 'int cap = Math.Max(16, maxPoints);',
     'DacClockProbe', 'selector honors hardware min/max and 16-bit table capacity'),
    ('below-floor path ignores minimum', 'DacClock.cs',
     'int lo = pass == 0 ? floor : minimum;', 'int lo = pass == 0 ? floor : 16;',
     'DacClockProbe', 'selector honors hardware min/max and 16-bit table capacity'),
    ('actual sample rate unchecked', 'DacClock.cs',
     'if (plan.Path == "refused" || plan.RateAboveSpec) continue;',
     'if (plan.Path == "refused") continue;',
     'DacClockProbe', 'selector does not publish a plan with an actual DAC rate above spec'),
    ('approximate errors rounded into ties', 'DacClock.cs',
     'Math.Abs(plan.ErrorHz) < Math.Abs(best.ErrorHz)) better = true;',
     'Math.Abs(plan.ErrorHz) < Math.Abs(best.ErrorHz) - 1e-12) better = true;',
     'DacClockProbe', 'selector keeps improving approximate plans'),
    ('integer lower bound reversed', 'DacClock.cs',
     'BestIntegerError(timclkHz, targetHz, n) >= Math.Abs(best.ErrorHz)',
     'BestIntegerError(timclkHz, targetHz, n) <= Math.Abs(best.ErrorHz)',
     'DacClockProbe', 'selector keeps improving approximate plans'),
]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve(); rsp_path = core / 'OcsFFT.Core.rsp'
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be new and outside checkout')
    if not rsp_path.is_file() or not (core / 'Enf.OcsFFT.Core.dll').is_file(): p.error('fresh Core DLL and response required')
    out.mkdir(parents=True); rsp = rsp_path.read_text(encoding='utf-8')
    for i, (name, filename, old, new, probe, assertion) in enumerate(CASES):
        source = CORE / filename; text = source.read_text(encoding='utf-8-sig')
        if text.count(old) != 1: raise RuntimeError(name + ': mutation anchor appears %d times' % text.count(old))
        case = out / ('case-%02d' % i); case.mkdir(); mutated = case / 'Mutated.cs'; mutated.write_text(text.replace(old, new, 1), encoding='utf-8')
        dll = case / 'Enf.OcsFFT.Core.dll'; src = '"' + str(source) + '"'; dst = '"' + str(core / dll.name) + '"'
        if rsp.count(src) != 1 or rsp.count(dst) != 1: raise RuntimeError(name + ': response paths changed')
        response = case / 'Core.rsp'; response.write_text(rsp.replace(src, '"' + str(mutated) + '"').replace(dst, '"' + str(dll) + '"'))
        built = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(response)], cwd=ROOT, capture_output=True, text=True)
        if built.returncode or not dll.is_file(): raise RuntimeError(name + ': mutant did not compile\n' + built.stdout + built.stderr)
        command = [sys.executable, str(ROOT / 'tools' / probe / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
                   '--runtime-dir', str(a.runtime_dir), '--core-dir', str(case), '--out', str(case / 'run')]
        if probe == 'ParallelSeamProbe': command.append('--quick')
        run = subprocess.run(command, cwd=ROOT, capture_output=True, text=True)
        (case / 'result.log').write_text(run.stdout + run.stderr, encoding='utf-8')
        if run.returncode == 0 or not any(line.startswith('[FAIL]') and assertion in line for line in run.stdout.splitlines()):
            raise RuntimeError(name + ': expected named failure missing; exit ' + str(run.returncode) + '\n' + run.stdout + run.stderr)
        print('CAUGHT: ' + name, flush=True)
    print('R448 DAC MUTATIONS: %d/%d compiled mutants caught by named tests; checkout untouched' % (len(CASES), len(CASES)))


if __name__ == '__main__': main()
