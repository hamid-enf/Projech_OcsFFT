#!/usr/bin/env python3
"""Controls for the evaluator finite-law guard and checkout verifier."""
from pathlib import Path
import sys

root = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(root))
import tools.static_checks as checks

original_read = checks.read_text

def finite_with(mutator):
    def read(path):
        data = original_read(path)
        if str(path).endswith('ExpressionEvaluator.cs'):
            text = data.decode('utf-8-sig')
            return mutator(text).encode('utf-8')
        return data
    checks.read_text = read
    try:
        return checks.check_r282at_b53_finite_law()
    finally:
        checks.read_text = original_read

assert not finite_with(lambda s: s)
for old, new in [
    ('v = lastGood;', 'v = 0;'),
    ('count, rejectNonFinite, 0, 0.0);', 'count, false, 0, 0.0);'),
    ('sampleRateHz, count, false);', 'sampleRateHz, count, true);'),
]:
    source = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ExpressionEvaluator.cs').read_text(encoding='utf-8-sig')
    assert old in source
    problems = finite_with(lambda s, old=old, new=new: s.replace(old, new, 1))
    assert any('evaluator must hold' in item for item in problems), (old, problems)
assert not checks.check_r168_checkout_verifier()

def rolling_with(mutator):
    def read(path):
        data = original_read(path)
        if str(path).endswith('OscilloscopeWindow.xaml.cs'):
            return mutator(data.decode('utf-8-sig')).encode('utf-8')
        return data
    checks.read_text = read
    try:
        return checks.check_r26_rolling_modes_round()
    finally:
        checks.read_text = original_read

assert not rolling_with(lambda s: s)
for old, new in [
    ('skipped = missing / rawPerOutput + (missing % rawPerOutput == 0 ? 0 : 1);',
     'skipped = (missing + rawPerOutput - 1) / rawPerOutput;'),
    ('return checked(outputEnd + skipped);', 'return outputEnd + skipped;'),
    ('long nextOutput = checked(wireStart + chunk.Length);', 'long nextOutput = wireStart + chunk.Length;'),
    ('wireStart = AdvanceRollingGap(_tapWireEnd[ch], missing, rawPerOutput, out gapOut);',
     'wireStart = _tapWireEnd[ch] + missing / rawPerOutput;'),
]:
    source = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    assert old in source
    assert rolling_with(lambda s, old=old, new=new: s.replace(old, new, 1)), old
print('PASS finite-law and rolling-gap guards catch mutations; checkout verifier checks current/stale controls')

# Structural controls only: runtime interleavings and parity remain the
# oracle. Allocation is outside the gate; metadata comes from the second pass.
store_path = root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarAcquisitionStore.cs'
reader_path = root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarSynchronizedReader.cs'
store_text = store_path.read_text(encoding='utf-8-sig')
reader_text = reader_path.read_text(encoding='utf-8-sig')

def exact_owned_wiring(store, reader):
    try:
        owned = store.split('internal int CopySynchronizedContiguousSegmentOwned(', 1)[1].split(
            'private int CopySynchronizedContiguousSegment(', 1)[0]
        core = store.split('private int CopySynchronizedContiguousSegment(', 1)[1].split(
            'public int TryScanEdgeTriggerWindow(', 1)[0]
        read = reader.split('private PlanarSynchronizedBlock ReadCore(', 1)[1]
        return (('maxCount > MaxSynchronizedDisplayPoints' in owned)
            and 'Array.Empty<double>()' in owned
            and owned.index('CopySynchronizedContiguousSegment(ref plannedCursor, null, maxCount, true,')
                < owned.index('dstByPlane[ch] = new double[planned];')
                < owned.index('CopySynchronizedContiguousSegment(ref cursorG, dstByPlane, planned, false,')
                < owned.index('Array.Resize(ref dstByPlane[ch], copied);')
            and 'new double[planned]' not in core and 'new double[take]' not in core
            and core.index('lock (_writeGate)') < core.index('int take = avail > maxCount')
                < core.index('if (!planOnly)\n                    for')
                < core.index('CopyCalibratedWindowLocked(ch, cursorG, take')
            and 'CopySynchronizedContiguousSegmentOwned(ref next, maxCount, out planes,' in read
            and 'else for (int p = 0; p < planes.Length; p++) planes[p] = new double[maxCount];' not in read)
    except (IndexError, ValueError):
        return False

assert exact_owned_wiring(store_text, reader_text)
for old, new in [
    ('dstByPlane[ch] = new double[planned];', 'dstByPlane[ch] = new double[maxCount];'),
    ('CopySynchronizedContiguousSegment(ref cursorG, dstByPlane, planned, false,',
     'CopySynchronizedContiguousSegment(ref plannedCursor, dstByPlane, planned, false,'),
    ('maxCount > MaxSynchronizedDisplayPoints', 'maxCount > int.MaxValue'),
]:
    assert old in store_text and not exact_owned_wiring(store_text.replace(old, new, 1), reader_text)
old = 'CopySynchronizedContiguousSegmentOwned(ref next, maxCount, out planes,'
assert old in reader_text and not exact_owned_wiring(store_text, reader_text.replace(old, 'CopyWrong(ref next, maxCount, out planes,', 1))
print('PASS exact-owned allocation wiring catches eager allocation, missing bound and bypass mutations')

def short_borrowed_wiring(reader):
    try:
        core = reader.split('private PlanarSynchronizedBlock ReadCore(', 1)[1]
        return ('_borrowedShortBuffers[0].Length != count' in core
            and '_borrowedShortBuffers[p] = new double[count];' in core
            and 'Array.Copy(planes[p], _borrowedShortBuffers[p], count);' in core
            and 'planes[p] = _borrowedShortBuffers[p];' in core
            and 'if (count == 0) planes[p] = Array.Empty<double>();' in core)
    except IndexError:
        return False

assert short_borrowed_wiring(reader_text)
for old, new in [
    ('_borrowedShortBuffers[0].Length != count', '_borrowedShortBuffers[0].Length == count'),
    ('Array.Copy(planes[p], _borrowedShortBuffers[p], count);', '// skipped copy'),
    ('planes[p] = _borrowedShortBuffers[p];', 'planes[p] = new double[count];'),
]:
    assert old in reader_text and not short_borrowed_wiring(reader_text.replace(old, new, 1))
print('PASS borrowed short-buffer wiring detects cache and copy mutations')

# A textual tripwire, not a runtime or concurrency proof. The aggregate must
# not expose borrowed arrays, skip discontinuity checks, or discard its cap.
def aggregate_wiring(reader):
    try:
        body = reader.split('internal PlanarSynchronizedBlock ReadContiguous(int count, Action<int> afterCopy)', 1)[1].split(
            'public PlanarSynchronizedBlock Read(int maxCount)', 1)[0]
        return (('64L * 1024 * 1024' in body)
            and '(long)count * _sources.Length > aggregatePayloadLimit / sizeof(double)' in body
            and 'partIndex < 2 || likelyDry ? Read(request) : ReadCore(request, true)' in body
            and 'part.Overflowed || part.SkippedSamples > 0 || part.SkippedGapEvents > 0' in body
            and 'part.StartG != first.StartG + total' in body
            and 'Math.Min((long)count, span)' in body
            and 'Math.Min((long)count,\n                                Math.Max((long)needed, (long)result[0].Length * 2))' in body
            and body.index('Array.Copy(first.Planes[p], result[p], total);')
                < body.index('Array.Copy(part.Planes[p], 0, result[p], total, part.Count);')
                < body.index('total += part.Count;')
            and 'if (result == null) result = first.Planes;' in body
            and 'Array.Resize(ref result[p], total);' in body
            and 'new PlanarSynchronizedBlock(result, first.StartG' in body
            and 'catch { _failed = true; throw; }' in body)
    except (ValueError, IndexError):
        return False

assert aggregate_wiring(reader_text)
for old, new in [
    ('64L * 1024 * 1024', 'long.MaxValue'),
    ('part.Overflowed || part.SkippedSamples > 0 || part.SkippedGapEvents > 0', 'false'),
    ('Math.Min((long)count, span)', 'span'),
    ('Array.Copy(part.Planes[p], 0, result[p], total, part.Count);', '// skip copy'),
    ('Array.Resize(ref result[p], total);', '// skip trim'),
    ('if (result == null) result = first.Planes;', 'if (result == null) result = last.Planes;'),
    ('catch { _failed = true; throw; }', 'catch { throw; }'),
]:
    assert old in reader_text and not aggregate_wiring(reader_text.replace(old, new, 1)), old
print('PASS aggregate bounded ownership, discontinuity and retirement mutation controls')

# Wiring controls: numerical and interleaving behavior is tested in Core and
# the hidden-window App runner, not proved by these string checks.
conditioning_path = root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarConditioningTracker.cs'
scope_path = root / 'OcsFFT_Solution/src/OcsFFT.Core/Signals/ScopeChannel.cs'
logger_path = root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.ScopeLogger.cs'
conditioning = conditioning_path.read_text(encoding='utf-8-sig')
scope = scope_path.read_text(encoding='utf-8-sig')
logger = logger_path.read_text(encoding='utf-8-sig')
# R282-round1: the tracker's boundary validation is IsConditioningIdentityCurrent,
# NOT IsConditioningBoundaryCurrent. d98bc5c (T-252) made that change on purpose:
# once the ring fills, eviction advances FirstValidG every frame, so a
# frontier-based check refused a map whose read horizon was still valid -- the
# measured CH2/CH3 "Wait" of the bench. This guard pinned the old call and so had
# been failing since that commit; a guard that asserts a law the code deliberately
# retired is a red light nobody reads. The identity half (owner/generation/plane/
# calibration) is what must stay pinned.

def conditioning_wiring(store, tracker, channel, log):
    try:
        capture = store.split('internal PlanarStoreSnapshot CaptureConditioningBoundary(', 1)[1].split(
            'internal bool IsConditioningBoundaryCurrent(', 1)[0]
        validate = store.split('internal bool IsConditioningBoundaryCurrent(', 1)[1].split(
            'internal bool IsConditioningIdentityCurrent(', 1)[0]
        update = tracker.split('private ChannelLinearMap UpdateAndGetDisplayMapLocked(', 1)[1].split(
            'public static int ReadConditionedWindow(', 1)[0]
        logging = log.split('internal void ServiceDirectPlanarScopeLogger(', 1)[1].split(
            'private bool HasLogMetrics(', 1)[0]
        return ('lock (_writeGate)' in capture and 'map = _hardwareMaps[channel];' in capture
            and 'return CaptureSnapshot();' in capture and 'lock (_writeGate)' in validate
            and 'snapshot.Generation == _generation' in validate and '_writeFault == null' in validate
            and 'calibration == _calibrationTransitions' in validate
            and 'rateTransitions == _rateTransitionsAccepted' in validate
            and 'snapshot.FirstValidG >= _firstValidG' in validate
            and 'lock (_stateGate)' in tracker and 'catch { ResetState(); throw; }' in tracker
            and '!object.ReferenceEquals(_identityStore, store)' in update
            and '_identityGeneration != boundary.Generation' in update
            and '_identityPlane != planeChannel || _identityCalibration != calibration' in update
            and 'store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)' in update
            and 'scopeChannel.IsFrontEndObservationCurrent(revision)' in update
            and 'return ChannelLinearMap.Invalid(hwMap.Unit);' in update
            and 'segment.StartIndex >= fromG' in tracker
            and '(started & 1L) == 0 && started == Interlocked.Read(ref _frontEndRevision)' in channel
            and logging.index('if (!condMap.IsValid) continue;')
                < logging.index('TryCopyNextContiguousCalibratedSegment('))
    except (IndexError, ValueError):
        return False

assert conditioning_wiring(store_text, conditioning, scope, logger)
for source_name, source, old, new in [
    ('store', store_text, 'calibration == _calibrationTransitions', 'true'),
    ('store', store_text, 'rateTransitions == _rateTransitionsAccepted', 'true'),
    ('tracker', conditioning, '_identityGeneration != boundary.Generation', 'false'),
    ('tracker', conditioning, '_identityPlane != planeChannel || _identityCalibration != calibration', 'false'),
    ('tracker', conditioning, 'segment.StartIndex >= fromG', 'segment.StartIndex > fromG'),
    ('tracker', conditioning, 'scopeChannel.IsFrontEndObservationCurrent(revision)', 'true'),
    ('channel', scope, '(started & 1L) == 0 && started == Interlocked.Read(ref _frontEndRevision)', 'true'),
    ('log', logger, 'if (!condMap.IsValid) continue;', '// consume invalid map'),
]:
    assert old in source
    variants = {'store': store_text, 'tracker': conditioning, 'channel': scope, 'log': logger}
    variants[source_name] = source.replace(old, new, 1)
    assert not conditioning_wiring(variants['store'], variants['tracker'], variants['channel'], variants['log']), old
print('PASS conditioning epoch, observation, serialization and logger retry mutation controls')

# Structural tripwires only. Runtime epoch/gap parity is checked in Core;
# direct logger record semantics require the Windows hidden-window runner.
window = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
def rate_epoch_wiring(store, log, ui):
    try:
        copy = store.split('public int TryCopyNextContiguousCalibratedSegment(', 2)[2].split(
            'public int TryCopySynchronizedContiguousSegment(', 1)[0]
        direct = log.split('internal void ServiceDirectPlanarScopeLogger(', 1)[1].split(
            'private bool HasLogMetrics(', 1)[0]
        persist = ui.split('private void RenderPersistenceRolling()', 1)[1]
        return ('TryGetSegmentSpanAt(cursorG, out rateSegment, out nextRateBreak)' in copy
            and 'if (nextRateBreak < segEnd) segEnd = nextRateBreak;' in copy
            and 'sampleRateHz = 1.0 / rateSegment.SecondsPerSample;' in copy
            and 'rateCapped = nextRateBreak != long.MaxValue && nextRateBreak == cursorG;' in copy
            and '!holeCapped && !rateCapped && got > usable' in direct
            and 'planar_rate_epoch_discarded_raw_tail' in direct
            and '!holeCapped && !rateCapped && got > usable' in persist
            and 'if (oldWindowsRemain) continue;' in persist
            and '_planarPersistLastRateHz[ch] > 0.0 && _planarPersistLastRateHz[ch] != rawRate' in persist
            and '_planarPersistCursorsG[ch] = wireStart;' in persist
            and 'if (rateCapped) { _planarPersistRateSeamPending[ch] = true; break; }' in persist)
    except IndexError:
        return False
assert rate_epoch_wiring(store_text, logger, window)
for name, text, old, new in [
    ('store', store_text, 'if (nextRateBreak < segEnd) segEnd = nextRateBreak;', '// no rate cap'),
    ('store', store_text, 'sampleRateHz = 1.0 / rateSegment.SecondsPerSample;', '// latest rate'),
    ('store', store_text, 'rateCapped = nextRateBreak != long.MaxValue && nextRateBreak == cursorG;', 'rateCapped = false;'),
    ('log', logger, '!holeCapped && !rateCapped && got > usable', '!holeCapped && got > usable'),
    ('log', logger, 'planar_rate_epoch_discarded_raw_tail', 'silent_tail'),
    ('ui', window, 'if (oldWindowsRemain) continue;', '// mix epochs'),
    ('ui', window, '_planarPersistLastRateHz[ch] > 0.0 && _planarPersistLastRateHz[ch] != rawRate', 'false'),
]:
    assert old in text
    variants = {'store': store_text, 'log': logger, 'ui': window}
    variants[name] = text.replace(old, new, 1)
    assert not rate_epoch_wiring(variants['store'], variants['log'], variants['ui']), old
print('PASS single-plane rate seam and consumer wiring mutation controls')

# Tripwires, not a numerical oracle: executable Core and hidden-window tests
# cover the data, cursors and files separately.
def direct_group_wiring(tracker, log, ui, export):
    try:
        group = tracker.split('public static long RawSamplesPerProcessingGroup(', 1)[1].split('[ThreadStatic]', 1)[0]
        direct = log.split('internal void ServiceDirectPlanarScopeLogger(', 1)[1].split('private bool HasLogMetrics(', 1)[0]
        persist = ui.split('private void RenderPersistenceRolling()', 1)[1]
        xy = ui.split('private bool TryFillProcessedDirectPlanarXy(', 1)[1].split('private void RenderPersistenceRolling()', 1)[0]
        preview = export.split('private static long PreviewPoints(', 1)[1].split('public static void CsvPreviewFile(', 1)[0]
        return ('AcquireMode.PeakDetect || mode == AcquireMode.Envelope' in group
            and 'rawStart % span == 0 ? rawStart / span : -1L' in group
            and 'RawSamplesPerProcessingGroup(acqMode, d)' in direct
            and 'ExactOutputGridIndexOrUnknown(wireStart, acqMode, d)' in direct
            and 'int feLen = usable;' in direct
            and 'planar_gap_discarded_raw_tail' in direct
            and 'RawSamplesPerProcessingGroup(pAcq, pDecim)' in persist
            and 'int feLen = usable;' in persist
            and 'double.IsInfinity(dv) ? double.NaN : dv' in persist
            and 'int rawLen = capRaw;' in xy
            and 'if (r.Kind == ScopeLogKind.Waveform)\n                {\n                    FlushBucket(wave[r.Channel], publish);\n                    wave[r.Channel].Last = null;' in preview)
    except IndexError:
        return False
export = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Capture/ScopeSessionPreviewExport.cs').read_text(encoding='utf-8-sig')
assert direct_group_wiring(conditioning, logger, window, export)
for name, text, old, new in [
    ('tracker', conditioning, 'AcquireMode.PeakDetect || mode == AcquireMode.Envelope', 'AcquireMode.Sample || mode == AcquireMode.Sample'),
    ('tracker', conditioning, 'rawStart % span == 0 ? rawStart / span : -1L', 'rawStart / span'),
    ('log', logger, 'RawSamplesPerProcessingGroup(acqMode, d)', 'RawSamplesPerOutputSample(acqMode, d)'),
    ('log', logger, 'int feLen = usable;', 'int feLen = 0;'),
    ('ui', window, 'int rawLen = capRaw;', 'int rawLen = 0;'),
    ('ui', window, 'double.IsInfinity(dv) ? double.NaN : dv', 'double.IsInfinity(dv) ? 0.0 : dv'),
    ('export', export, 'if (r.Kind == ScopeLogKind.Waveform)\n                {\n                    FlushBucket(wave[r.Channel], publish);\n                    wave[r.Channel].Last = null;',
        'if (r.Kind == ScopeLogKind.Waveform)\n                {\n                    // retain stale last frame'),
]:
    assert old in text
    variants = {'tracker': conditioning, 'log': logger, 'ui': window, 'export': export}
    variants[name] = text.replace(old, new, 1)
    assert not direct_group_wiring(variants['tracker'], variants['log'], variants['ui'], variants['export']), old
print('PASS direct processing groups, unknown grids, finite counts and preview seam mutation controls')

# STFT unit/seam/generation wiring: a tripwire, not a UI or race oracle.
stft = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarStftTap.cs').read_text(encoding='utf-8-sig')
spectrogram = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs').read_text(encoding='utf-8-sig')
hub = (root / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs').read_text(encoding='utf-8-sig')

def stft_wiring(tap, view, hub_text):
    try:
        drain = view.split('private void DrainPlanarChannelToStft(', 1)[1].split('private void FeedStreamerFastForward(', 1)[0]
        read = tap.split('bool requireGeneration, out PlanarStftReadResult result)', 1)[1].split('public static long RawSpanForOutputSamples', 1)[0]
        return ('(requireGeneration || expectedGeneration != 0L)' in read
            and 'DiscardedRawSamples = (gapEnd || rateEnd) ? avail : 0L' in read and 'RateBoundaryReached = crossedRateInTail' in read
            and 'commitEnd = hitGapAtEnd ? postGapNextG : hitRateAtEnd ? endLimit : readEnd' in read
            and read.count('IsSnapshotRangeStillRetained(') >= 3
            and 'expectedSampleRateHz, expectedGeneration, dest, true, expectedProcessingRevision, expectedChannelEpoch, out result' in hub_text
            and 'cursor = r.ReadStartG;' in drain and 'cursor = r.NextG;' in drain
            and 'cursor + r.Copied' not in drain
            and 'PlanarStftTap.RawSpanForOutputSamples(tailWindow, rawPerOutput)' in drain
            and 'remaining > tailWindowRaw' in drain and 'if (r.RateBoundaryReached)' in drain
            and 'PlanarStftTap.RawSpanForOutputSamples(prefillSamples, pHead.RawSamplesPerOutput)' in view)
    except IndexError:
        return False

assert stft_wiring(stft, spectrogram, hub)
for old, new in [
    ('(requireGeneration || expectedGeneration != 0L)', '(expectedGeneration != 0L)'),
    ('DiscardedRawSamples = (gapEnd || rateEnd) ? avail : 0L', 'DiscardedRawSamples = 0'),
    ('RateBoundaryReached = crossedRateInTail', 'RateBoundaryReached = false'),
    ('commitEnd = hitGapAtEnd ? postGapNextG : hitRateAtEnd ? endLimit : readEnd', 'commitEnd = readEnd'),
]:
    assert old in stft and not stft_wiring(stft.replace(old, new, 1), spectrogram, hub), old
for old, new in [
    ('cursor = r.ReadStartG;', 'cursor += r.SkippedFromOldest;'),
    ('cursor = r.NextG;', 'cursor += r.Copied;'),
    ('remaining > tailWindowRaw', 'remaining > tailWindow'),
    ('if (r.RateBoundaryReached)', 'if (false)'),
    ('PlanarStftTap.RawSpanForOutputSamples(prefillSamples, pHead.RawSamplesPerOutput)', 'prefillSamples'),
]:
    assert old in spectrogram and not stft_wiring(stft, spectrogram.replace(old, new, 1), hub), old
old = 'expectedSampleRateHz, expectedGeneration, dest, true, expectedProcessingRevision, expectedChannelEpoch, out result'
assert old in hub and not stft_wiring(stft, spectrogram, hub.replace(old, 'expectedSampleRateHz, expectedGeneration, dest, false, expectedProcessingRevision, expectedChannelEpoch, out result', 1))
print('PASS STFT raw/output, seam, strict generation and UI sizing structural mutation controls')

# Processing revision is distinct from rate and store generation. This
# checks wiring only; deterministic Core hooks and Windows App tests are
# the behavioral evidence.
def stft_processing_wiring(tap, view, hub_text):
    try:
        read = tap.split('bool requireGeneration, long expectedProcessingRevision, out PlanarStftReadResult result)', 1)[1]
        setter = tap.split('public void SetAcquisitionProcessing(', 1)[1].split('public long TotalLagSamples', 1)[0]
        drain = view.split('private void DrainPlanarChannelToStft(', 1)[1].split('private void FeedStreamerFastForward(', 1)[0]
        callback = view.split('// A setting can change after a read', 1)[1].split('private void DrainRingChannelToStft(', 1)[0]
        return ('private volatile ProcessingConfig _processing' in tap
            and 'checked(current.Revision + 1L)' in setter
            and 'current.Mode == acquireMode && current.Decim == d && current.Average == a' in setter
            and 'expectedProcessingRevision >= 0L && config.Revision != expectedProcessingRevision' in read
            and read.count('!object.ReferenceEquals(config, _processing)') >= 6
            and 'expectedSampleRateHz, expectedGeneration, dest, true, expectedProcessingRevision, expectedChannelEpoch, out result' in hub_text
            and 'pHead.ProcessingRevision != _livePlanarProcessingRevision' in view
            and 'header.SampleRateHz != _liveHeaderRate' in view
            and 'pHead.SampleRateHz != _liveFs' in view
            and '_liveFs = usePlanar ? pHead.SampleRateHz : header.SampleRateHz;' in view
            and 'expectedProcessingRevision, channelEpoch, buffer, out r' in drain
            and 'r.RateMismatch || r.ProcessingMismatch' in drain
            and 'commitHead.ProcessingRevision != expectedPlanarProcessing' in callback
            and 'session == _liveSession && _liveRunning && !planarEpochStale' in callback
            and 'rateTrigger || planarEpochStale' in callback)
    except IndexError:
        return False

assert stft_processing_wiring(stft, spectrogram, hub)
for old, new in [
    ('private volatile ProcessingConfig _processing', 'private ProcessingConfig _processing'),
    ('checked(current.Revision + 1L)', 'current.Revision'),
    ('expectedProcessingRevision >= 0L && config.Revision != expectedProcessingRevision', 'false'),
    ('!object.ReferenceEquals(config, _processing)', 'false'),
]:
    assert old in stft and not stft_processing_wiring(stft.replace(old, new), spectrogram, hub), old
for old, new in [
    ('pHead.ProcessingRevision != _livePlanarProcessingRevision', 'false'),
    ('header.SampleRateHz != _liveHeaderRate', 'header.SampleRateHz != _liveFs'),
    ('pHead.SampleRateHz != _liveFs', 'false'),
    ('_liveFs = usePlanar ? pHead.SampleRateHz : header.SampleRateHz;', '_liveFs = header.SampleRateHz;'),
    ('expectedProcessingRevision, channelEpoch, buffer, out r', '-1L, channelEpoch, buffer, out r'),
    ('r.RateMismatch || r.ProcessingMismatch', 'r.RateMismatch'),
    ('commitHead.ProcessingRevision != expectedPlanarProcessing', 'false'),
    ('session == _liveSession && _liveRunning && !planarEpochStale', 'session == _liveSession && _liveRunning'),
    ('rateTrigger || planarEpochStale', 'rateTrigger'),
]:
    assert old in spectrogram and not stft_processing_wiring(stft, spectrogram.replace(old, new, 1), hub), old
print('PASS STFT processing configuration and callback epoch structural mutation controls')

# FFT/MSO controls are structural tripwires, not numerical or concurrency tests.
fft = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarFftTap.cs').read_text(encoding='utf-8-sig')

def fft_mso_wiring(tap):
    try:
        single = tap.split('public bool TrySnapshotAtEnd(', 1)[1].split('public bool TrySnapshotSynchronizedTail(', 1)[0]
        mso = tap.split('public bool TrySnapshotSynchronizedTail(', 1)[1].split('private bool TryObserveEpoch(', 1)[0]
        stamp = tap.split('private bool TryObserveEpoch(', 1)[1]
        return ('private volatile ProcessingConfig _processing' in tap
            and 'checked(current.Revision + 1L)' in tap
            and 'CaptureConditioningBoundary(plane, out ignoredMap, out calibration, out rateTransitions)' in single
            and 'IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L)' in single
            and 'completeFinite = valid == take' in single
            and 'completeFinite = rawValid == rawTake && valid == outLen' in single
            and 'if (!completeFinite || copiedOut <= 0)' in single
            and '!object.ReferenceEquals(config, _processing)' in single
            and 'TryObserveEpoch(plane, sc, boundary, frontRev, calibration, rateTransitions, config,' in single
            and 'stamp.Calibration != calibration' in stamp and 'stamp.RateTransitions != rateTransitions' in stamp
            and 'checked(_nextEpochToken + 1L)' in stamp and '^ (frontRev' not in tap
            and 'commonCapacity = Math.Min(commonCapacity, buffersByScopeChannel[idx].Length)' in mso
            and 'object.ReferenceEquals(buffersByScopeChannel[idx], buffersByScopeChannel[previous])' in mso
            and 'rawValid != rawTake || valid != outLen || chCopied <= 0' in mso
            and 'channel.BeginFrontEndObservation() != frontRevisions[p]' in mso
            and mso.count('!object.ReferenceEquals(config, _processing)') >= 2)
    except IndexError:
        return False

assert fft_mso_wiring(fft)
for old, new in [
    ('private volatile ProcessingConfig _processing', 'private ProcessingConfig _processing'),
    ('checked(current.Revision + 1L)', 'current.Revision'),
    ('IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L)', 'true'),
    ('completeFinite = valid == take', 'completeFinite = valid > 0'),
    ('completeFinite = rawValid == rawTake && valid == outLen', 'completeFinite = valid > 0'),
    ('if (!completeFinite || copiedOut <= 0)', 'if (copiedOut <= 0)'),
    ('stamp.Calibration != calibration', 'false'),
    ('stamp.RateTransitions != rateTransitions', 'false'),
    ('checked(_nextEpochToken + 1L)', '_nextEpochToken'),
    ('commonCapacity = Math.Min(commonCapacity, buffersByScopeChannel[idx].Length)', 'commonCapacity = maxSamples'),
    ('object.ReferenceEquals(buffersByScopeChannel[idx], buffersByScopeChannel[previous])', 'false'),
    ('rawValid != rawTake || valid != outLen || chCopied <= 0', 'rawValid <= 0 || valid <= 0 || chCopied <= 0'),
    ('channel.BeginFrontEndObservation() != frontRevisions[p]', 'false'),
    ('!object.ReferenceEquals(config, _processing)', 'false'),
]:
    assert old in fft and not fft_mso_wiring(fft.replace(old, new)), old
print('PASS FFT/MSO processing, opaque epochs, finite/synchronized tails and frontend structural mutation controls')

# STFT channel-conditioning boundary and FFT pending path: structural only.
stft = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarStftTap.cs').read_text(encoding='utf-8-sig')
spectrogram = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs').read_text(encoding='utf-8-sig')
hub = (root / 'OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs').read_text(encoding='utf-8-sig')
fft_ui = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.LiveFft.cs').read_text(encoding='utf-8-sig')
store_text = store_path.read_text(encoding='utf-8-sig')

def channel_epoch_wiring(tap, view, hub_text, store, fft_view):
    try:
        epoch = tap.split('private bool EpochMatchesBoundary(', 1)[1].split('public bool TryReadNew(', 1)[0]
        read = tap.split('PlanarStftChannelEpoch? expectedChannelEpoch,\n            out PlanarStftReadResult result)', 1)[1]
        identity = store.split('internal bool IsConditioningIdentityCurrent(', 1)[1].split('public bool TryGetRetainedTimeBounds(', 1)[0]
        drain = view.split('private void DrainPlanarChannelToStft(', 1)[1].split('private void FeedStreamerFastForward(', 1)[0]
        callback = view.split('// A setting can change after a read', 1)[1].split('private void DrainRingChannelToStft(', 1)[0]
        return ('object.ReferenceEquals(epoch.Owner, this)' in epoch and 'epoch.Plane == plane' in epoch
            and 'epoch.Calibration == calibration' in epoch and 'epoch.RateTransitions == rateTransitions' in epoch
            and 'sc.IsFrontEndObservationCurrent(epoch.FrontRevision)' in epoch
            and 'IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)' in epoch
            and 'snapshot.Generation == _generation' in identity and '_writeFault == null' in identity
            and 'calibration == _calibrationTransitions' in identity and 'rateTransitions == _rateTransitionsAccepted' in identity
            and 'snapshot.FirstValidG >= _firstValidG' not in identity
            and read.count('!EpochMatchesBoundary(expectedChannelEpoch.Value,') >= 5
            and 'HasChannelEpoch = copiedOut > 0' in read
            and 'expectedSampleRateHz, expectedGeneration, dest, true, expectedProcessingRevision, expectedChannelEpoch, out result' in hub_text
            and 'expectedProcessingRevision, channelEpoch, buffer, out r' in drain
            and 'if (r.ConditioningMismatch) conditioningChanged = true;' in drain
            and 'channelEpoch = r.ChannelEpoch;' in drain
            and 'conditioningTrigger' in callback
            and callback.count('IsPlanarStftChannelEpochCurrent(') >= 3
            and '_livePlanarChannelEpoch = channelEpoch;' in callback
            and 'if (!usePlanar && ScopeTapHub.IsPlanarFftActiveFor(h)) continue;' in fft_view
            and 'PublishLiveFftSnapshotPlanar(ch, waiting, h, cfg.Version, cursorEpoch, subscriptionEpoch)' in fft_view)
    except IndexError:
        return False

assert channel_epoch_wiring(stft, spectrogram, hub, store_text, fft_ui)
for old, new in [
    ('epoch.Calibration == calibration', 'true'),
    ('epoch.RateTransitions == rateTransitions', 'true'),
    ('sc.IsFrontEndObservationCurrent(epoch.FrontRevision)', 'true'),
    ('HasChannelEpoch = copiedOut > 0', 'HasChannelEpoch = false'),
    ('!EpochMatchesBoundary(expectedChannelEpoch.Value,', 'OtherMatch(expectedChannelEpoch.Value,'),
]:
    assert old in stft and not channel_epoch_wiring(stft.replace(old, new), spectrogram, hub, store_text, fft_ui), old
for old, new in [
    ('channelEpoch = r.ChannelEpoch;', '// discarded epoch'),
    ('if (r.ConditioningMismatch) conditioningChanged = true;', '// discard mismatch'),
    ('_livePlanarChannelEpoch = channelEpoch;', '_livePlanarChannelEpoch = null;'),
]:
    assert old in spectrogram and not channel_epoch_wiring(stft, spectrogram.replace(old, new, 1), hub, store_text, fft_ui), old
for old, new in [
    ('if (!usePlanar && ScopeTapHub.IsPlanarFftActiveFor(h)) continue;', '// fallback permitted'),
    ('PublishLiveFftSnapshotPlanar(ch, waiting, h, cfg.Version, cursorEpoch, subscriptionEpoch)', 'PublishLiveFftSnapshotPlanar(ch, waiting, h, cfg.Version, 0L, subscriptionEpoch)'),
]:
    assert old in fft_ui and not channel_epoch_wiring(stft, spectrogram, hub, store_text, fft_ui.replace(old, new, 1)), old
print('PASS STFT channel epoch and FFT waiting/fallback structural mutation controls')

streamer = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Fft/StftStreamer.cs').read_text(encoding='utf-8-sig')
spectrogram = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs').read_text(encoding='utf-8-sig')
def stream_failure_wiring(core, view):
    try:
        validate = core.split('private static void ValidateInput(', 1)[1].split('private void ValidateAdvance(', 1)[0]
        advance = core.split('private void ValidateAdvance(', 1)[1].split('/// <summary>GPT-F07', 1)[0]
        budget = core.split('public List<double[]> Feed(double[] samples, int offset, int count, int maxFrames)', 1)[1].split('private void FastForwardForBudget(', 1)[0]
        sink = core.split('private void ValidateSinkInput(', 1)[1].split('/// <summary>F-10: the ONE frame loop', 1)[0]
        gap = core.split('private long SkipGapCore(', 1)[1].split('/// <summary>E-2: the physical cap', 1)[0]
        window = view.split('System.Threading.Tasks.Task.Run(delegate', 1)[1].split('private void DrainRingChannelToStft(', 1)[0]
        pooled = view.split('private System.Collections.Generic.List<double[]> FeedStreamerPooled(', 1)[1].split('/// <summary>E-2:', 1)[0]
        return ('count > samples.Length - offset' in validate
            and 'SamplesConsumed > long.MaxValue - count' in advance
            and budget.index('ValidateInput(samples, offset, count)') < budget.index('FastForwardForBudget(count, maxFrames)')
            and 'catch { _faulted = true; throw; }' in budget
            and 'Interlocked.CompareExchange(ref _inOperation, 1, 0)' in core
            and 'if (_faulted && !allowFaulted)' in core and '_faulted = false;' in core
            and 'object.ReferenceEquals(samples, rowBuffer)' in sink
            and 'SamplesConsumed > long.MaxValue - dropped' in gap
            and 'gapEnd > long.MaxValue - adjustment' in gap
            and gap.index('gapEnd > long.MaxValue - adjustment') < gap.index('_bufCount = 0;')
            and core.index('if (double.IsNaN(amp) || double.IsInfinity(amp))') < core.index('else if (amp > 0)')
            and '_invalidAmplitudeCells++;' in core
            and 'feedFault = true;' in window and '&& !planarEpochStale && !feedFault' in window
            and '(rateTrigger || planarEpochStale || feedFault)' in window
            and 'else if (feedFault) StopLive();' in window
            and 'ReturnLiveRows(chartIdx, rows);' in pooled and 'ReturnLiveRow(chartIdx, dest);' in pooled)
    except (IndexError, ValueError):
        return False
assert stream_failure_wiring(streamer, spectrogram)
for old, new in [
    ('count > samples.Length - offset', 'offset + count > samples.Length'),
    ('SamplesConsumed > long.MaxValue - count', 'false'),
    ('Interlocked.CompareExchange(ref _inOperation, 1, 0)', '0'),
    ('if (_faulted && !allowFaulted)', 'if (false)'),
    ('object.ReferenceEquals(samples, rowBuffer)', 'false'),
    ('gapEnd > long.MaxValue - adjustment', 'false'),
    ('if (double.IsNaN(amp) || double.IsInfinity(amp))', 'if (false)'),
]:
    assert old in streamer and not stream_failure_wiring(streamer.replace(old, new, 1), spectrogram), old
for old, new in [
    ('feedFault = true;', 'feedFault = false;'),
    ('&& !planarEpochStale && !feedFault', '&& !planarEpochStale'),
    ('(rateTrigger || planarEpochStale || feedFault)', '(rateTrigger || planarEpochStale)'),
    ('ReturnLiveRows(chartIdx, rows);', '// leaked rows'),
]:
    assert old in spectrogram and not stream_failure_wiring(streamer, spectrogram.replace(old, new, 1)), old
print('PASS STFT failure retirement, overflow, buffer alias, and UI fault wiring mutation controls')

def stream_static_mutation(check, old, new):
    def read(path):
        data = original_read(path)
        if str(path).endswith('StftStreamer.cs'):
            text = data.decode('utf-8-sig')
            assert old in text
            return text.replace(old, new, 1).encode('utf-8')
        return data
    checks.read_text = read
    try:
        return check()
    finally:
        checks.read_text = original_read

assert not checks.check_gpt_f07_stft_grid()
assert not checks.check_gpt_f11_custom_window_validation()
for old, new in [
    ('SamplesConsumed > long.MaxValue - dropped', 'false'),
    ('gapEnd > long.MaxValue - adjustment', 'false'),
    ('long nextStart = gapEnd + adjustment;', 'long nextStart = gapEnd;'),
]:
    assert stream_static_mutation(checks.check_gpt_f07_stft_grid, old, new), old
for old, new in [
    ('if (double.IsNaN(amp) || double.IsInfinity(amp))', 'if (double.IsNaN(amp))'),
    ('else if (amp > 0)', 'else if (amp != 0)'),
    ('_invalidAmplitudeCells++;', '// lost count'),
]:
    assert stream_static_mutation(checks.check_gpt_f11_custom_window_validation, old, new), old
print('PASS refreshed STFT grid and finite-amplitude static guards catch mutations')

# Frozen conditioner + stamp serialization: structural controls only; the
# Core interleaving suite is the behavioral oracle.
fft = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarFftTap.cs').read_text(encoding='utf-8-sig')
stft = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarStftTap.cs').read_text(encoding='utf-8-sig')
tracker = (root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarConditioningTracker.cs').read_text(encoding='utf-8-sig')
store_text = store_path.read_text(encoding='utf-8-sig')

def frozen_fft_stft_wiring(fft_text, stft_text, tracker_text, store):
    try:
        single = fft_text.split('public bool TrySnapshotAtEnd(', 1)[1].split('public bool TrySnapshotSynchronizedTail(', 1)[0]
        mso = fft_text.split('public bool TrySnapshotSynchronizedTail(', 1)[1].split('private bool TryObserveEpoch(', 1)[0]
        stamp = fft_text.split('private bool TryObserveEpoch(', 1)[1]
        frozen = tracker_text.split('internal ChannelLinearMap UpdateAndGetDisplayMapAtBoundary(', 1)[1].split('private ChannelLinearMap UpdateAndGetDisplayMapLocked(', 1)[0]
        rangecheck = store.split('internal bool IsConditioningRangeCurrent(', 1)[1].split('public bool TryGetRetainedTimeBounds(', 1)[0]
        return ('_scopeChannels = (ScopeChannel[])scopeChannels.Clone();' in fft_text
            and '_scopeChannels = (ScopeChannel[])scopeChannels.Clone();' in stft_text
            and 'lock (stamp)' in stamp
            and stamp.index('lock (stamp)') < stamp.index('IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)') < stamp.index('stamp.Generation = boundary.Generation;')
            and 'IsConditioningRangeCurrent(boundary, calibration, rateTransitions, rangeStart, rangeEnd)' in stamp
            and stamp.count('!object.ReferenceEquals(config, _processing)') >= 2
            and stamp.count('!sc.IsFrontEndObservationCurrent(frontRevision)') >= 2
            and 'startG >= snapshot.FirstValidG && startG >= _firstValidG' in rangecheck
            and 'endG < snapshot.PublishedG && endG < _publishedG' in rangecheck
            and 'calibration == _calibrationTransitions && rateTransitions == _rateTransitionsAccepted' in rangecheck
            and 'boundary.HasSameStoreGeneration(current)' in frozen
            and 'calibration != currentCalibration || rateTransitions != currentRateTransitions' in frozen
            and 'boundary.SampleIndexEstimated, boundary.FirstValidG, endG, sampleRateHz' in frozen
            and 'if (_lastProcessedG > endG) ResetState();' in frozen
            and 'store, plane, sc, boundary, calibration, rateTransitions, endG, segRateHz' in single
            and 'store, p, sc, boundary, calibration, rateTransitions, endG, segRateHz' in mso
            and mso.count('IsConditioningRangeCurrent(boundary, calibration, rateTransitions, startG, endG - 1L)') >= 2
            and 'store, plane, sc, boundary, calibration, rateTransitions, endLimit, segRateHz' in stft_text)
    except (IndexError, ValueError):
        return False

assert frozen_fft_stft_wiring(fft, stft, tracker, store_text)
for old, new in [
    ('_scopeChannels = (ScopeChannel[])scopeChannels.Clone();', '_scopeChannels = scopeChannels;'),
    ('lock (stamp)', 'if (true)'),
    ('store.IsConditioningIdentityCurrent(boundary, calibration, rateTransitions)', 'true'),
    ('!sc.IsFrontEndObservationCurrent(frontRevision)', 'false'),
    ('!object.ReferenceEquals(config, _processing)', 'false'),
    ('store, plane, sc, boundary, calibration, rateTransitions, endG, segRateHz', 'store, plane, sc, boundary, calibration, rateTransitions, boundary.PublishedG, segRateHz'),
    ('store, p, sc, boundary, calibration, rateTransitions, endG, segRateHz', 'store, p, sc, boundary, calibration, rateTransitions, boundary.PublishedG, segRateHz'),
]:
    assert old in fft and not frozen_fft_stft_wiring(fft.replace(old, new), stft, tracker, store_text), old
for old, new in [
    ('if (_lastProcessedG > endG) ResetState();', '// no rewind'),
    ('boundary.HasSameStoreGeneration(current)', 'true'),
    ('calibration != currentCalibration || rateTransitions != currentRateTransitions', 'false'),
    ('boundary.SampleIndexEstimated, boundary.FirstValidG, endG, sampleRateHz', 'boundary.SampleIndexEstimated, boundary.FirstValidG, boundary.PublishedG, sampleRateHz'),
]:
    assert old in tracker and not frozen_fft_stft_wiring(fft, stft, tracker.replace(old, new, 1), store_text), old
old = 'store, plane, sc, boundary, calibration, rateTransitions, endLimit, segRateHz'
assert old in stft and not frozen_fft_stft_wiring(fft, stft.replace(old, 'store, plane, sc, boundary, calibration, rateTransitions, boundary.PublishedG, segRateHz', 1), tracker, store_text)
old = '_scopeChannels = (ScopeChannel[])scopeChannels.Clone();'
assert old in stft and not frozen_fft_stft_wiring(fft, stft.replace(old, '_scopeChannels = scopeChannels;', 1), tracker, store_text)
for old, new in [
    ('startG >= snapshot.FirstValidG && startG >= _firstValidG', 'true'),
    ('endG < snapshot.PublishedG && endG < _publishedG', 'true'),
    ('calibration == _calibrationTransitions && rateTransitions == _rateTransitionsAccepted', 'true'),
]:
    # Only mutate the range helper, not another validation earlier in the file.
    begin = store_text.index('internal bool IsConditioningRangeCurrent(')
    mutated = store_text[:begin] + store_text[begin:].replace(old, new, 1)
    assert old in store_text[begin:] and not frozen_fft_stft_wiring(fft, stft, tracker, mutated), old
print('PASS frozen conditioning and serialized FFT stamp structural mutation controls')
