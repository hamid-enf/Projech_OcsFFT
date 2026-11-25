#!/usr/bin/env python3
"""Structural guard for the optional pyramid Zoom path; not WPF/SciChart."""
from pathlib import Path
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'tools' / 'CaptureGapProbe'))
from check_scope_stub import extract_method

FILES = {
    'slot': 'OcsFFT_Solution/src/OcsFFT.Core/Capture/CapturePyramidSlot.cs',
    'tests': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/PyramidSlotTests.cs',
    'registry': 'OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs',
    'scope': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs',
    'xaml': 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml',
    'runner': 'tools/PyramidZoomProbe/Program.cs',
    'scopeoracle': 'tools/PyramidZoomProbe/ScopeOracle.cs',
    'viewport': 'tools/PyramidZoomProbe/ViewportOracle.cs',
    'stress': 'tools/PyramidZoomProbe/SlotStress.cs',
    'fixture': 'tools/LazyCaptureProbe/ScopeChecks.template',
    'generator': 'tools/LazyCaptureProbe/generate_scope_checks.py',
    'project': 'tools/PyramidZoomProbe/PyramidZoomProbe.csproj',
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
    def need(condition, label):
        if not condition: problems.append(label)
    try:
        slot = source['slot']
        for token in ('MaxAdditionalPayloadBytes = 48L * 1024 * 1024', 'MaxSamples = 4000000',
                      'private static readonly ReservationPool SharedPool', 'samples and typed ledger', 'not a limit on the process',
                      'whole cache lifetime', 'best-effort worker-thread notification'):
            need(token in slot, 'slot declaration: ' + token)
        take = extract_method(slot, 'internal Claim TryTake()')
        need('Interlocked.CompareExchange(ref _held, 1, 0) != 0' in take
             and 'Interlocked.Exchange(ref _held, 0)' in take, 'global admission must be atomic and unwind')
        release = extract_method(slot, 'internal void Release()')
        need(ordered(release, 'Interlocked.Decrement(ref _references) == 0', '_pool.Return()'),
             'only the last claim reference releases admission')
        request = extract_method(slot, 'public CapturePyramidSlotState Request(')
        need(ordered(request, '_disposed', '!object.ReferenceEquals(_owner, owner)', 'RetireCurrent()',
                     '_owner = owner', '_ownerSamples = samples', '_ready != null', '_failure != null', '_job != null',
                     'CapturePyramidSlotState.Waiting', 'samples == null',
                     'samples.Length > MaxSamples', '_pool.TryTake()', 'claim == null',
                     'CapturePyramidSlotState.Waiting', 'new CancellationTokenSource()', '_job = job',
                     'Task.Run(delegate { Build(job); })', 'catch', '_job = null', 'source.Dispose()', 'claim.Release()'),
             'request must retire, validate, atomically admit one job and unwind on scheduling failure')
        acquire = extract_method(slot, 'public bool TryAcquire(')
        need(ordered(acquire, 'lock (_gate)', '_disposed', '!object.ReferenceEquals(_owner, owner)',
                     '!object.ReferenceEquals(_ownerSamples, owner.Samples)', 'RetireCurrent()',
                     '_ready == null', '_ready.Acquire()'), 'only the current owner and sample reference may lease')
        build = extract_method(slot, 'private void Build(BuildJob job)')
        need(ordered(build, '_build(job.Owner, MaxAdditionalPayloadBytes, job.Source.Token)',
                     'job.Source.Token.ThrowIfCancellationRequested()', 'lock (_gate)', '_job = null',
                     'object.ReferenceEquals(_owner, job.Owner)', 'object.ReferenceEquals(_ownerSamples, job.Samples)',
                     '!object.ReferenceEquals(job.Owner.Samples, job.Samples)',
                     '!_disposed && sameIdentity && !sourceChanged && !job.Source.IsCancellationRequested',
                     'new Holder(result, job.Source, job.Claim)', 'job.Claim.Retain()', '_ready = holder',
                     '_failure =', 'job.Source.Dispose()', 'changed = _changed', 'job.Claim.Release()', 'changed()'),
             'worker must publish only current owned results, release its claim and only then notify')
        retire = extract_method(slot, 'private void RetireCurrent()')
        need(ordered(retire, '_owner = null', '_ownerSamples = null', '_failure = null', '_changed = null', '_job.Source.Cancel()',
                     '_ready.Retire()', '_ready = null'), 'retirement clears identity/notification and cancels job/holder')
        holder = slot[slot.index('internal sealed class Holder'):slot.index('public sealed class Lease')]
        holder_acquire = extract_method(holder, 'internal Lease Acquire()')
        holder_retire = extract_method(holder, 'internal void Retire()')
        holder_release = extract_method(holder, 'internal void ReleaseLease()')
        holder_finish = extract_method(holder, 'private void Finish()')
        need(ordered(holder_acquire, 'lock (_holderGate)', 'if (_retired) return null', 'new Lease(', '_leases++', 'return lease')
             and ordered(holder_retire, 'lock (_holderGate)', '_retired = true', '_source.Cancel()', 'if (_leases == 0) Finish()')
             and ordered(holder_release, 'lock (_holderGate)', '_leases--', 'if (_retired && _leases == 0) Finish()')
             and ordered(holder_finish, '_source.Dispose()', '_claim.Release()'),
             'holder must serialize cancellation/disposal and retain the claim through every lease')
        lease = extract_method(slot, 'public int FillTrace(')
        dispose = extract_method(slot, 'public void Dispose()')  # first Dispose belongs to Lease
        need('_token)' in lease and ordered(dispose, 'Interlocked.Exchange(ref _holder, null)', 'old.ReleaseLease()'),
             'lease must pass cancellation and release exactly once')
        need('public CapturePyramidSlot() : this(CapturePyramidView.BuildOwned, SharedPool)' in slot,
             'the public constructor must use the one shared product pool')
        need(source['tests'].count('new CapturePyramidSlot.ReservationPool()') == 6
             and 'new CapturePyramidSlot(build ?? CapturePyramidView.BuildOwned, pool)' in source['tests'],
             'Core lifecycle self-tests must use isolated pools, not the active product reservation')
        need('PyramidSlotTests.Run' in source['registry'], 'Core lifecycle suite must be registered')
        for n in range(1, 7): need('PYR-L%d:' % n in source['tests'], 'missing Core lifecycle group L%d' % n)

        xaml = ET.fromstring(source['xaml'])
        xname = '{http://schemas.microsoft.com/winfx/2006/xaml}Name'
        boxes = [node for node in xaml.iter() if node.attrib.get(xname) == 'ZoomPyramidPreviewCheck']
        need(len(boxes) == 1 and boxes[0].attrib.get('IsChecked') == 'False'
             and boxes[0].attrib.get('Checked') == 'OnPyramidZoomPreviewChanged'
             and boxes[0].attrib.get('Unchecked') == 'OnPyramidZoomPreviewChanged'
             and 'not a total RAM cap' in boxes[0].attrib.get('ToolTip', ''),
             'XAML preview must default off, name both toggle events and disclose payload scope')
        scope = source['scope']
        need('using Enf.OcsFFT.Core.Streams;' in scope, 'the UI must import the actual bucket type')
        draw = extract_method(scope, 'private void DrawFileZoom(')
        need(ordered(draw, 'length > MaxWindowSamples', 'CaptureGapBoundaries.ForWindow(',
                     'TryDrawFileZoomPyramid(windowOwner, data, windowSource, windowFileStart,',
                     'new double[length]', 'Array.Copy(data, start, _zoomScratch, 0, length)',
                     'ScopeZoomChart.SetCaptureTraceData(', 'if (pyramidNote != null)'),
             'validate the current ledger first; retain existing bounded direct fallback and its reason')
        notify = extract_method(scope, 'private void QueuePyramidZoomRefresh()')
        need(ordered(notify, 'Dispatcher.BeginInvoke', '_fileZoomPyramidClosed', '!IsLoaded', '!_zoomOn', '_running',
                     '_loadedCapture == null', 'ZoomPyramidPreviewCheck.IsChecked != true', 'DrawZoom()'),
             'worker completion must marshal and redraw only the current active file view')
        preview = extract_method(scope, 'private bool TryDrawFileZoomPyramid(')
        need(ordered(preview, 'ZoomPyramidPreviewCheck.IsChecked != true', 'IsLazyFileCapture',
                     'owner == null', 'owner.Samples == null',
                     'selectedFileStart > windowSource.LongLength', 'length > windowSource.LongLength - selectedFileStart',
                     'CaptureSparseBucketBudget(', 'CapturePyramidView.LimitBucketsForPoints(',
                     '_fileZoomPyramid.Request(owner, QueuePyramidZoomRefresh', 'TryAcquire(owner, out lease)',
                     'checked((int)selectedFileStart)', 'checked(start + length)',
                     'lease.MatchesWindowSeams(start, length, seams)', '_fileZoomPyramid.Retire()',
                     'new EnvelopeBucket[budget]', 'CaptureTraceProjection.PointsPerBucket',
                     'lease.FillTrace(start, end, budget, fs, 0, PositionOf(0), VdivOf(0)',
                     'lease.IsRetired', '!object.ReferenceEquals(_loadedCapture, owner)',
                     'ZoomPyramidPreviewCheck.IsChecked != true', 'Array.Resize(ref x, points)',
                     'ScopeZoomChart.SetCaptureSparseData(0, x, y)', 'display only', 'lease.Interrupted',
                     'only declared gaps are known', 'catch', '_fileZoomPyramid.Retire()',
                     'Using the current direct view', 'finally { if (lease != null) lease.Dispose(); }'),
             'preview must gate owner/mode/cap, query a lease, preserve gaps and retire/fallback on errors')
        for signature in ('private void RefuseFileZoom(', 'private void RetireFileViewJobs()',
                          'private void OnZoomToggle(', 'private void OnPyramidZoomPreviewChanged('):
            need('_fileZoomPyramid.Retire()' in extract_method(scope, signature), 'retirement path: ' + signature)
        close = extract_method(scope, 'private void OnWindowClosed(')
        need(ordered(close, '_fileZoomPyramidClosed = true', 'RetireFileViewJobs()', '_fileZoomPyramid.Dispose()'),
             'closing must gate late callbacks and dispose the slot')
        for signature in ('private void BeginLiveView()', 'private void OnClear(', 'private void OnOpenCapture('):
            need('RetireFileViewJobs()' in extract_method(scope, signature), 'owner change must retire slot: ' + signature)
        for marker in ('%PYRAMID_TOGGLE%', '%PYRAMID_NOTIFY%', '%PYRAMID_DRAW%'):
            need(marker in source['fixture'] and marker in source['generator'], 'extracted Scope fixture: ' + marker)
        for token in ('coreMinimum = { 5, 5, 4, 5, 7, 3 }', 'result.Failed == 0', 'ui7 >= 13', 'ui8 >= 18',
                      'oracle == 3000', 'stress == 300', 'fakeFailures == 0', 'PYR-L1..L8 PASS'):
            need(token in source['runner'], 'runner gate: ' + token)
        for token in ('NoBridge(', 'SetCaptureSparseData', 'SetEnabled(0, false)', 'BeginLive()',
                      'shared preview budget', 'synthetic build refusal', 'SelfTest.RunAll('):
            need(token in source['scopeoracle'], 'fake Scope/chart cases: ' + token)
        for token in ('total = 3000', 'samples[7] = double.NaN', 'samples[95] = double.PositiveInfinity',
                      'samples[200] = double.NegativeInfinity', 'samples[34] = double.MaxValue',
                      'Connected transform/extremum', 'Connected preview bridged a seam', 'hiddenTotal < 500', 'edgeTotal < 10'):
            need(token in source['viewport'], 'independent connected oracle: ' + token)
        for token in ('workers = 6, perWorker = 50', 'overlappingBuilds != 0', 'rejectedWhileLeased != workers * 17',
                      'CapturePyramidSlotState.Waiting', 'OperationCanceledException'):
            need(token in source['stress'], 'concurrency stress: ' + token)
        for token in ('../LazyCaptureProbe/ScopeChecks.generated.cs', '../FileSeamRenderProbe/ChartChecks.generated.cs', 'GoldenCaptures'):
            need(token in source['project'], 'portable probe wiring: ' + token)
    except Exception as ex:
        problems.append('guard could not examine source: %r' % (ex,))
    return problems


def main():
    problems = check(read_sources())
    if problems:
        for problem in problems: print('FAIL:', problem)
        return 1
    print('PYRAMID ZOOM CONTRACT PASS (structural; not WPF)')
    return 0


if __name__ == '__main__': raise SystemExit(main())
