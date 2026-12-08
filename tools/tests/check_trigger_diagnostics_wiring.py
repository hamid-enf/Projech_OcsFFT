#!/usr/bin/env python3
"""Structural guard only: does not exercise WPF, runtime scheduling or hardware."""
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CORE = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition'
APP = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views'


def wiring(scanner, runner, scope, feed):
    try:
        read = scanner.split('long readCursor = _cursor;', 1)[1].split('RequireUnchangedIngress();', 1)[0]
        loop = runner.split('if (diagnostics == null) step = scanner.Step();', 1)[1].split('for (int p = 0; p < sources.Length; p++)', 1)[0]
        capture = scope.split('private bool TryCaptureMultiPlanarAdvanced(', 1)[1].split('internal static string FormatPlanarTriggerDiagnostics', 1)[0]
        # R282-round1: the fast-metrics row's branch string changed in d98bc5c
        # (T-252). The old anchor 'if ((!fast && (m.Count == 0 || ...))' is now
        # 'if ((!fastUsable && (m.Count == 0 || ...))', because the row decides
        # on fastUsable -- fresh OR borrowed-held -- instead of fast alone. The
        # guard was therefore failing on a rename while the law it exists to
        # protect (the row must name WHY a window is unavailable, never blink
        # to an em dash) was intact. Re-anchored on the branch that calls
        # IsFastMetricsReadoutOwned() and re-pinned on the refusal path the
        # commit added: an unavailable snapshot keeps its own reason.
        ui = scope.split('if ((!fastUsable && (m.Count == 0 || IsFastMetricsReadoutOwned()))', 1)[1].split('// R75: the quick-measure chip', 1)[0]
        return all((
            'out published)' in read and 'DiagnosticLastSkipped = missing;' in read,
            'readCursor >= 0 && published >= readCursor' in read,
            'finally' in loop and 'diagnostics.LastSkippedSamples = scanner.DiagnosticLastSkipped;' in loop,
            'ThreadPool.QueueUserWorkItem' in capture and 'if (first || scanFaulted)' in capture,
            'fastSnap.ConditionedWindowUnavailable' in ui and 'fastSnap.UnavailableReason' in ui,
            'MetricPresentation.Unavailable(in fastSnap)' in ui,
            'rawWindow=' in feed and 'reason != _lastUnavailable[ch]' in feed,
        ))
    except IndexError:
        return False


def rearm_wiring(runner, scope, xaml):
    try:
        rearm = runner.split('public static long RearmAtPublishedTail(', 1)[1].split('private static double Milliseconds', 1)[0]
        ac = runner.split('public static long FeedPacedRearm(', 1)[1].split('public static long RearmAtPublishedTail(', 1)[0]
        loop = scope.split('private bool CollectTriggeredWindows(', 1)[1].split('internal static bool PlanarIngressIncomplete', 1)[0]
        warning = scope.split('private void OnStatusTick(', 1)[1].split('UpdatePlanarRunWarning();', 1)[0]
        recovery = runner.split('public static long RecoverPacedRearmGap(', 1)[1].split('public static long RearmAtPublishedTail(', 1)[0]
        return all((
            'cursor < boundary.FirstValidG' in rearm,
            'expectedBoundary.HasSameStoreGeneration(boundary)' in rearm,
            'capture.Generation != boundary.Generation' in ac and 'capture.CalibrationTransitions' in ac,
            'throw new WireCaptureDiscontinuityException("Planar re-arm encountered a wire gap' in ac,
            'RecoverPacedRearmGap(' in loop and 'Interlocked.Add(ref _planarTriggerGapRecoveryPositions, skipped);' in loop,
            'boundary.Gaps.IntersectsInclusive(cursor, boundary.PublishedG - 1)' in recovery
                and 'capture.Generation != boundary.Generation' in recovery
                and 'source.CursorGOrUninitialized != cursor' in recovery,
            'overflow || missing != 0 || gaps != 0' in ac and 'trigger.Feed(index++' in ac,
            'FeedPacedRearm(' in loop and 'advancedNativeCapture' in loop
                and loop.index('FeedPacedRearm(') < loop.index('ApplyChannelFrontEnd('),
            'Interlocked.Add(ref _planarTriggerMonitoredRearmSamples, fed);' in loop
                and 'Interlocked.Add(ref _planarTriggerMonitoredRearmMatches, matches);' in loop,
            'Planar trigger re-arm policy v2' in loop and 'AC-monitored-no-capture' in loop,
            'advancedPlanarBoundary = advancedPlanarSession.Store.CaptureSnapshot();' in loop,
            'advancedPlanarSession.Store.CaptureSnapshot().Generation' not in loop,
            'boundary.Gaps.IntersectsInclusive(cursor, end - 1)' in rearm,
            'IsSnapshotRangeStillRetained(boundary, cursor, end - 1)' in rearm,
            'return end - cursor;' in rearm,
            'advancedPlanarCapture = planarHandled && result != null && result.Triggered;' in loop,
            'if (_singleShot)' in loop and 'Thread.Sleep(40)' in loop,
            'RearmAtPublishedTail(' in loop and 'Interlocked.Add(ref _planarTriggerBlindSamples, blind);' in loop,
            'builtCoupling == ChannelCoupling.AC' in loop and 'builtDataCoupling == ChannelCoupling.AC' in loop
                and '_trigCoupling == TriggerCoupling.AC' in loop,
            '_reusableAdvanced = null;' in loop and 'builtArmRev = -1;' in loop,
            'TriggerBlindWarning.Text' in warning and 'Events may be missed' in warning,
            'x:Name="TriggerBlindWarning"' in xaml,
        ))
    except IndexError:
        return False


def candidate_gap_wiring(scanner, scope):
    try:
        fit = scope.split('internal static bool TryReadPlanarFitProbe(', 1)[1].split('internal static bool ShouldProbeNormalFit(', 1)[0]
        loop = scope.split('private bool CollectTriggeredWindows(', 1)[1].split('internal static bool PlanarIngressIncomplete', 1)[0]
        catch = loop.split('catch (WireCaptureDiscontinuityException ex)', 1)[1].split('catch (Exception ex)', 1)[0]
        return all((
            'block.SkippedSamples > 0 || block.SkippedGapEvents > 0 || block.GapAfter' in fit,
            'throw new WireCaptureDiscontinuityException(' in fit,
            fit.index('block.SkippedSamples > 0') < fit.index('samples = block.Planes'),
            'Planar trigger scan encountered a wire gap.", missing, gaps, 0)' in scanner,
            '_planarTriggerCandidateGapRejections' in catch,
            'ex.SkippedGridPositions' in catch and '_planarTriggerCandidateUnknownSkipped' in catch,
            'Trigger candidate gap rejections at Stop' in scope,
            loop.index('TryReadPlanarFitProbe(') < loop.index('triedNormalAutoFit = true;'),
        ))
    except (IndexError, ValueError):
        return False


def main():
    scanner = (CORE / 'PlanarAdvancedTriggerScanner.cs').read_text(encoding='utf-8-sig')
    runner = (CORE / 'PlanarAdvancedTriggerRunner.cs').read_text(encoding='utf-8-sig')
    scope = (APP / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
    feed = (APP / 'PlanarFastMetricsFeed.cs').read_text(encoding='utf-8-sig')
    xaml = (APP / 'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')
    assert candidate_gap_wiring(scanner, scope)
    assert not candidate_gap_wiring(scanner.replace('Planar trigger scan encountered a wire gap.", missing, gaps, 0)', 'Planar trigger scan encountered a wire gap.")'), scope)
    assert not candidate_gap_wiring(scanner, scope.replace('block.SkippedSamples > 0 || block.SkippedGapEvents > 0 || block.GapAfter', 'false'))
    assert not candidate_gap_wiring(scanner, scope.replace('Trigger candidate gap rejections at Stop', ''))
    assert rearm_wiring(runner, scope, xaml)
    assert not rearm_wiring(runner.replace('boundary.Gaps.IntersectsInclusive(cursor, end - 1)', 'false'), scope, xaml)
    assert not rearm_wiring(runner.replace('expectedBoundary.HasSameStoreGeneration(boundary)', 'true'), scope, xaml)
    assert not rearm_wiring(runner.replace('capture.Generation != boundary.Generation', 'false'), scope, xaml)
    assert not rearm_wiring(runner, scope.replace('FeedPacedRearm(', 'no_feed('), xaml)
    assert not rearm_wiring(runner, scope.replace('RecoverPacedRearmGap(', 'no_recovery('), xaml)
    assert not rearm_wiring(runner.replace('source.CursorGOrUninitialized != cursor', 'false'), scope, xaml)
    assert not rearm_wiring(runner, scope.replace('Interlocked.Add(ref _planarTriggerMonitoredRearmMatches, matches);', ''), xaml)
    assert not rearm_wiring(runner, scope.replace('advancedPlanarSession.Store.CaptureSnapshot();', 'advancedPlanarSession.Store.CaptureSnapshot().Generation;'), xaml)
    assert not rearm_wiring(runner, scope.replace('Interlocked.Add(ref _planarTriggerBlindSamples, blind);', ''), xaml)
    assert not rearm_wiring(runner, scope, xaml.replace('x:Name="TriggerBlindWarning"', ''))
    assert wiring(scanner, runner, scope, feed)
    assert not wiring(scanner.replace('DiagnosticLastSkipped = missing;', ''), runner, scope, feed)
    assert not wiring(scanner, runner, scope.replace('if ((!fastUsable && (m.Count == 0 || IsFastMetricsReadoutOwned()))', 'if (!fastUsable && m.Count == 0)'), feed)
    assert not wiring(scanner, runner, scope, feed.replace('reason != _lastUnavailable[ch]', 'false'))
    print('PASS trigger diagnostics and fast-metric UI structural guards; mutation controls bite')


if __name__ == '__main__':
    main()
