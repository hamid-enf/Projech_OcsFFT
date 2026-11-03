#!/usr/bin/env python3
"""Serial synthetic regression battery for R458-R476 and inherited guards.

Run on an unchanged disposable source snapshot. Each step has an individual
log and the script stops at the first failure. Logs and most probe outputs go
to a new caller-supplied directory outside the source tree. The inherited
firmware-host stage also writes ignored firmware/enf/tests/build inside the
snapshot; Python may create ignored __pycache__ directories there. These checks
do NOT build or run Windows/WPF/SciChart, execute a real Framework self-test,
flash ARM, test a board, or establish hardware throughput/loss/parity. Supplied
WPF references are third-party metadata whose publisher has not been independently
verified.
"""
import argparse
import importlib
import json
import os
import subprocess
import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def require_numerics():
    """The battery's FFT/static stages need importable NumPy and SciPy.

    Fail before creating output or starting long mutation stages; a spec on
    disk is insufficient if the extension itself cannot actually be loaded.
    """
    errors = []
    for name in ('numpy', 'scipy'):
        try:
            importlib.import_module(name)
        except Exception as exc:
            errors.append('%s (%s: %s)' % (name, type(exc).__name__, exc))
    if errors:
        raise RuntimeError('numeric prerequisites unavailable: ' + ', '.join(errors)
            + '; configure PYTHONPATH for the local NumPy/SciPy installation '
              '(see docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md)')


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ('dotnet', 'csc', 'refs', 'wpf-refs', 'runtime-dir', 'out'):
        ap.add_argument('--' + name, type=Path, required=True)
    ap.add_argument('--skip-static', action='store_true',
                    help='do not run the comprehensive static suite; this is a partial battery')
    ap.add_argument('--start-at', type=int, default=1,
                    help='resume: first 1-based stage to execute; earlier stages are not run')
    a = ap.parse_args()
    out = a.out.resolve()
    if out == ROOT or ROOT in out.parents or out.exists():
        ap.error('out must be a new directory outside the source tree')
    for path in (a.dotnet, a.csc, a.refs, a.wpf_refs, a.runtime_dir):
        if not path.exists():
            ap.error('missing prerequisite: ' + str(path))
    try:
        require_numerics()
    except RuntimeError as exc:
        ap.error(str(exc))
    out.mkdir(parents=True)
    logs = out / 'logs'
    logs.mkdir()
    core = out / 'core'
    py = sys.executable
    base = ['--dotnet', str(a.dotnet), '--csc', str(a.csc)]
    rt = base + ['--runtime-dir', str(a.runtime_dir)]
    ref = base + ['--refs', str(a.refs)]
    runtime_core = rt + ['--core-dir', str(core)]
    refs_core = ref + ['--core-dir', str(core)]
    stages = []

    def add(name, relative, args=()):
        stages.append((name, [py, str(ROOT / relative)] + [str(v) for v in args]))

    def runtime_probe(name, folder, extra=()):
        add(name, 'tools/' + folder + '/run_linux.py', runtime_core + ['--out', out / name] + list(extra))

    # R539: the cheap BOM fence runs even when the comprehensive static suite
    # is skipped. R538 shipped a BOM-less source because --skip-static runs
    # never looked at check_bom; this stage is seconds, not minutes.
    add('source-hygiene', 'tools/SourceHygieneProbe/run.py')
    add('source-hygiene-controls', 'tools/SourceHygieneProbe/test_guard.py')
    add('static-guard-member-controls', 'tools/StaticGuardIntegrityProbe/test_member_model.py')
    add('static-guard-event-controls', 'tools/StaticGuardIntegrityProbe/test_r55_event.py')
    add('static-guard-census-controls', 'tools/StaticGuardIntegrityProbe/test_census.py')
    add('static-guard-mutations', 'tools/StaticGuardIntegrityProbe/run_mutations.py')
    add('static-guard-compiler-witness', 'tools/StaticGuardIntegrityProbe/run_compiler_witness.py', ref + ['--out', out / 'static-guard-compiler-witness'])
    add('r511-static-guards', 'tools/Round511StaticGuardProbe/run_linux.py', ref + ['--out', out / 'r511-static-guards'])
    add('r516-speaker-static-guards', 'tools/SignalLabGuardIntegrityProbe/test_speaker.py')
    add('r516-pair-census-guards', 'tools/SignalLabGuardIntegrityProbe/test_census.py')
    add('r516-numeric-preflight-guards', 'tools/SignalLabGuardIntegrityProbe/test_preflight.py')
    add('debugs-v011-audit', 'tools/DebugsV011Audit/verify.py')
    add('debugs-v011-audit-controls', 'tools/DebugsV011Audit/test_verify.py')
    add('core', 'tools/net472_compile_probe.py', ref + ['--out', core])
    add('app-synthetic', 'tools/AppSyntheticCompileProbe/run_linux.py', base + ['--refs', a.wpf_refs, '--core-dir', core, '--out', out / 'app'])
    runtime_probe('reported', 'ReportedSelfTestProbe')
    for name, section in [('logic', 'Logic analyzer & decoders'), ('signal-lab', 'Signal Lab'), ('scope', 'Oscilloscope'), ('fft-section', 'FFT & spectrum')]:
        runtime_probe(name, 'ReportedSelfTestProbe', ['--section', section])
    runtime_probe('scope-product-setup-hold', 'ReportedSelfTestProbe', ['--section', 'Oscilloscope', '--extra-class', 'SetupHoldTests'])
    runtime_probe('scope-mso-domain-selftest', 'ReportedSelfTestProbe', ['--section', 'Oscilloscope', '--extra-class', 'DerivedDomainAndTriggerIntegrityTests'])
    runtime_probe('scope-device-bridge-selftest', 'ReportedSelfTestProbe', ['--section', 'Oscilloscope', '--extra-class', 'DeviceBridgeTests'])
    runtime_probe('scope-auto-trim', 'ScopeAutoTrimProbe')
    runtime_probe('board-calibration-cas', 'BoardCalibrationCasProbe')
    runtime_probe('stream-rate-integrity', 'StreamRateIntegrityProbe')
    runtime_probe('stream-index-integrity', 'StreamRateIntegrityProbe', ['--index-overflow-diagnostic'])
    runtime_probe('stream-pump-retirement', 'StreamPumpRetirementProbe')
    add('stream-pump-retirement-wiring', 'tools/StreamPumpRetirementProbe/check_scope_wiring.py')
    add('stream-pump-retirement-mutations', 'tools/StreamPumpRetirementProbe/run_mutations.py', runtime_core + ['--out', out / 'stream-pump-retirement-mutations'])
    runtime_probe('scope-hub-stop', 'ScopeHubStopProbe')
    add('scope-hub-stop-wiring', 'tools/ScopeHubStopProbe/check_wiring.py')
    add('scope-hub-stop-static-anchor', 'tools/ScopeHubStopProbe/check_gptf15_guard.py')
    add('scope-hub-stop-mutations', 'tools/ScopeHubStopProbe/run_mutations.py', runtime_core + ['--out', out / 'scope-hub-stop-mutations'])
    add('stream-rate-wiring', 'tools/StreamRateIntegrityProbe/check_wiring.py')
    add('stream-index-wiring', 'tools/StreamRateIntegrityProbe/check_index_wiring.py')
    add('scope-index-accounting', 'tools/StreamRateIntegrityProbe/run_index_accounting.py', rt + ['--out', out / 'scope-index-accounting'])
    add('stream-index-mutations', 'tools/StreamRateIntegrityProbe/run_index_mutations.py', runtime_core + ['--out', out / 'stream-index-mutations'])
    add('arb-loop-integrity', 'tools/ArbLoopIntegrityProbe/run_linux.py', refs_core + ['--out', out / 'arb-loop-integrity'])
    add('arb-loop-ui', 'tools/ArbLoopIntegrityProbe/run_ui.py', refs_core + ['--out', out / 'arb-loop-ui'])
    add('arb-loop-mutations', 'tools/ArbLoopIntegrityProbe/run_mutations.py', refs_core + ['--out', out / 'arb-loop-mutations'])
    add('arb-loop-xaml', 'tools/ArbLoopIntegrityProbe/test_xaml.py')
    add('point-wave-integrity', 'tools/PointWaveIntegrityProbe/run_linux.py', refs_core + ['--out', out / 'point-wave-integrity'])
    add('arb-point-plan-ui', 'tools/ArbPointPlanProbe/run_linux.py', refs_core + ['--out', out / 'arb-point-plan-ui'])
    add('arb-point-plan-mutations', 'tools/ArbPointPlanProbe/run_mutations.py', refs_core + ['--out', out / 'arb-point-plan-mutations'])
    add('arb-point-plan-xaml', 'tools/ArbPointPlanProbe/test_xaml.py')
    add('arb-point-plan-static-policy', 'tools/ArbPointPlanProbe/test_static_policy.py')
    add('logic-gap-export', 'tools/LogicGapExportProbe/run_linux.py', refs_core + ['--out', out / 'logic-gap-export'])
    add('logic-gap-export-ui', 'tools/LogicGapExportProbe/run_ui.py', refs_core + ['--out', out / 'logic-gap-export-ui'])
    add('logic-gap-export-mutations', 'tools/LogicGapExportProbe/run_mutations.py', refs_core + ['--out', out / 'logic-gap-export-mutations'])
    add('logic-gap-export-xaml', 'tools/LogicGapExportProbe/test_xaml.py')
    add('measurement-histogram-jitter', 'tools/MeasurementHistogramJitterProbe/run_linux.py', refs_core + ['--out', out / 'measurement-histogram-jitter'])
    add('measurement-histogram-jitter-ui', 'tools/MeasurementHistogramJitterProbe/run_ui.py', refs_core + ['--out', out / 'measurement-histogram-jitter-ui'])
    add('measurement-histogram-jitter-mutations', 'tools/MeasurementHistogramJitterProbe/run_mutations.py', refs_core + ['--out', out / 'measurement-histogram-jitter-mutations'])
    add('measurement-histogram-jitter-wiring', 'tools/MeasurementHistogramJitterProbe/test_wiring.py')
    add('adc8-raw-integrity', 'tools/Adc8RawProbe/run_linux.py', refs_core + ['--out', out / 'adc8-raw-integrity'])
    add('adc-legacy-grid-integrity', 'tools/AdcGridIntegrityProbe/run_linux.py', refs_core + ['--out', out / 'adc-legacy-grid-integrity'])
    add('adc-legacy-grid-mutations', 'tools/AdcGridIntegrityProbe/run_mutations.py', refs_core + ['--out', out / 'adc-legacy-grid-mutations'])
    add('adc-session-format', 'tools/AdcSessionFormatProbe/run_linux.py', refs_core + ['--out', out / 'adc-session-format'])
    add('adc-session-format-mutations', 'tools/AdcSessionFormatProbe/run_mutations.py', refs_core + ['--out', out / 'adc-session-format-mutations'])
    add('logic-rle-retention', 'tools/LogicRleRetentionProbe/run_linux.py', ['--out', out / 'logic-rle-retention'])
    add('logic-rle-retention-mutations', 'tools/LogicRleRetentionProbe/run_mutations.py', ['--out', out / 'logic-rle-retention-mutations'])
    add('logic-push-loss', 'tools/LogicPushLossProbe/run_linux.py', refs_core + ['--out', out / 'logic-push-loss'])
    add('logic-push-loss-mutations', 'tools/LogicPushLossProbe/run_mutations.py', refs_core + ['--out', out / 'logic-push-loss-mutations'])
    add('logic-push-queue', 'tools/LogicPushQueueProbe/run_linux.py', refs_core + ['--out', out / 'logic-push-queue'])
    add('logic-push-queue-mutations', 'tools/LogicPushQueueProbe/run_mutations.py', refs_core + ['--out', out / 'logic-push-queue-mutations'])
    add('logic-transport-selftest', 'tools/LogicPushQueueProbe/run_selftest_linux.py', runtime_core + ['--out', out / 'logic-transport-selftest'])
    runtime_probe('logic-long-run-compact', 'LogicLongRunCompactProbe')
    add('logic-long-run-mutations', 'tools/LogicLongRunCompactProbe/run_mutations.py', runtime_core + ['--out', out / 'logic-long-run-mutations'])
    add('logic-block-integrity', 'tools/LogicBlockIntegrityProbe/run_linux.py', refs_core + ['--out', out / 'logic-block-integrity'])
    add('logic-block-mutations', 'tools/LogicBlockIntegrityProbe/run_mutations.py', refs_core + ['--out', out / 'logic-block-mutations'])
    add('logic-record-integrity', 'tools/LogicRecordIntegrityProbe/run_linux.py', refs_core + ['--out', out / 'logic-record-integrity'])
    add('logic-record-mutations', 'tools/LogicRecordIntegrityProbe/run_mutations.py', refs_core + ['--out', out / 'logic-record-mutations'])
    runtime_probe('signal-noise-rms', 'SignalNoiseRmsProbe')
    add('signal-noise-rms-mutations', 'tools/SignalNoiseRmsProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-noise-rms-mutations'])
    add('signal-noise-rms-wiring', 'tools/SignalNoiseRmsProbe/test_wiring.py')
    add('signal-noise-rate-ui', 'tools/SignalNoiseRmsProbe/run_app_rate.py', runtime_core + ['--out', out / 'signal-noise-rate-ui'])
    add('signal-noise-rate-ui-mutations', 'tools/SignalNoiseRmsProbe/test_app_mutants.py', runtime_core + ['--out', out / 'signal-noise-rate-ui-mutations'])
    runtime_probe('measurement-enob', 'MeasurementEnobProbe')
    add('measurement-enob-labels', 'tools/MeasurementEnobProbe/check_labels.py')
    add('measurement-enob-label-negative', 'tools/MeasurementEnobProbe/test_guards.py')
    runtime_probe('mso-fresh-capture', 'MsoFreshCaptureProbe')
    runtime_probe('mso-peeler-full', 'MsoPeelerIntegrityProbe')
    runtime_probe('mso-sideband-integrity', 'MsoSidebandIntegrityProbe', ['--long-fallback'])
    runtime_probe('mso-math-wiring', 'MsoMathWiringProbe')
    add('mso-physical-math', 'tools/MsoPhysicalMathProbe/run_core.py', rt + ['--out', out / 'mso-physical-math'])
    add('mso-physical-math-ui', 'tools/MsoPhysicalMathProbe/run_ui.py', rt + ['--out', out / 'mso-physical-math-ui'])
    add('mso-physical-math-mutations', 'tools/MsoPhysicalMathProbe/run_mutations.py', rt + ['--out', out / 'mso-physical-math-mutations'])
    add('mso-physical-math-source-wiring', 'tools/MsoPhysicalMathProbe/test_wiring.py')
    add('r496-stats-math-mutations', 'tools/Round496MutationProbe/run_linux.py', runtime_core + ['--refs', a.refs, '--out', out / 'r496-stats-math-mutations'])
    add('r440-spi-measurement-mutations', 'tools/Round440MutationProbe/run_linux.py', runtime_core + ['--refs', a.refs, '--out', out / 'r440-spi-measurement-mutations'])
    runtime_probe('mso-render-origin', 'MsoRenderOriginProbe')
    runtime_probe('mso-file-origin', 'MsoIntegrityProbe')
    runtime_probe('mso-alignment-compatibility', 'MsoAlignmentPerfProbe')
    add('mso-alignment-contract', 'tools/MsoAlignmentPerfProbe/check_contract.py')
    add('mso-alignment-negative-controls', 'tools/MsoAlignmentPerfProbe/test_static_guards.py')
    runtime_probe('spi-trigger-index', 'SpiTriggerIndexProbe')
    runtime_probe('spi-sampling-advice', 'SpiSamplingAdviceProbe')
    add('spi-sampling-advice-mutations', 'tools/SpiSamplingAdviceProbe/run_mutations.py', runtime_core + ['--out', out / 'spi-sampling-advice-mutations'])
    add('spi-sampling-advice-wiring', 'tools/SpiSamplingAdviceProbe/test_wiring.py')
    runtime_probe('spi-offload-reference', 'SpiOffloadPrototype')
    add('r483-mutations', 'tools/Round483MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r483-mutations'])
    add('r477-mutations', 'tools/Round477MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r477-mutations'])
    add('r529-static-guard-controls', 'tools/Round529StaticGuards/test_guards.py')
    add('r476-mutations', 'tools/Round476MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r476-mutations'])
    add('r476-historical-pin-controls', 'tools/Round476StaticGuards/test_guards.py')
    runtime_probe('scoped-matcher', 'ScopedMatcherProbe')
    runtime_probe('scope-invert', 'ScopeInvertProbe')
    runtime_probe('scope-inverse-numeric-oracle', 'ScopeInverseNumericProbe')
    runtime_probe('scope-calibration', 'ScopeCalibrationProbe')
    runtime_probe('scope-frontend-atomic', 'ScopeFrontEndAtomicProbe')
    runtime_probe('scope-trigger-live-notices', 'ScopeTriggerLiveNoticeProbe')
    runtime_probe('setup-hold-integrity', 'SetupHoldIntegrityProbe')
    add('setup-hold-capture', 'tools/SetupHoldCaptureProbe/run_linux.py', refs_core + ['--out', out / 'setup-hold-capture'])
    add('setup-hold-segmented', 'tools/SetupHoldCaptureProbe/segmented_probe.py', refs_core + ['--out', out / 'setup-hold-segmented'])
    add('setup-hold-tail', 'tools/SetupHoldCaptureProbe/tail_probe.py', refs_core + ['--out', out / 'setup-hold-tail'])
    runtime_probe('stft-custom', 'StftCustomWindowProbe')
    add('native-edge', 'tools/NativeEdgeSearchProbe/run_linux.py', rt + ['--out', out / 'native-edge'])
    add('native-gesture-release', 'tools/NativeGestureReleaseProbe/run_linux.py', rt + ['--out', out / 'native-gesture-release'])
    add('native-gesture-release-mutations', 'tools/NativeGestureReleaseProbe/run_mutations.py', rt + ['--out', out / 'native-gesture-release-mutations'])
    add('r464-mutations', 'tools/Round464MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r464-mutations'])
    add('r464-static-negative-controls', 'tools/Round464StaticGuards/test_guards.py')
    runtime_probe('rainflow', 'RainflowIntegrityProbe')
    add('rainflow-oracle', 'tools/RainflowIntegrityProbe/oracle.py', ['--dotnet', a.dotnet, '--assembly', out / 'rainflow/RainflowIntegrity.dll'])
    runtime_probe('i2s-integrity', 'I2sIntegrityProbe')
    runtime_probe('jtag-integrity', 'JtagIntegrityProbe')
    runtime_probe('report-vectors', 'ReportDecoderVectorsProbe')
    runtime_probe('pulse', 'PulseTriggerProbe')
    runtime_probe('spi-byte-frame', 'SpiByteEligibilityProbe')
    runtime_probe('protocol-pattern-safety', 'ProtocolPatternSafetyProbe')
    runtime_probe('decode-event-integrity', 'DecodeEventIntegrityProbe')
    add('decode-event-integrity-mutations', 'tools/DecodeEventIntegrityProbe/run_mutations.py', runtime_core + ['--out', out / 'decode-event-integrity-mutations'])
    add('protocol-pattern-ui', 'tools/ProtocolPatternSafetyProbe/run_ui.py', runtime_core + ['--out', out / 'protocol-pattern-ui'])
    add('protocol-pattern-mutations', 'tools/ProtocolPatternSafetyProbe/run_mutations.py', runtime_core + ['--out', out / 'protocol-pattern-mutations'])
    runtime_probe('decode-event-batch', 'DecodeEventBatchProbe', ['--benchmark'])
    add('r457-mutations', 'tools/Round457MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r457-mutations'])
    runtime_probe('spi-audit', 'SpiAuditProbe')
    add('spi-seam-phase-mutations', 'tools/SpiAuditProbe/run_seam_mutations.py', runtime_core + ['--out', out / 'spi-seam-phase-mutations'])
    add('spi-observed-rate-mutations', 'tools/SpiAuditProbe/run_rate_mutations.py', runtime_core + ['--out', out / 'spi-observed-rate-mutations'])
    add('spi-wiring', 'tools/SpiAuditProbe/test_live_wiring.py')
    runtime_probe('spi-twin', 'SpiTwinComparisonProbe')
    add('encoder', 'tools/EncoderSafetyProbe/run_linux.py', ref + ['--out', out / 'encoder', '--ui', '--wpf-refs', a.wpf_refs])
    runtime_probe('parallel-seams', 'ParallelSeamProbe')
    runtime_probe('parallel-enable', 'ParallelEnableProbe')
    add('parallel-wiring', 'tools/ParallelEnableProbe/test_wiring.py')
    runtime_probe('ps2', 'Ps2SeamProbe')
    runtime_probe('dac', 'DacClockProbe')
    add('dac-exact', 'tools/DacClockProbe/exact_oracle.py', ['--dotnet', a.dotnet, '--probe', out / 'dac/DacClock.dll'])
    add('dac-selection', 'tools/DacClockProbe/selection_oracle.py', ['--dotnet', a.dotnet, '--probe', out / 'dac/DacClock.dll'])
    add('dac-timing', 'tools/DacClockProbe/run_linux.py', runtime_core + ['--out', out / 'dac-timing', '--benchmark'])
    runtime_probe('file-trigger', 'FileTriggerProbe')
    add('trigger-oracle', 'tools/FileTriggerProbe/check_trigger_oracle.py', ['--dotnet', a.dotnet, '--assembly', out / 'file-trigger/FileTrigger.dll'])
    runtime_probe('lazy-capture', 'LazyCaptureProbe')
    add('scope-freshness', 'tools/ScopeSearchFreshnessProbe/test_wiring.py')
    add('scope-markers', 'tools/ScopeMarkerProbe/run_linux.py', rt + ['--out', out / 'scope-markers'])
    add('measurement', 'tools/MeasurementStatsProbe/run_linux.py', refs_core + ['--out', out / 'measurement'])
    add('measurement-hub', 'tools/MeasurementStatsProbe/run_hub_linux.py', runtime_core + ['--out', out / 'measurement-hub'])
    # R489: receive containment, non-finite gates and discontinuity boundaries.
    runtime_probe('udp-fault-isolation', 'UdpFaultProbe')
    runtime_probe('scope-fault-stop', 'ScopeFaultStopProbe')
    runtime_probe('pulse-nonfinite', 'PulseNonFiniteProbe')
    runtime_probe('manchester-seam', 'ManchesterSeamProbe')
    runtime_probe('loop-period-boundary', 'LoopPeriodEdgeProbe')
    add('loop-period-regression', 'tools/LoopSeamRegressionProbe/run_linux.py', refs_core + ['--out', out / 'loop-period-regression'])
    add('r489-mutations', 'tools/Round489MutationProbe/run_linux.py', runtime_core + ['--refs', a.refs, '--out', out / 'r489-mutations'])
    runtime_probe('measurement-reference', 'MeasurementReferenceProbe')
    add('measurement-guards', 'tools/MeasurementReferenceProbe/test_snapshot_guards.py')
    runtime_probe('duration', 'SignalDurationProbe')
    runtime_probe('signal-sweep-contract', 'SignalSweepProbe')
    add('signal-sweep-mutations', 'tools/SignalSweepProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-sweep-mutations'])
    add('signal-sweep-wiring', 'tools/SignalSweepProbe/test_wiring.py')
    runtime_probe('signal-shape-contract', 'SignalShapeContractProbe')
    add('signal-modulation-parameters', 'tools/SignalModulationProbe/run_linux.py', runtime_core + ['--out', out / 'signal-modulation-parameters'])
    add('signal-modulation-parameter-mutations', 'tools/SignalModulationProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-modulation-parameter-mutations'])
    add('signal-modulation-stream', 'tools/SignalModulationStreamProbe/run_linux.py', runtime_core + ['--out', out / 'signal-modulation-stream'])
    add('signal-modulation-stream-mutations', 'tools/SignalModulationStreamProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-modulation-stream-mutations'])
    add('signal-level-bound', 'tools/SignalLevelBoundProbe/run_linux.py', runtime_core + ['--out', out / 'signal-level-bound'])
    add('signal-level-bound-ui', 'tools/SignalLevelBoundProbe/run_ui.py', runtime_core + ['--out', out / 'signal-level-bound-ui'])
    add('signal-level-bound-mutations', 'tools/SignalLevelBoundProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-level-bound-mutations'])
    add('signal-level-bound-ui-mutations', 'tools/SignalLevelBoundProbe/run_ui_mutations.py', runtime_core + ['--out', out / 'signal-level-bound-ui-mutations'])
    add('signal-level-bound-static-controls', 'tools/SignalLevelBoundProbe/test_static_guard.py')
    add('signal-shape-wiring', 'tools/SignalShapeContractProbe/test_wiring.py')
    add('report-twin-strict-controls', 'tools/TwinStrictFuzzProbe/test_controls.py')
    add('report-twin-strict-fuzz', 'tools/TwinStrictFuzzProbe/run_linux.py', ['--work', out / 'report-twin-strict-fuzz'])
    add('static-regression-518', 'tools/StaticRegression518Probe/test_guards.py')
    runtime_probe('stream-ring-wrap', 'StreamRingWrapProbe')
    add('stream-ring-wrap-mutations', 'tools/StreamRingWrapProbe/run_mutations.py', runtime_core + ['--out', out / 'stream-ring-wrap-mutations'])
    add('stream-ring-wrap-wiring', 'tools/StreamRingWrapProbe/test_wiring.py')
    runtime_probe('sequence-integrity', 'SequenceIntegrityProbe')
    runtime_probe('sequence-snapshot', 'SequenceSnapshotProbe')
    add('sequence-snapshot-mutations', 'tools/SequenceSnapshotProbe/run_mutations.py', runtime_core + ['--out', out / 'sequence-snapshot-mutations'])
    add('sequence-mutations', 'tools/SequenceIntegrityProbe/run_mutations.py', runtime_core + ['--out', out / 'sequence-mutations'])
    add('sequence-ui', 'tools/SequenceIntegrityProbe/run_ui.py', runtime_core + ['--out', out / 'sequence-ui'])
    add('sequence-ui-mutations', 'tools/SequenceIntegrityProbe/run_ui_mutations.py', runtime_core + ['--out', out / 'sequence-ui-mutations'])
    add('sequence-wiring', 'tools/SequenceIntegrityProbe/test_wiring.py')
    runtime_probe('signal-pair-integrity', 'SignalPairIntegrityProbe')
    runtime_probe('deep-measure-refinement', 'DeepMeasureRefinementProbe')
    add('deep-measure-refinement-mutations', 'tools/DeepMeasureRefinementProbe/run_mutations.py', runtime_core + ['--out', out / 'deep-measure-refinement-mutations'])
    add('deep-measure-refinement-ui', 'tools/DeepMeasureRefinementProbe/run_ui.py', refs_core + ['--out', out / 'deep-measure-refinement-ui'])
    add('deep-measure-refinement-wiring', 'tools/DeepMeasureRefinementProbe/test_wiring.py')
    runtime_probe('iq-view-pairing', 'IqViewPairingProbe')
    add('iq-view-pairing-mutations', 'tools/IqViewPairingProbe/run_mutations.py', runtime_core + ['--out', out / 'iq-view-pairing-mutations'])
    add('signal-pair-mutants', 'tools/SignalPairIntegrityProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-pair-mutants'])
    add('signal-pair-wiring', 'tools/SignalPairIntegrityProbe/test_wiring.py')
    add('signal-pair-fake-ui', 'tools/SignalPairIntegrityProbe/run_ui.py', runtime_core + ['--out', out / 'signal-pair-fake-ui'])
    add('signal-planner-short-source', 'tools/SignalPairIntegrityProbe/run_planner_injection.py', runtime_core + ['--out', out / 'signal-planner-short-source'])
    runtime_probe('signal-spectrum-contract', 'SignalSpectrumContractProbe')
    add('signal-spectrum-mutants', 'tools/SignalSpectrumContractProbe/run_mutations.py', runtime_core + ['--out', out / 'signal-spectrum-mutants'])
    add('signal-spectrum-wiring', 'tools/SignalSpectrumContractProbe/test_wiring.py')
    add('adc-axis-exhaustion-wiring', 'tools/AdcTimelineProbe/test_scope_exhaustion_wiring.py')
    runtime_probe('fft-json', 'FftJsonPrecisionProbe')
    add('fft-independent', 'tools/FftIndependentProbe/run_linux.py', rt + ['--core', core / 'Enf.OcsFFT.Core.dll', '--out', out / 'fft-independent'])
    add('native-pure', 'tools/NativeChartProbe/run_linux.py', rt + ['--out', out / 'native-pure'])
    add('native-fake-wpf', 'tools/NativeChartProbe/run_linux.py', rt + ['--out', out / 'native-fake-wpf', '--wpf-stubs'])
    add('native-dense-title-mutation', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-dense-title-mutation', '--contains', 'dense-title 482'])
    add('native-release-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-release-mutations', '--contains', 'release 489'])
    add('native-reentrancy-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-reentrancy-mutations', '--contains', 'reentrant 490'])
    add('native-release-context-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-release-context-mutations', '--contains', 'release context 521'])
    add('native-logic-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-logic-mutations', '--contains', 'logic slice 485'])
    add('native-digital-cursor-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-digital-cursor-mutations', '--contains', 'digital cursors 488'])
    add('native-viewport-cursor-mutations', 'tools/NativeChartProbe/mutation_probe.py', rt + ['--out', out / 'native-viewport-cursor-mutations', '--contains', 'digital viewport 493'])
    add('native-logic-sdk-links', 'tools/NativeChartProbe/test_logic_integration.py')
    add('native-metadata', 'tools/NativeChartProbe/compile_wpf.py', base + ['--refs', a.wpf_refs, '--out', out / 'native-metadata'])
    add('r441-mutations', 'tools/Round441MutationProbe/run_linux.py', refs_core + ['--runtime-dir', a.runtime_dir, '--out', out / 'r441-mutations'])
    add('r446-r447-mutations', 'tools/Round446MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r446-r447-mutations'])
    add('r448-mutations', 'tools/Round448MutationProbe/run_linux.py', runtime_core + ['--out', out / 'r448-mutations'])
    add('static-negative-controls', 'tools/Round441StaticGuards/test_guards.py')
    add('archive-policy-controls', 'tools/ReportRegressionProbe/test_static_policy.py')
    add('public-api-census-controls', 'tools/MsoFreshCaptureProbe/test_census_roots.py')
    add('dac-mirror', 'tools/mirrors/mirror_r282m.py')
    # Same-snapshot C sender -> product parser -> EnfDevice and targeted
    # negative controls. These remain synthetic and never substitute for ARM.
    adc = out / 'adc-wire'
    add('adc-wire-integration', 'tools/AdcWireProbe/run_firmware.py', ref + ['--out', adc])
    add('adc-handshake', 'tools/AdcHandshakeProbe/run_linux.py', ref + ['--control', adc])
    add('maxperf-host', 'tools/MaxPerfSafetyProbe/run_host.py', rt + ['--core-dir', adc / 'product', '--out', out / 'maxperf-host'])
    add('maxperf-host-mutants', 'tools/MaxPerfSafetyProbe/run_host_mutations.py', rt + ['--control', adc, '--out', out / 'maxperf-host-mutants'])
    add('maxperf-ui', 'tools/MaxPerfSafetyProbe/run_ui.py', rt + ['--out', out / 'maxperf-ui'])
    add('maxperf-ui-mutants', 'tools/MaxPerfSafetyProbe/run_ui_mutations.py', rt + ['--out', out / 'maxperf-ui-mutants'])
    add('maxperf-wiring', 'tools/MaxPerfSafetyProbe/test_wiring.py')
    add('adc-parser-mutations', 'tools/AdcWireProbe/run_mutations.py', base + ['--control', adc / 'product', '--out', out / 'adc-parser-mutations'])
    add('adc-sender-mutations', 'tools/AdcWireProbe/run_firmware_mutations.py', ['--control', adc, '--out', out / 'adc-sender-mutations'])
    add('adc-port-observed-prefix', 'tools/AdcWireProbe/run_port_stop_diagnostic.py', ['--out', out / 'adc-port-observed-prefix'])
    add('adc-port-freeze-mutants', 'tools/AdcStopFreezeProbe/run_linux.py', ['--out', out / 'adc-port-freeze-mutants'])
    add('adc-observed-stop-drain', 'tools/AdcStopDrainProbe/run_linux.py', ['--out', out / 'adc-observed-stop-drain'])
    add('inline-maxperf', 'tools/InlineMaxPerfProbe/run_linux.py', ['--out', out / 'inline-maxperf'])
    add('maxperf-output-interlock', 'tools/MaxPerfInterlockProbe/run_linux.py', ['--out', out / 'maxperf-output-interlock'])
    add('native-edge-coverage', 'tools/NativeEdgeCoverageProbe/run_linux.py', rt + ['--out', out / 'native-edge-coverage'])
    add('adc-handshake-host-mutations', 'tools/AdcHandshakeProbe/run_mutations.py', base + ['--control', adc, '--out', out / 'adc-handshake-host-mutations'])
    add('adc-handshake-firmware-mutations', 'tools/AdcHandshakeProbe/run_firmware_mutations.py', ['--control', adc, '--out', out / 'adc-handshake-firmware-mutations'])
    timeline = out / 'adc-timeline'
    add('adc-timeline', 'tools/AdcTimelineProbe/run_linux.py', ref + ['--out', timeline])
    add('adc-timeline-mutations', 'tools/AdcTimelineProbe/run_mutations.py', base + ['--control', timeline, '--out', out / 'adc-timeline-mutations'])
    add('adc-timestamp-static-controls', 'tools/AdcTimelineProbe/test_static_guard.py')
    add('adc-aggregate-warning', 'tools/AdcTimelineProbe/test_scope_warning.py')
    # The separate run_diagnostic.py intentionally reproduces OPEN failures;
    # do not count its zero exit as a passing repair stage in this battery.
    add('start-race', 'tools/StartRaceProbe/run_linux.py', ref + ['--out', core])
    runtime_probe('stop-acknowledgement', 'StopAcknowledgementProbe')
    add('stop-ack-mutations', 'tools/StopAcknowledgementProbe/run_mutations.py', runtime_core + ['--out', out / 'stop-ack-mutations'])
    add('stop-ack-ui', 'tools/StopAcknowledgementProbe/run_ui.py', rt + ['--out', out / 'stop-ack-ui'])
    add('stop-ack-wiring', 'tools/StopAcknowledgementProbe/test_wiring.py')
    add('start-static-negative-controls', 'tools/StartRaceProbe/test_static_pins.py')
    add('scope-start-wiring', 'tools/StartRaceProbe/test_scope_wiring.py')
    add('scope-tail-warning', 'tools/StartRaceProbe/test_scope_tail_warning.py')
    # Crash investigation is currently deferred at the owner's request.
    stages.append(('firmware-host', ['sh', str(ROOT / 'firmware/enf/tests/run.sh')]))
    if not a.skip_static:
        add('static-comprehensive', 'tools/static_checks.py')

    results = out / 'results.jsonl'
    if not 1 <= a.start_at <= len(stages):
        ap.error('--start-at must be between 1 and %d' % len(stages))
    selected = list(enumerate(stages, 1))[a.start_at - 1:]
    for number, (name, command) in selected:
        log = logs / ('%02d-%s.log' % (number, name))
        print('START %02d/%02d %s' % (number, len(stages), name), flush=True)
        started = time.monotonic()
        with log.open('w', encoding='utf-8') as stream:
            try:
                result = subprocess.run(command, cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT,
                                        timeout=2400, env=os.environ.copy())
                rc = result.returncode
            except subprocess.TimeoutExpired:
                rc = 124
                stream.write('\nTIMEOUT after 2400 seconds\n')
        record = {'stage': name, 'exit': rc, 'seconds': round(time.monotonic() - started, 3), 'log': str(log)}
        with results.open('a', encoding='utf-8') as stream:
            stream.write(json.dumps(record, sort_keys=True) + '\n')
        print('%s %02d/%02d %s (%.2fs)' % ('PASS' if rc == 0 else 'FAIL', number, len(stages), name, record['seconds']), flush=True)
        if rc:
            print('\n'.join(log.read_text(encoding='utf-8', errors='replace').splitlines()[-30:]), flush=True)
            return rc if 0 < rc < 126 else 1
    label = ('PARTIAL BATTERY (comprehensive static NOT RUN)' if a.skip_static else 'BATTERY')
    if a.start_at > 1:
        label += ' RESUMED FROM STAGE %d; stages 1-%d were not re-run' % (a.start_at, a.start_at - 1)
    print('R458-R476 %s: %d/%d exit zero; synthetic/modelled/static only'
          % (label, len(selected), len(stages)))
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
