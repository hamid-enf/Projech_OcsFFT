#!/usr/bin/env python3
"""Test an audited, scratch-only patched report twin; never firmware or a board."""
import argparse, math, os, re, signal, subprocess, sys, time
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools.DebugsV011Audit.verify import package_audit

REPLACEMENTS = (
    ('(uint8_t)~b0 != b1', '((unsigned)b0 ^ (unsigned)b1) != 0xFFu'),
    ('(uint8_t)~b2 != b3', '((unsigned)b2 ^ (unsigned)b3) != 0xFFu'),
)

def patch_source(src):
    for old, new in REPLACEMENTS:
        if src.count(old) != 1: raise ValueError('twin patch anchor missing/ambiguous: ' + old)
        src = src.replace(old, new, 1)
    return src

def improve_rng(src):
    # The upstream LCG's low bits feed every mode/config choice; with its
    # fixed seed the recorded 1000-stream baseline never selects modes 0/2.
    # This deterministic xorshift is a broader test input, not crypto or an
    # assertion about the unmodified package. No decoder source is changed.
    old = 'static unsigned rng_next(void) { g_seed = g_seed * 1664525u + 1013904223u; return g_seed; }'
    new = 'static unsigned rng_next(void) { g_seed ^= g_seed << 13; g_seed ^= g_seed >> 17; g_seed ^= g_seed << 5; return g_seed; }'
    if src.count(old) != 1: raise ValueError('RNG anchor missing/ambiguous')
    return src.replace(old, new, 1)


def instrument(src):
    anchors = [
        ('    for (unsigned it = 0; it < iters; it++) {',
         '    uint64_t measured_samples = 0, measured_edges = 0;\n'
         '    unsigned measured_modes[4] = { 0, 0, 0, 0 }, spi_modes[4] = { 0, 0, 0, 0 };\n'
         '    unsigned pin_masks[4] = { 0, 0, 0, 0 }, polarity_mask = 0; uint32_t width_mask = 0;\n'
         '    for (unsigned it = 0; it < iters; it++) {'),
        ('        uint8_t *rb = (uint8_t *)calloc(sz, 1); unsigned mode = RNG() % 4u; uint8_t last = 0;',
         '        measured_samples += n;\n        uint8_t *rb = (uint8_t *)calloc(sz, 1); unsigned mode = RNG() % 4u; uint8_t last = 0;\n'
         '        measured_modes[mode]++;'),
        ('        uint32_t ne; enf_edge_t *E = edges_of(rb, n, 0xFF, &ne);',
         '        uint32_t ne; enf_edge_t *E = edges_of(rb, n, 0xFF, &ne);\n        measured_edges += ne;'),
        ('        enf_spi_t sp; enf_spi_cfg_t sc = { L8, L8, L8, L8, (uint8_t)(RNG() % 2u), (uint8_t)(RNG() % 2u), (uint8_t)(1u + RNG() % 32u), (uint8_t)(RNG() % 2u) };',
         '        enf_spi_t sp; enf_spi_cfg_t sc = { L8, L8, L8, L8, (uint8_t)(RNG() % 2u), (uint8_t)(RNG() % 2u), (uint8_t)(1u + RNG() % 32u), (uint8_t)(RNG() % 2u) };\n'
         '        spi_modes[(sc.cpol << 1) | sc.cpha]++; polarity_mask |= 1u << sc.cs_active_high;\n'
         '        pin_masks[0] |= 1u << sc.clk_lane; pin_masks[1] |= 1u << sc.mosi_lane;\n'
         '        pin_masks[2] |= 1u << sc.miso_lane; pin_masks[3] |= 1u << sc.cs_lane; width_mask |= 1u << (sc.bits - 1u);'),
        ('    printf("[PASS] fuzz: %u random streams x 16 decoders, no sanitizer findings\\n", iters);',
         '    printf("FUZZ_SAMPLES: %llu\\n", (unsigned long long)measured_samples);\n'
         '    printf("FUZZ_EDGES: %llu\\n", (unsigned long long)measured_edges);\n'
         '    printf("FUZZ_MODES: %u %u %u %u\\n", measured_modes[0], measured_modes[1], measured_modes[2], measured_modes[3]);\n'
         '    printf("FUZZ_SPI_MODES: %u %u %u %u\\n", spi_modes[0], spi_modes[1], spi_modes[2], spi_modes[3]);\n'
         '    printf("FUZZ_SPI_COVERAGE: %x %x %x %x %x %x\\n", pin_masks[0], pin_masks[1], pin_masks[2], pin_masks[3], polarity_mask, (unsigned)width_mask);\n'
         '    printf("[PASS] fuzz: %u random streams x 16 decoders, no sanitizer findings\\n", iters);'),
    ]
    for old,new in anchors:
        if src.count(old) != 1: raise ValueError('fuzz counter anchor missing/ambiguous: ' + old)
        src = src.replace(old,new,1)
    return src

def check_algebra():
    # uint8_t operands are promoted to int; the cast truncates ~a to a byte.
    # All 65,536 pairs are checked. Two intentional wrong operators must differ.
    mismatches = bad_or = bad_equal = 0
    for a in range(256):
        for b in range(256):
            original = ((~a) & 255) != b
            fixed = (a ^ b) != 255
            mismatches += original != fixed
            bad_or += original != ((a | b) != 255)
            bad_equal += original != ((a ^ b) == 255)
    if mismatches or not bad_or or not bad_equal: raise AssertionError('complement rewrite or negative controls failed')
    return bad_or, bad_equal

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--work',type=Path,required=True,help='new output directory outside the checkout')
    p.add_argument('--streams',type=int,default=1000)
    p.add_argument('--min-samples',type=int,default=10000000)
    p.add_argument('--min-per-minute',type=float,default=10000000)
    p.add_argument('--timeout',type=int,default=240)
    a=p.parse_args(); work=a.work.resolve()
    if work.exists() or work == ROOT or ROOT in work.parents: p.error('work must be new and outside checkout')
    if (a.streams<=0 or a.streams>2147483647 or a.min_samples<=0 or a.timeout<=0
        or not math.isfinite(a.min_per_minute) or a.min_per_minute<=0):
        p.error('positive, finite limits and Int32-representable streams required')
    work.mkdir(parents=True); (work/'bin').mkdir(); (work/'tmp').mkdir()
    inputs=work/'input'
    for name,data in package_audit().items():
        if name.startswith(('OcsFFT_Debug_Package/twin/','OcsFFT_Debug_Package/golden/')):
            target=inputs/name;target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(data)
    twin=inputs/'OcsFFT_Debug_Package/twin'; src=twin/'enf_dec_proto.c'; fuzz=twin/'twin_test.c'
    original=src.read_text(); mutated=patch_source(original)
    n=check_algebra(); print('COMPLEMENT: 65,536/65,536 byte pairs equivalent; 2/2 wrong operators caught (%d/%d mismatches)'%n,flush=True)
    # Compile the original exact upstream files/flags before patching. An
    # unexpected diagnostic is never reclassified as the known two warnings.
    cfiles=['twin_test.c','enf_dec_edge.c','enf_dec_crc.c','enf_dec_spi.c','enf_dec_uart.c',
            'enf_dec_i2c.c','enf_dec_serial.c','enf_dec_proto.c','enf_dec_can.c','enf_wire.c']
    cmd=['gcc','-std=c99','-O2','-g','-Wall','-Wextra','-Werror','-fsanitize=address,undefined',
         '-fno-sanitize-recover=all','-o',str(work/'bin/original')]+cfiles
    build=subprocess.run(cmd,cwd=twin,text=True,capture_output=True,timeout=a.timeout)
    (work/'original-build.log').write_text(build.stdout+build.stderr)
    if build.returncode:
        lines=[x for x in build.stderr.splitlines() if 'error:' in x]
        if len(lines)!=2 or any('sign-compare' not in x or 'enf_dec_proto.c:' not in x for x in lines):
            raise RuntimeError('original build failed for more than the documented sign-compare; inspect original-build.log')
        print('ORIGINAL STRICT BUILD: failed on exactly 2 sign-compare errors (recorded, not called green)',flush=True)
    else: print('ORIGINAL STRICT BUILD: succeeded with this compiler (recorded)',flush=True)
    src.write_text(mutated); fuzz.write_text(instrument(improve_rng(fuzz.read_text())))
    print('FUZZ RNG: deterministic xorshift32; upstream low-bit mode starvation is NOT silently attributed to the original', flush=True)
    env=os.environ.copy();env['OUT']=str(work/'bin');env['TMPDIR']=str(work/'tmp')
    started=time.monotonic()
    # Own a process group: on timeout terminate the shell AND its compiler or
    # fuzzer children, then keep the partial log instead of leaving a stray run.
    run=subprocess.Popen(['sh','build.sh',str(a.streams)],cwd=twin,env=env,text=True,
                         stdout=subprocess.PIPE,stderr=subprocess.PIPE,start_new_session=True)
    try:
        stdout,stderr=run.communicate(timeout=a.timeout)
    except subprocess.TimeoutExpired as ex:
        try: os.killpg(run.pid,signal.SIGKILL)
        except ProcessLookupError: pass
        stdout,stderr=run.communicate()
        (work/'patched-build-run.log').write_text(stdout+stderr+'\nTIMEOUT: incomplete, not a pass\n')
        raise RuntimeError('patched twin timed out; inspect partial log') from ex
    elapsed=time.monotonic()-started; output=stdout+stderr;(work/'patched-build-run.log').write_text(output)
    if run.returncode: raise RuntimeError('patched strict build/test exited %d; see patched-build-run.log'%run.returncode)
    match=re.findall(r'^FUZZ_SAMPLES: (\d+)\s*$',output,re.M)
    if (len(match)!=1 or 'SUMMARY: 27 passed, 0 failed' not in output
        or 'WIRE SUMMARY: 26 passed, 0 failed' not in output):
        raise RuntimeError('missing exact sample counter, twin summary or all 26 wire vectors; see log')
    samples=int(match[0]); per_min=samples*60/elapsed
    edges=re.findall(r'^FUZZ_EDGES: (\d+)\s*$',output,re.M)
    modes=re.findall(r'^FUZZ_MODES: (\d+) (\d+) (\d+) (\d+)\s*$',output,re.M)
    spi_modes=re.findall(r'^FUZZ_SPI_MODES: (\d+) (\d+) (\d+) (\d+)\s*$',output,re.M)
    spi_cov=re.findall(r'^FUZZ_SPI_COVERAGE: ([0-9a-f]+) ([0-9a-f]+) ([0-9a-f]+) ([0-9a-f]+) ([0-9a-f]+) ([0-9a-f]+)\s*$',output,re.M)
    if len(edges)!=1 or len(modes)!=1 or len(spi_modes)!=1 or len(spi_cov)!=1:
        raise RuntimeError('missing edge or mode counters')
    if sum(map(int,modes[0])) != a.streams or sum(map(int,spi_modes[0])) != a.streams:
        raise RuntimeError('invalid mode counts')
    print('FUZZ COVERAGE: %s extracted edges; traffic modes %s; SPI modes %s; lane/polarity/width masks %s'
          %(edges[0], '/'.join(modes[0]), '/'.join(spi_modes[0]), '/'.join(spi_cov[0])))
    if (any(int(x)==0 for x in modes[0]+spi_modes[0])
        or tuple(int(x,16) for x in spi_cov[0]) != (255,255,255,255,3,0xffffffff)):
        raise RuntimeError('synthetic SPI fuzz configuration coverage incomplete')
    if samples<a.min_samples or per_min<a.min_per_minute:
        raise RuntimeError('rate/volume not met: samples=%d, wall=%.2fs, per-minute=%.0f'%(samples,elapsed,per_min))
    print('PATCHED STRICT + ASan/UBSan: 27/0; %d streams, %d generated sample words in %.2fs, %.0f/min (includes build/golden/wire)'%(a.streams,samples,elapsed,per_min))
    print('TWIN STRICT FUZZ PASS (scratch-patched report twin, not firmware/board/standards certification)')
    print('Log:',work/'patched-build-run.log')
    return 0
if __name__=='__main__':raise SystemExit(main())
