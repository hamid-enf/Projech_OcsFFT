#!/usr/bin/env python3
"""Selected static pins for the bounded MSO live retry; not a race proof."""
import importlib.util
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


extract = load(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "retry_contract_extract").extract_method


def code(text):
    # These pinned methods contain no comment delimiters inside string literals.
    return re.sub(r'/\*.*?\*/|//[^\n]*', '', text, flags=re.S)


def ordered(text, *tokens):
    position = 0
    for token in tokens:
        at = text.find(token, position)
        if at < 0:
            return False
        position = at + len(token)
    return True


def read_sources():
    paths = {
        "hub": "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs",
        "window": "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs",
        "runner": "tools/MsoFreshCaptureProbe/Program.cs",
        "tests": "tools/MsoFreshCaptureProbe/LiveRetry.template",
        "fixture": "tools/MsoFreshCaptureProbe/LiveRetry.generated.cs",
        "window_tests": "tools/MsoFreshCaptureProbe/WindowCases.template",
        "perf": "tools/MsoLiveRetryPerfProbe/Program.cs",
        "perf_fixture": "tools/MsoLiveRetryPerfProbe/Methods.generated.cs",
        "perf_project": "tools/MsoLiveRetryPerfProbe/MsoLiveRetryPerfProbe.csproj",
    }
    return {key: (ROOT / path).read_text(encoding="utf-8-sig") for key, path in paths.items()}


def check(s, verify_generated=True):
    problems = []
    def need(ok, message):
        if not ok: problems.append(message)
    try:
        hub = s["hub"]; window = s["window"]
        retry = code(extract(window, "private static bool TryRetryLiveScopeTap("))
        need(ordered(retry, 'plannedHeader == null',
                     '!string.Equals(plannedHeader.Mode, "rolling", StringComparison.Ordinal)',
                     'maxSamples <= 0', 'maxSamples > ScopeTapHub.MaxRetainedMsoScratchSamples',
                     'refusal != "Scope Tap channel state changed during snapshot; wait and retry."',
                     'refusal != "Scope Tap channel feed positions differ; relative channel alignment is unknown."',
                     'return false;'), "retry policy must allow only rolling, capped, two exact race reasons")
        identity = ('!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current)',
                    'plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch',
                    'plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch')
        call = 'TrySnapshotScopeTap(maxSamples, out analog, out sampleRateHz, out refusal, stamp)'
        need(ordered(retry, *identity, call, *identity, 'return success;'),
             "header, subscriber and boundary epochs must bracket the entire additional strict snapshot")
        need(all(retry.count(pin) == 2 for pin in identity) and retry.count(call) == 1,
             "one retry and two checks for each identity are required")
        need(retry.count('analog = null; sampleRateHz = 0.0;') == 6
             and len(re.findall(r'\breturn false\s*;', retry)) == 7,
             "all changed-identity refusals must clear outputs and refuse")
        need(not re.search(r'\b(for|foreach|while|lock)\s*\(', retry)
             and 'Thread.Sleep' not in retry and 'Monitor.' not in retry,
             "retry may not add loops, sleeps or shared long locks")
        need('internal const int MaxRetainedMsoScratchSamples = 65536;' in hub,
             "retry sample cap must stay 65536")
        need('get { return Interlocked.Read(ref _msoBoundaryEpoch); }' in hub
             and 'Interlocked.Increment(ref _msoBoundaryEpoch);' in hub,
             "boundary epoch must use atomic monotonic reads and increments")
        bump = 'ScopeTapHub.AdvanceMsoBoundaryEpoch();'
        rules = (
            ('internal void Clear(long runId)', ('lock (_gate)', 'unchecked { _msoSnapshotVersion++; }', bump, '_ring.RemoveHead(')),
            ('internal bool NoteGapStamped(', ('lock (_gate)', 'if (expected != null', 'unchecked { _msoSnapshotVersion++; }', bump, '_wireGapSeq++;')),
            ('internal bool CopyInStamped(', ('lock (_gate)', 'unchecked { _msoSnapshotVersion++; }',
                 'if (_msoLastSubscriptionEpoch != subscriptionEpoch', '|| !SameMsoIdentity(_msoLastFeedHeader, header)',
                 '|| !SameObservedFrontEnd(_frontEnd, frontEnd))', '{', bump, '_msoEpochStart = _written;', '}', '_ring.AddRange(chunk);')),
            ('internal bool MarkFrontEndUnverifiedStamped(', ('lock (_gate)', 'unchecked { _msoSnapshotVersion++; }', bump, '_msoEpochStart = _written;', '_frontEnd = null;')),
        )
        for signature, pins in rules:
            method = code(extract(hub, signature))
            need(method.count(bump) == 1 and ordered(method, *pins),
                 "boundary signal missing or misplaced in " + signature)
        need(code(hub).count(bump) == len(rules), "boundary should advance only at the four documented sites")
        capture = code(extract(window, "private void RunCapturePass("))
        only = code(extract(capture, 'if (mode == 1)'))
        need(ordered(only, 'long onlyTapEpoch = isLiveTick ? ScopeTapHub.MsoSubscriptionEpoch : 0L;',
                     'long onlyBoundaryEpoch = isLiveTick ? ScopeTapHub.MsoBoundaryEpoch : 0L;',
                     'TrySnapshotScopeTap(tapDepth, out onlyTap, out onlyFs, out onlyRefusal, onlyStamp)',
                     'isLiveTick && TryRetryLiveScopeTap(tapDepth, tapHdr, onlyTapEpoch,',
                     'onlyBoundaryEpoch, ref onlyTap, ref onlyFs, ref onlyRefusal, onlyStamp)',
                     'if (!object.ReferenceEquals(tapHdr, ScopeTapHub.Current))', '_capture = candidate;'),
             "scope-only retry must be live-only, keep original identities and precede publication")
        need(ordered(capture, 'long initialTapEpoch = isLiveTick ? ScopeTapHub.MsoSubscriptionEpoch : 0L;',
                     'long initialBoundaryEpoch = isLiveTick ? ScopeTapHub.MsoBoundaryEpoch : 0L;',
                     'bool hasTap = TrySnapshotScopeTap(tapAsk, out tapAnalog, out tapFs, out tapRefusal, initialStamp);',
                     'if (!hasTap && isLiveTick)', 'TryRetryLiveScopeTap(tapAsk, tapHdr, initialTapEpoch,',
                     'initialBoundaryEpoch, ref tapAnalog, ref tapFs, ref tapRefusal, initialStamp)',
                     'if (!object.ReferenceEquals(tapHdr, ScopeTapHub.Current))'),
             "initial mixed retry must be live-only and keep original identities")
        need(ordered(capture, 'ScopeTapRunHeader freshHeader = ScopeTapHub.Current;',
                     'long freshTapEpoch = isLiveTick ? ScopeTapHub.MsoSubscriptionEpoch : 0L;',
                     'long freshBoundaryEpoch = isLiveTick ? ScopeTapHub.MsoBoundaryEpoch : 0L;',
                     'hasTap = TrySnapshotScopeTap(freshAsk, out freshTap, out freshFs, out freshTapRefusal, freshStamp);',
                     'if (!hasTap && isLiveTick)', 'TryRetryLiveScopeTap(freshAsk, freshHeader, freshTapEpoch,',
                     'freshBoundaryEpoch, ref freshTap, ref freshFs, ref freshTapRefusal, freshStamp)',
                     'if (!object.ReferenceEquals(freshHeader, ScopeTapHub.Current))'),
             "fresh mixed retry must be live-only and keep fresh identities")
        need(capture.count('TryRetryLiveScopeTap(') == 3,
             "only the three reviewed live acquisition paths may call the retry")
        for token in ('LiveRetryChecks.Run(out retryFailed)', 'retryPassed < 45',
                      'windowPassed < 177', 'MSO-A1..A7 PASS'):
            need(token in s['runner'], "focused runner lost: " + token)
        for token in ('200 coordinated live retry feed/gap interleavings recover or refuse correctly',
                      'clear advances the boundary before any follow-up feed',
                      'unverified front-end marker advances the boundary before any follow-up feed',
                      'observed front-end ABA during first attempt cannot be hidden',
                      'boundary after a successful strict retry is caught by the wrapper',
                      'subscription after a successful strict retry is caught by the wrapper',
                      'header after a successful strict retry is caught by the wrapper',
                      'successfully retried rows retain ownership across later feeds and scratch reuse'):
            need(token in s['tests'], "real-hub retry regression lost: " + token)
        for token in ('MSO-A manual scope-only remains a single attempt',
                      'MSO-A triggered live cannot retry a different logical capture window',
                      'MSO-A mixed manual initial path cannot retry',
                      'MSO-A mixed initial live path retries before the LA-held fallback',
                      'MSO-A mixed live fresh path uses the retried fresh rows, not old analog',
                      'MSO-A mixed manual fresh path cannot retry'):
            need(token in s['window_tests'], "fake-window retry regression lost: " + token)
        for token in ('"no-reader", "single", "one-retry"', 'new Random(30261030)',
                      '"paced-fast", 64, 1000, 49152, 160, 3200',
                      '"paced-small", 16, 4000, 4096, 160, 3200',
                      '"saturated", 256, 0, 4096, 0, 1200', 'CopyInWait',
                      'producerTimes.Recorded, producerTimes.Count'):
            need(token in s['perf'], "fixed-wall synthetic benchmark lost: " + token)
        root = ET.fromstring(s['perf_project'])
        need(any(x.tag == 'TargetFramework' and x.text == 'net472' for x in root.iter()),
             "live retry comparison must remain net472")
        for path in ('../../OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj',
                     '../../OcsFFT_Solution/src/OcsFFT.Transport/OcsFFT.Transport.csproj',
                     '../../OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs'):
            need(any(x.attrib.get('Include') == path for x in root.iter()), "performance project missing: " + path)
        if verify_generated:
            g = load(HERE / 'check_live_retry.py', 'retry_fixture_gen')
            p = load(ROOT / 'tools/MsoLiveRetryPerfProbe/generate_methods.py', 'retry_perf_gen')
            need(s['fixture'] == g.generated_source(), "live retry fixture is out of date")
            need(s['perf_fixture'] == p.source(), "performance methods are out of date")
    except (KeyError, ValueError, ET.ParseError) as ex:
        problems.append('live retry contract failed: %r' % ex)
    return problems


def main():
    try:
        errors = check(read_sources())
    except Exception as ex:
        print('MSO LIVE RETRY CONTRACT ERROR:', repr(ex), file=sys.stderr); return 1
    if errors:
        for error in errors: print('MSO LIVE RETRY CONTRACT FAIL:', error, file=sys.stderr)
        return 1
    print('MSO LIVE RETRY CONTRACT PASS (static only)')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
