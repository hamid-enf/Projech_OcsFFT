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
assert cap == field(core, 'MaxPerfRateHz') == 20_000_000
# Feasible TIM4 periods are NOT proof that the DMA/host/link can keep up.
for ticks, expected_one, expected_three in ((12, 2.5, 7.5),
                                             (10, 3.0, 9.0),
                                             (9, 10 / 3, 10.0),
                                             (8, 3.75, 11.25)):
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
board_ui = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/BoardDecodedOnlyWindow.cs').read_text(encoding='utf-8-sig')
board_entry = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.BoardDecode.cs').read_text(encoding='utf-8-sig')
assert 'TryArmLogicDecodeOnly(out refusal)' in board_ui
assert '_device.ReadDecodeFrames(48)' in board_ui
assert '_device.ReadDecodeStats()' in board_ui
assert 'Action<string> _onStartupFallback' in board_ui
assert 'released && verdict != null && !enteredLoop && !_cancel' in board_ui
assert 'BoardSpiDecodePlan.TryCreate(' in board_entry
spi_plan = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/BoardSpiDecodePlan.cs').read_text(encoding='utf-8-sig')
assert 'primaryIsMiso = !mosi.HasValue;' in spi_plan
assert 'DataLane = data, MisoLane = primaryIsMiso ? -1 : (miso ?? -1)' in spi_plan
assert 'primaryIsMiso && wireKind == HwFrameKind.Mosi' in spi_plan
assert 'BoardSpiDecodePlan.DisplayKind(frame.Kind, _primaryIsMiso)' in board_ui
assert 'out primaryIsMiso, out refusal' in board_entry
assert 'new BoardDecodedOnlyWindow(' in board_entry
assert 'StartLive();' in board_entry  # startup refusal re-arms an exclusive HOST raw run
assert 'if (_boardDecodedOnlyWindow != null)' in ui  # raw reader cannot steal it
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
card = next(e for e in r.iter() if e.get(x) == 'DecodePanel')
dock = next(e for e in card if e.tag.endswith('DockPanel'))
assert any(e.get(x) == 'DecodeSourceCombo' for e in dock[0].iter())
assert any(e.get(x) == 'DecodeExecutionText' for e in dock[0].iter())
assert not any(e.get(x) == 'DecodeExecutionText' for e in dock[1].iter())
print('LA route/rate: clock/caps, payload arithmetic, push/poll, host execution and sticky source card PASS')
print('No statement about >20 MS/s hardware feasibility follows from these assertions.')
