#!/usr/bin/env python3
"""V13 source-level regression guards; these are NOT executed C# or board tests."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
CORE = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MixedCapture.cs').read_text(encoding='utf-8-sig')
MATH = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs').read_text(encoding='utf-8-sig')
APP = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs').read_text(encoding='utf-8-sig')
PEEL = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs').read_text(encoding='utf-8-sig')


class V13Contracts(unittest.TestCase):
    def test_equal_length_native_grid_is_not_resampled(self):
        # MM-10's assertion in the report contradicts the actual predicate.
        self.assertIn('Native = sourceLength == targetLength && targetLength > 0', MATH)
        self.assertIn('return p.Native ? null : p.Note;', APP)
        self.assertIn('if (p.Native)\n            {\n                p.WorstShiftSamples = 0.0;\n                p.Note = null;', MATH)

    def test_no_fake_cross_domain_interval(self):
        self.assertIn('r.MeanDelaySec = r.MinDelaySec = r.MaxDelaySec = double.NaN;', CORE)
        self.assertIn('r.CaptureAlignment = TimeAlignment.Unknown("multi-burst seams', CORE)
        self.assertIn('if (rep.MatchedDelayCount > 0 && rep.DelayIsMeasured', APP)
        self.assertIn('Math.Abs(rep.MeanDelaySec) > rep.DelayFloorSeconds', APP)
        self.assertIn('var analogEdgeUsed = new bool[analogRisings.Count]', CORE)
        self.assertIn('r.UnpairedDigitalEdges = digEdgeTimes.Count;', CORE)

    def test_resampled_calculus_refused_and_grid_error_unit(self):
        self.assertIn('if (!job.IsPeelerStage && job.ANote != null', APP)
        for op in ('Derivative', 'DerivativePerSecond', 'IntegralAc', 'IntegralSeconds'):
            self.assertIn('job.Op == MsoMathOp.' + op, APP)
        self.assertIn('p.WorstShiftSamples = 1.0;', MATH)
        self.assertIn('less than 1 source sample of floor-mapping error', MATH)

    def test_solver_and_memory_failure_is_explicit(self):
        self.assertIn('throw new InvalidOperationException("singular or ill-conditioned Gram matrix")', PEEL)
        self.assertIn('return Unavailable("Numerical fit failed: " + ex.Message)', PEEL)
        self.assertIn('if (n > 262144 && (req.Mode == MsoPeelerMode.PeelFmLayer', PEEL)
        self.assertIn('bin spacing "', PEEL)


if __name__ == '__main__':
    unittest.main(verbosity=2)
