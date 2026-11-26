#!/usr/bin/env python3
"""Static ordering/cleanup guard for the actual Scope START wiring.
The executable START fixture tests real transport/taps, not this WPF method.
"""
from pathlib import Path
import sys
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from check_scope_stub import extract_method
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
    for signature in ('private void StartRolling()', 'private void StartTriggered(bool single)'):
        try:
            run = extract_method(text, signature)
        except ValueError:
            missing.append('run method missing: ' + signature)
            continue
        if 'ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();' not in run:
            missing.append('run must keep confirmed wire status after TransferHint: ' + signature)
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

    def test_deep_record_requires_explicit_opt_in(self):
        root = ET.fromstring(XAML.read_text(encoding='utf-8-sig'))
        key = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        controls = {e.get(key): e for e in root.iter() if e.get(key)}
        self.assertEqual('False', controls['DeepRecordEnable'].get('IsChecked'))
        self.assertEqual('False', controls['RawArchiveEnable'].get('IsChecked'))
        self.assertIn('next Run', controls['DeepRecordEnable'].get('ToolTip'))
        text = PATH.read_text(encoding='utf-8-sig')
        self.assertIn('bool deepRecordRequested = !forTriggered && DeepRecordEnable != null', text)
        self.assertIn('&& DeepRecordEnable.IsChecked == true;', text)
        self.assertNotIn('GetEnvironmentVariable("OCSFFT_DEEP_RECORD")', text)

    def test_recording_unavailable_hint_only_for_rolling_board_run(self):
        text = PATH.read_text(encoding='utf-8-sig')
        rolling = extract_method(text, 'private void StartRolling()')
        triggered = extract_method(text, 'private void StartTriggered(bool single)')
        guard = 'if (_runDevice != null && _runDeepRecordRequested && _runDeepRecorder == null)'
        message = 'Deep recording unavailable: ingress data is not being saved. See the log.'
        self.assertEqual(1, rolling.count(guard))
        self.assertIn(guard + '\n                ConfigHint.Text = CombineStopAccountingHint(ConfigHint.Text,\n                    "' + message + '");', rolling)
        self.assertNotIn(message, triggered)

    def test_confirmed_wire_display_survives_run_hint_and_rejects_decoys(self):
        text = PATH.read_text(encoding='utf-8-sig')
        self.assertEqual([], wire_display_violations(text))
        for signature in ('private void StartRolling()', 'private void StartTriggered(bool single)'):
            body = extract_method(text, signature)
            old = 'ConfigHint.Text = TransferHint() + ConfirmedPackedWireHint();'
            self.assertIn(old, body)
            mutant = text.replace(body, body.replace(old, 'ConfigHint.Text = TransferHint();', 1), 1)
            self.assertTrue(wire_display_violations(mutant))
        for old, new in (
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
