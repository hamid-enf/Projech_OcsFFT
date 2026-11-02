#!/usr/bin/env python3
"""Compile isolated decoder mutants; require the named synthetic tests to fail.

No compilation error, missing anchor, or unrelated assertion counts as caught.
All generated sources and binaries stay outside the checkout.
"""
import argparse
import subprocess
import sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders'

# name, source, exactly-once replacement, probe, named failing assertion
CASES = [
    ('parallel ignores all seams', 'ParallelBusDecoder.cs',
     'int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,\n                capture.SegmentOffset, capture.SegmentStarts);',
     'int[] seams = new int[0];', 'ParallelSeamProbe', 'same-valued free-running spans split at the seam'),
    ('parallel treats seam as a clock edge', 'ParallelBusDecoder.cs',
     'observed = i > 0 && !boundary\n', 'observed = i > 0\n',
     'ParallelSeamProbe', 'a clock change across a seam is not an observed sampling edge'),
    ('parallel ignores enable', 'ParallelBusDecoder.cs',
     'bool enabled = enable == null\n', 'bool enabled = enable == null || capture.LaneCount > 0\n',
     'ParallelEnableProbe', 'report active-high enable vector excludes 3 and 4'),
    ('parallel inverts enable polarity', 'ParallelBusDecoder.cs',
     '(enableLevel == "high")', '(enableLevel != "high")',
     'ParallelEnableProbe', 'report active-high enable vector excludes 3 and 4'),
    ('parallel accepts enable-clock coincidence', 'ParallelBusDecoder.cs',
     'observed = false;\n                        coincidentEnableEdges++;',
     'observed = true;\n                        coincidentEnableEdges++;',
     'ParallelEnableProbe', 'enable transition at the clock edge is omitted'),
    ('parallel ignores data-clock coincidence', 'ParallelBusDecoder.cs',
     'bool uncertain = clk != null\n', 'bool uncertain = clk != null && capture.LaneCount < 0\n',
     'ParallelEnableProbe', 'parallel data transition coincident with sampling stays visible but unverified'),
    ('parallel merges equal samples of different certainty', 'ParallelBusDecoder.cs',
     'activeStart < 0 || value != activeValue || uncertain != activeUncertain',
     'activeStart < 0 || value != activeValue',
     'ParallelEnableProbe', 'equal samples with different certainty split into separate spans'),
    ('PS2 sews partial frames across seams', 'Ps2Decoder.cs',
     '// a gap. Subsequent apparent start bits remain provisional.\n                    frameStart = -1;',
     '// a gap. Subsequent apparent start bits remain provisional.\n                    if (frameStart == int.MinValue) frameStart = -1;',
     'Ps2SeamProbe', 'a cut frame cannot bridge a seam'),
    ('PS2 loses post-gap uncertainty tag', 'Ps2Decoder.cs',
     'if (alignmentUncertain) uncertainty += " [uncertain: frame alignment]";',
     'if (alignmentUncertain) uncertainty += "";',
     'Ps2SeamProbe', 'post-gap bytes remain visible but cannot be used as verified matches'),
    ('PS2 ignores coincident data transition', 'Ps2Decoder.cs',
     'bool simultaneous = ((words[edge - 1] ^ words[edge]) & (1u << dat.Value)) != 0;',
     'bool simultaneous = false;', 'Ps2SeamProbe', 'a data transition coincident with sampling marks the byte unverified'),
    ('SPI loses deselect/clock warning', 'SpiDecoder.cs',
     'if (deselectWithClock) coincidentDeselectClock++;',
     'if (deselectWithClock && coincidentDeselectClock < 0) coincidentDeselectClock++;',
     'SpiAuditProbe', 'CS deassertion at a sampling edge warns'),
    ('SPI loses uncertain ending guide', 'SpiDecoder.cs',
     'pendingBitUncertain || deselectWithClock);', 'pendingBitUncertain);',
     'SpiAuditProbe', 'a bit guide ending at coincident CS deassertion stays visible but uncertain'),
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
    print('R446-R447 MUTATIONS: %d/%d compiled mutants caught by named tests; checkout untouched' % (len(CASES), len(CASES)))


if __name__ == '__main__': main()
