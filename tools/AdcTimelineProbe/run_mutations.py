#!/usr/bin/env python3
"""Compile targeted Core/Transport mutants; named behavioral failures are required.

Build errors are not catches. Uses the exact same-source control, fixture and
Roslyn response file from run_linux.py; all mutants are outside the checkout.
"""
import argparse
import hashlib
import json
import shutil
import subprocess
import sys
from pathlib import Path
import importlib.util

# Load the timeline runner under a unique name: its firmware helper imports a
# different AdcWireProbe/run_linux.py and must not see this module by mistake.
_spec = importlib.util.spec_from_file_location('adc_timeline_control', Path(__file__).with_name('run_linux.py'))
_control = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_control)
ROOT, hashes = _control.ROOT, _control.hashes

SOURCE = ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
PROTOCOL = ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs'
CORE = ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'
MUTANTS = (
    ('skip-grid', '(TransferMode == EnfProtocol.TmSkip ? k : 1)', '1',
     'axis keeps contiguous packets and represents one missing packet'),
    ('skip-gap-axis', 'info.Format == EnfProtocol.FmtI16 && TransferMode != EnfProtocol.TmSkip',
     'info.Format == EnfProtocol.FmtI16 && TransferMode != 255',
     'axis keeps contiguous packets and represents one missing packet'),
    ('sum-round', 'sums[i] / (double)pending.SumK', 'Math.Round(sums[i] / (double)pending.SumK)',
     'SUM retains fractional code mean and original integer sum'),
    ('sum-wrong-k', 'SumK = DecimK', 'SumK = 2',
     'SUM retains fractional code mean and original integer sum'),
    ('raw8-shift', 'pending.RawI8 ? raw[i] * 256.0 : raw[i]', 'pending.RawI8 ? raw[i] : raw[i]',
     'RAW or SKIP values follow the current legacy code interpretation'),
    ('adc8-warning', '&& _transferMode != EnfProtocol.TmRaw; } }',
     '&& _transferMode == EnfProtocol.TmRaw; } }',
     'ADC8 aggregate scale is explicitly unverified'),
    ('ambiguous-wire-line', 'dseq is exactly half-range from the ledger;', 'sequence was ordered;',
     'device names ambiguous sequence and does not emit the rejected packet'),
    ('fallback-unmarked', 'if (!gapMeasured && info.HoleBeforeData > 0)',
     'if (!gapMeasured && info.HoleBeforeData < 0)',
     'initial dseq fallback marks the first data index as an estimate'),
    ('sum-estimate-unmarked', 'SampleIndexEstimated = _wireAxisEstimated,\n                                    Channels = sessionChannels,\n                                    SumChannels',
     'SampleIndexEstimated = false,\n                                    Channels = sessionChannels,\n                                    SumChannels',
     'dseq-only gap marks the axis estimate without deleting samples'),
    ('raw-estimate-unmarked', 'SampleIndexEstimated = _wireAxisEstimated,\n                                    Channels = sessionChannels,\n                                    RawChannels',
     'SampleIndexEstimated = false,\n                                    Channels = sessionChannels,\n                                    RawChannels',
     'dseq-only gap marks the axis estimate without deleting samples'),
    ('saturation-wire-line', 'missing-datagram count saturated, exact gap unknown', 'count exact',
     'saturated fallback marks later indices and preserves delivered samples'),
    ('positionable-gap-guard',
     'else if (pendingGapAxis > long.MaxValue - _sessionWireIndex - frameWidth)',
     'else if (pendingGapAxis > long.MaxValue)',
     'unrepresentable gap preserves two-channel samples and marks later indices'),
    ('exhausted-frame-guard',
     'if (_sessionWireIndex < 0 || _sessionWireIndex > long.MaxValue - frameWidth)',
     'if (_sessionWireIndex < 0 || _sessionWireIndex > long.MaxValue)',
     'exhausted index faults once instead of emitting wrapped frames'),
    ('exclusive-end-too-strict',
     'if (_sessionWireIndex < 0 || _sessionWireIndex > long.MaxValue - frameWidth)',
     'if (_sessionWireIndex < 0 || _sessionWireIndex >= long.MaxValue - frameWidth)',
     'exclusive endpoint at Int64 max is accepted once then faults'),
    ('unpositionable-sample-count',
     '_unpositionableAxisSamples = AddPackedSamples(_unpositionableAxisSamples, frameWidth);',
     '_unpositionableAxisSamples = AddPackedSamples(_unpositionableAxisSamples, 1);',
     'exhausted index faults once instead of emitting wrapped frames'),
    ('index-fault-state',
     '_state = DeviceState.Faulted;\n                                if (!_errorFired)',
     '_state = DeviceState.Streaming;\n                                if (!_errorFired)',
     'exhausted index faults once instead of emitting wrapped frames'),
    ('index-fault-event', 'if (indexFaultMessage != null) PublishError(indexFaultMessage, null);',
     'if (indexFaultMessage != null) { }', 'exhausted index faults once instead of emitting wrapped frames'),
    ('gap-total-wraps', 'if (_wireGapSamples > long.MaxValue - pendingGapAxis)',
     'if (_wireGapSamples < 0)', 'gap accounting saturates and taints index instead of wrapping'),
    ('emitted-total-wraps',
     '_sessionEmitted = AddPackedSamples(_sessionEmitted, count);\n                            _sessionWireIndex += count;\n                        }\n                    }\n                    // The flat-memory law',
     '_sessionEmitted += count;\n                            _sessionWireIndex += count;\n                        }\n                    }\n                    // The flat-memory law',
     'emitted accounting saturates and taints index instead of wrapping'),
    ('sum-window-epoch', '                    SumWindowsEmitted = 0;\n', '',
     'SUM counters and last value reset before a new session'),
    ('sum-value-epoch', '                    LastSumWindow = 0;\n', '',
     'SUM counters and last value reset before a new session'),
    ('timestamp-overflow-unchecked',
     'if (maxGap < minGap || maxGap > long.MaxValue)\n                        timestampUnusable = true;\n                    else\n                    {\n                        gapReal = (long)minGap;',
     'if (maxGap < minGap)\n                        timestampUnusable = true;\n                    else\n                    {\n                        gapReal = minGap > long.MaxValue ? 0 : (long)minGap;',
     'out-of-range non-sentinel timestamp is untrusted'),
    ('timestamp-saturation-sentinel', '&& info.TimestampUs != ulong.MaxValue;', '&& true;',
     'saturated timestamp sentinel is never measured'),
    ('timestamp-lower-open-bound', 'Math.Floor((elapsedUs - 1m) * rate / 1000000m) + 1m',
     'Math.Floor((elapsedUs - 1m) * rate / 1000000m)', 'quantized timestamp one-sample gap'),
    ('timestamp-upper-open-bound', 'Math.Ceiling((elapsedUs + 1m) * rate / 1000000m) - 1m',
     'Math.Ceiling((elapsedUs + 1m) * rate / 1000000m)', 'quantized timestamp exact contiguous'),
    ('timestamp-upper-not-lower', 'gapReal = (long)minGap;', 'gapReal = (long)maxGap;',
     'quantized timestamp ambiguous minimum gap'),
    ('timestamp-ambiguity-unmarked', 'measured = minGap == maxGap;', 'measured = true;',
     'quantized timestamp ambiguous contiguous'),
    ('timestamp-equal-rejected', 'if (info.TimestampUs < _prevDataT || fs < 1',
     'if (info.TimestampUs <= _prevDataT || fs < 1', '20k integer timestamp oracle and conservative bounds'),
    ('timestamp-quantized-warning', 'timestamp resolution allows multiple grid gaps;', 'timestamp certain;',
     'quantized timestamp ambiguity is named'),
    ('timestamp-lower-bound-label', 'lower bound from timestamp resolution', 'exact timestamp',
     'quantized timestamp gap uses a labelled lower bound'),
    ('timestamp-stale-baseline', '_prevDataTValid = false; // never compare a later packet to a non-adjacent/invalid timestamp',
     '_prevDataTValid = true; // mutant stale comparison',
     'missing middle timestamp disarms stale adjacent-time comparison'),
    ('timestamp-double-cancellation', 'decimal elapsedUs = (decimal)(info.TimestampUs - _prevDataT);',
     'decimal elapsedUs = (decimal)((double)info.TimestampUs - (double)_prevDataT);',
     'large absolute timestamps retain small integer microsecond differences'),
    ('fractional-gap-unmarked', 'fractionalGap = measured && gapReal % k != 0;', 'fractionalGap = false;',
     'fractional aggregate phase is flagged without inventing a boundary'),
    ('timestamp-warning-lost', 'timestamp missing, inconsistent or unrepresentable;', 'timestamp confirmed;',
     'unrepresentable timestamp is untrusted without discarding samples'),
)
PROTOCOL_MUTANTS = (
    ('half-range-accepted', 'if (seqDiff == 0x80000000u)', 'if (seqDiff == 0u)',
     'half-range dseq rejects whole without moving the ledger'),
    ('half-range-not-counted', 'AmbiguousSequenceDatagrams++;', 'AmbiguousSequenceDatagrams += 0;',
     'half-range dseq rejects whole without moving the ledger'),
    ('half-range-reason-lost', 'LastRejectedAmbiguous = true;', 'LastRejectedAmbiguous = false;',
     'half-range dseq rejects whole without moving the ledger'),
    ('missing-wraps', 'return int.MaxValue;\n            }\n            return current + added;',
     'return current + added;\n            }\n            return current + added;',
     'large dseq holes saturate and label both counters'),
    ('missing-flag-lost', 'saturated = true;\n                return int.MaxValue;',
     'saturated = false;\n                return int.MaxValue;',
     'large dseq holes saturate and label both counters'),
    ('pending-flag-lost', 'info.HoleBeforeDataSaturated = ledger.MissingSinceDataSaturated;',
     'info.HoleBeforeDataSaturated = false;',
     'large dseq holes saturate and label both counters'),
)
CORE_MUTANTS = (
    ('tap-estimate-not-counted', 'if (frame.SampleIndexEstimated)', 'if (false)',
     'saturated fallback marks later indices and preserves delivered samples'),
    ('tap-estimate-not-anomaly', '|| _estimatedIndexFrames > 0 || _estimatedIndexFramesSaturated;',
     '|| false;',
     'saturated fallback marks later indices and preserves delivered samples'),
)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'control', 'out'):
        ap.add_argument('--'+name, type=Path, required=True)
    a = ap.parse_args()
    control, out = a.control.resolve(), a.out.resolve()
    if out.exists() or out == ROOT or ROOT in out.parents:
        ap.error('out must be NEW and outside the checkout')
    before = hashes()
    if json.loads((control/'source-sha256.json').read_text()) != before:
        ap.error('control sources or probe differ from current checkout')
    fixture = control/'normal.bin'
    if hashlib.sha256(fixture.read_bytes()).hexdigest() != (control/'fixture.sha256').read_text().strip():
        ap.error('control fixture hash differs')
    product = control/'product'
    out.mkdir(parents=True)
    cases = ([(SOURCE,) + m for m in MUTANTS] + [(PROTOCOL,) + m for m in PROTOCOL_MUTANTS]
             + [(CORE,) + m for m in CORE_MUTANTS])
    for target, name, old, new, expected in cases:
        is_core = target == CORE
        component = 'Core' if is_core else 'Transport'
        dll = product / ('Enf.OcsFFT.' + component + '.dll')
        response = (product / ('OcsFFT.' + component + '.rsp')).read_text()
        old_output = '-out:"'+str(dll)+'"'
        if response.count(old_output) != 1: raise RuntimeError(name + ': unexpected response output')
        old_source = '"'+str(target)+'"'
        if response.count(old_source) != 1: raise RuntimeError(name + ': response source is not unique')
        original = target.read_text(encoding='utf-8-sig')
        if original.count(old) != 1:
            raise RuntimeError(name + ': bad mutation anchor')
        folder = out/name
        folder.mkdir()
        source = folder/target.name
        source.write_text(original.replace(old, new, 1), encoding='utf-8-sig')
        binary, mrsp = folder/dll.name, folder/'mutant.rsp'
        mrsp.write_text(response.replace(old_source, '"'+str(source)+'"', 1)
                        .replace(old_output, '-out:"'+str(binary)+'"', 1))
        build = subprocess.run([str(a.dotnet), str(a.csc), '-noconfig', '@'+str(mrsp)], cwd=ROOT,
                               text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (folder/'build.log').write_text(build.stdout)
        if build.returncode or not binary.is_file():
            raise RuntimeError(name + ': compile failure is not a catch')
        for f in ('Enf.OcsFFT.Core.dll', 'Enf.OcsFFT.Transport.dll', 'Enf.OcsFFT.Licensing.dll',
                  'AdcTimelineProbe.exe', 'AdcTimelineProbe.runtimeconfig.json'):
            if f != dll.name: shutil.copyfile(product/f, folder/f)
        result = subprocess.run([str(a.dotnet), str(folder/'AdcTimelineProbe.exe'), str(fixture)],
                                cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        (folder/'result.log').write_text(result.stdout)
        if result.returncode != 1 or 'FAIL '+expected not in result.stdout:
            raise RuntimeError(name + ': expected assertion did not fail')
        print('CAUGHT '+name, flush=True)
    if before != hashes():
        raise RuntimeError('source changed during mutants')
    print('Timeline mutations: %d/%d caught (synthetic).' % (len(cases), len(cases)))


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
        print('SETUP/TEST ERROR: ' + str(exc), file=sys.stderr)
        sys.exit(2)
