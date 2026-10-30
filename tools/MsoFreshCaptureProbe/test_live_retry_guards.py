#!/usr/bin/env python3
"""Mutate retry-contract pins in memory; no project source is rewritten."""
import importlib.util
from pathlib import Path
import sys

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('live_retry_contract', str(HERE / 'check_live_retry_contract.py'))
contract = importlib.util.module_from_spec(spec)
spec.loader.exec_module(contract)


def mutate(source, key, old, new, method=None, occurrence=0):
    result = dict(source); text = result[key]
    if method:
        body = contract.extract(text, method)
        if body.count(old) <= occurrence: raise ValueError('missing method anchor')
        pos = body.find(old)
        for _ in range(occurrence): pos = body.find(old, pos + len(old))
        replacement = body[:pos] + new + body[pos + len(old):]
        if text.count(body) != 1: raise ValueError('method body not unique')
        result[key] = text.replace(body, replacement, 1)
    else:
        if text.count(old) != 1: raise ValueError('anchor not unique')
        result[key] = text.replace(old, new, 1)
    return result


def main():
    source = contract.read_sources()
    errors = contract.check(source)
    if errors:
        print('MSO LIVE RETRY CONTROL FAIL:', errors); return 1
    retry = 'private static bool TryRetryLiveScopeTap('
    capture = 'private void RunCapturePass('
    cases = [
        ('rolling mode', 'window', '!string.Equals(plannedHeader.Mode, "rolling", StringComparison.Ordinal)', 'false', retry, 0),
        ('positive depth', 'window', 'maxSamples <= 0', 'false', retry, 0),
        ('upper depth', 'window', 'maxSamples > ScopeTapHub.MaxRetainedMsoScratchSamples', 'false', retry, 0),
        ('changed-only reason', 'window', 'refusal != "Scope Tap channel state changed during snapshot; wait and retry."', 'false', retry, 0),
        ('position-only reason', 'window', 'refusal != "Scope Tap channel feed positions differ; relative channel alignment is unknown."', 'false', retry, 0),
        ('header before', 'window', '!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current)', 'false', retry, 0),
        ('header after', 'window', '!object.ReferenceEquals(plannedHeader, ScopeTapHub.Current)', 'false', retry, 1),
        ('subscriber before', 'window', 'plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch', 'false', retry, 0),
        ('subscriber after', 'window', 'plannedEpoch != ScopeTapHub.MsoSubscriptionEpoch', 'false', retry, 1),
        ('boundary before', 'window', 'plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch', 'false', retry, 0),
        ('boundary after', 'window', 'plannedBoundaryEpoch != ScopeTapHub.MsoBoundaryEpoch', 'false', retry, 1),
        ('failure clears rows', 'window', 'analog = null; sampleRateHz = 0.0;', 'sampleRateHz = 0.0;', retry, 0),
        ('strict call', 'window', 'TrySnapshotScopeTap(maxSamples, out analog, out sampleRateHz, out refusal, stamp)', 'UnknownSnapshot(maxSamples, out analog, out sampleRateHz, out refusal)', retry, 0),
        ('scope manual gate', 'window', 'isLiveTick && TryRetryLiveScopeTap(tapDepth', 'TryRetryLiveScopeTap(tapDepth', capture, 0),
        ('initial manual gate', 'window', 'if (!hasTap && isLiveTick)', 'if (!hasTap)', capture, 0),
        ('fresh manual gate', 'window', 'if (!hasTap && isLiveTick)', 'if (!hasTap)', capture, 1),
        ('scope boundary captured', 'window', 'onlyBoundaryEpoch, ref onlyTap', '0L, ref onlyTap', capture, 0),
        ('initial boundary captured', 'window', 'initialBoundaryEpoch, ref tapAnalog', '0L, ref tapAnalog', capture, 0),
        ('fresh boundary captured', 'window', 'freshBoundaryEpoch, ref freshTap', '0L, ref freshTap', capture, 0),
        ('clear boundary', 'hub', 'ScopeTapHub.AdvanceMsoBoundaryEpoch();', 'GC.KeepAlive(null);', 'internal void Clear(long runId)', 0),
        ('gap boundary', 'hub', 'ScopeTapHub.AdvanceMsoBoundaryEpoch();', 'GC.KeepAlive(null);', 'internal bool NoteGapStamped(', 0),
        ('feed-state boundary', 'hub', 'ScopeTapHub.AdvanceMsoBoundaryEpoch();', 'GC.KeepAlive(null);', 'internal bool CopyInStamped(', 0),
        ('uncertainty boundary', 'hub', 'ScopeTapHub.AdvanceMsoBoundaryEpoch();', 'GC.KeepAlive(null);', 'internal bool MarkFrontEndUnverifiedStamped(', 0),
        ('atomic boundary read', 'hub', 'get { return Interlocked.Read(ref _msoBoundaryEpoch); }', 'get { return 0; }', None, 0),
        ('atomic boundary advance', 'hub', 'Interlocked.Increment(ref _msoBoundaryEpoch);', 'GC.KeepAlive(null);', None, 0),
        ('retry suite registration', 'runner', 'LiveRetryChecks.Run(out retryFailed)', 'IgnoreRetry(out retryFailed)', None, 0),
        ('retry suite minimum', 'runner', 'retryPassed < 45', 'retryPassed < 0', None, 0),
        ('gap regression test', 'tests', 'clear advances the boundary before any follow-up feed', 'removed', None, 0),
        ('manual regression test', 'window_tests', 'MSO-A mixed manual fresh path cannot retry', 'removed', None, 0),
        ('no reader baseline', 'perf', '"no-reader", "single", "one-retry"', '"single", "single", "one-retry"', None, 0),
        ('framework', 'perf_project', '<TargetFramework>net472</TargetFramework>', '<TargetFramework>net10.0</TargetFramework>', None, 0),
    ]
    killed = invalid = 0
    for name, key, old, new, method, occurrence in cases:
        try:
            changed = mutate(source, key, old, new, method, occurrence)
            if contract.check(changed, verify_generated=False): killed += 1
            else: print('SURVIVED:', name)
        except Exception as ex:
            invalid += 1; print('INVALID:', name, repr(ex))
    passed = killed == len(cases) and invalid == 0
    print('MSO LIVE RETRY STATIC GUARDS %s: %d/%d (%d invalid)' %
          ('PASS' if passed else 'FAIL', killed, len(cases), invalid))
    return 0 if passed else 1


if __name__ == '__main__':
    raise SystemExit(main())
