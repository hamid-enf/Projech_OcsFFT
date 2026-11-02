#!/usr/bin/env python3
"""Static ordering/cleanup guard for the actual Scope START wiring.
The executable START fixture tests real transport/taps, not this WPF method.
"""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
PATH = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
XAML = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml'


def violations(text):
    start = text.find('var startingTaps = new List<DeviceStreamSource>();')
    end = text.find('// R270/R282: the EFFECTIVE rate', start)
    if start < 0 or end < 0:
        return ['staged Scope START block missing']
    block = text[start:end]
    required = ('startingTaps.Add(new DeviceStreamSource(board,', 'DeviceStreamSource[] frozenTaps = startingTaps.ToArray();',
                'board.Start(packedRawRequested);', 'started = true;', '_runDeviceTaps.AddRange(startingTaps);',
                '_runDeviceTapsFrozen = frozenTaps;', 'startingTaps.Clear();', 'finally',
                'try { board.Stop(); }', '_runDeviceTaps.Remove(tap);',
                'object.ReferenceEquals(_sources[i], tap)', 'tap.Dispose();')
    missing = [s for s in required if s not in block]
    if not missing:
        pre, frozen, command, publish, release = (block.index(required[i]) for i in (0, 1, 2, 4, 6))
        if not pre < frozen < command < publish < release:
            missing.append('taps must subscribe before START and transfer ownership only after successful START')
    return missing


def wire_display_violations(text):
    begin = text.find('private string ConfirmedPackedWireHint()')
    end = text.find('private int AdcResolutionBits()', begin)
    if begin < 0 or end < 0:
        return ['confirmed wire hint method missing']
    method = text[begin:end]
    required = (
        'enf.State != DeviceState.Streaming',
        'enf.PackedRawActive',
        'ADC wire: packed RAW v1 confirmed (16-bit escape possible).',
        'ADC wire: legacy.',
    )
    missing = [item for item in required if item not in method]
    if text.count('ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();') != 2:
        missing.append('both rolling and triggered runs must keep confirmed wire status after TransferHint')
    if 'FormatPackedWireStatus(board.PackedWireObservation)' not in text:
        missing.append('live status must consume the transport observation')
    for item in ('waiting for data', 'observation.NarrowSamples', 'observation.Escape16Samples'):
        if item not in method:
            missing.append('wire status does not distinguish ACK, narrow and escape: ' + item)
    return missing


def layout_violations(text):
    root = ET.fromstring(text)
    name = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
    controls = ('TransferModeCombo', 'TransferKCombo', 'PackedRawCheck', 'PackedRawStatusText')
    for parent in root.iter():
        children = list(parent)
        names = [child.get(name) for child in children]
        if all(control in names for control in controls):
            return [] if (names.index(controls[0]) < names.index(controls[1])
                          < names.index(controls[2]) < names.index(controls[3])) else ['packed checkbox and status must follow K']
    return ['transfer controls must share a parent']


class ScopeWiring(unittest.TestCase):
    def test_checkbox_follows_k_and_detects_regression(self):
        text = XAML.read_text(encoding='utf-8-sig')
        self.assertEqual([], layout_violations(text))
        root = ET.fromstring(text)
        name = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        for parent in root.iter():
            children = list(parent)
            names = [child.get(name) for child in children]
            if 'TransferKCombo' in names and 'PackedRawCheck' in names:
                checkbox = children[names.index('PackedRawCheck')]
                parent.remove(checkbox)
                parent.insert(names.index('TransferKCombo'), checkbox)
                break
        else:
            self.fail('missing K/packed siblings')
        self.assertTrue(layout_violations(ET.tostring(root, encoding='unicode')))

    def test_current_order_and_cleanup(self):
        self.assertEqual([], violations(PATH.read_text(encoding='utf-8-sig')))

    def test_confirmed_wire_display_survives_run_hint_and_rejects_decoys(self):
        text = PATH.read_text(encoding='utf-8-sig')
        self.assertEqual([], wire_display_violations(text))
        for old, new in (
            ('ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();', 'ConfigHint.Text = TransferHint();'),
            ('enf.State != DeviceState.Streaming', 'enf.State == DeviceState.Streaming'),
            ('enf.PackedRawActive', 'true'),
            ('return enf.PackedRawActive ? \"  ADC wire: packed RAW v1 confirmed (16-bit escape possible).\"', 'return enf.PackedRawActive ? \"  ADC wire: unknown.\"'),
        ):
            self.assertIn(old, text)
            self.assertTrue(wire_display_violations(text.replace(old, new, 1)))

    def test_mutations_caught(self):
        text = PATH.read_text(encoding='utf-8-sig')
        mutants = [
            text.replace('startingTaps.Add(new DeviceStreamSource(board,', 'startingTaps.Add(new DeviceStreamSource(other,', 1),
            text.replace('tap.Dispose();', '/* leaked tap */', 1),
            text.replace('try { board.Stop(); }', '/* no rollback stop */', 1),
            text.replace('board.Start(packedRawRequested);', '/* start later */', 1),
        ]
        for mutant in mutants:
            self.assertTrue(violations(mutant))


if __name__ == '__main__':
    unittest.main(verbosity=2)
