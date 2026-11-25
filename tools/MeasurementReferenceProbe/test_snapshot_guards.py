#!/usr/bin/env python3
"""Negative controls for historical CS1061 and current Measurement provenance markers.

These are source/checkout guards; they do not replace the compiled synthetic
MeasurementReferenceProbe or a Windows/device test. All fixtures are temporary.
"""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
import tools.static_checks as static_checks  # noqa: E402
import tools.verify_checkout as verify  # noqa: E402

REL = 'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'


class SnapshotGuards(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = (ROOT / REL).read_text(encoding='utf-8-sig')
        cls.markers = [m for m in verify.MARKERS if m[2] == REL and m[0] in ('R183b', 'MM-12')]
        assert len(cls.markers) == 4, 'expected one historical and three current markers'

    @staticmethod
    def mutants(source):
        edits = [
            ('primary channel snapshot',
             'int got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, header,',
             'int got = ScopeTapHub.Channels[ch].SnapshotLatest(buf);'),
            ('guarded reference snapshot',
             'int got = reference.SnapshotLatestForMeasurement(buf, header,',
             'int got = ScopeTapHub.Channels[ch].SnapshotLatest(buf);'),
            ('matching feed position', 'referenceEnd != _measurementTapEnd', 'false'),
            ('matching triggered window', '!ReferenceEquals(referenceWindow, _measurementTapWindow)', 'false'),
        ]
        for name, old, new in edits:
            if source.count(old) != 1:
                raise AssertionError('changed mutation anchor: ' + name)
            yield name, source.replace(old, new, 1)
        yield 'obsolete Tap API', source + '\n_tap.Snapshot(buf);\n'

    def test_static_guard_accepts_current_and_rejects_each_regression(self):
        self.assertEqual([], static_checks.r183b_measurement_snapshot_problems(self.source))
        for name, broken in self.mutants(self.source):
            with self.subTest(regression=name):
                self.assertTrue(static_checks.r183b_measurement_snapshot_problems(broken))

    def test_checkout_markers_accept_current_and_name_each_regression(self):
        with tempfile.TemporaryDirectory(prefix='measurement-checkout-') as temp:
            root = Path(temp)
            target = root / REL
            target.parent.mkdir(parents=True)
            project = root / 'OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj'
            project.write_text('<Project><Version>0.1.440</Version></Project>', encoding='utf-8')
            with mock.patch.object(verify, 'MARKERS', self.markers), mock.patch.object(verify, 'git', return_value=None):
                target.write_text(self.source, encoding='utf-8')
                self.assertEqual([], verify.check(str(root))['problems'])
                for name, broken in self.mutants(self.source):
                    with self.subTest(regression=name):
                        target.write_text(broken, encoding='utf-8')
                        problems = verify.check(str(root))['problems']
                        self.assertTrue(problems, name)
                        self.assertTrue(any('R183b' in p or 'MM-12' in p for p in problems))


if __name__ == '__main__':
    unittest.main(verbosity=2)
