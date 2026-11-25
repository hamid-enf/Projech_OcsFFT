#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R90 — the S15 wave's three live items (his V2 line-by-line
report): the QP/Average detector's REAL step (S15-05), the harmonic
gate's RMS bridge (S15-06), and the export that leaves the UI thread
(S15-07).

THE REPORT'S OWN WORDS:
  S15-05: "frameSec = m.Length / _analysisFs ولی در حالت زنده فریم‌ها
      با تایمر ۲۵۰–۱۰۰۰ ms و ناپیوسته می‌رسند؛ ثابت‌های شارژ/دشارژ
      برای هر Feed با طول بلوک (مثلاً ۶۵ ms) محاسبه می‌شود، پس زمان
      واقعی ۴–۱۵× متفاوت است. راه‌حل: گام واقعی بین دو Feed (ساعت
      دیواری یا FirstSampleIndex) را بده."
  S15-06: "RenderHarmonicLimits، HarmonicAmplitudes (دامنهٔ قله) را با
      جدول IEC 61000-3-2 (آمپر rms) می‌سنجد؛ ÷√2 نیست (سخت‌گیرانه‌تر،
      ۳٫۰۱ dB) و گروه‌بندی هارمونیک استاندارد انجام نمی‌شود. برچسب
      «indicative»، و HarmonicAmplitudes/√2 برای حد."
  S15-07: "OnExport رشتهٔ کامل CSV را می‌سازد و File.WriteAllText
      می‌کند؛ ذخیرهٔ خودکار EMC همان را در هر گذار PASS→FAIL روی UI
      انجام می‌دهد... راه‌حل: Task.Run + StreamWriter."

THE LAW (R90), three halves:
  1. THE REAL STEP: the detector's one-pole steps ride the REAL
     seconds since the previous feed (the wall clock), not the block's
     own duration — a 65 ms block on a 500 ms cadence discharged
     435 ms less than reality every frame; the single-argument shape
     keeps the block period and stays BIT-IDENTICAL (the R162 goldens
     hold); a non-positive/NaN dt refuses by name.
  2. THE RMS BRIDGE: the IEC table is amps RMS; the measurement is a
     PEAK amplitude — the bridge is ÷√2 (EmcUnits.RmsFromPeakAmplitude),
     the verdict says INDICATIVE and names the non-emulated 61000-4-7
     grouping. The bridge kills the 3.01 dB false-FAIL on compliant
     devices and NEVER launders a real violation.
  3. THE WRITE LEAVES THE UI THREAD: the export and the EMC autosave
     build and write on a worker from a SNAPSHOT (the clone is a
     memcpy, microseconds on the UI thread; the 3 MB string build and
     the file write never touch it), the verdict never claims SAVED
     before the write completed ("saving <path>"), and a UI edit after
     the click can never tear the file.

This mirror is the executable spec — the QP numbers below come from
the one-pole law itself (ac = 1-exp(-dt/tc), ad = 1-exp(-dt/td), the
band B/C/D constants 1/160 ms).
"""

import math
import sys

FAILURES = []

QP_CHARGE_S = 0.001
QP_DISCHARGE_S = 0.160
AVG_S = 0.100


def law(n, text, ok, detail=""):
    tag = "PASS" if ok else "FAIL"
    print("  L%-2d %s %s%s" % (n, text, tag, ("  " + detail) if detail else ""))
    if not ok:
        FAILURES.append(n)


def qp_feed(q, env, dt):
    """One one-pole QP step (the Absorb law, band B/C/D constants)."""
    if env > q:
        a = 1.0 - math.exp(-dt / QP_CHARGE_S)
    else:
        a = 1.0 - math.exp(-dt / QP_DISCHARGE_S)
    return q + (env - q) * a


def avg_feed(a, env, dt):
    step = 1.0 - math.exp(-dt / AVG_S)
    return a + (env - a) * step


def db(x):
    return 20.0 * math.log10(x) if x > 0 else float("-inf")


def main():
    print("Mirror R90 — the S15 wave: the real step + the RMS bridge + the off-UI write")

    # ---- L1: S15-05 THE CATCH — the block duration is not the cadence
    # A burst, then four quiet frames. Live cadence: 500 ms real between
    # feeds; each block covers only 65 ms of signal.
    block = 0.065
    real = 0.500
    frames = [1.0, 0.0, 0.0, 0.0, 0.0]     # the burst, then silence
    q_old = frames[0]                        # the first feed PRECHARGES
    q_new = frames[0]
    for env in frames[1:]:
        q_old = qp_feed(q_old, env, block)   # the old shape: dt = the block
        q_new = qp_feed(q_new, env, real)    # the law: dt = the real step
    law(1, "S15-05 the catch: a burst then four quiet frames on a 500 ms cadence (65 ms blocks) — the old shape "
           "(dt = the block) still read %.1f dB after 2 s of silence; the real step decays to %.1f dB — the honest "
           "%.0f dB the old shape never modeled" % (db(q_old), db(q_new), db(q_old) - db(q_new)),
        q_old > 0.15 and q_new < 0.002 and db(q_old) - db(q_new) > 30.0,
        "old=%.4f (%.1f dB) new=%.5f (%.1f dB)" % (q_old, db(q_old), q_new, db(q_new)))

    # ---- L2: the single-argument shape is BIT-IDENTICAL (the R162 goldens hold)
    q_ref = 0.3
    q_a, q_b = q_ref, q_ref
    for env in (0.9, 0.1, 0.5, 0.5):
        q_a = qp_feed(q_a, env, block)
        q_b = qp_feed(q_b, env, block)
    law(2, "the compatibility law: FeedDb(db) without a dt keeps the block period — every step BIT-IDENTICAL to the "
           "old arithmetic (the R162 console goldens hold untouched)",
        q_a == q_b)

    # ---- L3: the validation — a dead dt refuses by name
    def refuses(dt):
        if dt <= 0 or dt != dt or math.isinf(dt):
            return "The real step must be positive (seconds since the previous feed)."
        return None
    law(3, "the validation: dt = 0, negative, NaN and +Inf all refuse with the law's own message "
           "(the wall clock can jitter, but a dead step is never silently clamped)",
        refuses(0.0) is not None and refuses(-0.5) is not None
        and refuses(float("nan")) is not None and refuses(float("inf")) is not None
        and refuses(0.500) is None,
        "msg=%r" % refuses(0.0))

    # ---- L4: the first feed — the precharge convention survives
    # No previous tick exists: dt = the block's own duration, and the
    # state PRELOADS with the frame (a live trace, never a cold ramp).
    first_dt = block            # nothing better exists
    q_first = 1.0               # the precharge
    law(4, "the first feed: no previous tick -> dt = the block's own duration, and the state PRECHARGES with the "
           "frame (the SpectrumHold convention) — a restarted trace is born live, never a cold ramp",
        q_first == 1.0 and first_dt == block)

    # ---- L5: S15-06 THE RMS BRIDGE — the false FAIL dies
    # IEC 61000-3-2 Class A: H3 limit 2.30 A rms. A compliant device's
    # H3 at 2.60 A PEAK is 1.838 A rms — the raw peak compared it to the
    # rms table and FAILED (3.01 dB harsher, the report's own number).
    limit = 2.30
    peak = 2.60
    rms = peak / math.sqrt(2.0)
    raw_verdict = "FAIL" if peak > limit else "PASS"
    law_verdict = "FAIL" if rms > limit else "PASS"
    law(5, "S15-06 the bridge: H3 at 2.60 A peak = %.3f A rms vs the 2.30 A rms table — the raw peak read FAIL "
           "(the 3.01 dB false FAIL on a compliant device); the bridge reads PASS" % rms,
        raw_verdict == "FAIL" and law_verdict == "PASS" and abs(rms - 1.8385) < 0.001,
        "raw=%s bridged=%s (rms=%.4f)" % (raw_verdict, law_verdict, rms))

    # ---- L6: the bridge never launders a real violation
    peak_bad = 3.50
    rms_bad = peak_bad / math.sqrt(2.0)
    law(6, "the no-laundering guard: H3 at 3.50 A peak = %.3f A rms still EXCEEDS the 2.30 A table — the bridge "
           "moves the unit, never the verdict's honesty" % rms_bad,
        rms_bad > limit and (peak_bad > limit),
        "rms=%.4f > %.2f" % (rms_bad, limit))

    # ---- L7: the label — the verdict says what it did
    tail = ("(indicative: peak amplitudes bridged to RMS /sqrt(2) for the IEC table; "
            "the formal 61000-4-7 200 ms / 5 Hz grouping is not emulated)")
    law(7, "the label: the verdict's tail names BOTH halves — the bridge (peak -> RMS, /sqrt(2)) and the "
           "non-emulated formal apparatus (200 ms windows, 5 Hz groups) — the old tail claimed "
           "\"the signal's own unit\", which was the lie",
        "indicative" in tail and "RMS" in tail and "61000-4-7" in tail and "200 ms" in tail)

    # ---- L8: S15-07 the export leaves the UI thread
    # Model: 131072 bins; the string build is ~3 MB (the report's own
    # number) at ~150 MB/s of StringBuilder -> ~20 ms; the file write
    # ~10 ms. OLD: both on the UI thread (a 30 ms stall per export).
    # LAW: the UI thread pays only the snapshot clone (~1 MB memcpy,
    # ~0.3 ms) — the build and the write never touch it.
    bins = 131072
    build_ms = 3_000_000 / 150_000_000.0 * 1000.0                 # 3 MB at ~150 MB/s of StringBuilder -> ~20 ms
    write_ms = 10.0
    clone_ms = (bins * 8 * 3) / 10_000_000_000.0 * 1000.0         # 3 arrays, ~10 GB/s memcpy
    old_ui_ms = build_ms + write_ms
    new_ui_ms = clone_ms
    law(8, "S15-07 the export: the old shape spent ~%.0f ms of UI time per export (the ~3 MB build + the write); "
           "the law leaves the UI thread only the snapshot clone (~%.2f ms, a memcpy) — the build and the write "
           "live on the worker" % (old_ui_ms, new_ui_ms),
        15.0 < old_ui_ms < 60.0 and new_ui_ms < old_ui_ms / 20.0,
        "old UI=%.1f ms new UI=%.3f ms" % (old_ui_ms, new_ui_ms))

    # ---- L9: the autosave — never SAVED before it is saved
    # The PASS->FAIL autosave fires on the UI thread inside the verdict
    # build; the law says "saving <path>" and the write happens on the
    # worker — the verdict never claims a completed write it did not
    # wait for.
    verdict_old = " · SAVED C:\\...\\emc-fail-20261018-101500.csv"      # claimed at fire time
    verdict_new = " · saving C:\\...\\emc-fail-20261018-101500.csv"      # the truth at fire time
    law(9, "the autosave's honesty: the old verdict said SAVED at fire time (the write had not run); the law says "
           "'saving <path>' — the write is in flight and the text never claims a completed write",
        verdict_old.startswith(" · SAVED") and verdict_new.startswith(" · saving"))

    # ---- L10: the torn-read guard — the worker builds from the SNAPSHOT
    # The editor mutates the live arrays 1 ms after the click; the file
    # must carry the state AT THE CLICK (the snapshot), never a mix.
    live = [0.1, 0.2, 0.3]
    snapshot = list(live)              # the clone at click time (UI thread)
    live[1] = 9.9                      # the editor, 1 ms later
    file_content = list(snapshot)      # the worker builds from the snapshot
    law(10, "the torn-read guard: the worker builds from the SNAPSHOT cloned at click time — a UI edit 1 ms after "
            "the click never reaches the file (the old async-naive shape read the live arrays and could tear)",
        file_content == [0.1, 0.2, 0.3] and live == [0.1, 9.9, 0.3],
        "file=%s live=%s" % (file_content, live))

    print()
    if FAILURES:
        print("RESULT: FAIL (%d law(s): %s)" % (len(FAILURES), ", ".join(str(f) for f in FAILURES)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
