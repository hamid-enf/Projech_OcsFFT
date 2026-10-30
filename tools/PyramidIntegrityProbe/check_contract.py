#!/usr/bin/env python3
"""PYR-I source/wiring guard. Structural only; not behavior, WPF or hardware."""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'view': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidView.cs',
    'slot': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidSlot.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PyramidIntegrityTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'runner': 'tools/PyramidIntegrityProbe/Program.cs',
    'fake': 'tools/PyramidIntegrityProbe/ScopeIntegrity.cs',
    'oracle': 'tools/PyramidIntegrityProbe/SeamOracle.cs',
    'stress': 'tools/PyramidIntegrityProbe/IdentityStress.cs',
    'fixture': 'tools/LazyCaptureProbe/ScopeChecks.template',
    'generator': 'tools/LazyCaptureProbe/generate_scope_checks.py',
    'project': 'tools/PyramidIntegrityProbe/PyramidIntegrityProbe.csproj',
}


def read_sources():
    return {key: (ROOT / path).read_text(encoding='utf-8-sig') for key, path in FILES.items()}


def ordered(text, *parts):
    pos = 0
    for part in parts:
        pos = text.find(part, pos)
        if pos < 0: return False
        pos += len(part)
    return True


def check(source):
    problems = []
    def need(ok, label):
        if not ok: problems.append(label)
    try:
        view = extract_method(source['view'], 'public bool MatchesWindowSeams(')
        need(ordered(view, 'startIndex < 0', 'length < 0', 'relativeSeams == null',
                     'cancellationToken.ThrowIfCancellationRequested()', 'FirstSeamAfter(startIndex)',
                     'for (int i = 0; i < relativeSeams.Length; i++)', '(i & 4095) == 0',
                     'cancellationToken.ThrowIfCancellationRequested()', 'seam <= previous || seam >= length',
                     '_seams[next] >= end || _seams[next] != startIndex + seam', 'equal = false',
                     'else next++', 'previous = seam', 'cancellationToken.ThrowIfCancellationRequested()',
                     'return equal && (next >= _seams.Length || _seams[next] >= end)'),
             'exact, interior, cancellable seam comparison')
        slot = source['slot']
        lease = extract_method(slot, 'public bool MatchesWindowSeams(')
        need(ordered(lease, '_holder == null', '_token.ThrowIfCancellationRequested()',
                     '_view.MatchesWindowSeams(startIndex, length, relativeSeams, _token)',
                     '_token.ThrowIfCancellationRequested()', 'return same'), 'lease comparison passes cancellation')
        request = extract_method(slot, 'public CapturePyramidSlotState Request(')
        need(ordered(request, 'double[] samples = owner.Samples',
                     '!object.ReferenceEquals(_owner, owner) || !object.ReferenceEquals(_ownerSamples, samples)',
                     'RetireCurrent()', '_owner = owner', '_ownerSamples = samples', '_ready != null',
                     '_failure != null', 'samples == null', 'Samples = samples', '_job = job'),
             'request keys admission and failure by owner and sample-array identity')
        acquire = extract_method(slot, 'public bool TryAcquire(')
        need(ordered(acquire, 'owner == null', '!object.ReferenceEquals(_owner, owner)',
                     '!object.ReferenceEquals(_ownerSamples, owner.Samples)', 'RetireCurrent()', 'return false',
                     '_ready == null', '_ready.Acquire()'), 'replaced source retires old leases before reacquire')
        build = extract_method(slot, 'private void Build(BuildJob job)')
        need(ordered(build, '!object.ReferenceEquals(job.Owner.Samples, job.Samples)',
                     '_build(job.Owner, MaxAdditionalPayloadBytes, job.Source.Token)',
                     'object.ReferenceEquals(_owner, job.Owner)', 'object.ReferenceEquals(_ownerSamples, job.Samples)',
                     '!object.ReferenceEquals(job.Owner.Samples, job.Samples)', '!_disposed && sameIdentity && !sourceChanged',
                     '_ready = holder', 'changed = _changed', 'if (sameIdentity && sourceChanged)',
                     '_owner = null; _ownerSamples = null', 'job.Claim.Release()', 'changed()'),
             'worker checks original source before/after build and releases replaced identity')
        retire = extract_method(slot, 'private void RetireCurrent()')
        need(ordered(retire, '_owner = null; _ownerSamples = null', '_job.Source.Cancel()', '_ready.Retire()'),
             'retirement clears identity, cancels worker and holder')
        scope = source['scope']; draw = extract_method(scope, 'private void DrawFileZoom(')
        need(ordered(draw, 'CaptureData windowOwner = _loadedCapture', 'windowFileStart = _deepWindowFileStart',
                     'windowSource = _deepWindowFileSamples', 'windowIsLazy = IsLazyFileCapture',
                     'fs != _deepWindowFileRate', '!object.ReferenceEquals(windowSource, windowOwner.Samples)',
                     'RefuseFileZoom(', 'CaptureZoomRange.TrySelect(', 'length > MaxWindowSamples',
                     'CaptureGapBoundaries.ForWindow(windowOwner, fileCount, selectedFileStart, length)',
                     'TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,',
                     'selectedFileStart, length, fs, seams, out pyramidNote',
                     '!object.ReferenceEquals(_loadedCapture, windowOwner)', '!object.ReferenceEquals(_deepWindow[0], data)',
                     '!_deepWindowFullRate', '_deepWindowFileStart != windowFileStart', 'IsLazyFileCapture != windowIsLazy',
                     '!object.ReferenceEquals(_deepWindowFileSamples, windowSource)', 'windowOwner.SampleRateHz != fs',
                     '_deepWindowFileRate != fs', '!object.ReferenceEquals(windowSource, windowOwner.Samples)', 'RefuseFileZoom(',
                     'Array.Copy(data, start, _zoomScratch', 'SetCaptureTraceData(', 'windowOwner.Interrupted',
                     'if (pyramidNote != null)'),
             'direct and preview paths keep full ledger validation, window provenance, safe fallback and interruption')
        need(draw.count('windowSource = _deepWindowFileSamples') == 1,
             'do not recapture window source after ledger validation')
        preview = extract_method(scope, 'private bool TryDrawFileZoomPyramid(')
        need(ordered(preview, 'CaptureData owner, double[] window, double[] windowSource',
                     '!object.ReferenceEquals(_loadedCapture, owner)', '!object.ReferenceEquals(_deepWindow[0], window)',
                     '!_deepWindowFullRate', '_deepWindowFileStart != windowFileStart',
                     '!object.ReferenceEquals(_deepWindowFileSamples, windowSource)', '!object.ReferenceEquals(owner.Samples, windowSource)',
                     'owner.SampleRateHz != fs', '_deepWindowFileRate != fs',
                     '_fileZoomPyramid.Request(owner', 'TryAcquire(owner, out lease)',
                     'lease.MatchesWindowSeams(start, length, seams)', '_fileZoomPyramid.Retire()',
                     'Pyramid preview seams changed', 'return false', 'new EnvelopeBucket[budget]', 'lease.FillTrace(',
                     'lease.IsRetired', '!object.ReferenceEquals(_loadedCapture, owner)',
                     '!object.ReferenceEquals(_deepWindow[0], window)', '!_deepWindowFullRate', '_deepWindowFileStart != windowFileStart',
                     '!object.ReferenceEquals(_deepWindowFileSamples, windowSource)', '!object.ReferenceEquals(owner.Samples, windowSource)',
                     'owner.SampleRateHz != fs', '_deepWindowFileRate != fs',
                     'ScopeZoomChart.SetCaptureSparseData', '(lease.Interrupted || owner.Interrupted)',
                     'finally { if (lease != null) lease.Dispose(); }'),
             'preview matches current seams before allocation/publication and gates owner/window/source/rate')
        window = extract_method(scope, 'private void SetFileMeasurementWindow(')
        need(ordered(window, '_deepWindow[0] = view', '_deepWindowFileStart =',
                     '_deepWindowFileSamples = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.Samples : null',
                     '_deepWindowFileRate = _deepWindowFullRate && _loadedCapture != null ? _loadedCapture.SampleRateHz : 0'),
             'installed file window records its source and rate')
        for sig in ('private void BeginLiveView()', 'private void ResetDisplayBuffers()'):
            need('_deepWindowFileSamples = null; _deepWindowFileRate = 0;' in extract_method(scope, sig),
                 'window provenance released on ' + sig)
        need('PyramidIntegrityTests.Run' in source['registry'], 'registered Core suite')
        for i in range(1, 7): need('PYR-I%d:' % i in source['tests'], 'Core group I%d' % i)
        for token in ('minimum = { 11, 7, 4, 5, 6, 6 }', 'result.Failed == 0',
                      'i7 >= 10 && i8 >= 17 && fakeFailures == 0 && oracle == 5000 && stress == 120',
                      'PYR-I1..I8 PASS', 'Environment.SetEnvironmentVariable("TMPDIR", oldTmpDir)'):
            need(token in source['runner'], 'runner gate: ' + token)
        for token in ('NoBridge(', 'GapsTruncated = true', 'Recovered = true', 'BeforePyramidPublish',
                      'data.SampleRateHz = 20', 'data.Samples = NewSamples()', 'scope.BeginLive()', 'BeforePyramidAttempt'):
            need(token in source['fake'], 'fake coverage: ' + token)
        for token in ('const int cases = 5000', 'var original = new bool[n + 1]', 'expectedMatch = false',
                      'actual[i] != expectedRelative[i]', 'outsideOnly < 100'):
            need(token in source['oracle'], 'independent grid oracle: ' + token)
        for token in ('const int rounds = 120', 'CapturePyramidSlotState.Waiting', 'slot.TryAcquire(data, out old)',
                      'y[0] != 101', 'overlap != 0'):
            need(token in source['stress'], 'identity stress: ' + token)
        need('BeforePyramidPublish' in source['fixture'] and 'BeforePyramidAttempt' in source['fixture']
             and 'if marker == "%PYRAMID_DRAW%"' in source['generator']
             and 'if marker == "%DRAW_FILE_ZOOM%"' in source['generator']
             and 'beforeAttempt()' in source['generator'] and 'beforePublish()' in source['generator'], 'test-only publication barrier is source-generated')
        for token in ('OcsFFT.Core.csproj', '../LazyCaptureProbe/ScopeChecks.generated.cs', 'GoldenCaptures'):
            need(token in source['project'], 'portable probe wiring: ' + token)
        need('In-place edits' in slot and 'whole cache lifetime' in slot, 'identity hardening must not promise immutable samples')
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems: print('FAIL:', problem)
        return 1
    print('PYRAMID INTEGRITY CONTRACT PASS (structural; not WPF)')
    return 0


if __name__ == '__main__': raise SystemExit(main())
