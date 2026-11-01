#!/usr/bin/env python3
"""Static ordering/cleanup guard for the actual Scope START wiring.
The executable START fixture tests real transport/taps, not this WPF method.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
PATH = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def violations(text):
    start = text.find('var startingTaps = new List<DeviceStreamSource>();')
    end = text.find('// R270/R282: the EFFECTIVE rate', start)
    if start < 0 or end < 0:
        return ['staged Scope START block missing']
    block = text[start:end]
    required = ('startingTaps.Add(new DeviceStreamSource(board,', 'DeviceStreamSource[] frozenTaps = startingTaps.ToArray();',
                'board.Start();', 'started = true;', '_runDeviceTaps.AddRange(startingTaps);',
                '_runDeviceTapsFrozen = frozenTaps;', 'startingTaps.Clear();', 'finally',
                'try { board.Stop(); }', '_runDeviceTaps.Remove(tap);',
                'object.ReferenceEquals(_sources[i], tap)', 'tap.Dispose();')
    missing = [s for s in required if s not in block]
    if not missing:
        pre, frozen, command, publish, release = (block.index(required[i]) for i in (0, 1, 2, 4, 6))
        if not pre < frozen < command < publish < release:
            missing.append('taps must subscribe before START and transfer ownership only after successful START')
    return missing


class ScopeWiring(unittest.TestCase):
    def test_current_order_and_cleanup(self):
        self.assertEqual([], violations(PATH.read_text(encoding='utf-8-sig')))

    def test_mutations_caught(self):
        text = PATH.read_text(encoding='utf-8-sig')
        mutants = [
            text.replace('startingTaps.Add(new DeviceStreamSource(board,', 'startingTaps.Add(new DeviceStreamSource(other,', 1),
            text.replace('tap.Dispose();', '/* leaked tap */', 1),
            text.replace('try { board.Stop(); }', '/* no rollback stop */', 1),
            text.replace('board.Start();', '/* start later */', 1),
        ]
        for mutant in mutants:
            self.assertTrue(violations(mutant))


if __name__ == '__main__':
    unittest.main(verbosity=2)
