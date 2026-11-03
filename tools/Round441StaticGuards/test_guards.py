#!/usr/bin/env python3
"""Negative controls for selected R441/R448/R457 static guards; not runtime/WPF."""
import sys
import tempfile
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools import static_checks as checks  # noqa: E402
from tools.mirrors.mirror_r184_calibration_and_handoff import tamper_fixture_is_guarded  # noqa: E402


def text(path):
    return (ROOT / path).read_text(encoding='utf-8-sig')


class StaticGuardControls(unittest.TestCase):
    def test_wire_census_saturation_and_count(self):
        source = text('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
        label = '" wire=" + (censusBoard != null && censusBoard.DseqGapsSaturated ? ">=" : "")'
        value = 'wireGaps.ToString(CultureInfo.InvariantCulture) + "g"'
        self.assertEqual(source.count(label), 1)
        self.assertEqual(source.count(value), 1)
        self.assertEqual([], checks.r251p_wire_census_problems(source))
        for mutant in (source.replace(label, '" wire=" + ""', 1),
                       source.replace(label, label.replace('">="', '""'), 1),
                       source.replace(value, '"g"', 1),
                       source.replace(label, '" wire=" + ""', 1)
                           + '\n// ' + label + ' + ' + value + '\n'):
            self.assertTrue(checks.r251p_wire_census_problems(mutant))

    def test_wire_tap_snapshot_and_dispatch(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs')
        self.assertEqual([], checks.r281_wire_tap_problems(source))
        for token in ('public event Action<string> WireLine',
                      'Action<string>[] wireTap = _wireHandlerSnapshot;',
                      'wireTap[i](line)', 'public string EchoedAcqSummary'):
            self.assertIn(token, source)
            self.assertTrue(checks.r281_wire_tap_problems(source.replace(token, '', 1)), token)
        dispatch = 'wireTap[i](line)'
        self.assertTrue(checks.r281_wire_tap_problems(source.replace(dispatch, '', 1) + '\n// ' + dispatch + '\n'))

    def test_udp_pin_precedes_actual_cached_dispatch(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs')
        dispatch = 'handlers[i](_rxBuffer, received)'
        pin = '!from.Address.Equals(_pinAddress)'
        snapshot = 'Action<byte[], int>[] handlers = _datagramHandlerSnapshot;'
        self.assertEqual([], checks.r86_sender_dispatch_problems(source))
        for token in (dispatch, pin, snapshot):
            self.assertEqual(source.count(token), 1)
            self.assertTrue(checks.r86_sender_dispatch_problems(source.replace(token, '', 1)), token)
        moved = source.replace(dispatch, '', 1).replace(snapshot, dispatch + ';\n' + snapshot, 1)
        self.assertTrue(checks.r86_sender_dispatch_problems(moved))
        comment = source.replace(dispatch, '', 1) + '\n// ' + dispatch + '\n'
        self.assertTrue(checks.r86_sender_dispatch_problems(comment))
        branch = '_foreignDatagrams++;   // counted and named, never silent\n                    continue;'
        self.assertEqual(source.count(branch), 1)
        for replacement in ('_foreignDatagrams++;',
                            '_foreignDatagrams++; // continue;',
                            '_foreignDatagrams++; string fake = "continue;";',
                            'continue; // _foreignDatagrams++;'):
            self.assertTrue(checks.r86_sender_dispatch_problems(source.replace(branch, replacement, 1)), replacement)

    def test_marker_owner(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs')
        self.assertEqual([], checks.r53_marker_owner_problems(source))
        for token in ('SetPointMarkersCore(times, labels, _pointMarkerAnnotations);',
                      'SetPointMarkersCore(times, labels, group);',
                      'group.Add(line);', 'group.Add(chip);', 'group.Add(moreChip);'):
            self.assertEqual(source.count(token), 1)
            self.assertTrue(checks.r53_marker_owner_problems(source.replace(token, '', 1)), token)

    def test_six_json_commas(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeExport.cs')
        self.assertEqual([], checks.r75_scope_json_comma_problems(source))
        values = ('writer.Write(JsonString(DateTime.UtcNow.ToString("o")));',
                  'writer.Write(Json.FormatDouble(sampleRateHz));',
                  'writer.Write(Json.FormatDouble(t0Seconds));',
                  'writer.Write(JsonString(sourceDescription ?? ""));',
                  'writer.Write(JsonString(channelNames[c]));',
                  'writer.Write(channels[c].Length.ToString(CultureInfo.InvariantCulture));')
        for value in values:
            # Alter only the comma following this value, not the value itself.
            pos = source.index(value) + len(value)
            comma = source.index("writer.Write(',');", pos)
            mutant = source[:comma] + source[comma:].replace("writer.Write(',');", '', 1)
            self.assertTrue(checks.r75_scope_json_comma_problems(mutant), value)
        self.assertTrue(checks.r75_scope_json_comma_problems(
            source.replace('Json.FormatDouble(t0Seconds)', 'R(t0Seconds)', 1)))

    def test_search_refusal_owner(self):
        from tools.CaptureGapProbe.check_scope_stub import extract_method
        source = text('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs')
        body = extract_method(source, 'private void RefuseTriggerSearch(')
        self.assertEqual([], checks.r441_search_refusal_problems(body))
        for token, replacement in (('ScopeChart.ClearPointMarkers("scope.search");', 'ScopeChart.ClearMarkers();'),
                                   ('ScopeChart.ClearPointMarkers("scope.search");', 'ScopeChart.ClearPointMarkers("scope.mask-fail");'),
                                   ('ScopeChart.ClearPointMarkers("scope.search");', ''),
                                   ('SearchStatusText.Text =', 'other.Text ='),
                                   ('ConfigHint.Text =', 'other.Text =')):
            self.assertEqual(body.count(token), 1)
            self.assertTrue(checks.r441_search_refusal_problems(body.replace(token, replacement, 1)), token)

    def test_calibration_fixture(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs')
        self.assertTrue(tamper_fixture_is_guarded(source))
        for token in ('tamperedRoot["nominal_vref_v"] = 3.25;',
                      'tamperedRoot.ContainsKey("integrity_fnv1a64")',
                      'EnfCalFile.Deserialize(tampered);',
                      'ex.Message.IndexOf("FNV-1a-64 mismatch", StringComparison.Ordinal) >= 0;',
                      'SelfTest.Check(tamperCaught,'):
            self.assertEqual(source.count(token), 1)
            self.assertFalse(tamper_fixture_is_guarded(source.replace(token, '', 1)), token)
        self.assertFalse(tamper_fixture_is_guarded(source + '\ntamperedRoot.Remove("integrity_fnv1a64");'))

    def test_dac_capability_and_sample_rate(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Core/Signals/DacClock.cs')
        self.assertEqual([], checks.r448_dac_cap_problems(source))
        changes = (('int minimum = Math.Max(16, minPoints);', 'int minimum = 16;'),
                   ('int cap = Math.Min(maxPoints, NdtrMax);', 'int cap = Math.Max(16, maxPoints);'),
                   ('if (minimum > cap)', 'if (minPoints > cap)'),
                   ('int lo = pass == 0 ? floor : minimum;', 'int lo = pass == 0 ? floor : 16;'),
                   ('if (plan.Path == "refused" || plan.RateAboveSpec) continue;',
                    'if (plan.Path == "refused") continue;'))
        for old, new in changes:
            self.assertEqual(source.count(old), 1)
            self.assertTrue(checks.r448_dac_cap_problems(source.replace(old, new, 1)), old)

    def test_spi_row_lane_and_frame(self):
        source = text('OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/SpiDecoder.cs')
        call = ('result.Rows.Add(new DecoderRow(start / fs, i / fs, kind, text,\n'
                '                        lane, null, transactionStart));')
        self.assertEqual(source.count(call), 1)
        self.assertEqual([], checks.r457_spi_row_lane_problems(source))
        for replacement in (call.replace('lane, null, transactionStart', '-1, null, transactionStart'),
                            call.replace('lane, null, transactionStart', 'lane, null, null'),
                            '', '/* ' + call + ' */'):
            mutant = source.replace(call, replacement, 1)
            self.assertTrue(checks.r457_spi_row_lane_problems(mutant), replacement)
        # A correct-looking copy in a comment/string cannot hide a missing call.
        mutant = source.replace(call, '', 1) + '\n// ' + call.replace('\n', '\n// ') + '\n'
        self.assertTrue(checks.r457_spi_row_lane_problems(mutant))

    def test_manual_card_and_history(self):
        manual = text('docs/MANUAL_TESTS.md'); log = text('docs/SESSION_LOG.md')
        with tempfile.TemporaryDirectory(prefix='r441-static-guard-') as tmp:
            old_root = checks.ROOT
            try:
                checks.ROOT = tmp; docs = Path(tmp) / 'docs'; docs.mkdir()
                (docs / 'MANUAL_TESTS.md').write_text(manual); (docs / 'SESSION_LOG.md').write_text(log)
                self.assertEqual([], checks.check_manual_history_guard())
                (docs / 'MANUAL_TESTS.md').write_text(manual.replace('## Current card', '## Old card', 1))
                self.assertTrue(checks.check_manual_history_guard())
                (docs / 'MANUAL_TESTS.md').write_text(manual + '\n## Current card duplicate\n')
                self.assertTrue(checks.check_manual_history_guard())
                (docs / 'MANUAL_TESTS.md').write_text(manual.replace('## Previous card — R253-c', '## Removed card — R253-c', 1))
                self.assertTrue(checks.check_manual_history_guard())
            finally:
                checks.ROOT = old_root


if __name__ == '__main__':
    unittest.main(verbosity=2)
