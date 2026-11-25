#!/usr/bin/env python3
"""Negative controls for the fake UI/product resource-cap equality guard."""
import unittest
from pathlib import Path
from run_linux import verify_limits

ROOT = Path(__file__).resolve().parents[2]
PRODUCT = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs'
HARNESS = Path(__file__).resolve().parent / 'Harness.cs'


class LimitGuardTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.source = PRODUCT.read_text(encoding='utf-8-sig')
        cls.harness = HARNESS.read_text(encoding='utf-8')

    def test_equal_product_and_fake_caps(self):
        self.assertIsNone(verify_limits(self.source, self.harness))

    def test_product_or_fake_drift_is_rejected(self):
        for name, value in [('MaxRainflowSamples', '262144'), ('MaxRainflowScanSamples', '4194304')]:
            declaration = 'private const int ' + name + ' = ' + value + ';'
            self.assertEqual(self.source.count(declaration), 1)
            self.assertEqual(self.harness.count(declaration), 1)
            changed = declaration.replace(value, str(int(value) + 1))
            with self.assertRaises(ValueError):
                verify_limits(self.source.replace(declaration, changed, 1), self.harness)
            with self.assertRaises(ValueError):
                verify_limits(self.source, self.harness.replace(declaration, changed, 1))

    def test_missing_or_ambiguous_declaration_is_rejected(self):
        declaration = 'private const int MaxRainflowSamples = 262144;'
        with self.assertRaises(ValueError):
            verify_limits(self.source.replace(declaration, '', 1), self.harness)
        with self.assertRaises(ValueError):
            verify_limits(self.source + '\n' + declaration, self.harness)


if __name__ == '__main__':
    unittest.main(verbosity=2)
