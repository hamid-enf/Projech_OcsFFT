#!/usr/bin/env python3
"""Compare the actual .NET FFT/STFT against an independent NumPy rFFT.
Requires a fresh net472 Core build, .NET Core 3.1 and NumPy 1.x.
Uses reproducible synthetic values, not board data or a Windows test.
"""
import argparse
import json
import struct
import subprocess
from pathlib import Path
import numpy as np

ROOT = Path(__file__).resolve().parents[2]

def main():
    p = argparse.ArgumentParser(description=__doc__)
    for f in ('dotnet', 'csc', 'runtime-dir', 'core', 'out'):
        p.add_argument('--' + f, type=Path, required=True)
    a = p.parse_args(); out = a.out.resolve(); rt = a.runtime_dir.resolve()
    if out == ROOT or ROOT in out.parents or out.exists(): p.error('out must be a new directory outside checkout')
    if not rt.name.startswith('3.1.') or not (rt / 'System.Private.CoreLib.dll').is_file(): p.error('requires .NET Core 3.1 runtime')
    out.mkdir(parents=True); exe = out / 'FftIndependentProbe.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(a.dotnet), str(a.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
        '-target:exe', '-warnaserror+', '-out:' + str(exe), '-r:' + str(a.core.resolve())]
        + refs + [str(Path(__file__).with_name('Program.cs'))], check=True, cwd=ROOT)
    (out / 'FftIndependentProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}))
    # Core may live elsewhere; copy exactly the assembly used at compile time.
    (out / 'Enf.OcsFFT.Core.dll').write_bytes(a.core.read_bytes())
    t = np.arange(1024); rng = np.random.RandomState(434)
    samples = .35 + .9*np.sin(2*np.pi*71*t/1024 + .37) + .15*np.cos(2*np.pi*133*t/1024) + .02*rng.standard_normal(t.size)
    samples[218] += .33
    (out / 'input.bin').write_bytes(samples.astype('<f8').tobytes())
    subprocess.run([str(a.dotnet), str(exe), str(out / 'input.bin'), str(out / 'output.bin')], check=True, cwd=ROOT)
    raw = (out / 'output.bin').read_bytes(); pos = 0
    def ints(count):
        nonlocal pos
        result = struct.unpack_from('<' + 'i'*count, raw, pos); pos += 4*count; return result
    def long():
        nonlocal pos
        result = struct.unpack_from('<q', raw, pos)[0]; pos += 8; return result
    def doubles(count):
        nonlocal pos
        result = np.frombuffer(raw, dtype='<f8', count=count, offset=pos); pos += 8*count; return result
    magic, cases = ints(2)
    assert magic == 0x43464654 and cases == 72
    max_fft = max_db = max_phase = 0.; total_frames = total_cells = 0
    names = {0: 'Rect', 1: 'Hann', 2: 'Hamming', 3: 'BlackmanHarris'}
    for _ in range(cases):
        n, kind, hop, remove, frames, bins, same = ints(7)
        assert n in (64, 128, 256) and hop in (n//4, n//2, n) and kind in names and remove in (0, 1)
        assert frames == 1 + (len(samples)-n)//hop and bins == n//2+1 and same == 1, (n, kind, hop, remove, 'stream/batch')
        i = np.arange(n); ang = 2*np.pi*i/n
        if kind == 0: window = np.ones(n)
        elif kind == 1: window = .5-.5*np.cos(ang)
        elif kind == 2: window = .54-.46*np.cos(ang)
        else: window = .35875-.48829*np.cos(ang)+.14128*np.cos(2*ang)-.01168*np.cos(3*ang)
        gain = window.mean(); spec_re, spec_im = doubles(n), doubles(n)
        frequencies, amplitudes, spectrum_db = doubles(bins), doubles(bins), doubles(bins)
        expected_fft = np.fft.fft(samples[:n]*window)
        fft_error = max(np.max(np.abs(spec_re-expected_fft.real)), np.max(np.abs(spec_im-expected_fft.imag)))
        max_fft = max(max_fft, float(fft_error)); assert fft_error < 1e-10, (n, names[kind], fft_error)
        expected_amp = np.abs(expected_fft[:bins])*(2/n/gain); expected_amp[[0, -1]] *= .5
        expected_db = np.maximum(-240, 20*np.log10(expected_amp))
        assert np.allclose(frequencies, np.arange(bins)*48000/n, atol=1e-12, rtol=0)
        assert np.allclose(amplitudes, expected_amp, atol=2e-12, rtol=1e-11)
        assert np.allclose(spectrum_db, expected_db, atol=1e-8, rtol=0)
        for f in range(frames):
            time = doubles(1)[0]; db, phase = doubles(bins), doubles(bins)
            assert abs(time-(f*hop+(n-hop)/2)/48000) < 1e-15
            block = samples[f*hop:f*hop+n].copy()
            if remove: block -= block.mean()
            transformed = np.fft.rfft(block*window)
            amp = np.abs(transformed)*(2/n/gain); amp[[0, -1]] *= .5
            ref_db = np.maximum(-240, 20*np.log10(np.maximum(amp, 1e-300)))
            # Near exact cancellation (e.g. rectangular DC after mean removal)
            # phase and log magnitude are numerically ill-conditioned. Check
            # a tight absolute amplitude bound instead, never demand a phase.
            meaningful = amp > 1e-10
            if np.any(~meaningful): assert np.all(db[~meaningful] < -190)
            db_error = np.max(np.abs(db[meaningful]-ref_db[meaningful])); max_db = max(max_db, float(db_error))
            # atan2(+/-0, negative) is modulo 2pi; circular distance is authoritative.
            phase_error = np.max(np.abs(np.angle(np.exp(1j*(phase[meaningful]-np.angle(transformed[meaningful]))))))
            max_phase = max(max_phase, float(phase_error))
            assert db_error < 1e-8, (n, names[kind], hop, remove, f, db_error)
            assert phase_error < 1e-8, (n, names[kind], hop, remove, f, phase_error)
            total_frames += 1; total_cells += bins
    frame_count, = ints(1); hole_count = long(); flags = ints(frame_count)
    expected_flags = tuple(int(f*32 <= 200 < f*32+128) for f in range(frame_count))
    assert flags == expected_flags and hole_count == sum(expected_flags), (flags, expected_flags, hole_count)
    assert pos == len(raw), (pos, len(raw))
    print('INDEPENDENT FFT/STFT: %d cases, %d frames, %d cells PASS' % (cases, total_frames, total_cells))
    print('max FFT absolute error %.3g; max STFT dB error %.3g; max phase circular error %.3g rad' % (max_fft, max_db, max_phase))
    print('stream/batch bit-identical; non-finite hole rows %d/%d; synthetic NumPy oracle, no Windows or board' % (hole_count, frame_count))

if __name__ == '__main__': main()
