#!/usr/bin/env python3
"""Independent synthetic checks for the three-point trace analysis tool."""
import importlib.util
import math
from pathlib import Path
import tempfile
import unittest

path = Path(__file__).resolve().parents[1] / 'scope_pipeline_lab' / 'analyze_trace_phase.py'
spec = importlib.util.spec_from_file_location('scope_phase', path)
phase = importlib.util.module_from_spec(spec)
spec.loader.exec_module(phase)


class PhaseTests(unittest.TestCase):
    def test_exact_three_point_fit_and_mismatched_indices(self):
        indices = [1001, 1011, 1021]
        a = {i: 70 * math.sin(2 * math.pi * i / 30) + 5 for i in indices}
        b = {i: 80 * math.sin(2 * math.pi * i / 30 - math.radians(12)) + 8 for i in indices}
        self.assertAlmostEqual(phase.phase_difference(a, b, 100000, 3000000), -12.0, places=8)
        self.assertIsNone(phase.phase_difference(a, {i + 1: v for i, v in b.items()}, 100000, 3000000))
        self.assertIsNone(phase.fit({0: 0, 30: 0, 60: 0}, 100000, 3000000, 1, .8))
        a48 = {i: 70 * math.sin(2 * math.pi * i / 30) + 5 for i in range(400, 448)}
        b48 = {i: 80 * math.sin(2 * math.pi * i / 30 - math.radians(23)) + 8 for i in range(400, 448)}
        self.assertAlmostEqual(phase.phase_difference(a48, b48, 100000, 3000000), -23.0, places=8)
        self.assertIsNone(phase.phase_difference(a48, {i: b48[i] for i in list(b48)[:-1]}, 100000, 3000000))

    def test_group_thread_and_estimated_filter(self):
        line = ('SCOPE_TRACE_EVENTS v=1 id=12 '
                'event=1,10,ProbeContext,3,0,100,21 '
                'probe=2,10,3,FrameEstimated,0,100,0 '
                'probe=3,10,3,IngressCode,0,100,1 '
                'event=4,10,ProbeContext,4,1,0,3 '
                'probe=5,10,4,IngressCode,0,100,99 '
                'probe=6,10,3,IngressCode,1,100,2 '
                'event=7,20,ProbeContext,3,0,200,21 '
                'probe=8,20,3,FrameEstimated,0,200,1 '
                'probe=9,20,3,IngressCode,0,200,4\n')
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / 'log.txt'
            p.write_text(line, encoding='utf-8')
            frames = list(phase.frames(p, 'IngressCode'))
        self.assertEqual(len(frames), 1)
        self.assertEqual(frames[0]['codes'][0], {100: 1.0})
        self.assertEqual(frames[0]['codes'][1], {100: 2.0})


if __name__ == '__main__':
    unittest.main()
