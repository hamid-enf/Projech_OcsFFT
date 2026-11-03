#!/usr/bin/env python3
"""Compile level-bound Core mutants and require named behavioral failures."""
import argparse, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]; HERE = Path(__file__).resolve().parent
S = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLevelBound.cs'
R = S
CASES = [
 ('am-depth', S, '!Multiply(Math.Abs(recipe.Depth), mod, out weighted)', '!Multiply(0.0, mod, out weighted)', 'AM accounts for carrier, depth and modulator'),
 ('am-carrier-term', S, '!Add(1.0, weighted, out weighted)', '!Add(0.0, weighted, out weighted)', 'AM accounts for carrier, depth and modulator'),
 ('tone-absolute', S, 'Add(magnitude, Math.Abs(tone.Amplitude), out magnitude)', 'Add(magnitude, tone.Amplitude, out magnitude)', 'tone bound includes DC and absolute amplitudes'),
 ('tone-dc', S, 'magnitude = Math.Abs(recipe.DcOffset);', 'magnitude = 0.0;', 'tone bound includes DC and absolute amplitudes'),
 ('allow-noise', S, 'if (recipe.NoiseRms != 0.0 || !Finite(recipe.DcOffset) || recipe.Tones == null) return false;', 'if (!Finite(recipe.DcOffset) || recipe.Tones == null) return false;', 'unknown noise is not guessed'),
 ('allow-layers', S, '(recipe.Layers == null || recipe.Layers.Count == 0)', 'true', 'stacked and disabled base are unknown'),
 ('allow-disabled-base', S, 'recipe != null && recipe.BaseEnabled &&', 'recipe != null &&', 'stacked and disabled base are unknown'),
 ('allow-channel-b', S, 'recipe.ChannelB == null', '(recipe.ChannelB == null || recipe.ChannelB != null)', 'channel B and IQ are not claimed'),
 ('allow-nonfinite-table', S, 'if (!Finite(value)) return false;', 'if (value == 42.0) return false;', 'empty and nonfinite tables are unknown'),
 ('table-absolute', S, 'Math.Max(magnitude, Math.Abs(value))', 'Math.Max(magnitude, value)', 'arbitrary table maximum is used'),
 ('dsb-carrier-only', S, 'return Multiply(carrier, mod, out bound);', 'bound = carrier; return true;', 'DSB includes modulator magnitude'),
 ('sum-weight', S, 'Multiply(Math.Abs(recipe.SumWeight), mod, out weighted)', 'Multiply(0.0, mod, out weighted)', 'sum includes weighted modulator'),
 ('sweep-dc', S, 'Add(Math.Abs(recipe.DcOffset), peak, out bound)', 'Add(0.0, peak, out bound)', 'sweep bound includes offset and maximum amplitude'),
 ('sweep-overflow', S, '|| !Finite(recipe.SweepAmplitudeEnd - recipe.SweepAmplitudeStart)', '|| recipe.SweepAmplitudeEnd == 42.0', 'overflowing sweep interpolation is unknown'),
 ('underflow-round', S, 'result = a * b;\n            if (!Finite(result)) return false;\n            if (a != 0.0 && b != 0.0) result = NextUp(result);', 'result = a * b;\n            if (!Finite(result)) return false;\n            if (a < 0.0 && b < 0.0) result = NextUp(result);', 'positive underflow is rounded outward'),
 ('carrier-bound', S, 'bound = carrier;\n                    return true;', 'bound = 0.0;\n                    return true;', 'FM bound is carrier not an assumed modulator bound'),
 ('ask-depth', S, 'if (recipe.Kind == SignalRecipeKind.Ask\n                        && (!Finite(recipe.Depth) || recipe.Depth < 0.0 || recipe.Depth > 1.0)) return false;', 'if (recipe.Kind == SignalRecipeKind.Ask && recipe.Depth == 42.0) return false;', 'invalid ASK depth is unknown'),
 ('unknown-kind', S, 'bound = carrier;\n                    return true;\n                default:\n                    return false;', 'bound = carrier;\n                    return true;\n                default:\n                    bound = carrier; return true;', 'channel B and IQ are not claimed'),
 ('allow-imperfection', S, 'recipe.NoiseSigmaVolts == 0.0 && ', '', 'parent noise and imperfections are unknown'),
 ('rms-am-ignores-depth', S, '1.0 + recipe.Depth * recipe.Depth * modRms * modRms', '1.0', 'AM effective RMS matches the closed form'),
 ('rms-dsb-invents-depth', S, 'power = carrier * carrier * modRms * modRms / 2.0;', 'power = carrier * carrier * recipe.Depth * recipe.Depth * modRms * modRms / 2.0;', 'DSB effective RMS uses the modulator as the depth'),
 ('rms-sum-drops-modulator', S, 'power = carrier * carrier / 2.0 + recipe.SumWeight * recipe.SumWeight * modRms * modRms;', 'power = carrier * carrier / 2.0;', 'sum effective RMS adds powers'),
 ('rms-accepts-any-shape', S, 'if (tone.FrequencyHz <= 0.0 || tone.Shape != WaveShape.Sine) return false;', 'if (tone.FrequencyHz <= 0.0) return false;', 'non-sine, multi-tone, table and noisy panels stay unknown'),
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
    print('SIGNAL LEVEL BOUND MUTANTS: %d/%d compiled and caught by named behavioral assertions; synthetic only' % (len(found), len(CASES)))
    return 0

if __name__ == '__main__': raise SystemExit(main())
