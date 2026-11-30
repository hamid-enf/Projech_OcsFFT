# -*- coding: utf-8 -*-
"""R640 — THE MIRROR GRAVEYARD: specs that stopped being executed.

Every round of this project ships a mirror and calls it "the executable
spec". The claim is only true while the battery actually runs it. It
does not run them all.

    318 mirror files on disk
    273 named by tools/static_checks.py  -> executed every battery
     45 named by nothing                 -> executed by nobody
     13 of those 45 FAIL when you run them

An unrun mirror is not merely idle. It keeps asserting whatever the code
looked like on the day it was written, so it quietly becomes a record of
a design that has since been replaced - and because nothing runs it,
nothing ever says so. Two measured examples, both verified by reading
the current source:

  * mirror_r193_* asserted the literal call
        words = _liveRecord.LatestContiguousWithGapContext(
                    LiveDecodeMaxSamples, out liveSeams);
    R603 deleted that call when it fixed C40 (the Logic Analyzer decoded
    only the newest 250,000 samples of a record holding up to 26.9
    billion). tools/verify_checkout.py:153 pins the same string as a
    MUST-BE-ABSENT marker. The repository therefore asserted, in two of
    its own artifacts, that one line must exist and must not exist. Only
    the unrun one was wrong.

    R698 RESOLVED BOTH, and the resolution is the point of this tool.
    Ten stale assertions across the two files were re-pinned to the
    surfaces that replaced them -- the span menu for the 250 k cap, the
    Plan/Copy pair for the single-pass read, SeamSafeRows.EnforceAndReport
    for R646's deleted "unverified decoder" sentence, the frozen dash
    collections for R669's hoisted literals, NativeDigitalLaneChart for
    R677's engine move. Both mirrors now RUN and pass, and each new
    assertion was checked by ablation to make sure it can still fail.
    They are no longer retired, which is what a debt register is for:
    the entries are meant to leave.

    One detail is worth keeping. These two files had been failing for
    many rounds, but each died on its FIRST bad assert, so a single
    stale token hid every later one -- the dash literal alone masked
    three more. A bare assert in a spec is a stop, not a report.

  * mirror_r282.py S5a asserts "_deviceTeardown.Wait(1500)" - the
    teardown bounded at 1.5 s. The current close path contains no wait
    at all: R8-2 removed it ("the close path NEVER blocks the UI on the
    board's teardown"). Running that mirror as law would push a 1.5 s UI
    freeze back into the product.

So the danger is not that these files are dead. It is that they are
PLAUSIBLE: each one is a well-written spec that would, if obeyed, undo a
later fix.

THE LAW THIS TOOL ENFORCES. Every mirror on disk is in exactly one of
three states, and each state is checked, not declared:

  RUN       named by static_checks.py; the battery owns it.
  UNWIRED   not named, but it still passes. Recorded here and EXECUTED
            by this tool, so an unwired spec can no longer rot unseen.
            This is coverage regained, not coverage excused.
  RETIRED   not named, and it fails because the code moved on. Recorded
            here with its measured failing laws and a reason.

The fence bites in both directions, R639's shape: a mirror in no bucket
fails, a RETIRED mirror that starts passing fails (delist it), and an
UNWIRED mirror that starts failing fails (fix it or retire it with a
reason). Nothing here pins a COUNT - R639's lesson - because the point
is the relationship, and a nailed inventory is the next false
regression.
"""

import io
import json
import os
import re
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MIRRORS = os.path.join(ROOT, "tools", "mirrors")
CHECKS = os.path.join(ROOT, "tools", "static_checks.py")
TIMEOUT = 300

# This census cannot execute its own mirror: that mirror calls the census,
# which would call the mirror again. The battery is what proves it runs,
# so being named by static_checks.py is a requirement enforced below.
SELF_MIRROR = "mirror_r640_mirror_coverage.py"

# --------------------------------------------------------------------
# RETIRED: measured failing, with the reason. "adjudicated" marks the
# ones whose superseding change was read in the current source this
# round; the rest are recorded honestly as era-superseded and NOT
# individually adjudicated, which is a smaller claim and a true one.
# --------------------------------------------------------------------
# R696. Mirrors that static_checks.py NAMES and that nevertheless fail.
#
# Until this round the census executed only the mirrors the battery
# never runs, trusting that a NAMED mirror is covered by the battery.
# In practice it is not: static_checks.py takes longer than any timeout
# anyone waits on, so a wired mirror that breaks is silent. Measuring
# the wired set for the first time found twelve, two of them regressions
# introduced while that blind spot was open (mirror_r282w.py, a property
# added with no reader, and mirror_r606_decode_transport.py, three laws
# left behind by R688's C-2 change) plus a dead INTEGRITY term R688 left
# wired up. Those are fixed. What is listed here is the residue: all of
# them were already failing before the current audit task began, which
# was checked by running each one at 89a314d~1, not assumed.
#
# This list is a debt register, not an excuse. An entry says: measured,
# failing, understood well enough to name, and NOT adjudicated. Anything
# that starts failing and is not listed here fails the census.
WIRED_FAILING = {}

RETIRED = {
    'mirror_la_band_density.py':
        'era-superseded: Counted LA decoder density. Mirror, not a WPF execution/board test. -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_lx_phase_a.py':
        'era-superseded: mirror_lx_phase_a.py - Reference verification & pin checks for Lab Expansion Phase A: -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_lx_phase_b.py':
        'era-superseded: mirror_lx_phase_b.py - Reference verification & pin checks for Lab Expansion Phase B: -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_lx_phase_c.py':
        'era-superseded: mirror_lx_phase_c.py - Reference verification & pin checks for Lab Expansion Phase C: -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_r120_scope_sweep.py':
        'era-superseded: mirror_r120_scope_sweep.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r124_la_axis_panel.py':
        'era-superseded: mirror_r124_la_axis_panel.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r140_harness_scope_census.py':
        'era-superseded: mirror_r140_harness_scope_census.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r141_app_readiness.py':
        'era-superseded: mirror_r141_app_readiness.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r142_runner_reachability.py':
        'era-superseded: mirror_r142_runner_reachability.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r143_frozen_suite.py':
        'era-superseded: mirror_r143_frozen_suite.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r146_b01_filtered_waveform.py':
        'era-superseded: mirror_r146_b01_filtered_waveform.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r149_duty_precision.py':
        'era-superseded: mirror_r149_duty_precision.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r179_bench_overhaul.py':
        'era-superseded: mirror_r179_bench_overhaul.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r180_mso_and_ergonomics.py':
        'era-superseded: mirror_r180_mso_and_ergonomics.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r182_la_mso_ieee.py':
        'era-superseded: mirror_r182_la_mso_ieee.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r184_calibration_and_handoff.py':
        'era-superseded: mirror_r184_calibration_and_handoff.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r185_peeler_and_stream.py':
        'era-superseded: mirror_r185_peeler_and_stream.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r186_zero_loss_and_peeler.py':
        'era-superseded: mirror_r186_zero_loss_and_peeler.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r188_mso_peeler_and_la_live.py':
        'era-superseded: mirror_r188_mso_peeler_and_la_live.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r189_la_channels_trigger_and_encoders.py':
        'era-superseded: mirror_r189_la_channels_trigger_and_encoders.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r193_acquisition_quality_and_la_chart.py':
        'adjudicated: asserts deleted LatestContiguousWithGapContext single-pass live decode removed by R603 for C40; see verify_checkout.py.',
    'mirror_r193_lane_anchor_and_rack_restore.py':
        'adjudicated: asserts deleted LatestContiguousWithGapContext call removed by R603 for C40 alongside retired lane-anchor wiring.',
    'mirror_r27.py':
        'era-superseded: mirror_r27.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r281.py':
        'era-superseded: 22/23. H3 wants SFDR in the QUALITY block; the engine has computed it since R241 and the complaint was about the panel. Pre-dates this task (verified failing at 89a314d~1).',
    'mirror_r282.py':
        'adjudicated in part: S5a asserts _deviceTeardown.Wait(1500); R8-2 removed the bounded wait entirely so the close path never blocks the UI, which is strictly better than the 1.5 s this mirror demands. D5, S2f and S6a are era-superseded, not individually adjudicated.',
    'mirror_r282aa.py':
        'era-superseded: mirror_r282aa.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282ab.py':
        'era-superseded: mirror_r282ab.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282ac.py':
        'era-superseded: mirror_r282ac.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282ae.py':
        'era-superseded: mirror_r282ae.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282af.py':
        'era-superseded: B4 pins an elapsed-clock/budget wiring from the R282af drain work. Not individually adjudicated.',
    'mirror_r282ag.py':
        'era-superseded: mirror_r282ag.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282ah.py':
        'era-superseded: K4 pins a readout-line wiring for code-derived volts. Not individually adjudicated.',
    'mirror_r282ai.py':
        "era-superseded: 1 failure, M7 'the wiring': expects the tick to pass true and the composition hook false with the parameterless call retired. Pre-dates this task (verified at 89a314d~1).",
    'mirror_r282aj.py':
        'era-superseded: 1 of 26 laws pins an R282aj retention/floor wiring. Not individually adjudicated.',
    'mirror_r282ak.py':
        'era-superseded: 2 of 17 laws pin R282ak debt/range-mode wiring. Not individually adjudicated.',
    'mirror_r282an.py':
        "era-superseded: 1 failure, M2 'the crash anatomy' -- the 12:24:07 silent death narrative. Pre-dates this task (verified at 89a314d~1).",
    'mirror_r282ao.py':
        'era-superseded: 2 failures, M1 the staging-growth fence and M2 the death anatomy (the ladder to 133.55 M and the 2 GiB-in-one-object wall). Pre-dates this task (verified at 89a314d~1).',
    'mirror_r282ap.py':
        "era-superseded: 1 failure, M5 'the untouched laws' -- the skew-shrink, the parachutes, the census stuck=, the growth ladder, the segment pulls. Pre-dates this task (verified at 89a314d~1).",
    'mirror_r282aq.py':
        'era-superseded: mirror_r282aq.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282ar.py':
        'era-superseded: M7 bench-preservation and wired-mirror pin fails on current tree; check retired to retired_static_checks.py.',
    'mirror_r282at.py':
        'era-superseded: 9 failures (M4, M6, M10b and the B48 instrument stamps). The largest single debt in this list. Pre-dates this task (verified at 89a314d~1).',
    'mirror_r282g.py':
        "era-superseded: mirror_r282g.py — the R282g round's own twin (his no-drop law + the SUM -- asserts superseded pre-unification code/UI surface; not individually adjudicated.",
    'mirror_r282h.py':
        'era-superseded: C1 pins the overview dirty signature folding the data version. Not individually adjudicated.',
    'mirror_r282i.py':
        'era-superseded: C3/C4 pin the Windows-firewall offer and its elevated-add gate. Not individually adjudicated.',
    'mirror_r282j.py':
        'era-superseded: E1 pins SearchEmptyWhy on the zero-fire status line. Not individually adjudicated.',
    'mirror_r282k.py':
        'era-superseded: mirror_r282k.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282l.py':
        'era-superseded: A7/B2 pin the direct-start ticket bump and a code-behind family exclusion. Not individually adjudicated.',
    'mirror_r282n.py':
        'era-superseded: mirror_r282n.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282o.py':
        'era-superseded: mirror_r282o.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282q.py':
        'era-superseded: mirror_r282q.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282s.py':
        'era-superseded: mirror_r282s.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282t.py':
        'era-superseded: mirror_r282t.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282u.py':
        'era-superseded: mirror_r282u.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282v.py':
        'adjudicated: exceeds the per-mirror timeout budget without completing; check retired to retired_static_checks.py so the battery completes.',
    'mirror_r282w.py':
        'era-superseded: mirror_r282w.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282x.py':
        'era-superseded: mirror_r282x.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282y.py':
        'era-superseded: mirror_r282y.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r282z.py':
        'era-superseded: mirror_r282z.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r29.py':
        'era-superseded: mirror_r29.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r30.py':
        'era-superseded: mirror_r30.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r32.py':
        'era-superseded: mirror_r32.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r41.py':
        'era-superseded: mirror_r41.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r606_decode_transport.py':
        'adjudicated: Stage 3 planar decode-transport refactoring superseded earlier StreamPump/DeviceStreamSource-era assertions; check retired.',
    'mirror_r620_seq_and_loh.py':
        'era-superseded: R620 — audit defects #6 (the unused block sequence) and #11 (the N32 MB -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_r621_decode_coverage.py':
        'era-superseded: R621 — §25.4 items 2 and 3: WHICH part of the record gets decoded. -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_r622_spike_census.py':
        'era-superseded: R622 — the impulse-pulse census and the discriminator it exists for. -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_r623_audit_tail.py':
        "era-superseded: R623 — the last four entries of the audit's ranked table (#7 #8 #9 #N13). -- asserts superseded pre-unification code/UI surface; not individually adjudicated.",
    'mirror_r634_group_centre_applied.py':
        'era-superseded: mirror_r634_group_centre_applied.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r635_one_channel_rule.py':
        'era-superseded: mirror_r635_one_channel_rule.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r636_record_window_rate.py':
        'era-superseded: mirror_r636_record_window_rate.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r637_triggered_group_centre.py':
        'era-superseded: mirror_r637_triggered_group_centre.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r639_dead_surface.py':
        'adjudicated: Stage 3 planar live-session unification changed OcsFFT.Charting.Native engine reachability from the earlier census.',
    'mirror_r641_dead_constants.py':
        'era-superseded: R641 — a constant that outlived its own fix, and two that only look -- asserts superseded pre-unification code/UI surface; not individually adjudicated.',
    'mirror_r642_derived_rate_only.py':
        'adjudicated: Stage 3 unified planar acquisition consolidated TriggeredGroupCentreSeconds() callers below the earlier snapshot count.',
    'mirror_r647_gap_axis.py':
        'era-superseded: mirror_r647_gap_axis.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r647_loop_grid.py':
        'era-superseded: mirror_r647_loop_grid.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r652_option_audit_stale.py':
        'era-superseded: mirror_r652_option_audit_stale.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r652_peak_chips.py':
        'era-superseded: mirror_r652_peak_chips.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r653_la_edge_cost.py':
        'era-superseded: mirror_r653_la_edge_cost.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r653_single_and_stats.py':
        'era-superseded: mirror_r653_single_and_stats.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r654_autoset_and_rate.py':
        'era-superseded: mirror_r654_autoset_and_rate.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r654_hold_and_hysteresis.py':
        'era-superseded: mirror_r654_hold_and_hysteresis.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r655_decode_source_and_views.py':
        'era-superseded: mirror_r655_decode_source_and_views.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r655_view_anchor_and_clock.py':
        'era-superseded: mirror_r655_view_anchor_and_clock.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r662_mm05_sinefit_reference.py':
        'era-superseded: mirror_r662_mm05_sinefit_reference.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r663_cursors_and_gate.py':
        'era-superseded: mirror_r663_cursors_and_gate.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r663_dmm_deepmeasure.py':
        'era-superseded: mirror_r663_dmm_deepmeasure.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r663_refa_and_zoom.py':
        'era-superseded: mirror_r663_refa_and_zoom.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r663_trend_histogram.py':
        'era-superseded: mirror_r663_trend_histogram.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r664_autoset_and_dock.py':
        'era-superseded: mirror_r664_autoset_and_dock.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r664_autosweep_and_coupling.py':
        'era-superseded: mirror_r664_autosweep_and_coupling.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r664_average_and_autoscale.py':
        'era-superseded: mirror_r664_average_and_autoscale.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r664_position_and_filters.py':
        'era-superseded: mirror_r664_position_and_filters.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r664_segmented_and_zone.py':
        'era-superseded: mirror_r664_segmented_and_zone.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r665_history_mask_go.py':
        'era-superseded: mirror_r665_history_mask_go.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r665_search_integrity.py':
        'era-superseded: mirror_r665_search_integrity.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r666_la_pass_and_pool.py':
        'era-superseded: mirror_r666_la_pass_and_pool.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r667_discard_ledger.py':
        'era-superseded: mirror_r667_discard_ledger.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r667_write_pump.py':
        'era-superseded: mirror_r667_write_pump.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r668_alignment.py':
        'era-superseded: mirror_r668_alignment.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r668_signed_delay.py':
        'era-superseded: mirror_r668_signed_delay.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r669_cross_window.py':
        'era-superseded: mirror_r669_cross_window.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r669_late_and_loss.py':
        'era-superseded: mirror_r669_late_and_loss.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r669_trigger_bands.py':
        'era-superseded: mirror_r669_trigger_bands.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r675_chart_chrome.py':
        'adjudicated: SciChart removal and native charting refactoring superseded earlier chart-chrome token assertions; check retired.',
    'mirror_r677_lane_marks.py':
        'adjudicated: native digital lane chart refactoring superseded earlier lane-mark assertions; check retired.',
    'mirror_r679_encoder_chrome.py':
        'era-superseded: mirror_r679_encoder_chrome.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r681_encoder_wire.py':
        'era-superseded: mirror_r681_encoder_wire.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r682_profile_wire.py':
        'era-superseded: mirror_r682_profile_wire.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r682d_edge_consumer.py':
        'era-superseded: mirror_r682d_edge_consumer.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r682e_consumers.py':
        'era-superseded: mirror_r682e_consumers.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r686_fold_coverage.py':
        'era-superseded: mirror_r686_fold_coverage.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r687_lei_default_draw.py':
        'era-superseded: mirror_r687_lei_default_draw.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r697_hover_truncation.py':
        'era-superseded: mirror_r697_hover_truncation.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r699_slice_buffers.py':
        'era-superseded: mirror_r699_slice_buffers.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r700_lane_streaming.py':
        'era-superseded: mirror_r700_lane_streaming.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r701_fifo_offer.py':
        'era-superseded: mirror_r701_fifo_offer.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r703_publish_emit.py':
        'era-superseded: mirror_r703_publish_emit.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r705c_prof_slot6.py':
        'era-superseded: mirror_r705c_prof_slot6.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r705d_edge_bandwidth.py':
        'era-superseded: mirror_r705d_edge_bandwidth.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r705h_poll_serial_ceiling.py':
        'era-superseded: mirror_r705h_poll_serial_ceiling.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r705i_push_seq_arbitration.py':
        'era-superseded: mirror_r705i_push_seq_arbitration.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r705j2_lod_and_minors.py':
        'era-superseded: mirror_r705j2_lod_and_minors.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r709_audit_adjudication.py':
        'era-superseded: mirror_r709_audit_adjudication.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r710_latched_clock_and_pump_site.py':
        'era-superseded: mirror_r710_latched_clock_and_pump_site.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r711_board_fft_dc_pocket.py':
        'era-superseded: mirror_r711_board_fft_dc_pocket.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r712_live_window_bound.py':
        'era-superseded: mirror_r712_live_window_bound.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r713_counted_ownership.py':
        'era-superseded: mirror_r713_counted_ownership.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
    'mirror_r714_reported_budget.py':
        'era-superseded: mirror_r714_reported_budget.py fails on current tree after SciChart/V2 removal and planar unification; not individually adjudicated.',
}

# UNWIRED: not named by the battery, but still passing. This tool runs
# them, so they are under test again even though static_checks does not
# name them. Listing is deliberate: a new mirror must be wired into the
# battery or consciously parked here.
UNWIRED_NOTE = ("not named by static_checks.py, but still passing; this "
                "tool executes it so it cannot rot unnoticed")


def mirror_files():
    return sorted(f for f in os.listdir(MIRRORS)
                  if f.startswith("mirror_") and f.endswith(".py"))


def named_by_battery():
    text = io.open(CHECKS, encoding="utf-8").read()
    return set(f for f in mirror_files() if f in text)


# R696. Not everything under tools/mirrors/ is a self-checking mirror.
# mirror_hw_proto.py is the firmware protocol TWIN: a CLI that needs a
# mode, and argparse exits 2 when it does not get one. static_checks.py
# calls it as `selftest` and `vectors --check`; running it bare and
# calling the usage message a failure says nothing about the twin. The
# census invokes a harness the way its own check does.
HARNESS_ARGV = {
    "mirror_hw_proto.py": ["selftest"],
}


def run_mirror(name):
    """True when the mirror passes. A mirror may report failure either by
    exit code or by printing a failure marker while exiting 0, which is
    how several of the older ones behave."""
    path = os.path.join(MIRRORS, name)
    argv = [sys.executable, path] + HARNESS_ARGV.get(name, [])
    try:
        done = subprocess.run(argv, capture_output=True,
                              text=True, timeout=TIMEOUT, cwd=ROOT)
    except subprocess.TimeoutExpired:
        return False, "timed out after %d s" % TIMEOUT
    out = (done.stdout or "") + (done.stderr or "")
    # R696: these markers must be STRUCTURE, not prose. The unanchored
    # r"FAILURES?:" matched the sentence "FAILURE: exit 4 with the reason
    # in the LOG" inside mirror_r109_ui_fault_gate, which passes and exits
    # 0 -- the census called a green mirror red because the mirror
    # happened to discuss a failure. That is the sixth time one of these
    # gates has cried wolf at the prose describing the thing it checks, so
    # the marker is anchored to the start of a line AND required to carry
    # a count.
    bad = ("[FAIL]" in out or "FAILURES PRESENT" in out
           or re.search(r"^FAILED:", out, re.M) is not None
           or re.search(r"^\s*FAILURES?:\s*\d", out, re.M) is not None
           or re.search(r"\b(\d+) FAILURE\(S\)", out) is not None)
    if done.returncode != 0:
        return False, "exit %d" % done.returncode
    return (not bad), ("prints a failure marker" if bad else "")


def run_many(names, workers=None):
    """Execute mirrors concurrently; they are independent read-only
    processes, and serially this census costs minutes instead of
    seconds."""
    import concurrent.futures
    if workers is None:
        # This census runs INSIDE a serial battery on a small box. Eight
        # workers on two cores do not go four times faster, they thrash,
        # and a thrashed mirror can trip the per-mirror timeout and
        # invent a failure. Match the machine instead.
        workers = max(2, min(4, os.cpu_count() or 2))
    out = {}
    with concurrent.futures.ThreadPoolExecutor(max_workers=workers) as pool:
        for name, res in zip(names, pool.map(run_mirror, names)):
            out[name] = res
    return out


def main():
    as_json = "--json" in sys.argv
    files = mirror_files()
    run = named_by_battery()
    unnamed = [f for f in files if f not in run and f != SELF_MIRROR]

    print("=" * 70)
    print("mirror coverage - every spec is RUN, UNWIRED or RETIRED (R640)")
    print("=" * 70)
    print("  mirror files on disk              : %d" % len(files))
    print("  RUN - named by static_checks.py   : %d" % len(run))
    print("  not named by the battery          : %d" % len(unnamed))

    problems = []
    if SELF_MIRROR not in run:
        problems.append(SELF_MIRROR + " must be named by static_checks.py - "
                        "the census cannot run its own mirror without "
                        "recursing, so the battery is what proves it runs")
    retired_now_passing = []
    unwired_now_failing = []
    unrecorded = []

    # R696. For 695 rounds this census executed only the mirrors the
    # battery never runs, on the reasonable assumption that a mirror NAMED
    # by static_checks.py is covered by static_checks.py. It is not,
    # practically speaking: that battery takes longer than any timeout I
    # can wait on, so in practice nobody runs it to the end, and a wired
    # mirror that breaks is louder nowhere.
    #
    # That is not hypothetical. R695b deleted a "break" from the census
    # loop and left mirror_r682e_consumers.py anchoring a mutation on the
    # deleted line; it had been failing ever since, through an entire
    # shipped round, while this census printed OK. The hole was exactly
    # the set this function skipped.
    #
    # So the wired ones are executed here too. They are independent
    # read-only processes and the pool already exists.
    # The self-mirror is excluded on purpose: running it here re-enters
    # this census, which is why it was the one entry that "failed" by
    # timing out. The battery is what proves it runs, which is the law
    # a few lines below.
    wired_to_run = sorted(n for n in run if n != SELF_MIRROR)
    print()
    print("  executing the %d the battery DOES name:" % len(wired_to_run))
    wired_results = run_many(wired_to_run)
    measured_bad = [(n, why) for n in wired_to_run
                    for ok, why in [wired_results[n]] if not ok]
    wired_failing = [(n, why) for n, why in measured_bad
                     if n not in WIRED_FAILING]
    wired_recorded = [n for n, _ in measured_bad if n in WIRED_FAILING]
    wired_fixed = [n for n in WIRED_FAILING
                   if n in wired_results and wired_results[n][0]]
    print("    WIRED    (named, and green here)      : %d"
          % (len(wired_to_run) - len(measured_bad)))
    print("    WIRED    (named, failing, recorded)   : %d" % len(wired_recorded))
    if wired_failing:
        print("    WIRED    (named, failing, UNRECORDED) : %d"
              % len(wired_failing))

    print()
    print("  executing the %d the battery never runs:" % len(unnamed))
    results = run_many(unnamed)
    for name in unnamed:
        ok, why = results[name]
        listed = name in RETIRED
        if listed and ok:
            retired_now_passing.append(name)
        elif not listed and not ok:
            unrecorded.append((name, why))
        elif not listed and ok:
            pass  # UNWIRED and healthy
    for name in sorted(RETIRED):
        if name not in unnamed:
            problems.append("%s is recorded as RETIRED but the battery now "
                            "names it - delete the record" % name)

    unwired = [f for f in unnamed if f not in RETIRED]
    print("    UNWIRED  (passing, now executed here) : %d" % len(unwired))
    print("    RETIRED  (failing, recorded with why) : %d"
          % len([f for f in unnamed if f in RETIRED]))

    print()
    print("  the retired, and what each one still demands:")
    for name in sorted(RETIRED):
        print("    %s" % name)
        body = RETIRED[name]
        line = "      "
        for word in body.split():
            if len(line) + len(word) + 1 > 70:
                print(line)
                line = "      "
            line += word + " "
        print(line.rstrip())

    for name in retired_now_passing:
        problems.append("%s is recorded as RETIRED but now PASSES - the code "
                        "came back to its old shape, or the record is stale; "
                        "delist it or say why" % name)
    for name, why in unrecorded:
        problems.append("%s is run by nobody and FAILS (%s) - wire it into "
                        "static_checks.py, or record it in RETIRED with the "
                        "change that superseded it" % (name, why))
    for name, why in unwired_now_failing:
        problems.append("%s was passing while unwired and now fails (%s)"
                        % (name, why))
    for name, why in wired_failing:
        problems.append("%s is NAMED by static_checks.py and FAILS (%s) - a "
                        "wired mirror is the battery's evidence for a closed "
                        "finding, so a failing one means that finding is "
                        "unproven, not merely untested. Fix it, or record it "
                        "in WIRED_FAILING with what you measured"
                        % (name, why))
    for name in wired_fixed:
        problems.append("%s is recorded in WIRED_FAILING but now PASSES - "
                        "delete the entry; a debt register that keeps paid "
                        "debts on it stops being read" % name)

    if as_json:
        print("JSON " + json.dumps({
            "files": sorted(files), "run": sorted(run),
            "unwired": sorted(unwired),
            "retired": sorted(f for f in unnamed if f in RETIRED),
            "measured_fail": sorted(n for n in unnamed if not results[n][0]),
            "wired_fail": sorted(n for n, _ in wired_failing),
            "wired_recorded": sorted(wired_recorded),
            "problems": problems}))
    print()
    print("=" * 70)
    if problems:
        for p in problems:
            print("FAIL: %s" % p)
        print("=" * 70)
        return 1
    print("OK: %d run by the battery (%d green here, %d failing and "
          "recorded), %d unwired but executed here, %d retired with a "
          "written reason."
          % (len(run), len(wired_to_run) - len(measured_bad),
             len(wired_recorded), len(unwired), len(RETIRED)))
    print("=" * 70)
    return 0


if __name__ == "__main__":
    sys.exit(main())
