#!/usr/bin/env python3
"""Structural checks for Arb Editor redo and its opt-in raw preview.

These do not execute XAML, WPF, the product chart, or a board. The linked
source handler is exercised separately by NativeChartWpfStubProbe.
"""
import re
import unittest
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def method(text, name):
    found = re.search(r'private\s+void\s+' + re.escape(name) + r'\s*\([^)]*\)\s*\{', text)
    if not found:
        return ''
    depth = 1
    start = found.end()
    for i in range(start, len(text)):
        if text[i] == '{':
            depth += 1
        elif text[i] == '}':
            depth -= 1
            if depth == 0:
                return text[start:i]
    return ''


def contract(xaml, partial, editor):
    problems = []
    root = ET.fromstring(xaml)
    xname = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
    nodes = list(root.iter())
    buttons = [x for x in nodes if x.get('Content') == 'Native raw preview']
    button = buttons[0] if len(buttons) == 1 else None
    if button is None or button.get('Click') != 'OnNativeRawTablePreviewClicked':
        problems.append('opt-in XAML button is missing or miswired')
    elif not all(token in button.get('ToolTip', '') for token in
                 ('raw stored table', 'stored sample rate', 'not the DAC output', 'No data is changed or truncated')):
        problems.append('button must disclose raw provenance, rate, and limits')
    names = {x.get(xname) for x in nodes}
    if not {'ChartA', 'ChartB', 'ChartSum', 'ChartXy'} <= names:
        problems.append('existing editor charts must remain')
    wrapper = method(editor, 'OnNativeRawTablePreviewClicked')
    if 'OnNativeRawTablePreview(sender, e);' not in wrapper:
        problems.append('XAML handler must forward to the native preview')
    handler = method(partial, 'OnNativeRawTablePreview')
    for token in ('channel.Table.Length < 2', 'channel.Table.Length > NativeTrace.MaxSamples',
                  'new NativeTimeSnapshot(channel.Fs', 'new[] { channel.Table }',
                  'before scale, offset, invert and range fit', 'not DAC output; no auto-refresh',
                  'preview.Owner = this', 'preview.Show()'):
        if token not in handler:
            problems.append('missing preview boundary: ' + token)
    for forbidden in ('SetLineData(', 'Effective(', 'BoardSession', 'EnfDevice', 'CaptureFile', 'Array.Copy('):
        if forbidden in handler:
            problems.append('unexpected write/device/truncation path: ' + forbidden)
    undo, redo = method(editor, 'OnUndo'), method(editor, 'OnRedo')
    for name, body in (('Undo', undo), ('Redo', redo)):
        if ('UndoStack.' + name + '(Active.Table, Active.Fs, Active.SourceNote,') not in body:
            problems.append(name + ' must save the current table, rate and provenance')
        for field in ('Active.Fs = rate', 'Active.SourceNote = note',
                      'SampleRateBox.Text =', 'LengthBox.Text ='):
            if field not in body:
                problems.append(name + ' must restore ' + field)
    if 'Active.SourceNote = Active.SourceNote +' in undo:
        problems.append('undo must not grow source provenance indefinitely')
    if 'UndoStack.Push(Active.Table, label, Active.Fs, Active.SourceNote)' not in method(editor, 'PushUndo'):
        problems.append('active undo must snapshot stored rate and provenance')
    if 'stack.Push(ch.Table, label, ch.Fs, ch.SourceNote)' not in method(editor, 'PushUndoOn'):
        problems.append('other-channel undo must snapshot stored rate and provenance')
    for token in ('_undoA.Push(_chA.Table, "load Signal Lab wave", _chA.Fs, _chA.SourceNote)',
                  '_undoA.Push(_chA.Table, "load Signal Lab pair", _chA.Fs, _chA.SourceNote)',
                  '_undoB.Push(_chB.Table, "load Signal Lab pair", _chB.Fs, _chB.SourceNote)'):
        if token not in editor: problems.append('external load history must carry metadata: ' + token)
    copy = method(editor, 'CopyChannel')
    swap = method(editor, 'OnSwapChannels')
    built = method(editor, 'BuiltTable')
    if 'targetUndo.Clear();' not in copy:
        problems.append('copy must invalidate the replaced channel history')
    if '_undoA.Clear();' not in swap or '_undoB.Clear();' not in swap:
        problems.append('swap must invalidate both replaced histories')
    if '_undoB.Clear();' not in built:
        problems.append('tracked build must invalidate the replaced B history')
    return problems


class Seams(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.xaml = (APP / 'ArbWaveEditorWindow.xaml').read_text(encoding='utf-8-sig')
        cls.partial = (APP / 'ArbWaveEditorWindow.NativeTime.cs').read_text(encoding='utf-8-sig')
        cls.editor = (APP / 'ArbWaveEditorWindow.xaml.cs').read_text(encoding='utf-8-sig')

    def test_real_contract(self):
        self.assertEqual([], contract(self.xaml, self.partial, self.editor))

    def test_rejects_miswired_button(self):
        self.assertTrue(contract(self.xaml.replace('Click="OnNativeRawTablePreviewClicked"', 'Click="Other"'), self.partial, self.editor))

    def test_rejects_missing_handler_forwarder(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace(
            'OnNativeRawTablePreview(sender, e);', 'Other(sender, e);')))

    def test_rejects_fake_samples(self):
        self.assertTrue(contract(self.xaml, self.partial.replace('new[] { channel.Table }', 'new[] { new double[2] }'), self.editor))

    def test_rejects_omitted_maximum(self):
        self.assertTrue(contract(self.xaml, self.partial.replace('channel.Table.Length > NativeTrace.MaxSamples', 'false'), self.editor))

    def test_rejects_missing_current_undo(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('UndoStack.Undo(Active.Table, Active.Fs, Active.SourceNote,', 'UndoStack.Undo(Active.Table, 0, null,')))

    def test_rejects_lost_rate_restore(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('Active.Fs = rate', 'Active.Fs = 1')))

    def test_rejects_stale_copy_history(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('targetUndo.Clear();', '')))

    def test_rejects_missing_metadata_on_push(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('label, Active.Fs, Active.SourceNote', 'label')))

    def test_rejects_stale_tracked_history(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('_undoB.Clear(); // B was replaced', '// B was replaced')))

    def test_rejects_stale_swap_history(self):
        self.assertTrue(contract(self.xaml, self.partial, self.editor.replace('_undoA.Clear(); _undoB.Clear(); // swap', '// swap')))

    def test_rejects_wrong_rate(self):
        self.assertTrue(contract(self.xaml, self.partial.replace('new NativeTimeSnapshot(channel.Fs', 'new NativeTimeSnapshot(1'), self.editor))


if __name__ == '__main__':
    unittest.main(verbosity=2)
