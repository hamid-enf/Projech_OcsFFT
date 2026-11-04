#!/usr/bin/env python3
"""Compile Core mutants and require named modulation parameter failures."""
import argparse, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
S = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ModulatedSignal.cs'
R = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs'
CASES = [
 ('sideband-refusal-removed', R, 'upperHz >= nyquist', 'upperHz > nyquist * 100.0', 'recipe refuses an AM upper sideband at or beyond Nyquist'),
 ('sideband-boundary-open', R, 'upperHz >= nyquist', 'upperHz > nyquist', 'recipe refuses an AM upper sideband at or beyond Nyquist'),
 ('sideband-ignores-modulator', R, 'upperHz = CarrierHz + tone.FrequencyHz;', 'upperHz = CarrierHz;', 'recipe refuses an AM upper sideband at or beyond Nyquist'),
 ('amplitude-nan', S, 'double.IsNaN(amplitude) || double.IsInfinity(amplitude)', 'double.IsInfinity(amplitude)', 'constructor rejects nonfinite amplitude Amplitude'),
 ('amplitude-infinity', S, 'double.IsNaN(amplitude) || double.IsInfinity(amplitude)', 'double.IsNaN(amplitude)', 'constructor rejects nonfinite amplitude Frequency'),
 ('deviation-nan', S, 'double.IsNaN(depthOrDeviation) || double.IsInfinity(depthOrDeviation)', 'double.IsInfinity(depthOrDeviation)', 'constructor rejects nonfinite deviation Frequency'),
 ('deviation-infinity', S, 'double.IsNaN(depthOrDeviation) || double.IsInfinity(depthOrDeviation)', 'double.IsNaN(depthOrDeviation)', 'constructor rejects nonfinite deviation Phase'),
 ('mark-nan', S, 'double.IsNaN(markHz) || double.IsInfinity(markHz)', 'double.IsInfinity(markHz)', 'constructor rejects nonfinite FSK mark'),
 ('tone-nan', S, 'double.IsNaN(_fskTones[i]) || double.IsInfinity(_fskTones[i])', 'double.IsInfinity(_fskTones[i])', 'constructor rejects nonfinite later Multi-FSK tone'),
 ('empty-tones', S, 'if (tones.Length < 2)', 'if (tones.Length < 0)', 'empty Multi-FSK table has named range error'),
 ('single-tone', S, 'if (tones.Length < 2)', 'if (tones.Length < 1)', 'single Multi-FSK tone has named range error'),
 ('recipe-carrier-nan', R, '!IsFiniteModulationValue(CarrierHz) || CarrierHz <= 0', 'double.IsInfinity(CarrierHz) || CarrierHz <= 0', 'recipe rejects nonfinite carrier Am'),
 ('recipe-amp-nan', R, 'if (!IsFiniteModulationValue(CarrierAmplitude)) return "Carrier amplitude must be finite.";\n                    if (Kind == SignalRecipeKind.Fsk', 'if (double.IsInfinity(CarrierAmplitude)) return "Carrier amplitude must be finite.";\n                    if (Kind == SignalRecipeKind.Fsk', 'recipe rejects nonfinite amplitude Am'),
 ('recipe-depth-nan', R, '!IsFiniteModulationValue(Depth))', 'double.IsInfinity(Depth))', 'recipe rejects nonfinite control Am'),
 ('recipe-fm-nan', R, '!IsFiniteModulationValue(DeviationHz))', 'double.IsInfinity(DeviationHz))', 'recipe rejects nonfinite control Fm'),
 ('recipe-pm-nan', R, '!IsFiniteModulationValue(PhaseDeviationDeg))', 'double.IsInfinity(PhaseDeviationDeg))', 'recipe rejects nonfinite control Pm'),
 ('recipe-mark-nan', R, '!IsFiniteModulationValue(MarkHz) || MarkHz <= 0', 'double.IsInfinity(MarkHz) || MarkHz <= 0', 'recipe rejects nonfinite control Fsk'),
 ('recipe-sum-nan', R, '!IsFiniteModulationValue(SumWeight) || SumWeight < 0', 'double.IsInfinity(SumWeight) || SumWeight < 0', 'recipe rejects nonfinite control Sum'),
 ('recipe-tone-nan', R, '!IsFiniteModulationValue(f) || f <= 0 || f >= nyquist', 'double.IsInfinity(f) || f <= 0 || f >= nyquist', 'recipe rejects nonfinite control MultiFsk'),
]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'): p.add_argument('--' + flag, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); core = a.core_dir.resolve(); rsp = core / 'OcsFFT.Core.rsp'; dll = core / 'Enf.OcsFFT.Core.dll'
    if out.exists() or out == ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    if not rsp.is_file() or not dll.is_file(): p.error('fresh compiled Core and response file required')
    response = rsp.read_text(); texts = {path: path.read_text(encoding='utf-8-sig') for path in (S, R)}; out.mkdir(parents=True)
    def run(case):
        name, path, old, new, witness = case; text = texts[path]
        if text.count(old) != 1: raise RuntimeError(name + ': missing/ambiguous anchor')
        sub = out / name; sub.mkdir(); src = sub / path.name; src.write_text(text.replace(old, new, 1), encoding='utf-8-sig')
        anchor = '"' + str(path) + '"'; dst = '"' + str(dll) + '"'; target = sub / dll.name
        if response.count(anchor) != 1 or response.count(dst) != 1: raise RuntimeError(name + ': stale response')
        (sub / 'core.rsp').write_text(response.replace(anchor, '"' + str(src) + '"', 1).replace(dst, '"' + str(target) + '"', 1))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@' + str(sub / 'core.rsp')], cwd=ROOT, capture_output=True, text=True, timeout=150)
        (sub / 'build.log').write_text(build.stdout + build.stderr)
        if build.returncode or not target.is_file(): raise RuntimeError(name + ': compile failed; not a behavioral catch\n' + build.stdout + build.stderr)
        test = subprocess.run([sys.executable, str(HERE / 'run_linux.py'), '--dotnet', str(a.dotnet), '--csc', str(a.csc),
            '--runtime-dir', str(a.runtime_dir), '--core-dir', str(sub), '--out', str(sub / 'test')], cwd=ROOT, capture_output=True, text=True, timeout=90)
        (sub / 'result.log').write_text(test.stdout + test.stderr)
        if test.returncode != 1 or '[FAIL] ' + witness not in test.stdout:
            raise RuntimeError(name + ': named failure not observed\n' + test.stdout + test.stderr)
        print('CAUGHT ' + name, flush=True); return name
    with ThreadPoolExecutor(max_workers=2) as pool: found = list(pool.map(run, CASES))
    print('MODULATION PARAMETER MUTANTS: %d/%d compiled and caught by named behavioral assertions; synthetic only' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
