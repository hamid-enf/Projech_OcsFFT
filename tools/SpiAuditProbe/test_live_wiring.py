#!/usr/bin/env python3
"""Static live SPI dispatch guard and negative controls; not WPF/hardware."""
from pathlib import Path
import re
import sys
ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))
from tools.CaptureGapProbe.check_scope_stub import extract_method  # noqa: E402
from tools.static_checks import _strip_comments_strings  # noqa: E402


def problems(source):
    try:
        body = extract_method(source, 'private string RunDecodersCore()')
    except ValueError:
        return ['missing decoder runner']
    code = re.sub(r'\s+', '', _strip_comments_strings(body))
    ordered = (
        'boolliveSnapshot=false;', 'if(_liveRunning&&_liveRecord!=null)', 'liveSnapshot=true;',
        'SpiDecoderliveSpi=liveSnapshot?decoderasSpiDecoder:null;',
        '?liveSpi.DecodeWithLatestBitGuides(decodeTarget,inst.Config)',
        ':decoder.Decode(decodeTarget,inst.Config)', 'DecoderDisplayOrder.SortChronologically(result);',
        'if(liveSnapshot&&result!=null)', 'DecoderDisplayOrder.KeepLatest(result,LiveDecodeMaxRowsPerInstance)',
    )
    positions = [code.find(token) for token in ordered]
    result = []
    if min(positions) < 0 or positions != sorted(positions):
        result.append('live SPI dispatch, non-live fallback or chronological cap missing')
    if 'Live SPI retains the latest available bit guides;' not in body or 'Zoom alone cannot recover omitted guides.' not in body:
        result.append('live SPI omission warning missing')
    return result


def main():
    source = (ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs').read_text(encoding='utf-8-sig')
    mutations = (
        ('live-only selection', 'liveSnapshot ? decoder as SpiDecoder : null', 'decoder as SpiDecoder'),
        ('latest dispatch', 'liveSpi.DecodeWithLatestBitGuides(decodeTarget, inst.Config)', 'liveSpi.Decode(decodeTarget, inst.Config)'),
        ('ordinary fallback', ': decoder.Decode(decodeTarget, inst.Config)', ': liveSpi.DecodeWithLatestBitGuides(decodeTarget, inst.Config)'),
        ('mark snapshot', 'liveSnapshot = true;', 'liveSnapshot = false;'),
        ('missing live warning', 'Live SPI retains the latest available bit guides;', 'SPI guides are present;'),
    )
    if problems(source): raise AssertionError('valid source rejected: ' + repr(problems(source)))
    caught = 1
    for name, before, after in mutations:
        if source.count(before) != 1: raise AssertionError(name + ': mutation anchor changed')
        if not problems(source.replace(before, after, 1)): raise AssertionError(name + ': regression passed guard')
        caught += 1
    print('R441 SPI LIVE WIRING: %d/%d guards passed (static only)' % (caught, len(mutations) + 1))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
