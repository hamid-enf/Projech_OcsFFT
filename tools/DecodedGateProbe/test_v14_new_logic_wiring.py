"""Source-level wiring guards for v14 LA UI changes (not a WPF runtime test)."""
import pathlib
import unittest
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[2]
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'
UI = (APP / 'LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
XAML = APP / 'LogicAnalyzerWindow.xaml'


class NewLogicWiring(unittest.TestCase):
    def test_single_partial_plan_keeps_its_ownership_and_ui_lease(self):
        self.assertIn('if (plan == null)\n', UI)
        self.assertNotIn('if (plan == null || plan.Count <= 1)', UI)
        self.assertIn('if (_boardCaptureBusy || _finiteGateScanBusy || _captureAfterOpen)', UI)
        self.assertIn('if (_liveRunning || _liveStartPending || _liveBoardOpening', UI)
        self.assertIn('record.CapacitySamples - record.Count', UI)
        self.assertIn('if (dropped > 0 && _stopLiveOnOverflow)', UI)
        self.assertIn('NoteLiveIngestRefusal(refusedNow)', UI)
        self.assertEqual(UI.count('if (actualRate != (uint)_liveRate)'), 2)

    def test_new_report_option_wiring_and_defaults(self):
        xaml = XAML.read_text(encoding='utf-8-sig')
        setup = UI[UI.index('DataBitsCombo.SelectionChanged += OnPageSettingSelected;'):
                   UI.index('// R193: marker overlays')]
        for name in ('OneWireSlotBox', 'OneWireResetBox'):
            self.assertIn(name + '.TextChanged += OnPageSettingText;', setup)
            self.assertIn('config.Option(OneWireDecoder.' + ('SlotOption' if 'Slot' in name else 'ResetOption')
                          + ', ' + name + '.Text)', UI)
        self.assertIn('x:Name="ParallelWidthBox" Width="48" HorizontalAlignment="Left" Text="8"', xaml)
        self.assertIn('x:Name="FdArbBox" MinWidth="72" Text="500000"', xaml)
        self.assertIn('x:Name="FdDataBox" MinWidth="72" Text="2000000"', xaml)
        self.assertEqual(UI.count('FdArbBox.TextChanged += delegate { ScheduleAutoDecode(); };'), 0)
        self.assertIn('if (selected is CanFdWireDecoder)', UI)
        parallel = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/ParallelBusDecoder.cs').read_text()
        self.assertIn('else if (clk != null && result.CountsSample(i))\n                    omittedGuides += width;', parallel)

    def test_seam_aware_store_and_worker_bounded_merge(self):
        capture = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicEdgeStore.cs').read_text(encoding='utf-8-sig')
        census = UI[UI.index('private string BuildEdgeStoreCensusR682d('):
                    UI.index('private void ScheduleEdgeStoreCensusR705m(')]
        self.assertIn('_edgeStore.AppendSegmented(words, seams)', census)
        self.assertNotIn('edge-store estimate unavailable across DMA seams', census)
        self.assertIn('foreach (LogicEdge edge in ReadTransitions())', capture)
        self.assertIn('_seamSamples[nextSeam]', capture)
        merge = UI[UI.index('private DecoderResult DecodePlanned('):
                   UI.index('private static DecoderResult OffsetDecoderResult(')]
        for token in ('DecoderDisplayOrder.SortChronologically(part)',
                      'merged.Rows.Count >= mergedRowsCap',
                      'merged.BitAnnotations.Count >= mergedGuidesCap',
                      'omittedRows.ToString('):
            self.assertIn(token, merge)

    def test_skip_keeps_bus_ownership_through_window_merge_and_live_offset(self):
        self.assertEqual(UI.count('OwnedLaneMask = row.OwnedLaneMask'), 2)
        mask = UI[UI.index('foreach (DecoderRow row in result.Rows)', UI.index('private void ApplyDecodePass(')):
                  UI.index('int hidden = _displayIgnore.Apply(result);')]
        self.assertIn('? 1u << row.Lane : 0u', mask)
        self.assertNotIn('mask |= 1u << pin.Value', mask)
        self.assertIn('row.OwnedLaneMask != 0 ? row.OwnedLaneMask', mask)

    def test_coverage_uses_consumed_end_not_total(self):
        method = UI[UI.index('private void NoteDecodePassR682e('):UI.index('private void UpdateDecodeCoverageText(')]
        self.assertIn('plan.CoveredEndSample', method)
        self.assertNotIn('plan.TotalSamples', method)
        self.assertIn('plan.CoveredStartSample', method)
        self.assertIn('ReferenceEquals(capture.Words, _decodeSessionWords)', method)

    def test_status_does_not_release_live_scheduler(self):
        method = UI[UI.index('private string DescribeDecodeOffload('):UI.index('private readonly LogicDecodeScheduler _decodeScheduler')]
        self.assertNotIn('_decodeScheduler.ReleaseAll()', method)
        self.assertIn('new LogicDecodeScheduler()', method)

    def test_live_arm_failure_undoes_only_newly_acquired_mode(self):
        method = UI[UI.index('private void StartLive()'):UI.index('private void LiveLoop(')]
        self.assertIn('if (!ArmDecodedGate())', method)
        self.assertIn('_liveClock.Stop()', method)
        self.assertIn('_liveIngest = null;', method)
        self.assertIn('if (enabledMaxPerfForLive)', method)
        self.assertIn('TryApplyHardwareMaxPerf(false', method)

    def test_long_modbus_frame_context_is_used_for_both_scan_paths(self):
        gate = (APP / 'LogicAnalyzerWindow.DecodedGate.cs').read_text(encoding='utf-8-sig')
        self.assertIn('job.Decoder is ModbusRtuDecoder ? 256', gate)
        self.assertIn('job.Decoder is ModbusAsciiDecoder ? 515', gate)
        self.assertIn('DecodedGateRetention.ScanFrameGuard(rate, baud, bytes, bits)', gate)
        self.assertIn('GateScanGuard((int)rate, _finiteGateJob)', gate)
        self.assertIn('int guard = GateScanGuard(_gateRate,', gate)

    def test_stateless_boundary_never_certifies_manchester_or_rtu_by_slice_end(self):
        gate = (APP / 'LogicAnalyzerWindow.DecodedGate.cs').read_text(encoding='utf-8-sig')
        coverage = (ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/DecodedGateCoverage.cs').read_text()
        self.assertIn('job.Decoder is ManchesterDecoder && seams.Length != 0', gate)
        self.assertIn('DecodedGateCoverage.RtuTrailingIdleObserved(capture, row, rtuBaud)', gate)
        self.assertIn('foreach (int seam in seams)', coverage)
        self.assertIn('if (capture.Level(row.Lane, (int)i) != 1) return false;', coverage)

    def test_filter_debounces_and_counts_in_single_pass(self):
        handler = UI[UI.index('private void OnDecodeFilterChanged('):UI.index('private void OnDecodeRowSelected(')]
        self.assertIn('_decodeFilterTimer.Start()', handler)
        self.assertNotIn('RebuildDecodeTable()', handler)
        table = UI[UI.index('private void RebuildDecodeTable('):UI.index('private static bool RowMatches(')]
        self.assertEqual(table.count('for (int rowIndex = 0; rowIndex < _decodeRows.Count; rowIndex++)'), 1)
        self.assertIn('matched > _visibleRows.Count', table)
        self.assertIn('_decodeFilterTimer.Stop()', UI[UI.index('private void OnAnalyzerClosed('):])

    def test_incomplete_rows_do_not_use_red_error_overlay(self):
        guides = (APP / 'LogicAnalyzerWindow.FrozenGuides.cs').read_text(encoding='utf-8-sig')
        self.assertIn('row.Diagnostic == DecoderRowDiagnostic.Incomplete', guides)
        self.assertIn('incompletePoints.Contains(Tuple.Create(a.Lane, a.StartSeconds))', guides)
        self.assertIn('incomplete ? Color.FromRgb(0xD9, 0xA3, 0x32) : BandErrorColor', guides)
        self.assertEqual(UI.count('Diagnostic = row.Diagnostic'), 2)

    def test_onewire_round_trips_settings_and_panel_is_type_based(self):
        ET.parse(XAML)
        xaml = XAML.read_text(encoding='utf-8-sig')
        for name in ('OneWireOptionsPanel', 'OneWireSlotBox', 'OneWireResetBox', 'BaudLabel'):
            self.assertIn('x:Name="' + name + '"', xaml)
        self.assertIn('selected is OneWireDecoder', UI)
        self.assertIn('config.SetOption(OneWireDecoder.SlotOption, OneWireSlotBox.Text.Trim())', UI)
        self.assertIn('config.SetOption(OneWireDecoder.ResetOption, OneWireResetBox.Text.Trim())', UI)
        self.assertIn('config.Option(OneWireDecoder.SlotOption, OneWireSlotBox.Text)', UI)
        self.assertIn('config.Option(OneWireDecoder.ResetOption, OneWireResetBox.Text)', UI)
        self.assertNotIn('DecoderCombo.SelectedIndex == 3 ? Visibility.Visible', UI)


if __name__ == '__main__':
    unittest.main()
