#!/usr/bin/env python3
"""Static wiring guard, not a substitute for runtime/concurrency tests."""
from pathlib import Path

scope = Path('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text()
checks = {
    'legacy count in implementation (not wrapper)':
        'Interlocked.Increment(ref _pathLegacyChunkCalls);\n            int generated = chunk.Length;',
    'direct skip counted at decision':
        'Interlocked.Increment(ref _pathDirectSourceSkips);\n                    continue;',
    'edge fallback counted at call':
        'Interlocked.Increment(ref _pathTriggerEdgeFallback);\n                            if (trace != null) trace.Record(ScopeTraceSite.TriggerFallbackPath, 0, rawPre, rawPost);\n                            result = TriggeredAcquisition.CaptureMulti(',
    'advanced counted at call':
        'Interlocked.Increment(ref _pathTriggerAdvanced);\n                        // The AUTO',
    'planar advanced counted at runner':
        'Interlocked.Increment(ref _pathTriggerAdvancedPlanar);\n            var diagnostics = new Enf.OcsFFT.Core.Acquisition.PlanarAdvancedTriggerDiagnostics();',
    'AUTO planar sweep counted': 'if (planarBlock != null) Interlocked.Increment(ref _pathAutoPlanar);',
    'AUTO fallback sweep counted': 'else Interlocked.Increment(ref _pathAutoFallback);',
    'segmented planar block counted': 'Interlocked.Increment(ref _pathSegmentPlanarBlocks);',
    'rolling synchronized block counted': 'Interlocked.Increment(ref _pathRollingPlanarBlocks);',
    'fast handling counted': 'Interlocked.Increment(ref _pathTriggerFastHandled);',
    'lifetime scope named': '" pathLife=legacy:"',
}
for label, needle in checks.items():
    assert scope.count(needle) == 1, f'{label}: expected exactly one instrumentation site'
    print('PASS', label)
for field in ('LegacyChunkCalls', 'DirectSourceSkips', 'TriggerFastHandled',
              'TriggerEdgeFallback', 'TriggerAdvanced', 'TriggerAdvancedPlanar', 'AutoPlanar', 'AutoFallback', 'SegmentPlanarBlocks', 'RollingPlanarBlocks'):
    assert scope.count(f'Interlocked.Read(ref _path{field})') == 1, field
    assert scope.count(f'Interlocked.Increment(ref _path{field})') == 1, field
    print('PASS atomic increment and census read', field)
assert '&& DirectDrainSourcesMatchSession(_sources, planarSession);' in scope
assert 'session.GetScopeChannelForPlane(planar.PlaneIndex) != ch' in scope
assert 'return count == session.PlaneCount;' in scope
print('PASS direct drain checks complete session/source mapping (static wiring only)')
fast = scope.split('private bool TryCaptureMultiPlanarEdgeFast(', 1)[1].split('\n        // Keep the capture', 1)[0]
assert fast.count('RequireHealthyPlanarTriggerIngress(session);') == 3
assert fast.index('PlanarEdgeFastEligible(') < fast.index('RequireHealthyPlanarTriggerIngress(session);') < fast.index('int totalWin =')
assert fast.index('RequireHealthyPlanarTriggerIngress(session);', fast.index('TryScanEdgeTriggerWindow(')) > fast.index('TryScanEdgeTriggerWindow(')
print('PASS fast trigger checks ingress before fallback eligibility, while waiting and after scan (static wiring only)')
for needle in ('" planarNow=none"', 'censusPlanar.IngestedFrames', 'censusPlanar.RejectedFrames',
               'censusPlanar.FaultCount', 'censusPlanar.Store.IsFaulted',
               'censusPlanar.SampleIndexEstimated', 'censusPlanar.RecorderRejectedChunks'):
    assert needle in scope, needle
print('PASS census includes current session health fields (static wiring only)')
assert scope.count('RequireHealthyPlanarTriggerSources(_sources);') == 5
assert 'if (planar != null) RequireHealthyPlanarTriggerIngress(planar.Session);' in scope
print('PASS edge fallback and advanced capture check source health (static wiring only)')
store = Path('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarAcquisitionStore.cs').read_text()
single_copy = store.split('public int TryCopyNextContiguousCalibratedSegment(', 1)[1].split('public int TryCopySynchronizedContiguousSegment(', 1)[0]
assert single_copy.count('holeCapped = true;') == 1
assert single_copy.index('cursorG += take;') < single_copy.index('gaps[gi].StartG == cursorG')
print('PASS single-channel holeCapped marks the actual returned boundary (static wiring only)')
scan = store.split('public int TryScanEdgeTriggerWindow(', 1)[1].split('/// <summary>M6:', 1)[0]
assert 'bool useCurrentHardwareMap = false' in scan
assert scan.index('lock (_writeGate)') < scan.index('if (useCurrentHardwareMap) triggerMap = _hardwareMaps[triggerPlane];')
assert 'var trigMap = default(Enf.OcsFFT.Core.Acquisition.ChannelLinearMap);' in fast
assert 'out bool overflowed,\n                    true);' in fast
assert fast.index('RequirePlanarTriggerScanRetained(overflowed);') < fast.index('if (scan == 1)')
print('PASS direct edge scans with map chosen under the store write lock (static wiring only)')
assert 'out double capturedRate,' in fast
assert fast.index('RequirePlanarTriggerRate(capturedRate, expectedRawRate);') < fast.index('long advanceTo =')
print('PASS direct trigger checks captured window rate before advancing sources (static wiring only)')

fault_helper = scope.split('private bool StopFaultedPlanarRollingIfNeeded(', 1)[1].split('private void RunDrainTick(', 1)[0]
tick = scope.split('private void RunDrainTick(', 1)[1].split('private string BuildCensusXs()', 1)[0]
assert tick.count('StopFaultedPlanarRollingIfNeeded(myGen,') == 2
assert tick.index('StopFaultedPlanarRollingIfNeeded(myGen, _runPlanarShadow, tapContext.Producer)') < tick.index('bool planarDirectDrain =')
assert tick.index('StopFaultedPlanarRollingIfNeeded(myGen, planarSession, tapContext.Producer)') > tick.index('bool planarDirectDrain =')
assert 'Interlocked.Exchange(ref _planarFaultStopGeneration, myGen)' in fault_helper
assert 'object.ReferenceEquals(ingress, _runPlanarShadow)' in fault_helper
assert 'Stop(why);' in fault_helper
print('PASS observed rolling ingress faults queue a generation-guarded stop before legacy drain (static wiring only)')
identity = scope.split('private bool StopInvalidPlanarRollingIfNeeded(', 1)[1].split('private void RunDrainTick(', 1)[0]
assert 'DirectDrainSourcesMatchSession(_sources, session)' in identity
assert 'if (!_runPlanarLive && !anyPlanar) return false;' in identity
assert 'tapContext.RollingFaulted = true;' in identity
assert tick.count('StopInvalidPlanarRollingIfNeeded(myGen, tapContext)') == 2
assert tick.index('StopInvalidPlanarRollingIfNeeded(myGen, tapContext)') < tick.index('bool planarDirectDrain =')
assert 'fairSource is Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource' in tick
assert 'roundSource is Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource' in tick
print('PASS invalid planar source sets fail closed and cannot enter observed legacy pulls (static wiring only)')
rolling = scope.split('private bool DrainPlanarRollingBlocks(', 1)[1].split('private void RunDrainTick(', 1)[0]
assert 'new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(session, planes, expectedRate)' in rolling
assert 'tapContext.RollingProcessor.Process(block, geo.AcquireMode,' in rolling
assert 'values.AcquiredPlanes[p]' in rolling and 'PublishProcessedAcquisition(' in rolling
assert 'ProcessAcquiredChunk(' not in rolling
assert 'StopPlanarRollingBlockFailure(myGen, session, tapContext.Producer, ex.Message)' in rolling
assert 'if (tapContext.RollingFaulted) return false;' in rolling
assert rolling.index('tapContext.RollingFaulted = true;') < rolling.index('StopPlanarRollingBlockFailure(myGen, session, tapContext.Producer, ex.Message)')
assert '|| tapContext.RollingFaulted) return;' in tick
assert 'bool planarBlockDrain = _runPlanarLive && planarSession != null' in tick
assert 'if (planarBlockDrain) continue;' in tick
print('PASS non-RAW planar rolling uses the synchronized processing engine and shared consumers (static wiring only)')
publish = scope.split('private double[] PublishProcessedAcquisition(', 1)[1].split('private bool NotePlanarDirectBlock(', 1)[0]
rate_edit = publish.split('else if (rate != _tapWireRate[ch] || rawPerOutput != _tapWireRatio[ch])', 1)[1].split('else if (rawStart > _tapRawWireEnd[ch])', 1)[0]
assert 'wireStart = _tapWireEnd[ch];' in rate_edit and 'wireStart = rawStart / rawPerOutput;' not in rate_edit
assert 'wireStart = AdvanceRollingGap(wireStart, missing, rawPerOutput, out gapOut);' in rate_edit
assert 'seamR65 = true;' in rate_edit
assert 'wireStart = AdvanceRollingGap(_tapWireEnd[ch], missing, rawPerOutput, out gapOut);' in publish
assert 'long nextOutput = checked(wireStart + chunk.Length);' in publish
assert publish.index('long nextOutput = checked(wireStart + chunk.Length);') < publish.index('ScopeTapHub.TryNoteGap(tapContext.Producer, ch, recGap);')
print('PASS output-grid rate edit preserves frontier and marks coincident raw gaps (static wiring only)')
math_add = scope.split('private void MathTickAdd(', 1)[1].split('private static readonly double[] NoMathSamples', 1)[0]
math_eval = scope.split('private double[] EvaluateMathAligned(', 1)[1]
assert 'if (seamR65) ResetMathWarmHistory();' in math_add
assert math_add.count('ResetMathWarmHistory();') >= 3  # seam, anchor disagreement, bounded-queue drop
assert 'string.Equals(_mathWarmFormula, _mathFormula, StringComparison.Ordinal)' in math_eval
assert 'ResetMathWarmHistory();' in math_eval.split('long start = long.MinValue;', 1)[0]
assert 'int keep = Math.Min(fed, warmWant);' in math_eval
assert 'Array.Copy(scratch, fed - keep, history, 0, keep);' in math_eval
assert 'Array.Copy(scratch, 0, history, keep, fed);' not in math_eval
print('PASS math warm tails retire on discontinuity and formula/rate edits without duplicate prefixes (static wiring only)')
centre = scope.split('internal static double RollingGroupCentreSeconds(', 1)[1].split('internal static void PlanPlanarRollingDrain(', 1)[0]
assert 'GroupSpan(d, mode == AcquireMode.HighRes)' in centre
assert 'GroupCenterOffsetSeconds(span, activeRate * d)' in centre
assert 'RollingGroupCentreSeconds(\n                            geo.ActiveSampleRate, geo.DecimFactor, geo.AcquireMode)' in rolling
assert 'RollingGroupCentreSeconds(\n                geo.ActiveSampleRate, geo.DecimFactor, geo.AcquireMode)' in scope
assert 'RollingGroupCentreSeconds(tickRateR66, mathDecimation, mathMode)' in tick
assert 'mathCentre, mathAnchor, mathCentre);' in tick
assert 'FeedStreamMirrorWithGroupCentre(ch, view, rate, xOffset, wireStart, groupCentreR634)' in scope
print('PASS shared rolling group-centre uses the raw clock for channels and math (static wiring only)')
assert 'ConfigureRollingClockDomains();' in scope
assert 'DirectDrainSourcesMatchSession(_sources, session)' in scope
assert 'ScopeChart.NoteStreamClock(ch, wireStart, rate);' in scope
chart = Path('OcsFFT_Solution/src/OcsFFT.App/Controls/NativeScopeChart.cs').read_text(encoding='utf-8-sig')
assert 'if (_lineClockFollower[line])' in chart
assert 'Derived samples do not fit a known acquisition-clock epoch.' in chart
assert 'if (!_lineClockFollower[line])' in chart
assert 'TryGetDerivedClockSpan(5, firstIndex, common + warm, mathRate, out firstSeconds)' in math_eval
assert 'MathEngine.EvaluateCommonPrefixAt(_mathFormula,' in math_eval
assert 'long firstIndex = start - warm;' in math_eval
print('PASS synchronized rolling math follows a guarded acquisition clock (static wiring only)')
assert '&& PlanarFastMetricsEligibleForWire(_runXferFamily);' in scope
policy = scope.split('internal static bool PlanarFastMetricsEligibleForWire(', 1)[1].split('private bool IsFastMetricsReadoutActive()', 1)[0]
assert 'return family == Enf.OcsFFT.Core.Signals.WireFamily.Raw;' in policy
print('PASS non-RAW rolling does not bypass acquired-stream measurements (static wiring only)')
rolling_geometry = scope.split('internal static void PlanPlanarRollingDrain(', 1)[1].split('private bool DrainPlanarRollingBlocks(', 1)[0]
assert 'double inputRate = outputRate * decimation;' in rolling_geometry
assert 'StreamDrain.TimeBoxFraction(inputBacklog, nominalInputPoints)' in rolling_geometry
assert 'StreamDrain.DebtPointsPerTick(inputRate, elapsedMs)' in rolling_geometry
assert 'PlanPlanarRollingDrain(tickRate, Math.Max(1, decimation), TickIntervalMs,' in scope
pump = scope.split('internal static int PumpPlanarRollingBlocks(', 1)[1].split('private void StopPlanarRollingBlockFailure(', 1)[0]
assert 'int request = Math.Min(slice, Math.Min(budget - consumed, available));' in pump
assert 'reader.ConsumeNext(request,' in pump and 'if (request < slice) break;' in pump
reader = Path('OcsFFT_Solution/src/OcsFFT.Core/Acquisition/PlanarSynchronizedReader.cs').read_text(encoding='utf-8-sig')
assert 'public PlanarSynchronizedBlock Read(int maxCount)' in reader and 'return ReadCore(maxCount, false);' in reader
assert 'public void ConsumeNext(int maxCount' in reader and 'if (_inBorrowedCallback)' in reader
assert 'CopySynchronizedContiguousSegmentOwned(ref next, maxCount, out planes,' in reader
assert 'if (count == 0) planes[p] = Array.Empty<double>();' in reader
assert 'Array.Copy(planes[p], _borrowedShortBuffers[p], count);' in reader
assert 'planes[0].BufferedCount >= slice' not in pump
focused_runner = Path('OcsFFT_Solution/tests/OcsFFT.App.Planar.Tests/Program.cs').read_text(encoding='utf-8-sig')
assert '"PlanarRollingShortTail"' in focused_runner
print('PASS rolling geometry uses input grid, bounded budget and short-tail service (static wiring only)')


assert 'DisablePlanarTapsForProducer(producer);' in fault_helper
assert 'DisablePlanarTapsForProducer(tapContext.Producer);' in tick
assert 'object.ReferenceEquals(owner.Producer, producer)' in scope
assert 'SetPlanarFftEligible(ScopeTapHub.Current.RunId, false)' not in tick
print('PASS retired drain cannot disable a successor producer tap by current run id (static wiring only)')

startup = scope.split('private bool TryBuildSources(', 1)[1].split('private Enf.OcsFFT.Core.Signals.WireFamily', 1)[0]
assert 'PlanarTriggerRetentionNeed(WindowSamples(boardEffGrid / Math.Max(1, _decimFactor))' in startup
assert 'triggerRetentionNeed > planarRetention' in startup
assert '((long)_preSamples + _postSamples)' not in startup
print('PASS trigger retention planned from current echoed grid, not previous run fields (static wiring only)')

advanced = scope.split('private bool TryCaptureMultiPlanarAdvanced(', 1)[1].split('private bool TryCaptureMultiPlanarEdgeFast(', 1)[0]
assert 'MapAdvancedPlanarSources(sources, session)' in advanced
assert 'PlanarAdvancedTriggerRunner.Capture(' in advanced
assert (advanced.index('RequireHealthyPlanarTriggerIngress(session);')
        < advanced.index('Interlocked.Increment(ref _pathTriggerAdvancedPlanar);')
        < advanced.index('PlanarAdvancedTriggerRunner.Capture('))
assert advanced.count('RequireHealthyPlanarTriggerIngress(session);') == 2
assert 'RequirePlanarTriggerRate(captured.SampleRateHz, expectedRawRate);' in advanced
assert 'bool planarHandled = TryCaptureMultiPlanarAdvanced(' in scope
assert 'TryReadPlanarFitProbe(_sources, _runPlanarShadow, triggerChannel,' in scope
assert 'ShouldProbeNormalFit(probeNormalFit, MonoClock.DueSince(armStartTicks, 900), result)' in scope
assert '(timeout != null && timeout())' in advanced
assert 'autoAllowsAlignmentFallback' not in advanced
assert 'result = TriggeredAcquisition.CaptureMultiAdvanced(' in scope
print('PASS planar advanced trigger and fit probe wired; nonplanar fallback remains (static wiring only)')

auto = scope.split('private void AutoSweep(', 1)[1].split('private void ObserveAutoWireChunk', 1)[0] if 'private void ObserveAutoWireChunk' in scope.split('private void AutoSweep(', 1)[1] else scope.split('private void AutoSweep(', 1)[1].split('private void StopForZeroChannelIdle()', 1)[0]
assert 'TryReadPlanarAutoBlock(_sources, _runPlanarShadow, rawRequest,' in auto
assert 'planarBlock.SkippedSamples > 0' in auto and 'planarBlock.Overflowed' in auto
assert 'MarkAutoDiscontinuity(ch);' in auto and 'AdvanceDrainGrid(ref _autoGridIdentity[ch]' in auto
seam = scope.split('private void MarkAutoDiscontinuity(int ch)', 1)[1].split('private void ObserveAutoWireChunk', 1)[0]
for required in ('_decimators[ch].ClearCarry();', '_streamPairs[ch].Reset();', '_avgers[ch].Reset();',
                 '_envelopes[ch].Reset();', '_measurements[ch].MarkDiscontinuity();', '_autoDeepSeamPending[ch] = true;'):
    assert required in seam
assert 'chunk = _streamPairs[ch].Process(chunk, _acquireMode);' in auto
assert 'if (_autoGridIdentity[ch].HasValue) MarkAutoDiscontinuity(ch);' in scope
assert '_autoGridIdentity[i] = default(DrainGridIdentity);' in scope
reset_triggered = scope.split('private void ResetTriggeredStreamState()', 1)[1].split('private void MarkAutoDiscontinuity', 1)[0]
for required in ('_decimators[ch].Reset();', '_streamPairs[ch].Reset();', '_avgers[ch].Reset();',
                 '_envelopes[ch].Reset();', '_chanCfg[ch].Reset();'):
    assert required in reset_triggered
triggered_start = scope.split('private void StartTriggered(bool single)', 1)[1].split('private void ', 1)[0]
assert triggered_start.index('ResetTriggeredStreamState();') < triggered_start.index('_triggerMode = true;')
assert 'else chunk = PullAutoRawSegment(_sources[ch], rawRequest, out wireStart);' in auto
auto_reader = scope.split('internal static Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedBlock TryReadPlanarAutoBlock(', 1)[1].split('internal static bool TryReadPlanarFitProbe(', 1)[0]
assert 'if (byPlane == null) return null;' in auto_reader and '.ReadContiguous(count)' in auto_reader
assert '!PlanarAdvancedCursorsAligned' not in auto_reader
print('PASS AUTO uses contiguous planar blocks and marks known discontinuities; nonplanar fallback remains (static wiring only)')

handoff = scope.split('private void FinishAutoSweepHandoff(', 1)[1].split('internal static bool ShouldStopPlanarAutoFailure', 1)[0]
assert handoff.count('RequireHealthyPlanarTriggerIngress(sweepSession);') == 2
assert handoff.index('RequireHealthyPlanarTriggerIngress(sweepSession);') < handoff.index('AutoSweep(sweepSession != null ? sweepSession.Trace : null);')
assert handoff.index('RequireHealthyPlanarTriggerIngress(sweepSession);', handoff.index('AutoSweep(sweepSession != null ? sweepSession.Trace : null);')) > handoff.index('AutoSweep(sweepSession != null ? sweepSession.Trace : null);')
assert 'ShouldStopPlanarAutoFailure(_running, myGeneration, _triggerGeneration,' in handoff
assert 'Stop("AUTO planar acquisition stopped: "' in handoff
print('PASS AUTO planar sweep failure stops matching session instead of repeated retry (static wiring only)')

seg = scope.split('private bool RunSegmentedCapture(', 1)[1].split('private void PushSegmentHistory(', 1)[0]
assert 'MapAdvancedPlanarSources(_sources, segmentSession)' in seg
assert 'new Enf.OcsFFT.Core.Acquisition.PlanarSynchronizedReader(' in seg
assert 'TryConsumePlanarSegmentBlock(planarReader, ChunkSize, collector,' in seg
assert 'feedSamples(chunks);' in seg and 'collector.Feed(index, sample)' in seg
assert 'finally { Array.Clear(chunks, 0, chunks.Length); }' in seg
helper = scope.split('internal static bool TryConsumePlanarSegmentBlock(', 1)[1].split('private bool RunSegmentedCapture(', 1)[0]
assert 'reader.ConsumeNext(count,' in helper and 'catch (InvalidOperationException ex)' in helper
assert helper.index('PlanarSegmentBlockRefusal(block, allowApproximate)') < helper.index('consume(block)')
assert 'if (enteredConsumer) throw;' in helper and helper.count('collector.Stop(fault)') == 2
assert 'if (_stopTriggered || generation != _triggerGeneration) break;' in seg
assert 'planarReader != null ? (double?)segmentSampleRate : null' in seg
segment_history = scope.split('private void PushSegmentHistory(', 1)[1].split('private ChannelFrontEndState[] ApplyChannelFrontEnd(', 1)[0]
assert '_history.Add(dense.ToArray(), capturedRawRate ?? _sources[triggerChannel].SampleRateHz,' in segment_history
assert 'out capturedSubscriptionEpoch, capturedRawRate)' in segment_history
assert '(capturedRawRate ?? _sources[ch].SampleRateHz)' in scope
policy = scope.split('internal static string PlanarSegmentBlockRefusal(', 1)[1].split('private bool RunSegmentedCapture(', 1)[0]
assert 'block.Overflowed || block.SkippedSamples > 0 || block.SkippedGapEvents > 0' in policy
assert 'block.Estimated && !allowApproximate' in policy
assert 'anyIndexed && planarReader == null' in seg
print('PASS segmented planar reader checks gap/overrun/index policy before feeding; nonplanar fallback remains (static wiring only)')

recovery = Path('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.ReliableUdp.cs').read_text()
abandon = recovery.split('private bool AbandonRecovery(', 1)[1].split('private void StopOrderedRecovery(', 1)[0]
assert abandon.index('_wireAxisEstimated = true;') < abandon.index('OnDatagramCore(held.Bytes')
assert abandon.index('_wireAxisEstimated = true;') < abandon.index('_repairFailures++')
assert '(expectedMissing.HasValue && _repairNext != expectedMissing.Value)' in abandon
assert 'requirePending && _repairPending.Count == 0 && !_repairTerminal && !_repairHole' in abandon
assert abandon.index('(expectedMissing.HasValue') < abandon.index('_wireAxisEstimated = true;')
print('PASS failed replay marks held suffix estimated before parser publication (static wiring only)')
