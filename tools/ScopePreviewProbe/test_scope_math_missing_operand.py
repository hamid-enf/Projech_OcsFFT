"""Source guard for named rolling Math operands; runtime probe executes methods."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] /
          'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


class MissingMathOperand(unittest.TestCase):
    def test_named_mask_cached_separately_from_constant_fallback(self):
        uses = SOURCE.split('private bool[] MathUsesChannels()', 1)[1].split('private void MathTickAdd(', 1)[0]
        self.assertLess(uses.index('_mathUsesExplicitChannel = any;'),
                        uses.index('if (!any)'))
        self.assertIn('_mathUsesChannel = mask;', uses)

    def test_waits_for_named_missing_or_stale_channel_before_evaluate(self):
        aligned = SOURCE.split('private double[] EvaluateMathAligned(', 1)[1].split('private void OnAcquisitionConfigChanged(', 1)[0]
        self.assertLess(aligned.index('bool[] uses = MathUsesChannels();'),
                        aligned.index('MathEngine.EvaluateCommonPrefix('))
        self.assertIn('if (!uses[ch])', aligned)
        self.assertIn('pendLen[ch] = 0;\n                    }\n                    else if (pendLen[ch] <= 0) return NoMathSamples;', aligned)
        self.assertIn('if (_mathUsesExplicitChannel && uses[ch])', aligned)
        self.assertIn('pendLen[ch] = 0;\n                        return NoMathSamples;', aligned)
        self.assertIn('if (!any)\n            {', SOURCE.split('private bool[] MathUsesChannels()', 1)[1].split('private void MathTickAdd(', 1)[0])
        drain = SOURCE.split('double[] mathRaw = EvaluateMathAligned(mathRate, out mathAnchor);', 1)[1].split('// R282y ->', 1)[0]
        self.assertIn('_mathFailStreak = 0;', drain)
        self.assertIn('if (++_mathFailStreak >= 240)', drain)


if __name__ == '__main__':
    unittest.main()
