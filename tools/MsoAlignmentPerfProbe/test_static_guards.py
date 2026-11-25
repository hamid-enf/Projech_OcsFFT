#!/usr/bin/env python3
"""In-memory structural mutants; these are not behavioral or hardware tests."""
from check_contract import read_sources, check, extract


def mutate(sources, key, old, new, method=None):
    result = dict(sources)
    text = result[key]
    target = extract(text, method) if method else text
    count = target.count(old)
    if count != 1:
        raise ValueError('%s anchor %r count=%d' % (key, old, count))
    changed = target.replace(old, new, 1)
    result[key] = text.replace(target, changed, 1) if method else changed
    return result


def main():
    source = read_sources()
    errors = check(source)
    if errors:
        print('Baseline contract failed:', errors)
        return 1
    align = 'public static MixedCapture AlignStreams('
    native = 'private static void ProjectAnalogOnNativeGrid('
    interp = 'private static double InterpolateAnalog('
    many = 'private static void ProjectSlowAnalogMany('
    live = 'public static bool TryAlign('
    cases = [
        ('exact equal rates', 'mixed', 'analogSampleRateHz == digitalSampleRateHz', 'Math.Abs(analogSampleRateHz - digitalSampleRateHz) < 1e-6', align),
        ('fast bound', 'mixed', 'int cap = Math.Min(maxSamples, fastLength);', 'int cap = Math.Max(maxSamples, fastLength);', align),
        ('slow length bound', 'mixed', 'slowGrid.AvailableTicks(slowLength, cap)', 'slowGrid.AvailableTicks(slowLength, maxSamples)', align),
        ('finite span', 'mixed', 'EnsureFiniteTimeSpan(commonFs, n);', 'IgnoreTime(commonFs, n);', align),
        ('allocation', 'mixed', 'var alignedWords = new uint[n];', 'var alignedWords = digitalWords;', align),
        ('equal word copy', 'mixed', 'Array.Copy(digitalWords, alignedWords, n);', '// Array.Copy(digitalWords, alignedWords, n);', align),
        ('equal analog arithmetic', 'mixed', 'Array.Copy(digitalWords, alignedWords, n);\n                    ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);', 'Array.Copy(digitalWords, alignedWords, n);\n                    UnsafeCopy();', align),
        ('slow digital cursor', 'mixed', 'cursor.Next(false, out dIdx, out unused);', 'dIdx = i;', align),
        ('slow digital clamp', 'mixed', 'if (dIdx >= digitalWords.Length) dIdx = digitalWords.Length - 1;', 'IgnoreClamp();', align),
        ('slow digital word', 'mixed', 'alignedWords[i] = digitalWords[dIdx];', 'alignedWords[i] = digitalWords[i];', align),
        ('future count', 'mixed', 'if (aCount > 4)', 'if (aCount > 9)', align),
        ('future fallback', 'mixed', 'ProjectSlowAnalogMany(analogChannels, alignedAnalog, digitalWords, alignedWords, aMinLen, n, cursor);', 'IgnoreMany();', align),
        ('analog cursor', 'mixed', 'cursor.Next(true, out aIdx, out frac);', 'aIdx = i;', align),
        ('analog final hold', 'mixed', 'if (aIdx >= aMinLen - 1) { aIdx = aMinLen - 1; frac = 0.0; }', 'IgnoreHold();', align),
        ('analog next clamp', 'mixed', 'int aNext = aIdx + 1 < aMinLen ? aIdx + 1 : aIdx;', 'int aNext = aIdx + 1;', align),
        ('channel zero', 'mixed', 'o0[i] = InterpolateAnalog(a0[aIdx], a0[aNext], frac);', 'o0[i] = 0;', align),
        ('channel one', 'mixed', 'o1[i] = InterpolateAnalog(a1[aIdx], a1[aNext], frac);', 'o1[i] = 0;', align),
        ('channel two', 'mixed', 'o2[i] = InterpolateAnalog(a2[aIdx], a2[aNext], frac);', 'o2[i] = 0;', align),
        ('channel three', 'mixed', 'o3[i] = InterpolateAnalog(a3[aIdx], a3[aNext], frac);', 'o3[i] = 0;', align),
        ('faster digital word', 'mixed', 'alignedWords[i] = digitalWords[i];', 'alignedWords[i] = 0;', align),
        ('native next sample', 'mixed', 'input[i + 1 < minimumLength ? i + 1 : i]', 'input[i]', native),
        ('native signed zero', 'mixed', 'output[i] = InterpolateAnalog(v0, v1, 0.0);', 'output[i] = v0;', native),
        ('overflow subtraction', 'mixed', 'double delta = v1 - v0;', 'double delta = v0 - v1;', interp),
        ('overflow guard', 'mixed', 'double.IsInfinity(delta)', 'false', interp),
        ('overflow convex form', 'mixed', 'v0 * (1.0 - frac) + v1 * frac', 'v0 + delta * frac', interp),
        ('fallback cursor', 'mixed', 'cursor.Next(true, out index, out fraction);', 'IgnoreCursor();', many),
        ('fallback hold', 'mixed', 'if (index >= minimumLength - 1)', 'if (false)', many),
        ('fallback channels', 'mixed', 'for (int c = 0; c < destination.Length; c++)', 'for (int c = 0; c < 4; c++)', many),
        ('fallback words', 'mixed', 'alignedWords[i] = words[i];', 'alignedWords[i] = 0;', many),
        ('live shape guard', 'live', 'MsoTapSnapshotGuard.TrySelect(', 'PretendSelect(', live),
        ('live numeric guard', 'live', 'if (!IsFinite(value))', 'if (false)', live),
        ('live output guard', 'live', 'TryValidateAligned(aligned, out reason)', 'true', live),
        ('self-test signed zero', 'tests', 'NativeGridSignedZero(true); NativeGridSignedZero(false);', 'NativeGridSignedZero(true);', None),
        ('self-test minimum', 'time_runner', 'msoChecks < 62', 'msoChecks < 54', None),
        ('paired legacy input', 'runner', 'Run(LegacyAlignment.AlignStreams, a, af, d, df, lanes, limit)', 'Run(MixedCapture.AlignStreams, a, af, d, df, lanes, limit)', 'private static void Compare('),
        ('concurrent test', 'runner', 'Parallel.For(0, 64', 'Parallel.For(0, 0', None),
        ('frozen reference', 'legacy', 'Frozen test-only MSO alignment', 'Modified MSO alignment', None),
        ('frozen live guard', 'legacy_live', 'Frozen test-only Live guard', 'Modified Live guard', None),
        ('project core reference', 'project', '../../OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj', '../../missing.csproj', None),
        ('project framework', 'project', '<TargetFramework>net472</TargetFramework>', '<TargetFramework>net10.0</TargetFramework>', None),
        ('oracle exact rate', 'oracle', 'value.as_integer_ratio()', '(1, 1)', None),
        ('oracle digital words', 'oracle', 'actual_word != expected_word', 'False', None),
        ('oracle current core', 'oracle_runner', 'MixedCapture.AlignStreams(new[] { a }, af, d, df, 16, limit, out note)', 'IgnoreAlignment()', None),
    ]
    killed = invalid = 0
    for name, key, old, new, method in cases:
        try:
            if check(mutate(source, key, old, new, method)): killed += 1
            else: print('SURVIVED:', name)
        except Exception as ex:
            invalid += 1
            print('INVALID:', name, repr(ex))
    ok = killed == len(cases) and invalid == 0
    print('MSO ALIGNMENT STATIC GUARD %s: %d/%d (%d invalid)' %
          ('PASS' if ok else 'FAIL', killed, len(cases), invalid))
    return 0 if ok else 1


if __name__ == '__main__':
    raise SystemExit(main())
