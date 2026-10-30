#!/usr/bin/env python3
"""Selected in-memory static mutants, not behavioral or hardware tests."""
from check_contract import check, extract, read_sources


def mutate(sources, key, old, new, method=None):
    result = dict(sources)
    text = result[key]
    target = extract(text, method) if method else text
    count = target.count(old)
    if count != 1: raise ValueError('%s anchor %r count=%d' % (key, old, count))
    changed = target.replace(old, new, 1)
    result[key] = text.replace(target, changed, 1) if method else changed
    return result


def main():
    source = read_sources()
    errors = check(source)
    if errors:
        print('Healthy contract failed:', errors)
        return 1
    take = 'internal static double[] TryTakeMsoScratch('
    rent = 'internal static double[] RentMsoScratch('
    release = 'internal static void ReturnMsoScratch('
    snap = 'private static bool TrySnapshotScopeTap('
    cases = [
        ('idle capacity', 'hub', 'MaxRetainedMsoScratchSamples = 65536;', 'MaxRetainedMsoScratchSamples = 90000;', None),
        ('physical slot count', 'hub', 'new double[ChannelCatalog.AnalogInputCount][];', 'new double[1][];', None),
        ('oversize preflight', 'hub', 'if (samples > MaxRetainedMsoScratchSamples) return null;', 'if (false) return null;', take),
        ('exclusive take', 'hub', 'Interlocked.Exchange(ref _msoScratch[channel], null)', '_msoScratch[channel]', take),
        ('exact size', 'hub', 'buffer.Length == samples', 'buffer.Length >= samples', take),
        ('exact miss allocation', 'hub', '?? new double[samples]', '?? new double[samples / 2]', rent),
        ('oversize return', 'hub', 'buffer == null || buffer.Length > MaxRetainedMsoScratchSamples', 'buffer == null', release),
        ('single returned slot', 'hub', 'Interlocked.CompareExchange(ref _msoScratch[channel], buffer, null)', '_msoScratch[channel] = buffer', release),
        ('ring bound', 'window', 'Math.Min(maxSamples, ScopeTapChannel.RingCapacity)', 'maxSamples', snap),
        ('preparation', 'window', 'ScopeTapHub.TryTakeMsoScratch(i, snapshotCapacity)', 'null', snap),
        ('lazy miss', 'window', 'if (buf == null)', 'if (false)', snap),
        ('wrong-sized rent', 'window', 'ScopeTapHub.RentMsoScratch(c, snapshotCapacity)', 'ScopeTapHub.RentMsoScratch(c, 1)', snap),
        ('miss not tracked', 'window', 'buffers[c] = buf;', 'buffers[c] = null;', snap),
        ('stamp not captured', 'window', 'out windowId, out snapshotVersions[c]);', 'out windowId, out ignored);', snap),
        ('counts lost', 'window', 'counts[c] = got;', 'counts[c] = 0;', snap),
        ('channel validation', 'window', 'IsMsoSnapshotCurrent(snapshotVersions[c])', 'PretendCurrent(snapshotVersions[c])', snap),
        ('initial header check', 'window', '// Every header update creates a new immutable object. A change\n                // while copying channels is refused, even if each copy was safe.\n                if (!object.ReferenceEquals(header, ScopeTapHub.Current))', '// Every header update creates a new immutable object. A change\n                // while copying channels is refused, even if each copy was safe.\n                if (false)', snap),
        ('epoch checks', 'window', 'if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)\n                {\n                    refusal = \"Scope Tap subscription changed during snapshot; wait and retry.\";\n                    return false;\n                }\n                // Each channel is locked separately.', 'if (false)\n                {\n                    refusal = \"Scope Tap subscription changed during snapshot; wait and retry.\";\n                    return false;\n                }\n                // Each channel is locked separately.', snap),
        ('post-trim header', 'window', '// Trimming can itself take time. A header or subscriber\n                // change during it must not escape the shared-identity guard.\n                if (!object.ReferenceEquals(header, ScopeTapHub.Current))', '// Trimming can itself take time. A header or subscriber\n                // change during it must not escape the shared-identity guard.\n                if (false)', snap),
        ('post-trim epoch', 'window', 'if (subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch)\n                {\n                    refusal = \"Scope Tap subscription changed during snapshot; wait and retry.\";\n                    return false;\n                }\n                if (!MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)) return false;', 'if (false)\n                {\n                    refusal = \"Scope Tap subscription changed during snapshot; wait and retry.\";\n                    return false;\n                }\n                if (!MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)) return false;', snap),
        ('trim length', 'window', 'var trimmed = new double[got];', 'var trimmed = new double[buf.Length];', snap),
        ('trim copy', 'window', 'Array.Copy(buf, 0, trimmed, 0, got);', 'Array.Copy(buf, 0, trimmed, 0, got - 1);', snap),
        ('sparse guard', 'window', 'if (!MsoTapSnapshotGuard.TrySelect(slots, out analog, out refusal)) return false;', 'if (!PretendSelect(slots, out analog, out refusal)) return false;', snap),
        ('position guard', 'window', 'if (differentEnds)', 'if (false)', snap),
        ('returned ownership', 'window', 'if (object.ReferenceEquals(slots[i], buffers[i])) buffers[i] = null;', 'buffers[i] = null;', snap),
        ('published flag', 'window', 'published = true;', 'published = false;', snap),
        ('failure out reset', 'window', 'if (!published) { analog = null; sampleRateHz = 0.0; }', 'if (!published) { }', snap),
        ('release in finally', 'window', 'ScopeTapHub.ReturnMsoScratch(i, buffers[i]);', 'IgnoreRelease();', snap),
        ('runner count', 'runner', 'scratchPassed < 17', 'scratchPassed < 0', None),
        ('runner registration', 'runner', 'MsoScratchBufferChecks.Run(out scratchFailed)', 'IgnoreChecks(out scratchFailed)', None),
        ('concurrent lease regression', 'scratch_tests', '9600 concurrent rent/write/return cycles never share a live buffer', 'concurrent test removed', None),
        ('ownership regression', 'coherence_tests', 'published full-length rows stay independent of later snapshots and feeds', 'ownership test removed', None),
        ('frozen reference', 'baseline', 'refusal = null;', 'refusal = "changed";', 'internal static bool Baseline('),
        ('independent seam oracle', 'perf', 'CheckSeamOracle(', 'NoSeamOracle(', 'private static int CheckSeams('),
        ('paced producer measurement', 'perf', 'Paced(run, variant, 49152, 160, 1920, 1000)', 'IgnorePaced()', None),
        ('project framework', 'project', '<TargetFramework>net472</TargetFramework>', '<TargetFramework>net10.0</TargetFramework>', None),
    ]
    killed = invalid = 0
    for name, key, old, new, method in cases:
        try:
            if check(mutate(source, key, old, new, method), verify_generated=False): killed += 1
            else: print('SURVIVED:', name)
        except Exception as ex:
            invalid += 1
            print('INVALID:', name, repr(ex))
    ok = killed == len(cases) and invalid == 0
    print('MSO SCRATCH STATIC GUARDS %s: %d/%d (%d invalid)' %
          ('PASS' if ok else 'FAIL', killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == '__main__':
    raise SystemExit(main())
