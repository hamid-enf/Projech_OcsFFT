#!/usr/bin/env python3
"""Safety/exit-code controls for the diagnostic runner; not a device test."""
import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import run_adc8_linux as runner

MARKER = 'Real EnfDevice + synthetic fake board/frames; no physical device or firmware run.'


class RunnerControls(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory(prefix='ocsfft-adc-runner-')
        self.addCleanup(self.tmp.cleanup)
        root = Path(self.tmp.name)
        self.dotnet, self.csc = root / 'dotnet', root / 'csc.dll'
        self.dotnet.write_text('stub'); self.csc.write_text('stub')
        self.refs, self.core, self.out = root / 'refs', root / 'core', root / 'out'
        self.refs.mkdir(); self.core.mkdir()
        for name in ('mscorlib', 'System', 'System.Core'):
            (self.refs / (name + '.dll')).write_bytes(b'stub')
        for name in ('Enf.OcsFFT.Core.dll', 'Enf.OcsFFT.Transport.dll'):
            (self.core / name).write_bytes(b'stub')
        self.argv = ['runner', '--dotnet', str(self.dotnet), '--csc', str(self.csc),
                     '--refs', str(self.refs), '--core-dir', str(self.core), '--out', str(self.out)]

    def invoke(self, mocked_run):
        with patch.object(sys, 'argv', self.argv), patch.object(runner.subprocess, 'run', mocked_run), \
                contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            try:
                return runner.main()
            except SystemExit as exc:
                return exc.code

    def result(self, runtime_rc, stdout):
        def run(cmd, **kwargs):
            outputs = [arg[5:] for arg in cmd if arg.startswith('-out:')]
            if outputs:
                Path(outputs[0]).write_bytes(b'newly-compiled-stub')
                return SimpleNamespace(returncode=0)
            return SimpleNamespace(returncode=runtime_rc, stdout=stdout, stderr='runtime stderr')
        return run

    def test_existing_output_is_refused_without_modification(self):
        self.out.mkdir()
        sentinel = self.out / 'Adc8BitDiagnostic.exe'
        sentinel.write_bytes(b'leave me alone')
        self.assertEqual(2, self.invoke(lambda *a, **k: self.fail('must not run')))
        self.assertEqual(b'leave me alone', sentinel.read_bytes())

    def test_missing_inputs_are_setup_errors(self):
        self.csc.unlink()
        self.assertEqual(2, self.invoke(lambda *a, **k: self.fail('must not run')))
        self.assertFalse(self.out.exists())

    def test_diagnostic_result_is_preserved_only_with_marker(self):
        self.assertEqual(1, self.invoke(self.result(1, MARKER + '\n')))

    def test_runtime_failure_cannot_masquerade_as_a_scale_mismatch(self):
        self.assertEqual(2, self.invoke(self.result(1, 'runtime could not start\n')))

    def test_compile_failure_or_oserror_are_setup_errors(self):
        self.assertEqual(2, self.invoke(lambda *a, **k: SimpleNamespace(returncode=1)))
        self.out = self.out.with_name('out2')
        self.argv[-1] = str(self.out)
        def fail(*args, **kwargs):
            raise OSError('cannot execute')
        self.assertEqual(2, self.invoke(fail))


if __name__ == '__main__':
    unittest.main(verbosity=2)
