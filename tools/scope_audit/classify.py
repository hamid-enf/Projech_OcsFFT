#!/usr/bin/env python3
"""Scope-panel audit classifier -- the map every audit session reads.

WHY THIS FILE EXISTS
--------------------
Four scope audits already sit in docs/ and all four stopped short, for one
shared reason: they counted DEFECTS toward a target number, so nobody could
ever see which lines had never been read. This script fixes that by making
the partition reproducible and total: every method in the panel gets exactly
one unit, and the sum of the units is the file.

Run it, get the same numbers, extend the rules when a method lands in Z.
Z must be zero before any unit is considered closed.

Usage:
    python3 tools/scope_audit/classify.py            # summary
    python3 tools/scope_audit/classify.py --unit C   # list C's methods
    python3 tools/scope_audit/classify.py --z        # the stragglers
    python3 tools/scope_audit/classify.py --tsv      # full assignment

Requires: pip install tree-sitter tree-sitter-c-sharp
"""
import sys, os, re, collections

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"

# Ordered rules: FIRST match wins, so specific patterns must come first.
# Every rule is (regex, unit). Units are defined in SCOPE_CLOSURE_PLAN.md.
RULES = [
    # ---- N. SCPI / instrument surface (ScopeScpiInstrument and delegates) --
    (r'^(CreateScpiInstrument|GetSampleRate|GetChannelUnit|IsRunning|Identity|WaitNoThrow)$', 'N'),

    # ---- A. Lifecycle: start, stop, teardown, refusal, restart ------------
    (r'^(StartRolling|StartTriggered|StartSegmented|StartSearchScanCore|RunSegmentedCapture)$', 'A'),
    (r'^(StartLiveFft|StartMask|BeginLiveView|BeginFileView|StartLazyTriggerScan)$', 'A'),
    (r'^(StartDeepEnvelope|StartReferenceAlignment|Run|OnRunStop|RunAutoSweepHandoff)$', 'A'),
    (r'^(Stop|StopRunDevice|StopForZeroChannelIdle|StopIfRunningForFaultStorm|StopRun)$', 'A'),
    (r'^(TeardownChain|TeardownDevice|FaultTeardown|RegisterDeviceTeardown|RetireMissingTriggeredChannel)$', 'A'),
    (r'^(DeferStartIfTeardownBusy|RestartAfterTeardown|RefuseFileZoom|RefuseNewRunWhileHeld)$', 'A'),
    (r'^(SendSegmentedRefusal|SegmentedPayloadRefusal|SegmentedRateRefusal|FileExportRefusal|TransferHint)$', 'A'),
    (r'^(AttachPump|DetachPump|TryRetirePump|DisposePumpBundle|SpawnDrainWorker|DrainWorkerLoop)$', 'A'),
    (r'^(RetireLazyScan|CancelLazyScanByUser|RetireReferenceRead|RetireReferenceAlignment)$', 'A'),
    (r'^(RetireFileViewJobs|RetireMaskSaveQueueR\d+|DrainMaskSaveQueueR\d+|ExportProgressR\d+)$', 'A'),
    (r'^(EnsureSingleArmTimer|EnsureTriggerStatusTimer|EnsureAutoTimer|OnAutoSweepTimer)$', 'A'),
    (r'^(SingleStep|OnSingle|OnSingleCore|OnGoSample|OnGoSampleKey|OnResumeLive|OnDisplayHold)$', 'A'),
    (r'^(EnterZeroChannelIdleRun|PrepareDisplayForRun|PrepareSessionOwner|OnWindowClosed|ConfigChanged)$', 'A'),

    # ---- B. Sources, front-end, ADC pacing, transfer mode -----------------
    (r'^(TryBuildSources|BuildSources|RebuildSources|TryCurrentLinearQuantity)$', 'B'),
    (r'^(ApplyChannelFrontEnd|ApplyChannel|ApplyChannelQuantity|ApplyCoupling|UpdateCouplingUnit)$', 'B'),
    (r'^(ApplyDac|ReapplyDacHardwareAsync|ApplyCalibration|ApplyGraticule|ApplyPageAnchor)$', 'B'),
    (r'^(SetSampleRate|SelectedSampleRate|AcquiredRateHz|MeasurementRateHz|StaticWindowRateHz)$', 'B'),
    (r'^(Adc|CurrentAdcSiliconCeilingHz|CurrentStartRateCeilingHz|HasKnownH743|HasUsableSampleTimeControl)$', 'B'),
    (r'^(AdcSampleTimeX10|AdcResolutionBits|AdcResolutionPending|SyncSampleTimeUi|SyncExpertAdcPacingUi)$', 'B'),
    (r'^(SelectedTransferMode|SelectedTransferK|TransferPending|SetRateDial|OnRateDialChanged|OnSincChanged)$', 'B'),
    (r'^(MapWireFamily|BuildTapProvenance|RetainedTriggeredGridRate|CountEnabledChannels|ActiveChannelUnits)$', 'B'),

    # ---- C. Drain, tick clock, lockstep, decimators -----------------------
    (r'^(RunDrainTick|OnStreamTick|DrainSlice|DrainTapContext|PublishDrainInputs|PublishDrainStats)$', 'C'),
    (r'^(ProcessAcquiredChunk|ProcessDecimatorSegment|Process$|AdvanceDrainGrid|CarryDrainSeam)$', 'C'),
    (r'^(Lockstep|LockstepWireIndex|LockstepLeader|LockstepSpread|LockstepGroupPending)$', 'C'),
    (r'^(LockstepMinWireIndex|LockstepMinPulled|LockstepSiblingCanCatchUp|TryGetWireStart|TryGetLiveEdgeX)$', 'C'),
    (r'^(QueueTail|EnqueueBounded|AutoWireCarryBreak|ObserveAutoWireChunk|ClearCarry|Reset)$', 'C'),
    (r'^(PullAutoRawSegment|ExtendAutoSweepBounds|AutoSweepPreSamples|AutoSweepBudgetMs|AutoRawRequestCount)$', 'C'),
    (r'^(SummarizeStreamAccounting|AddIndexAccounting|EmitWireIndex|LiveBacklog|RollingRetentionFillPercent)$', 'C'),
    (r'^(EnsureRollingRetention|RollingSlideSeconds|RollingMirrorTarget|InsideWindow|MathTickAdd)$', 'C'),
    (r'^(MathTickEnsure|MathTickStop|MathTickReset|MathUsesChannels|MathWireMaxR\d+|MathFedMax|MathLeadIndexR\d+)$', 'C'),
    (r'^(MathPairLagMs|MathFedSpreadMs|VisibleSampleSpan|LifetimeSamples|DrawnWindowSpreadMs)$', 'C'),

    # ---- D. Trigger and auto-set -----------------------------------------
    (r'^(Trigger|Arm|Holdoff|AutoSet|AutoSweep|FitTrigger|Transition|NthEdge|PulseWidth|Glitch|Timeout)', 'D'),
    (r'^(TryReadTriggerOptions|CollectTriggeredWindows|DisplayTriggered|TriggerLoop|TriggerLoopTail)$', 'D'),
    (r'^(UpdateTriggerLevelMarker|UpdateTriggerControls|UpdateTriggerSignalStats\w*|TriggerFamilyName|TriggerTypeName)$', 'D'),
    (r'^(ApplyTriggerOptionsLive|InvalidateTriggerForFrontEnd|WrapTriggerForChannelCoupling|OrientTrigger)$', 'D'),
    (r'^(ChannelTriggerLevelForStream|RawLevel|RawTrigLevel|OrientedLevel|OrientedThresholdFromVolts|Hyst|RawHysteresis)$', 'D'),
    (r'^(BuildEdgeStream|BuildFileTrigger|BuildMonoFileTrigger|BuildAdvancedTrigger|FileTriggerFingerprint)$', 'D'),
    (r'^(CountDirectedCrossings|TryFindObservedRuntBounds|TryFindObservedGlitchLimit|FirstTransitionSpanMs)$', 'D'),
    (r'^(LongestBRunAfterArm|TryGetGateSeconds|WindowSamples|WindowSamplesAt|RefreshTriggerWindow)$', 'D'),
    (r'^(TriggeredGroupCentreSeconds|TriggeredMeasurementStart|RetainedTriggeredGridRate|HandleTriggeredDisplayError)$', 'D'),
    (r'^(TryPublishTriggeredDisplay|DisplayLatestTriggered|TriggerDisplayIsNew|IsTriggerParameterControl)$', 'D'),
    (r'^(RiseFallTimeRule|RuntRule|EdgeRule|TryFindObservedRuntBounds)$', 'D'),

    # ---- E. Rendering, axes, transforms, chart surface --------------------
    (r'^(Display|Render|Redraw|Draw|Paint|Refresh|ScopeChart|ScopeZoomChart|Plot)', 'E'),
    (r'^(Transform|ExactSlice|TrimTo|SdivSecondsAtIndex|XPosSeconds|ApplyXPosition|ApplyXRange)$', 'E'),
    (r'^(VdivOf|PositionOf|AddCell|SetRow|MakeAccentBrush|AddCell|BuildMeasurementGrid)$', 'E'),
    (r'^(ChooseVdivIndexKeepingPosition|RefreshVerticalIfIdle|RedrawTriggeredVertical|RedrawTriggeredXy)$', 'E'),
    (r'^(UpdateAnalysisOverlays|ApplyChartRenderVisibility|SetHideChartRender|ApplyChartRenderPausedBanner)$', 'E'),
    (r'^(ShowDeepResult|ShowGoControls|ShowHistoryChannels|ApplyDisplayVisibility)$', 'E'),
    (r'^(ApplyLazyTriggerWindow|ApplyRecordWindow|ApplyPageAnchor|AdoptPageAnchor|ReleasePageAnchor)$', 'E'),
    (r'^(ApplyOptionsDock|SetOptionsDock|SetOptionsPanelOpen|OptionsPanelPx|CaptureOptionsPanelSize)$', 'E'),
    (r'^(ClampOptionsPanelPx|OnOptionsHeaderUp|OnOptionsHeaderDown|OnOptionsHeaderMove)$', 'E'),
    (r'^(ApplyCursors|PlaceCursorsInDefaultPositions|OnCursorsChanged|SlideRollingCursors)$', 'E'),
    (r'^(ResetDisplayBuffers|ResetAcquisitionMeters|InvalidateTriggerForFrontEnd)$', 'E'),
    (r'^(ApplyMinMaxToCharts|SyncChannelVisibility|UpdateViewBadge|ComposeMathTraceNote)$', 'E'),

    # ---- F. FFT and spectral --------------------------------------------
    (r'(Fft|Spectrum|Harmonic|Spectral|Thd|Snr|Sfdr)', 'F'),

    # ---- G. Mask / pass-fail --------------------------------------------
    (r'^(Mask|PassFail|Verdict|LimitLine|WholeField|MaskLibField|BlankStatsRow|HasMaskWindow)$', 'G'),
    (r'^(OnMask|FeedMaskVerdict|DrawMask|ClearMaskOverlay|MaskScreenOffset|UpdateMask\w+|CurrentMaskActionSettings)$', 'G'),
    (r'^(IsNonFinite|UpdateMaskParseStatus|UpdateMaskRunStats|BuildStatsPanel|UpdateStatsPanel)$', 'G'),

    # ---- H. Math and analysis -------------------------------------------
    (r'^(Math|Aligned|Xy|Histogram|Eye|Jitter|Cdr|Bathtub|Search|Fit|Evaluate)', 'H'),
    (r'^(TryGetDrawnCoverage|TryGetDrawnWindow|ScoreAndRankWindows)$', 'H'),

    # ---- I. Persist, session, log, files ---------------------------------
    (r'^(Export|Import|Save|Load|Session|Record|Logger|Log[A-Z]|Archive|Replay|Recover|Convert|Document)', 'I'),
    (r'^(EnsurePersist|AppendPersistCarry|AppendDeepChunk|TrySnapshotDeep|TryCopyContinuousDeepTail)$', 'I'),
    (r'^(Persist|Persistence|Prune|History|ShowHistory|PushSegmentHistory|PruneHistorySidecars)$', 'I'),
    (r'^(SaveAppConfigQuiet|SaveChannelConfig|RestoreChannelConfig|RestoreSessionSelection|RestoreSessionQuantity)$', 'I'),
    (r'^(TryBuildSources.*)?^$', 'I'),

    # ---- J. Statistics, meters, readouts, census -------------------------
    (r'^(Census|Coverage|Anomaly|Diagnostic|BuildCensus)', 'J'),
    (r'^(UpdateGcRates|Meter|Measure|Readout|Cursor|Unit|Badge|Accent)', 'J'),
    (r'^(UpdateStatsPanel|UpdateStatus|UpdateStatusInner|UpdateCursorReadout|UpdateVerticalReadouts)$', 'J'),
    (r'^(UpdateXReadouts|UpdateTimebaseReadout|UpdateMathReadouts|UpdateChannelUnitLabels)$', 'J'),
    (r'^(SetReadout|DisplayLiveFftPeakHz|DisplayDataUnit|ChannelUnit|RecordAcquisitionVpp)$', 'J'),
    (r'^(HasDeviceIndexIntegrityAnomaly|UpdateTriggerSignalStats|MeasureSignalSummary)$', 'J'),
    (r'^(CopyCensusToClipboard|BuildCensusCoverage|BuildCensusXe|BuildCensusXo|BuildCensusXs)$', 'J'),
    (r'^(BuildCensusEpochs|BuildCensusPhosphor|MeterWindow|MeterWindowCached|MeterWindowRate|BumpMeterWindow)$', 'J'),
    (r'^(MeterTailIsContinuous|ResetAcquisitionMeters|SummarizeStreamAccounting)$', 'J'),

    # ---- K. Config, profile, parsing ------------------------------------
    (r'^(Config|Setting|Profile|Option|Budget|Choice|Combo|Pacing|Expert)', 'K'),
    (r'^(Cfg|Parse|TryParse|ParseInt|ParseScalar|TryParseEngineering)$', 'K'),
    (r'^(DescribeAverageCorner|DescribeRejectWidthTime|DecayFactorFromCombo|SelectedXy\w*)$', 'K'),

    # ---- L. Hint, status text, formatting -------------------------------
    (r'^(Hint|Status|Notice|Warn|Announce|Post)', 'L'),
    (r'^(Format|OrdinalWord|DescriptionOf|TransitionSuffix|alignedStatus|RefusalSentence)$', 'L'),
    (r'^(RecordingHolesSentence|CombineStopAccountingHint|ExplainRejectWidth)$', 'L'),

    # ---- M. UI event handlers -------------------------------------------
    (r'^On[A-Z]', 'M'),

    # ---- O. Calibration --------------------------------------------------
    (r'^(Cal|Calib|Zero|Probe|Trim|Vref|SetCalStudioStatus|RefreshSelectedCalChannelFields)', 'O'),
    (r'^(OnCal|OnProbe|OnApplyDacCal|OnReadCal|OnResetNominalCal|OnImportEnfCal|OnExportEnfCal)$', 'O'),
    (r'^(TryAutoTrim|TrySampleRawPinVolts|OnAutoTrim|OnSolveApplyChannelCal|SyncScopeCalibrationUi)$', 'O'),

    # ---- Q. Capture modes (lossless, lazy, segmented, rolling) ----------
    (r'^(Lossless|AttachLossless|DetachLossless|RetireLossless|BuildLossless|OnLossless|FinishedSnapshot)$', 'Q'),
    (r'^(ApplyMinMaxToCharts|OnMinMaxChanged|PaintLosslessStatus|LosslessBudgetBytesFromUi)$', 'Q'),
    (r'^(DisplayLazyCapture|LazyScan|ApplyLazy|BeginLiveView|ApplyRecordWindow)$', 'Q'),
    (r'^(OpenCapture|CapturesToSave|RunCaptureWrite|WriteCapture|PublishOpenedCapture|OpenCapture\w*)$', 'Q'),
    (r'^(SetCaptureButtonsEnabled|BuildLosslessDiskPath|AttachLosslessToSources)$', 'Q'),
    # ---- closing the Z list (round 1, measured) --------------------------
    # Constructors go with the class they belong to.
    (r'^\.ctor:OscilloscopeWindow$', 'A'),          # the window's own init
    (r'^\.ctor:', 'E'),                             # nested helper structs/classes
    (r'^(LiveDeviceTeardowns|CanApplyTeardownHint|HasDetachedRunBundle)$', 'A'),
    (r'^(ResumeLiveWindow|FinishAutoSweepHandoff|NewAutoTapWindowIdentity)$', 'A'),
    (r'^(TransformDrain)$', 'E'),
    (r'^(SelectOptionsTab|SetDisplaySelectorsHeld|UpdateChartRenderPausedBanner)$', 'E'),
    (r'^(FirstEnabledChannel)$', 'B'),
    (r'^(ConfirmedPackedWireHint|FormatPackedWireStatus|ActiveTransportLinkBudgetBps)$', 'B'),
    (r'^(UpdateSampleTimeHint|PersistAdcPacingSetting)$', 'B'),
    (r'^(QueuePyramidZoomRefresh|TryDrawFileZoomPyramid)$', 'E'),
    (r'^(AutoExportPairIsUnverified|RollingExportPairNeedsIndexProof)$', 'I'),
    (r'^(HistoryCaptureMayPublish|PushCaptureHistory|PruneByLiveIds)$', 'I'),
    (r'^(MapSessionChannels|BuildSessionDocument|ApplySessionConfig|RestoreGlitchPolarityIndex)$', 'I'),
    (r'^(AddSessionRefusal)$', 'I'),
    # R746c: a method ADDED BY a fix leaves the map. IsFinite and
    # AddSessionRefusal were both born in unit I's repairs and landed in Z
    # -- so the partition was total when the audit opened and not total
    # when it closed. Any future repair that introduces a helper must add
    # its rule in the same commit, or Z fills up again.
    (r'^(CfgDouble|CfgBool|CfgString|ParseBudgetCap|IsFinite)$', 'K'),
    (r'^(LiveHistorySpanSeconds|SetFileMeasurementWindow|ValidateFileMathWindow)$', 'H'),
    (r'^(UpdateTraceNotices|RefuseTriggerSearch)$', 'L'),
    (r'^(UpdateSearchLiveBadge|SchedulePendingSearchRefresh|InvalidateSearchForNewWindow)$', 'H'),
    (r'^(InvalidateSearchForNewCriteria|StartSearchScan|ApplySearchResult)$', 'H'),
    (r'^(LazyScanNote|LazyScanProgressLine|RunStateSegment)$', 'L'),
    (r'^(Format\w+|HystDisplay|RawHysteresisFor|FormatCallbackFaultCount)$', 'L'),
    (r'^(EnsurePersistence|ResetPersistenceBuffers|EnsurePersistRings)$', 'I'),
    (r'^(RetireDeepMeasureForNewOwner|CollectExportChannels)$', 'I'),
    (r'^(FormatMaskTime|ParseMaskSegments)$', 'G'),
    (r'^(ReadAutoSetRingTail|ReadAutoSetFileTail|ReadAutoSetScan)$', 'D'),
    (r'^(FormatCursorVolts|FormatCursorDivisions|FormatCursorSeconds)$', 'L'),
    (r'^(FormatTrigVolt|FormatTrigTime)$', 'L'),
    (r'^(ReportWorkbenchBusy)$', 'L'),
    (r'^(TrySampleRawPinVoltsForCal|TryAutoTrimPa4Preconditions)$', 'O'),
    (r'^(RetireLosslessLeg|WriteCaptureCsv|WriteCaptureBin|SelectedSampleRateOnWorker)$', 'Q'),
    (r'^(EstimateTriggeredAcPrimeBaseline)$', 'D'),
    (r'^(IsChannelEnabled|SetChannelEnabled|Clear)$', 'N'),
]

DOMAIN_NAMES = {
    'A': 'چرخهٔ عمر و شروع اکتساب',
    'B': 'منابع، front-end، ADC و انتقال',
    'C': 'drain، ساعت tick، lockstep، decimator',
    'D': 'trigger و auto-set',
    'E': 'رسم، محور، transform و چیدمان',
    'F': 'FFT و طیف',
    'G': 'ماسک، pass/fail، آمار پنل',
    'H': 'ریاضی و تحلیل',
    'I': 'ذخیره، نشست، لاگ، فایل',
    'J': 'آمار، متر، readout، census',
    'K': 'پیکربندی و تجزیه',
    'L': 'متن راهنما، وضعیت، قالب‌بندی',
    'M': 'رویدادهای UI',
    'N': 'SCPI و سطح instrument',
    'O': 'کالیبراسیون',
    'Q': 'حالت‌های capture و lossless',
    'Z': 'طبقه‌بندی‌نشده',
}


def parse_methods(path):
    import tree_sitter_c_sharp as tscs
    from tree_sitter import Language, Parser
    lang = Language(tscs.language())
    parser = Parser(lang)
    raw = open(path, 'rb').read()
    src = raw[3:] if raw.startswith(b'\xef\xbb\xbf') else raw
    tree = parser.parse(src)
    out = []

    def text(n):
        return src[n.start_byte:n.end_byte].decode('utf-8', 'replace')

    def walk(n, cls=None):
        if n.type in ('class_declaration', 'struct_declaration'):
            cls = ''
            for c in n.children:
                if c.type == 'identifier':
                    cls = text(c)
                    break
        if n.type in ('method_declaration', 'constructor_declaration'):
            name = ''
            for c in n.children:
                if c.type == 'identifier':
                    name = text(c)
            if n.type == 'constructor_declaration':
                name = '.ctor:' + name
            start = src[:n.start_byte].count(b'\n') + 1
            length = n.end_point[0] - n.start_point[0] + 1
            out.append((start, length, name, cls))
        for c in n.children:
            walk(c, cls)

    walk(tree.root_node)
    return out, len(src.split(b'\n'))


def unit_of(name):
    for pat, unit in RULES:
        if re.search(pat, name):
            return unit
    return 'Z'


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    root = os.path.abspath(os.path.join(here, '..', '..'))
    path = os.path.join(root, TARGET)
    methods, total = parse_methods(path)

    assigned = [(s, l, n, unit_of(n), c) for s, l, n, c in methods]
    by = collections.defaultdict(list)
    for m in assigned:
        by[m[3]].append(m)

    args = sys.argv[1:]
    if '--tsv' in args:
        print("start\tlines\tunit\tclass\tname")
        for s, l, n, u, c in sorted(assigned):
            print(f"{s}\t{l}\t{u}\t{c or '-'}\t{n}")
        return
    if '--z' in args:
        for s, l, n, u, c in sorted(by['Z']):
            print(f"L{s:<7} {l:>4}  {n}")
        print(f"\n{len(by['Z'])} unclassified, {sum(m[1] for m in by['Z'])} lines")
        return
    if '--unit' in args:
        u = args[args.index('--unit') + 1]
        if u not in by:
            print(f"no methods in unit {u}")
            return
        for s, l, n, _, c in sorted(by[u]):
            print(f"L{s:<7} {l:>4}  {n}")
        print(f"\n{len(by[u])} methods, {sum(m[1] for m in by[u])} lines")
        return

    print(f"file: {TARGET}")
    print(f"methods: {len(methods)}   lines: {total}")
    print()
    print(f"{'unit':6} {'methods':>7} {'lines':>8}  domain")
    print('-' * 68)
    tot_m = tot_l = 0
    for u in sorted(by, key=lambda k: -sum(m[1] for m in by[k])):
        if u == 'Z':
            continue
        L = sum(m[1] for m in by[u])
        tot_m += len(by[u]); tot_l += L
        print(f"{u:6} {len(by[u]):>7} {L:>8}  {DOMAIN_NAMES.get(u,'?')}")
    print('-' * 68)
    print(f"{'TOTAL':6} {tot_m:>7} {tot_l:>8}")
    if by['Z']:
        zl = sum(m[1] for m in by['Z'])
        print(f"\n!! Z is NOT empty: {len(by['Z'])} methods, {zl} lines")
        print("   No unit may be closed while Z is non-empty. Run --z and add rules.")
        sys.exit(1)
    print("\nZ is empty: the partition is total.")


if __name__ == '__main__':
    main()
