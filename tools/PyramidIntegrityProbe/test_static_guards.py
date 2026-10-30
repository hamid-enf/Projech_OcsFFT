#!/usr/bin/env python3
"""Selected in-memory mutations of the PYR-I structural guard (not runtime tests)."""
from pathlib import Path
import sys
from check_contract import read_sources, check
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'CaptureGapProbe'))
from check_scope_stub import extract_method


def mutate(source, key, before, after, method=None, all_matches=False):
    data = dict(source); text = data[key]
    target = extract_method(text, method) if method else text
    count = target.count(before)
    if count < 1 or (not all_matches and count != 1):
        raise ValueError('missing/ambiguous anchor %s / %r (%d)' % (key, before, count))
    altered = target.replace(before, after) if all_matches else target.replace(before, after, 1)
    data[key] = text.replace(target, altered, 1) if method else altered
    return data


def main():
    source = read_sources(); faults = check(source)
    if faults: print('Baseline guard failed:', faults); return 1
    view = 'public bool MatchesWindowSeams('
    request = 'public CapturePyramidSlotState Request('
    acquire = 'public bool TryAcquire('
    build = 'private void Build(BuildJob job)'
    retire = 'private void RetireCurrent()'
    draw = 'private void DrawFileZoom('
    preview = 'private bool TryDrawFileZoomPyramid('
    window = 'private void SetFileMeasurementWindow('
    cases = [
        ('start bound', 'view', 'startIndex < 0', 'false', view, False),
        ('length bound', 'view', 'length < 0', 'false', view, False),
        ('null list', 'view', 'relativeSeams == null', 'false', view, False),
        ('comparison cancellation', 'view', 'cancellationToken.ThrowIfCancellationRequested()', 'NoCancel()', view, True),
        ('strict start edge', 'view', 'FirstSeamAfter(startIndex)', 'FirstSeamAtOrAfter(startIndex, 0)', view, False),
        ('periodic comparison checkpoint', 'view', '(i & 4095) == 0', 'false', view, False),
        ('distinct interior input', 'view', 'seam <= previous || seam >= length', 'false', view, False),
        ('actual seam identity', 'view', '_seams[next] >= end || _seams[next] != startIndex + seam', 'false', view, False),
        ('mismatch result', 'view', 'equal = false', 'equal = true', view, False),
        ('advance comparison', 'view', 'else next++', 'else next += 0', view, False),
        ('extra snapshot seams', 'view', 'return equal && (next >= _seams.Length || _seams[next] >= end)', 'return equal', view, False),
        ('lease forwards token', 'slot', '_view.MatchesWindowSeams(startIndex, length, relativeSeams, _token)', '_view.MatchesWindowSeams(startIndex, length, relativeSeams)', view, False),
        ('lease cancellation', 'slot', '_token.ThrowIfCancellationRequested()', 'NoCancel()', view, True),
        ('request reference', 'slot', '!object.ReferenceEquals(_ownerSamples, samples)', 'false', request, False),
        ('request retires', 'slot', 'RetireCurrent()', 'KeepStale()', request, False),
        ('request source stored', 'slot', '_ownerSamples = samples', '_ownerSamples = null', request, False),
        ('job source captured', 'slot', 'Owner = owner, Samples = samples', 'Owner = owner, Samples = null', request, False),
        ('acquire null owner', 'slot', 'owner == null', 'false', acquire, False),
        ('acquire identity', 'slot', '!object.ReferenceEquals(_ownerSamples, owner.Samples)', 'false', acquire, False),
        ('acquire retires leases', 'slot', 'RetireCurrent()', 'KeepStale()', acquire, False),
        ('build original source', 'slot', '!object.ReferenceEquals(job.Owner.Samples, job.Samples)', 'false', build, True),
        ('build owner retained', 'slot', 'object.ReferenceEquals(_owner, job.Owner)', 'true', build, False),
        ('build source retained', 'slot', 'object.ReferenceEquals(_ownerSamples, job.Samples)', 'true', build, False),
        ('build changed guard', 'slot', '!_disposed && sameIdentity && !sourceChanged', '!_disposed && sameIdentity', build, False),
        ('discard source released', 'slot', '_owner = null; _ownerSamples = null', '_owner = null', build, False),
        ('retirement source cleared', 'slot', '_owner = null; _ownerSamples = null', '_owner = null', retire, False),
        ('window provenance owner', 'scope', 'CaptureData windowOwner = _loadedCapture', 'CaptureData windowOwner = null', draw, False),
        ('window source guard', 'scope', '!object.ReferenceEquals(windowSource, windowOwner.Samples)', 'false', draw, True),
        ('window rate guard', 'scope', 'fs != _deepWindowFileRate', 'false', draw, False),
        ('ledger validation', 'scope', 'CaptureGapBoundaries.ForWindow(', 'IgnoreLedger(', draw, False),
        ('compare current seam list', 'scope', 'TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,', 'TryDrawFileZoomPyramid(windowOwner, data, null, windowFileStart,', draw, False),
        ('attempt window binding', 'scope', 'TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,', 'TryDrawFileZoomPyramid(windowOwner, _deepWindow[0], windowSource, _deepWindowFileStart,', draw, False),
        ('attempt rate binding', 'scope', 'selectedFileStart, length, fs, seams, out pyramidNote', 'selectedFileStart, length, windowOwner.SampleRateHz, seams, out pyramidNote', draw, False),
        ('attempt source recaptured', 'scope', 'string pyramidNote;', 'windowSource = _deepWindowFileSamples; string pyramidNote;', draw, False),
        ('attempt and publication full rate', 'scope', '|| !_deepWindowFullRate || _deepWindowFileStart != windowFileStart', '|| false || _deepWindowFileStart != windowFileStart', preview, True),
        ('fallback owner', 'scope', '!object.ReferenceEquals(_loadedCapture, windowOwner)', 'false', draw, False),
        ('fallback array', 'scope', '!object.ReferenceEquals(_deepWindow[0], data)', 'false', draw, False),
        ('fallback origin', 'scope', '_deepWindowFileStart != windowFileStart', 'false', draw, False),
        ('fallback rate', 'scope', 'windowOwner.SampleRateHz != fs', 'false', draw, False),
        ('direct interruption warning', 'scope', 'windowOwner.Interrupted', 'false', draw, False),
        ('snapshot seams checked', 'scope', 'lease.MatchesWindowSeams(start, length, seams)', 'true', preview, False),
        ('mismatch retirement', 'scope', '_fileZoomPyramid.Retire();\n                    note = "Pyramid preview seams changed', 'KeepStale();\n                    note = "Pyramid preview seams changed', preview, False),
        ('publication owner', 'scope', 'if (lease.IsRetired || !object.ReferenceEquals(_loadedCapture, owner)', 'if (lease.IsRetired || false', preview, False),
        ('publication window', 'scope', '!object.ReferenceEquals(_deepWindow[0], window) || !_deepWindowFullRate ||', 'false || !_deepWindowFullRate ||', preview, False),
        ('publication origin', 'scope', '!object.ReferenceEquals(_deepWindow[0], window) || !_deepWindowFullRate || _deepWindowFileStart != windowFileStart', '!object.ReferenceEquals(_deepWindow[0], window) || !_deepWindowFullRate || false', preview, False),
        ('publication source', 'scope', '!object.ReferenceEquals(_deepWindowFileSamples, windowSource) || !object.ReferenceEquals(owner.Samples, windowSource)', 'false || !object.ReferenceEquals(owner.Samples, windowSource)', preview, False),
        ('publication rate', 'scope', 'owner.SampleRateHz != fs || _deepWindowFileRate != fs || !_zoomOn', 'false || _deepWindowFileRate != fs || !_zoomOn', preview, False),
        ('interruption metadata', 'scope', '(lease.Interrupted || owner.Interrupted)', 'lease.Interrupted', preview, False),
        ('window stores source', 'scope', '_deepWindowFileSamples = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.Samples : null', '_deepWindowFileSamples = null', window, False),
        ('window stores rate', 'scope', '_deepWindowFileRate = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.SampleRateHz : 0', '_deepWindowFileRate = 0', window, False),
        ('live cleanup', 'scope', '_deepWindowFileSamples = null; _deepWindowFileRate = 0;', 'IgnoreCleanup();', 'private void BeginLiveView()', False),
        ('buffer cleanup', 'scope', '_deepWindowFileSamples = null; _deepWindowFileRate = 0;', 'IgnoreCleanup();', 'private void ResetDisplayBuffers()', False),
        ('core registered', 'registry', 'PyramidIntegrityTests.Run', 'Missing.Run', None, False),
        ('core group', 'tests', 'PYR-I4:', 'REMOVED:', None, True),
        ('runner core failure', 'runner', 'result.Failed == 0', 'true', None, False),
        ('runner minimum', 'runner', 'minimum = { 11, 7, 4, 5, 6, 6 }', 'minimum = { 0, 0, 0, 0, 0, 0 }', None, False),
        ('runner fake oracle stress', 'runner', 'i7 >= 10 && i8 >= 17 && fakeFailures == 0 && oracle == 5000 && stress == 120', 'true', None, False),
        ('oracle categories', 'oracle', 'outsideOnly < 100', 'outsideOnly < 0', None, False),
        ('oracle expected comparison', 'oracle', 'expectedMatch = false', 'expectedMatch = true', None, False),
        ('stress stale lease', 'stress', 'slot.TryAcquire(data, out old)', 'false', None, False),
        ('stress overlap', 'stress', 'overlap != 0', 'false', None, False),
        ('attempt test hook', 'generator', 'beforeAttempt()', 'NoHook()', None, False),
        ('publication test hook', 'generator', 'beforePublish()', 'NoHook()', None, False),
        ('fixture field', 'fixture', 'BeforePyramidPublish', 'NoHook', None, False),
        ('fake source change', 'fake', 'data.Samples = NewSamples()', 'Ignored()', None, True),
        ('fixture project link', 'project', '../LazyCaptureProbe/ScopeChecks.generated.cs', '../Missing.cs', None, False),
    ]
    killed = invalid = 0
    for label, key, before, after, method, all_matches in cases:
        try:
            if check(mutate(source, key, before, after, method, all_matches)): killed += 1
            else: print('SURVIVED:', label)
        except Exception as ex:
            invalid += 1; print('INVALID:', label, repr(ex))
    total = len(cases); ok = killed == total and invalid == 0
    print('PYRAMID INTEGRITY STATIC GUARD PROBES %s: %d/%d (%d invalid)' %
          ('PASS' if ok else 'FAIL', killed, total, invalid))
    return 0 if ok else 1


if __name__ == '__main__': raise SystemExit(main())
