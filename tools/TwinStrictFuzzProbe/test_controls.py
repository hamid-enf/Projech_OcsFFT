#!/usr/bin/env python3
"""Mutation/anchor controls for scratch report-twin instrumentation."""
import subprocess,sys,tempfile,unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT))
from tools.DebugsV011Audit.verify import package_audit
from tools.TwinStrictFuzzProbe.run_linux import REPLACEMENTS,check_algebra,improve_rng,instrument,patch_source
FILES=package_audit()
def get(name):return next(v.decode() for k,v in FILES.items() if k.endswith('/twin/'+name))
class Controls(unittest.TestCase):
    def test_all_bytes_and_each_wrong_operator(self):
        errors=check_algebra();self.assertEqual(2,len(errors));self.assertTrue(all(n>0 for n in errors))
    def test_patches_exactly_two_expressions(self):
        source=get('enf_dec_proto.c');fixed=patch_source(source)
        for old,new in REPLACEMENTS:
            self.assertEqual(1,source.count(old));self.assertEqual(0,fixed.count(old));self.assertEqual(1,fixed.count(new))
        for old,new in reversed(REPLACEMENTS):fixed=fixed.replace(new,old,1)
        self.assertEqual(source,fixed)
    def test_missing_and_duplicate_patches_fail_closed(self):
        source=get('enf_dec_proto.c')
        for old,_ in REPLACEMENTS:
            for changed in (source.replace(old,'MISSING',1),source+'\n// '+old):
                with self.assertRaises(ValueError):patch_source(changed)
    def test_improved_rng_is_deterministic_and_anchor_guarded(self):
        source=get('twin_test.c');out=improve_rng(source)
        self.assertIn('g_seed ^= g_seed << 13',out)
        self.assertNotIn('g_seed = g_seed * 1664525u + 1013904223u',out)
        old='static unsigned rng_next(void) { g_seed = g_seed * 1664525u + 1013904223u; return g_seed; }'
        for broken in (source.replace(old,'MISSING',1),source+'\n'+old):
            with self.assertRaises(ValueError):improve_rng(broken)
    def test_sample_edge_mode_instrumentation_is_exact(self):
        source=get('twin_test.c');changed=instrument(source)
        for marker in ('FUZZ_SAMPLES:', 'FUZZ_EDGES:', 'FUZZ_MODES:', 'FUZZ_SPI_MODES:', 'FUZZ_SPI_COVERAGE:', 'measured_samples += n;', 'measured_edges += ne;', 'measured_modes[mode]++;'):
            self.assertEqual(1,changed.count(marker))
    def test_nonfinite_rate_and_invalid_stream_counts_fail_before_output(self):
        runner=ROOT/'tools/TwinStrictFuzzProbe/run_linux.py'
        with tempfile.TemporaryDirectory(prefix='twin-cli-') as directory:
            for args in (['--min-per-minute','nan'],['--min-per-minute','inf'],['--streams','0'],['--streams','2147483648']):
                output=Path(directory)/'must-not-exist'
                run=subprocess.run([sys.executable,str(runner),'--work',str(output)]+args,capture_output=True,text=True)
                self.assertEqual(2,run.returncode,run.stderr);self.assertFalse(output.exists())
    def test_missing_or_duplicated_instrumentation_anchor_fails_closed(self):
        source=get('twin_test.c')
        anchors=['for (unsigned it = 0; it < iters; it++) {',
                 'uint8_t *rb = (uint8_t *)calloc(sz, 1); unsigned mode = RNG() % 4u; uint8_t last = 0;',
                 'uint32_t ne; enf_edge_t *E = edges_of(rb, n, 0xFF, &ne);']
        for anchor in anchors:
            full=next(line for line in source.splitlines() if anchor in line)
            for changed in (source.replace(anchor,'MISSING',1),source+'\n'+full):
                with self.assertRaises(ValueError):instrument(changed)
if __name__=='__main__':
    result=unittest.TextTestRunner(verbosity=2).run(unittest.defaultTestLoader.loadTestsFromModule(sys.modules[__name__]))
    if result.wasSuccessful() and result.testsRun==7:
        print('TWIN STRICT CONTROLS: 7/7, including 2/2 negative operator mutations (synthetic)');sys.exit(0)
    print('TWIN STRICT CONTROLS: failed');sys.exit(1)
