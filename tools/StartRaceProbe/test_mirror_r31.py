#!/usr/bin/env python3
"""Run the R31 mirror in an isolated temporary tree with two mutations."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]


class MirrorR31(unittest.TestCase):
    def run_mutant(self, old, new, named):
        with tempfile.TemporaryDirectory(prefix='ocsfft-r31-') as tmp:
            tree = Path(tmp)
            files = ['tools/mirrors/mirror_r31.py',
                     'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs',
                     'OcsFFT_Solution/src/OcsFFT.Transport/SerialPortTransport.cs',
                     'OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs']
            for rel in files:
                target = tree / rel
                target.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(ROOT / rel, target)
            path = tree / files[1]
            text = path.read_text(encoding='utf-8-sig')
            self.assertIn(old, text)
            path.write_text(text.replace(old, new, 1), encoding='utf-8')
            result = subprocess.run([sys.executable, str(tree / files[0])],
                                    capture_output=True, text=True)
            self.assertNotEqual(0, result.returncode, result.stdout + result.stderr)
            self.assertIn('[FAIL] ' + named, result.stdout)

    def test_lost_timeout_state_is_caught(self):
        self.run_mutant('if (_state == DeviceState.Streaming || _state == DeviceState.Armed)\n                            _state = DeviceState.Idle;\n                    }\n                    throw;',
                        'if (_state == DeviceState.Streaming || _state == DeviceState.Armed)\n                            _state = DeviceState.Armed;\n                    }\n                    throw;', 'M7a')

    def test_lost_close_latch_reset_is_caught(self):
        self.run_mutant('_state = DeviceState.Disconnected;\n                    _errorFired = false;',
                        '_state = DeviceState.Disconnected;\n                    _errorFired = true;', 'M7b')


if __name__ == '__main__':
    unittest.main(verbosity=2)
