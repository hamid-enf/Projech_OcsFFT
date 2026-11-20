#!/usr/bin/env python3
"""LA route/rate audit: source-backed bounds, not a board throughput test."""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[2]
fw = (root / 'firmware/enf/enf.h').read_text()
logic = (root / 'firmware/enf/enf_logic.c').read_text()
ctl = (root / 'firmware/enf/enf_ctl.c').read_text()
core = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs').read_text(encoding='utf-8-sig')
ui = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
transport = (root / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Decode.cs').read_text(encoding='utf-8-sig')
xaml = root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml'


def define(text, name):
    m = re.search(r'^#define\s+' + name + r'\s+(\d+)u', text, re.M)
    assert m, name
    return int(m.group(1))


def field(text, name):
    m = re.search(r'public const int ' + name + r'\s*=\s*(\d+);', text)
    assert m, name
    return int(m.group(1))


clk = define(fw, 'ENF_LOGIC_TIM_CLK_HZ')
cap = define(fw, 'ENF_LOGIC_MAXPERF_RATE')
assert clk == field(core, 'TimerClockHz') == 240_000_000
assert cap == field(core, 'MaxPerfRateHz') == 48_000_000
assert define(fw, 'ENF_LOGIC_MAX_RATE') == field(core, 'MaxRateHz') == 40_000_000
assert clk // 5 == cap and clk % 5 == 0  # exact 240 MHz / 5
assert '20000000,\n            24000000,\n            30000000,\n            40000000,\n            48000000,' in core
selftest = (root / 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs').read_text(encoding='utf-8-sig')
assert 'LogicBlock.BuildConfig refuses 20 MS/s in both modes' not in selftest
assert 'Only 48 MS/s Max-Perf TLV valid above 10 MS/s' not in selftest
assert 'int[] normalRates = { 20000000, 24000000, 30000000, 40000000 };' in selftest
assert 'normal.Length == 25' in selftest and 'withMaxPerf.Length == 28' in selftest
assert 'mp48RefusedOff && mp48NearbyRefusedOn && mp48AboveRefusedOn' in selftest
for rate in (20, 24, 30, 40):
    assert xaml.read_text().count(f'Content="{rate} MS/s" ToolTip="Normal LA rate; does not require Max-Performance. Check board sampling, gaps and link throughput."') == 2
assert xaml.read_text().count('Content="34.286 MS/s (Experimental Max Perf)"') == 0
assert xaml.read_text().count('Content="48 MS/s (Experimental Max Perf)"') == 2
assert 'rateHz == MaxPerfRateHz' in core and 'rate_hz != ENF_LOGIC_MAXPERF_RATE' in logic
assert xaml.read_text().count('Content="60 MS/s (Experimental Max Perf)"') == 0
assert '_captureRate = hwMaxPerf ? LogicLaws.MaxPerfRateHz : LogicLaws.MaxRateHz;' in ui
assert 'if (!TryLeaveMaxPerfForNormalRate(wanted))' in ui
assert 'if (!TryLeaveMaxPerfForNormalRate(dialHz))' in ui
assert 'if (IsMaxPerfActive())' in ui and 'MaxPerfCheck.IsChecked = false;' in ui
assert 'SetRateComboIndexSilently(LogicLaws.NearestPresetIndex(wanted));' in ui
assert 'OnRateChanged(sender, e);' in ui
for rate in (20, 24, 30, 40):
    assert f'{rate} MS/s accepted without Max-Perf' in (root / 'firmware/enf/tests/test_host.c').read_text()
assert 'retired TIM4 / 7 refused' in (root / 'firmware/enf/tests/test_host.c').read_text()
assert '48000000u' in (root / 'firmware/enf/tests/test_host.c').read_text()
assert '60000000u' in (root / 'firmware/enf/tests/test_host.c').read_text()
assert 'arr == 9u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
assert 'arr == 7u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
assert 'arr == 6u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
assert 'arr == 5u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
assert 'arr == 4u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
assert 'arr == 3u' in (root / 'firmware/enf/tests/stubs/test_port_stub.c').read_text()
# Feasible TIM4 periods are NOT proof that the DMA/host/link can keep up.
for ticks, expected_one, expected_three in ((12, 2.5, 7.5),
                                             (10, 3.0, 9.0),
                                             (9, 10 / 3, 10.0),
                                             (8, 3.75, 11.25),
                                             (7, 30 / 7, 90 / 7),
                                             (6, 5.0, 15.0),
                                             (5, 6.0, 18.0),
                                             (4, 7.5, 22.5)):

    rate = clk / ticks
    assert abs(rate / 8e6 - expected_one) < 1e-9
    assert abs(rate * 3 / 8e6 - expected_three) < 1e-9
assert 'ENF_LogicCompactLanes(words[i], lane_mask)' in logic
assert 'ENF_LogicChooseEncoding(samples, (uint32_t)pairs, eff_mask' in logic
assert 'ENF_LogicCompactMasked(' in ctl  # poll scans once into masked runs
assert 'ENF_LogicPackedBlockFromRle' in logic  # push/poll may choose packed
assert 'ENF_LogicChooseEncoding(samples, pairs, dev->logic.lane_mask' in ctl
assert 'ENF_LogicPackedBlockFromRle(dev->logic_block_seq' in ctl
read_case = ctl.split('case ENF_CMD_DECODE_READ:')[1].split('case ENF_CMD_', 1)[0]
assert 'if (dev->logic_push_mode != 0u)' in read_case
assert read_case.index('if (dev->logic_push_mode != 0u)') < read_case.index('logic_stream_read(dev->port->ctx')
assert 'public string ConfigureDecode(' in transport
assert 'public EnfDecodeBatch ReadDecodeFrames(' in transport
assert 'ConfigureDecode(' not in ui and 'ReadDecodeFrames(' not in ui  # main chart stays HOST
# The frozen SPI-only popup is removed, not hidden behind Advanced.
assert not (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/BoardDecodedOnlyWindow.cs').exists()
assert not (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.BoardDecode.cs').exists()
assert '_boardDecodedOnlyWindow' not in ui and 'OnOpenBoardDecodedOnly' not in ui
spi_plan = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/BoardSpiDecodePlan.cs').read_text(encoding='utf-8-sig')
assert 'primaryIsMiso = !mosi.HasValue;' in spi_plan  # retained core contract for future generic offload
assert 'DataLane = data, MisoLane = primaryIsMiso ? -1 : (miso ?? -1)' in spi_plan
assert 'case ENF_CMD_DECODE_STATS:' in ctl
assert '#define ENF_CMD_DECODE_STATS  0x29' in fw
protocol = (root / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs').read_text(encoding='utf-8-sig')
assert 'CmdDecodeStats = 0x29;' in protocol
poll_case = ctl.split('case ENF_CMD_LOGIC_STREAM_READ:')[1].split('case ENF_CMD_', 1)[0]
assert 'if (dev->decode_armed != 0u) return ENF_ST_ORDER;' in poll_case
assert poll_case.index('if (dev->decode_armed != 0u)') < poll_case.index('logic_stream_read(dev->port->ctx')
assert 'gaps = dev->decode_gap_samples;' in ctl
assert 'uint32_t prior_debt = dev->decode_dropped;' in ctl
assert 'if (omitted_in_scan != 0xFFFFFFFFu) omitted_in_scan++;' in ctl
assert 'dev->decode_dropped = omitted_in_scan > 0xFFFFFFFFu - (uint32_t)(have - placed)' in ctl
assert 'prior_debt,' in ctl
assert define(fw, 'ENF_DEC_READ_FRAMES') == field(transport, 'DecodeReadMaxFrames') == 48
assert 'all.Dropped += one.Dropped;' in transport
assert 'job.Result = DecodePlanned(' in ui
assert 'ExecutedOnHost(_decodeDecision, rawSeconds)' in ui
assert '_liveWirePath = pushActive ? 1 : 2;' in ui
assert 'if (packedPoll && span != null && span.Length > 0)' in ui
assert '_livePackedPollObserved' in ui
# A 236-pair fully toggling poll response is only 236 samples, despite
# having filled the pair budget. The UI must not treat it as an empty ring.
assert 'if (!LogicLaws.PollReplyMayHaveBacklog(span.Length))' in ui
assert 'return expandedSamples >= StreamReadMaxPairs;' in core
assert 'span.Length < LogicLaws.StreamSliceMaxSamples / 2' not in ui
poll_host = (root / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs').read_text(encoding='utf-8-sig')
assert poll_host.count('(!blk.Header.IsPacked && blk.Pairs.Count == 0)') == 2
assert poll_host.count('return blk.ExpandAny();') == 2
assert 'packed = blk.Header.IsPacked;' in poll_host
assert 'try { board.SetLogic(_liveRate' not in ui

r = ET.parse(xaml).getroot()
x = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
# The two rate selectors index directly into PresetRatesHz. Their order must
# match the Core array, not merely contain a matching-looking TIM4 / 5 label.
preset_body = core.split('PresetRatesHz = new int[]', 1)[1].split('{', 1)[1].split('}', 1)[0]
preset_rates = [int(v) for v in re.findall(r'\b\d+\b', preset_body)]
assert len(preset_rates) == 16 and preset_rates[7:9] == [40_000_000, cap]
for name in ('QuickRateCombo', 'RateCombo'):
    selector = next(e for e in r.iter() if e.get(x) == name)
    items = [e.get('Content') for e in selector if e.tag.endswith('ComboBoxItem')]
    assert len(items) == len(preset_rates) and items[7] == '40 MS/s'
    assert items[8] == '48 MS/s (Experimental Max Perf)'
    assert items[6] == '30 MS/s' and items[-1] == '1 kS/s'
    assert all(selector[i].get('IsEnabled') != 'False' for i in range(4, 8))
depth = next(e for e in r.iter() if e.get(x) == 'DepthCombo')
depth_items = [e.get('Content') for e in depth if e.tag.endswith('ComboBoxItem')]
assert depth_items[-3:] == ['10,000,000 (host Live/trigger)',
                            '20,000,000 (host Live/trigger)',
                            '50,000,000 (host Live/trigger)']
assert 'SelectedLiveBudgetBytes()' in ui and 'HostFreezeLimitForDepth(SelectedDepth())' in ui
assert 'HostBudgetForDepth' in core and 'PortHByteSamples = 65504' in core
card = next(e for e in r.iter() if e.get(x) == 'DecodePanel')
dock = next(e for e in card if e.tag.endswith('DockPanel'))
assert any(e.get(x) == 'DecodeSourceCombo' for e in dock[0].iter())
assert any(e.get(x) == 'DecodeExecutionText' for e in dock[0].iter())
assert not any(e.get(x) == 'DecodeExecutionText' for e in dock[1].iter())
print('LA route/rate: clock/caps, payload arithmetic, push/poll, host execution and sticky source card PASS')
assert 'IsRetiredTimerStep(rateHz)' in core and '== 34285714u' in logic
assert 'LiveDecodeSpanForRate(RequestedLiveDecodeSpanSamples(), _liveRate)' in ui
print('TIM4 / 5 (48 MS/s) is the request ceiling; /4 and /7 retired; 40+ MHz Live gets a 5 ms decode window.')
