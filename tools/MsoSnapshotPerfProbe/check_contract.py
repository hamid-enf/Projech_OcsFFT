#!/usr/bin/env python3
"""Structural checks for MSO scratch ownership and snapshot ordering.

These selected pins are not a WPF, hardware, timing or exhaustive race proof.
"""
import hashlib
import importlib.util
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('mso_extract', ROOT / 'tools/CaptureGapProbe/check_scope_stub.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
extract = module.extract_method


def code(text):
    # The pinned methods contain no comment delimiters in string literals.
    return re.sub(r'/\*.*?\*/|//[^\n]*', '', text, flags=re.S)


def ordered(text, *tokens):
    position = 0
    for token in tokens:
        at = text.find(token, position)
        if at < 0: return False
        position = at + len(token)
    return True


def read_sources():
    paths = {
        'hub': 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs',
        'window': 'OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs',
        'scratch_tests': 'tools/MsoFreshCaptureProbe/MsoScratchBufferChecks.cs',
        'coherence_tests': 'tools/MsoFreshCaptureProbe/SnapshotCoherence.template',
        'runner': 'tools/MsoFreshCaptureProbe/Program.cs',
        'baseline': 'tools/MsoSnapshotPerfProbe/Baseline.cs',
        'current': 'tools/MsoSnapshotPerfProbe/Current.generated.cs',
        'perf': 'tools/MsoSnapshotPerfProbe/Program.cs',
        'project': 'tools/MsoSnapshotPerfProbe/MsoSnapshotPerfProbe.csproj',
        'window_stub': 'tools/MsoTapIntegrityProbe/WindowStubs.template',
    }
    return {name: (ROOT / path).read_text(encoding='utf-8-sig') for name, path in paths.items()}


def check(s, verify_generated=True):
    problems = []
    def need(ok, reason):
        if not ok: problems.append(reason)
    try:
        hub = code(s['hub'])
        take = code(extract(s['hub'], 'internal static double[] TryTakeMsoScratch('))
        rent = code(extract(s['hub'], 'internal static double[] RentMsoScratch('))
        release = code(extract(s['hub'], 'internal static void ReturnMsoScratch('))
        snap = code(extract(s['window'], 'private static bool TrySnapshotScopeTap('))
        need('internal const int MaxRetainedMsoScratchSamples = 65536;' in hub
             and 'new double[ChannelCatalog.AnalogInputCount][]' in hub,
             'idle scratch must be limited to one 65536-double slot per physical input')
        need(ordered(take, 'if (samples > MaxRetainedMsoScratchSamples) return null;',
                     'Interlocked.Exchange(ref _msoScratch[channel], null)',
                     'buffer != null && buffer.Length == samples ? buffer : null'),
             'preparation must exclusively take only an exact-size retained array')
        need('TryTakeMsoScratch(channel, samples) ?? new double[samples]' in rent,
             'a cache miss must allocate exactly the requested sample count')
        need(ordered(release, 'if (buffer == null || buffer.Length > MaxRetainedMsoScratchSamples) return;',
                     'Interlocked.CompareExchange(ref _msoScratch[channel], buffer, null)'),
             'return must reject oversized buffers and keep at most one exclusive lease')
        need(ordered(snap, 'int snapshotCapacity = Math.Min(maxSamples, ScopeTapChannel.RingCapacity);',
                     'var buffers = new double[chLimit][];', 'var counts = new int[chLimit];', 'try',
                     'buffers[i] = ScopeTapHub.TryTakeMsoScratch(i, snapshotCapacity);',
                     'long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;',
                     'for (int c = 0; c < chLimit; c++)', 'var buf = buffers[c];', 'if (buf == null)',
                     'buf = ScopeTapHub.RentMsoScratch(c, snapshotCapacity);', 'buffers[c] = buf;',
                     'SnapshotLatestForMso(buf, header,', 'out windowId, out snapshotVersions[c]);',
                     'counts[c] = got;', 'if (!object.ReferenceEquals(header, ScopeTapHub.Current))',
                     'if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)',
                     'IsMsoSnapshotCurrent(snapshotVersions[c])',
                     'if (!object.ReferenceEquals(header, ScopeTapHub.Current))',
                     'if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)',
                     'int got = counts[c];', 'if (got <= 0) continue;', 'var trimmed = new double[got];',
                     'Array.Copy(buf, 0, trimmed, 0, got);', 'slots[c] = trimmed;', 'slots[c] = buf;',
                     'if (!object.ReferenceEquals(header, ScopeTapHub.Current))',
                     'if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)',
                     'MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)', 'if (differentEnds)',
                     'if (object.ReferenceEquals(slots[i], buffers[i])) buffers[i] = null;',
                     'published = true;', 'return true;', 'finally',
                     'if (!published) { analog = null; sampleRateHz = 0.0; }',
                     'ScopeTapHub.ReturnMsoScratch(i, buffers[i]);'),
             'snapshot must take available scratch, copy/validate, then transfer or release owned buffers')
        need(snap.count('if (!object.ReferenceEquals(header, ScopeTapHub.Current))') == 3
             and snap.count('if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)') == 3
             and snap.count('IsMsoSnapshotCurrent(snapshotVersions[c])') == 1,
             'both shared identities must be rechecked after stamps and trimming, including every channel stamp')
        need('lock (' not in snap and 'while (' not in snap,
             'snapshot must not add a shared long lock or unbounded retry loop')
        for token in ('scratchPassed < 17', 'coherencePassed < 37', 'MsoScratchBufferChecks.Run(out scratchFailed)',
                      'MSO-S1..S7 PASS'):
            need(token in s['runner'], 'focused runner lost: ' + token)
        for token in ('9600 concurrent rent/write/return cycles never share a live buffer',
                      'a returned oversized buffer is not retained by the idle pool',
                      'a different requested depth never receives a larger or stale-size buffer'):
            need(token in s['scratch_tests'], 'scratch regression lost: ' + token)
        for token in ('published full-length rows stay independent of later snapshots and feeds',
                      'trimmed output never exposes stale scratch or changes after reuse',
                      'an interrupted snapshot returns every unexposed lease in finally',
                      'an epoch change before copying without fresh feeds cannot reuse stale data',
                      'a header change during trimming is refused before publication',
                      'a subscription change during trimming is refused before publication',
                      '1600 parallel stable snapshots return distinct, permanently owned rows',
                      'an empty trailing slot that fills during the snapshot is revalidated'):
            need(token in s['coherence_tests'], 'snapshot regression lost: ' + token)
        for token in ('ScopeTapHub.TryTakeMsoScratch', 'ScopeTapHub.RentMsoScratch', 'ScopeTapHub.ReturnMsoScratch'):
            need(token.split('.')[-1] in s['window_stub'], 'fake-window dependency missing: ' + token)
        method = extract(s['baseline'], 'internal static bool Baseline(')
        need(hashlib.sha256(method.encode('utf-8')).hexdigest() == '4bda745e89b6d281235d549665ba57293635ff30b9e43f13ed8df83a0154c2c3',
             'the frozen pre-change snapshot was modified')
        for token in ('const int cases = 2400;', 'CheckSeamOracle(', 'CheckSeams()',
                      'SnapshotBenchMethods.Baseline', 'SnapshotBenchMethods.Current',
                      'CopyInWait', 'SnapshotHold', 'PairedStable(run, 600)',
                      'Paced(run, variant, 49152, 160, 1920, 1000)',
                      'Paced(run, variant, 4096, 0, 600, 0)'):
            need(token in s['perf'], 'comparison probe lost: ' + token)
        seams = code(extract(s['perf'], 'private static int CheckSeams('))
        need('if (!CheckSeamOracle(method, depth, withGap != 0, first, last)) failed++;' in seams,
             'both implementations must be checked against the independent seam oracle')
        root = ET.fromstring(s['project'])
        need(any(x.tag == 'TargetFramework' and x.text == 'net472' for x in root.iter()),
             'comparison runner must stay net472')
        for included in ('../../OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj',
                         '../../OcsFFT_Solution/src/OcsFFT.Transport/OcsFFT.Transport.csproj',
                         '../../OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'):
            need(any(x.attrib.get('Include') == included for x in root.iter()),
                 'comparison runner missing reference: ' + included)
        if verify_generated:
            spec = importlib.util.spec_from_file_location('mso_current_snapshot', HERE / 'generate_current.py')
            generator = importlib.util.module_from_spec(spec)
            spec.loader.exec_module(generator)
            need(s['current'] == generator.generated_source(), 'current snapshot fixture is out of date')
    except (KeyError, ValueError, ET.ParseError) as ex:
        problems.append('MSO scratch structural check failed: %r' % ex)
    return problems


def main():
    try: errors = check(read_sources())
    except Exception as ex:
        print('MSO SCRATCH CONTRACT ERROR:', repr(ex), file=sys.stderr); return 1
    if errors:
        for error in errors: print('MSO SCRATCH CONTRACT FAIL:', error, file=sys.stderr)
        return 1
    print('MSO SCRATCH CONTRACT PASS (static only)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
