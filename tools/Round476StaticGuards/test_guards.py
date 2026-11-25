#!/usr/bin/env python3
"""Current structural replacements for three obsolete R282 mirror pins.

These guards do not rewrite the historical mirror. They strip comments and
literals, exercise deliberately mutated inputs, and are not behavioral or
hardware proof. Existing transport/teardown synthetic tests remain necessary.
"""
import sys
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT / 'tools/CaptureGapProbe'))
from tools.static_checks import _strip_comments_strings  # noqa: E402
from check_scope_stub import extract_method  # noqa: E402


def code(text): return _strip_comments_strings(text)


def d5(dev):
    s = code(dev)
    return all(x in s for x in (
        'public byte TransferMode { get { lock (_gate) { return _transferMode; } } }',
        'public ushort DecimK { get { lock (_gate) { return _decimK; } } }',
        'public double EffectiveSampleRateHz { get { lock (_gate) { return _effectiveSampleRateHz; } } }',
        'byte transferModeR64 = echoed.Transfer;',
        'ushort decimKR64 = (ushort)(echoed.Transfer == EnfProtocol.TmRaw ? 1 : echoed.K);',
        'echoed.RateHz, echoed.Transfer, decimKR64);',
        '_transferMode = transferModeR64;', '_decimK = decimKR64;', '_effectiveSampleRateHz = effectiveRateR64;'))


def s5a(win):
    s = code(win)
    try:
        build = extract_method(s, 'private bool TryBuildSources(')
        defer = extract_method(s, 'private bool DeferStartIfTeardownBusy(')
    except (ValueError, IndexError): return False
    # The UI call refuses a busy session now; any bounded wait is background.
    return (all(x in build for x in ('if (gate != null && !gate.IsCompleted)',
             '_startBusyRefusal = !doomed;', 'return false;'))
            and '_deviceTeardown.Wait(' not in build and 'gate.Wait(' not in build
            and 'Task.Run(delegate' in defer and 'teardown.Wait(10000)' in defer
            and 'Dispatcher.BeginInvoke' in defer and 'ticket != _restartTicket' in defer)


def s6a(dev):
    s = code(dev)
    try:
        entry = extract_method(s, 'private void OnDatagram(')
        core = extract_method(s, 'private void OnDatagramCore(')
    except (ValueError, IndexError): return False
    marker = 'if (!replay)'
    start = core.find(marker)
    count = core.find('_bytesReceived += length;', start)
    following = core.find('if (_startupBuffering)', start)
    return ('public long BytesReceived' in s and 'OnDatagramCore(dgram, length, false);' in entry
            and 0 <= start < count < following and '_datagramsReceived++' in core[start:following]
            and 'OnDatagramCore(packet, packet.Length, true);' in s)


class Controls(unittest.TestCase):
    def test_d5_verified_echo_is_exposed_through_locked_getters(self):
        s = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs').read_text(encoding='utf-8-sig')
        self.assertTrue(d5(s))
        for token in ('return _transferMode;', 'return _decimK;', 'return _effectiveSampleRateHz;',
                      'byte transferModeR64 = echoed.Transfer;', 'echoed.RateHz, echoed.Transfer, decimKR64);',
                      '_transferMode = transferModeR64;', '_decimK = decimKR64;', '_effectiveSampleRateHz = effectiveRateR64;'):
            self.assertEqual(s.count(token), 1)
            self.assertFalse(d5(s.replace(token, 'REMOVED', 1) + '\n// ' + token), token)

    def test_s5a_zero_ui_wait_and_background_defer(self):
        s = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
        self.assertTrue(s5a(s))
        for signature, token in (
            ('private bool TryBuildSources(', 'if (gate != null && !gate.IsCompleted)'),
            ('private bool TryBuildSources(', '_startBusyRefusal = !doomed;'),
            ('private bool DeferStartIfTeardownBusy(', 'teardown.Wait(10000)'),
            ('private bool DeferStartIfTeardownBusy(', 'ticket != _restartTicket')):
            method = extract_method(s, signature)
            self.assertEqual(method.count(token), 1)
            mutant = s.replace(method, method.replace(token, 'REMOVED', 1), 1) + '\n// ' + token
            self.assertFalse(s5a(mutant), token)
        begin = s.index('private bool TryBuildSources(')
        mutant = s[:begin] + s[begin:].replace('bool doomed =', 'gate.Wait(1500); bool doomed =', 1)
        self.assertFalse(s5a(mutant))

    def test_s6a_received_bytes_not_recounted_on_replay(self):
        s = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs').read_text(encoding='utf-8-sig')
        self.assertTrue(s6a(s))
        for token in ('_bytesReceived += length;', 'OnDatagramCore(dgram, length, false);',
                      'OnDatagramCore(packet, packet.Length, true);'):
            self.assertEqual(s.count(token), 1)
            self.assertFalse(s6a(s.replace(token, 'REMOVED', 1) + '\n// ' + token), token)
        start = s.index('private void OnDatagramCore(')
        mutant = s[:start] + s[start:].replace('if (!replay)', 'if (replay)', 2)
        self.assertFalse(s6a(mutant))


if __name__ == '__main__':
    unittest.main(verbosity=2)
