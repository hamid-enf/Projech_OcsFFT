#!/usr/bin/env python3
"""Build/test standalone C encoder against Python and C# decoder oracles.

No product protocol is enabled or modified. --out must be a NEW scratch
folder outside the checkout. This is a synthetic cross-language test, not an
STM32/Windows build, a performance benchmark, or a physical capture.
"""
import argparse
import ctypes
import hashlib
import json
import random
import struct
import subprocess
import sys
from pathlib import Path
from source_manifest import ROOT, HERE as SRC, source_hashes

FW = ROOT/'firmware/enf'
PRODUCT_DECODER = ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfPackedAdc.cs'
WIDTHS = (8, 10, 12, 14, 16)


def checked(cmd):
    result = subprocess.run([str(x) for x in cmd], cwd=ROOT, text=True,
                            stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.stdout:
        print(result.stdout, end='', flush=True)
    if result.returncode:
        raise RuntimeError('command failed ({})'.format(result.returncode))


def normalize(code, bits):
    return (code << (16 - bits)) - 32768


def oracle_encode(bits, samples):
    # Python integer serialization is independent of C's streaming accumulator.
    value = 0
    for i, sample in enumerate(samples):
        value |= ((sample + 32768) >> (16 - bits)) << (bits * i)
    return value.to_bytes((bits * len(samples) + 7) // 8, 'little')


def oracle_decode(bits, count, payload):
    if bits not in WIDTHS or count < 0 or len(payload) != (count * bits + 7) // 8:
        raise ValueError('count/length')
    used = count * bits % 8
    if used and payload[-1] >> used:
        raise ValueError('padding')
    packed = int.from_bytes(payload, 'little')
    mask = (1 << bits) - 1
    return [normalize((packed >> (i * bits)) & mask, bits) for i in range(count)]


def require(condition, message):
    if not condition:
        raise AssertionError(message)


class ModelLedger:
    """Illustrative isolated model; not the real ENF session/sequence parser."""
    def begin(self, sid, bits):
        self.sid, self.bits, self.last, self.next_index = sid, bits, None, 0
        self.accepted, self.gaps = [], []

    def feed(self, packet):
        sid, seq, first, count, channels = packet
        if sid != self.sid:
            return False
        if self.last is not None:
            diff = (seq - self.last) & 0xffffffff
            if diff == 0 or diff > 0x80000000:
                return False
        if first < self.next_index:
            return False
        # Stage every channel before mutating any ledger state.
        try:
            decoded = [oracle_decode(self.bits, count, c) for c in channels]
        except ValueError:
            return False
        if first > self.next_index:
            self.gaps.append((self.next_index, first))
        self.accepted.append((first, count, decoded))
        self.next_index, self.last = first + count, seq
        return True


def packet_model(encode, vectors):
    """Synthetic session/index/sequence model, not firmware/EnfStreamParser.

    Model packets supply explicit first index/count and two channel chunks;
    no product byte layout or format code is assigned. Rejected packets stage
    nothing, dropped sample ranges remain gaps, and a sequence hole alone
    does not fabricate missing samples when the next index is contiguous.
    """
    total = 0
    for bits in WIDTHS:
        packets, cursor = [], 0
        for seq, n in enumerate((1, 3, 2, 5, 4, 7)):
            channels = []
            for ch in range(2):
                vals = [normalize((cursor * 17 + i * 13 + ch * 71) % (1 << bits), bits)
                        for i in range(n)]
                payload = encode(bits, vals)
                vectors.append((bits, vals, payload))  # C# decodes packet tails too
                channels.append(payload)
            packets.append((1, seq, cursor, n, channels))
            cursor += n

        ledger = ModelLedger(); ledger.begin(1, bits)
        require(ledger.feed(packets[0]) and ledger.feed(packets[1]), 'initial packets')
        require(not ledger.feed(packets[1]), 'duplicate accepted')
        require(not ledger.feed(packets[0]), 'late packet accepted')
        snapshot = (ledger.last, ledger.next_index, len(ledger.accepted), len(ledger.gaps))
        corrupt = packets[3][:-1] + ([packets[3][4][0], packets[3][4][1][:-1]],)
        require(not ledger.feed(corrupt), 'malformed channel accepted')
        require(snapshot == (ledger.last, ledger.next_index, len(ledger.accepted), len(ledger.gaps)),
                'partial channel commit')
        require(ledger.feed(packets[3]) and ledger.feed(packets[4]), 'packets after loss')
        # Pretend two sequence numbers belonged to unrelated event packets.
        event_hole = (1, 7, packets[5][2], packets[5][3], packets[5][4])
        require(ledger.feed(event_hole), 'event sequence gap')
        require(ledger.gaps == [(4, 6)], 'sample gap or phantom event gap')
        require([x[0] for x in ledger.accepted] == [0, 1, 6, 11, 15], 'wrong index')
        require(ledger.next_index == 22, 'wrong final count')

        new_bits = WIDTHS[(WIDTHS.index(bits) + 1) % len(WIDTHS)]
        new_values = [normalize(v, new_bits) for v in (0, 1, (1 << new_bits) - 1)]
        new_payload = encode(new_bits, new_values)
        vectors.append((new_bits, new_values, new_payload))
        ledger.begin(2, new_bits)
        require(not ledger.feed(packets[5]), 'stale prior SID accepted')
        require(ledger.feed((2, 0, 0, 3, [new_payload, new_payload])), 'restart rejected')
        require(ledger.next_index == 3 and not ledger.gaps and
                ledger.accepted[0][2] == [new_values, new_values], 'restart leaked state')

        # Sequence wrap and a missing event do not invent a data gap.
        ledger.begin(3, new_bits)
        one = encode(new_bits, new_values[:1])
        require(ledger.feed((3, 0xfffffffe, 0, 1, [one, one])) and
                ledger.feed((3, 0, 1, 1, [one, one])) and not ledger.gaps,
                'sequence wrap/event gap')
        total += 1
    return total

def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for flag in ('dotnet', 'csc', 'refs', 'out'):
        ap.add_argument('--' + flag, type=Path, required=True)
    ap.add_argument('--cc', default='gcc')
    a = ap.parse_args()
    out = a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('--out must be a new directory outside the checkout')
    out.mkdir(parents=True)
    snapshot = source_hashes()
    base = ['-std=c99', '-Wall', '-Wextra', '-Werror', '-I' + str(SRC), '-I' + str(FW)]
    product_defines = ['-Dadc_pack_size=ENF_RawAdcPackSize', '-Dadc_pack_encode=ENF_RawAdcPack']
    checked([a.cc] + base + ['-O2', '-fPIC', '-shared', SRC/'adc_pack.c', '-o', out/'libadcpack.so'])
    checked([a.cc] + base + ['-O2', '-fPIC', '-shared', FW/'enf_pack.c', '-o', out/'libproductadc.so'])
    for name, code, defines in [('reference', SRC/'adc_pack.c', []),
                                ('firmware-helper', FW/'enf_pack.c', product_defines)]:
        for label, flags in [('normal', ['-O2']),
                             ('asan-ubsan', ['-O1', '-g', '-fno-omit-frame-pointer', '-fsanitize=address,undefined'])]:
            exe = out/(name + '-c-contract-' + label)
            print('C ' + name + ' ' + label + ':', flush=True)
            checked([a.cc] + base + flags + defines + [code, SRC/'test_c.c', '-o', exe])
            checked([exe])

    def configure_library(path, symbol):
        library = ctypes.CDLL(str(path))
        func = getattr(library, symbol)
        func.argtypes = [ctypes.c_uint, ctypes.POINTER(ctypes.c_int16), ctypes.c_size_t,
                         ctypes.POINTER(ctypes.c_uint8), ctypes.c_size_t,
                         ctypes.POINTER(ctypes.c_size_t)]
        func.restype = ctypes.c_int
        return library, func
    lib, reference_encode = configure_library(out/'libadcpack.so', 'adc_pack_encode')
    product_lib, product_encode = configure_library(out/'libproductadc.so', 'ENF_RawAdcPack')
    def encode_with(func, bits, samples):
        n = len(samples)
        size = (n * bits + 7) // 8
        src = (ctypes.c_int16 * max(1, n))(*samples)
        dst = (ctypes.c_uint8 * max(1, size))()
        written = ctypes.c_size_t(999999)
        if func(bits, src, n, dst, size, ctypes.byref(written)) != 0 or written.value != size:
            raise AssertionError('C encoder rejected valid vector')
        return bytes(dst[:size])
    def encode(bits, samples):
        return encode_with(reference_encode, bits, samples)

    vectors = []
    goldens = {
        8: '00 7f 80 ff', 10: '00 fc 07 e0 ff',
        12: '00 f0 7f 00 f8 ff', 14: '00 c0 ff 07 00 fe ff',
        16: '00 00 ff 7f 00 80 ff ff',
    }
    rng = random.Random(0x0C5FF7)
    for bits in WIDTHS:
        shift = 16 - bits
        values = [-32768, -(1 << shift), 0, 32768 - (1 << shift)]
        payload = encode(bits, values)
        require(payload == bytes.fromhex(goldens[bits]) == oracle_encode(bits, values), 'fixed golden mismatch')
        vectors.append((bits, values, payload))
        # Sweep every representable native code, in packets of 512 samples.
        for start in range(0, 1 << bits, 512):
            vals = [normalize(c, bits) for c in range(start, min(start + 512, 1 << bits))]
            vectors.append((bits, vals, encode(bits, vals)))
        for n in list(range(21)) + [rng.randrange(0, 400) for _ in range(250)]:
            vals = [normalize(rng.randrange(1 << bits), bits) for _ in range(n)]
            vectors.append((bits, vals, encode(bits, vals)))
    model_cases = packet_model(encode, vectors)
    for bits, vals, payload in vectors:
        if (payload != oracle_encode(bits, vals) or
                oracle_decode(bits, len(vals), payload) != vals or
                encode_with(product_encode, bits, vals) != payload):
            raise AssertionError('independent Python/firmware-helper oracle mismatch')
    fixture = out/'vectors.bin'
    with fixture.open('wb') as f:
        f.write(b'APV1' + struct.pack('<I', len(vectors)))
        for bits, vals, payload in vectors:
            f.write(struct.pack('<BHH', bits, len(vals), len(payload)))
            f.write(payload)
            if vals:
                f.write(struct.pack('<' + 'h' * len(vals), *vals))
    print('Python oracle: {} C vectors; complete 8/10/12/14/16-bit code sweeps'.format(len(vectors)), flush=True)
    print('Packet loss/duplicate/tail/restart MODEL: {}/{} widths (not product protocol)'.format(model_cases, len(WIDTHS)), flush=True)
    exe = out/'PackedDecoderProbe.exe'
    refs = ['mscorlib', 'System', 'System.Core']
    checked([a.dotnet, a.csc, '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe', '-out:' + str(exe)]
            + ['-r:' + str(a.refs/(r+'.dll')) for r in refs]
            + [SRC/'PackedDecoder.cs', SRC/'Program.cs'])
    (out/'PackedDecoderProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    checked([a.dotnet, exe, fixture])
    # Compile the non-WPF product targets afresh, then exercise the internal
    # codec from the actual Transport DLL (reflection keeps it non-public).
    product_out = out/'product-build'
    checked([sys.executable, ROOT/'tools/net472_compile_probe.py', '--dotnet', a.dotnet,
             '--csc', a.csc, '--refs', a.refs, '--out', product_out])
    product_exe = product_out/'ProductPackedDecoderProbe.exe'
    checked([a.dotnet, a.csc, '-nologo', '-nostdlib+', '-langversion:7.3', '-target:exe',
             '-out:' + str(product_exe)] + ['-r:' + str(a.refs/(r+'.dll')) for r in refs]
            + ['-r:' + str(product_out/('Enf.OcsFFT.' + r + '.dll')) for r in ('Core', 'Transport')]
            + [SRC/'ProductAssemblyAdapter.cs', SRC/'Program.cs'])
    (product_out/'ProductPackedDecoderProbe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions': {
        'tfm': 'netcoreapp3.1', 'framework': {'name': 'Microsoft.NETCore.App', 'version': '3.1.2'}}}))
    print('Compiled Transport assembly decoder:', flush=True)
    checked([a.dotnet, product_exe, fixture])
    after = source_hashes()
    require(snapshot == after, 'sources changed during the control run')
    (out/'vectors.sha256').write_text(hashlib.sha256(fixture.read_bytes()).hexdigest() + '\n')
    (out/'source-sha256.json').write_text(json.dumps(snapshot, indent=2, sort_keys=True) + '\n')
    print('Same-source pre/post hashes and vector hash recorded', flush=True)
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, RuntimeError, AssertionError) as exc:
        print('[FAIL] ' + str(exc), file=sys.stderr)
        sys.exit(1)
