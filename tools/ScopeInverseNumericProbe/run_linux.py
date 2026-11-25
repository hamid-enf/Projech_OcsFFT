#!/usr/bin/env python3
"""Compare actual Scope inverse against Decimal and legacy IEEE arithmetic.

Synthetic inputs only. The oracle is not a calibration or a hardware test.
"""
import argparse
import decimal
import json
import math
import random
import shutil
import struct
import subprocess
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def bits(x):
    return struct.pack('>d', x)


def close(actual, expected):
    if math.isinf(expected):
        return actual == expected
    if not math.isfinite(actual):
        return False
    # The production path contains rounded double operations; allow 4 ulps
    # including subnormals, while still checking the correctly rounded oracle.
    return abs(actual - expected) <= 4 * max(math.ulp(actual), math.ulp(expected))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'runtime-dir', 'core-dir', 'out'):
        parser.add_argument('--' + flag, type=Path, required=True)
    args = parser.parse_args()
    out, rt = args.out.resolve(), args.runtime_dir.resolve()
    core = args.core_dir.resolve() / 'Enf.OcsFFT.Core.dll'
    if out == ROOT or ROOT in out.parents or out.exists():
        parser.error('out must be new and outside the source tree')
    if not core.is_file() or not (rt / 'System.Private.CoreLib.dll').is_file():
        parser.error('compile Core and provide the runtime')
    out.mkdir(parents=True)
    dll = out / 'ScopeInverseNumeric.dll'
    refs = ['-r:' + str(x) for x in sorted(rt.glob('*.dll'))]
    subprocess.run([str(args.dotnet), str(args.csc), '-nologo', '-noconfig', '-nostdlib+', '-langversion:7.3',
                    '-target:exe', '-warnaserror+', '-out:' + str(dll), '-r:' + str(core)]
                   + refs + [str(HERE / 'Program.cs')], cwd=ROOT, check=True)
    shutil.copyfile(core, out / core.name)
    (out / 'ScopeInverseNumeric.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': rt.name}}}) + '\n')

    rng = random.Random(466)
    probes = (1.0, 10.0, 100.0, 1000.0)

    def magnitude():
        return (0.5 + 0.5 * rng.random()) * (10.0 ** rng.randint(-320, 308))

    cases = []
    # Modest ranges make bit-for-bit regression checks sensitive to changed
    # ordinary rounding. The rest spans tiny and huge finite double values.
    for _ in range(3500):
        cases.append((rng.choice(probes), 10.0 ** rng.uniform(-6, 6), rng.uniform(-1000, 1000),
                      rng.randrange(2), rng.uniform(-1000, 1000), rng.uniform(0, 1000)))
    for _ in range(5000):
        cases.append((rng.choice(probes), max(magnitude(), 5e-324), rng.choice((-1, 1)) * magnitude(),
                      rng.randrange(2), rng.choice((-1, 1)) * magnitude(), magnitude()))
    for _ in range(1500):
        scale = rng.choice((1e306, 1e307, 1e308))
        offset = rng.choice((-1.0, 1.0)) * rng.choice((1e307, 1e308, 1.7e308))
        voltage = -offset * rng.choice((0.75, 1.0))
        cases.append((rng.choice((100.0, 1000.0)), scale, offset, rng.randrange(2), voltage,
                      rng.choice((1e-300, 1.0, 1e307, 1e308))))
    data = ''.join(','.join((repr(p), repr(s), repr(o), str(i), repr(v), repr(b))) + '\n'
                   for p, s, o, i, v, b in cases)
    run = subprocess.run([str(args.dotnet), str(dll)], input=data, text=True, cwd=out,
                         capture_output=True, timeout=180, check=True)
    lines = run.stdout.splitlines()
    if len(lines) != len(cases):
        raise RuntimeError('missing results: %s/%s' % (len(lines), len(cases)))
    decimal.getcontext().prec = 1200
    D = decimal.Decimal.from_float
    failures = []
    products = differences = legacy = 0
    for index, (case, line) in enumerate(zip(cases, lines)):
        probe, scale, offset, invert, voltage, band = case
        raw, trigger, magnitude_result = map(float, line.split(','))
        before = -voltage if invert else voltage
        k = probe * scale
        diff = before - offset
        product_overflow = math.isinf(k)
        difference_overflow = math.isinf(diff)
        products += product_overflow
        differences += difference_overflow
        denominator = D(probe) * D(scale)
        exact_raw = float(((-D(voltage) if invert else D(voltage)) - D(offset)) / denominator)
        exact_band = float(D(band) / denominator)
        if not close(raw, exact_raw) or not close(magnitude_result, exact_band):
            failures.append((index, case, raw, exact_raw, magnitude_result, exact_band, 'decimal'))
        if bits(trigger) != bits(-raw if invert else raw):
            failures.append((index, case, trigger, raw, 'trigger sign'))
        if math.isfinite(k) and math.isfinite(diff):
            legacy += 1
            if bits(raw) != bits(diff / k) or bits(magnitude_result) != bits(band / k):
                failures.append((index, case, raw, diff / k, 'legacy rounding'))
    for failure in failures[:10]:
        print('[FAIL]', failure)
    print('%s %d finite cases; Decimal raw/band within 4 ULP; normal bit-parity %d; '
          'overflowed products %d, overflowed differences %d; failures %d (synthetic only)'
          % ('[PASS]' if not failures else '[FAIL]', len(cases), legacy, products, differences, len(failures)))
    return 1 if failures else 0


if __name__ == '__main__':
    raise SystemExit(main())
