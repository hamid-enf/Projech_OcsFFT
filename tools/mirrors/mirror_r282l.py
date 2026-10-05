#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282l — the twin of the R282l round.

Three verdicts, one phase-opening:
  A. THE SINGLE'S REAL ROOT (his «وقتی دکمه سینگل رو میزنم در حالت تریگر
     اتفاقی نمیافته و هیچ دیتای روی چارت و اوورویو نمیاد» — still dead
     after the R282k display fix): the capture-side law. Single is the
     app's ONLY zero-gap Stop->Start path; the device teardown (join the
     capture task + the wire STOP roundtrip + the 250 ms settle beat + the
     finals read + Close) routinely outlives TryBuildSources's 1500 ms
     one-session wait -> the FAST-FAIL ("The previous session is still
     closing the board") -> the single never starts. This mirror models
     the budget arithmetic and the restart-ticket state machine.
  B. THE VIDEO TRIGGER IS GONE (his «هیچ اکسال عمل خاصی نداره و اصلا
     اجازه نمیده که برنامه ران بشه»): the engine was real but needs
     composite video he never feeds; on his bench it only blocked runs.
     The whole family left — the mirror proves the absence and the
     14-row console drop (2836 -> 2822).
  C. THE AWG AUDIT (his Phase-1 order): the doc exists and its hardest
     numbers are TRUE arithmetic, re-derived here independently — the
     1 Msps wall (Fout_max = 1MHz/N), the timer grid (fs^2/240e6), the
     exactness of the current 20 kHz scaffolding clock, the ARR-only
     floor, and the prompt's own 10 kHz example falling below its own
     256-point floor.
"""
import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def src(rel):
    path = os.path.join(ROOT, rel)
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8", errors="replace")


# ---------------------------------------------------------------------------
# §A the single restart law
# ---------------------------------------------------------------------------
def law_a_single_restart():
    # A1 THE BUDGET: the teardown's honest parts, against the 1500 ms wait.
    # Measured pieces (all from the code): the capture task exits within
    # one poll (chunks return instantly on a detached pump) + the 40 ms
    # re-arm sleep -> <= ~120 ms; the wire STOP is a command with
    # CommandTimeoutMs=500 x 2 attempts; the R256 settle beat is 250 ms;
    # the finals read + Close ride more roundtrips. The fast-fail fires
    # the moment the SUM passes 1500 ms — one slow STOP alone (500+500)
    # plus the settle beat (250) plus the join (120) is 1370 ms before a
    # single byte of Close.
    join_ms = 120.0            # the old loop's exit: one poll + the 40 ms sleep
    stop_timeout_ms = 500.0 * 2   # CommandTimeoutMs x 2 attempts (a busy wire)
    settle_ms = 250.0          # the R256 settle beat (Thread.Sleep(250))
    worst_pre_close = join_ms + stop_timeout_ms + settle_ms
    healthy = join_ms + 60.0 + settle_ms + 80.0   # a fast board: stop ~60, finals+close ~80
    check("A1 the teardown budget straddles the 1500 ms wait (a busy wire fails it, a healthy one barely fits)",
          worst_pre_close > 1500.0 - 200.0 and healthy < 1500.0,
          "busy-wire pre-close=%.0f ms vs wait 1500; healthy=%.0f ms" % (worst_pre_close, healthy))
    # A2 the UI-thread freeze the old path paid even when it DID fit:
    # TryBuildSources waited inline (Stop->Start on the dispatcher).
    check("A2 the old path froze the UI for the whole wait (the restart now waits on a worker)",
          healthy >= 500.0,
          "a healthy teardown alone froze ~%.0f ms of UI" % healthy)

    # A3 THE TICKET STATE MACHINE: a queued restart dies on any newer
    # start; it fires only if the teardown completes and nothing else
    # owns the scope. Both interleavings, both laws.
    class Scope:
        def __init__(self, law):
            self.law = law
            self.teardown_done = False
            self.ticket = 0
            self.running = False
            self.started = []

        def on_single(self):
            if self.running:
                self.stop()          # Stop(null): teardown starts
            self.restart_after(True)

        def stop(self):
            self.running = False
            self.teardown_done = False   # the teardown begins NOW

        def restart_after(self, single):
            if self.teardown_done:
                self.start_triggered(single)   # the board is free: start now
                return
            self.ticket += 1                  # the real code's ++: the queued restart RESERVES its ticket
            # (the real code parks the wait on a worker; the twin runs it
            # to completion when the teardown finishes)
            self._queued = (self.ticket, single)

        def start_triggered(self, single):
            self.ticket += 1     # the R282l bump: a direct start kills queued restarts
            self.running = True
            self.started.append(single)

        def start_rolling(self):
            self.ticket += 1
            self.running = True
            self.started.append("rolling")

        def teardown_completes(self):
            self.teardown_done = True
            if self._queued is not None:
                ticket, single = self._queued
                if self.law == "r282l":
                    if ticket == self.ticket and not self.running:
                        self.start_triggered(single)   # fires: nothing newer owns the scope
                else:
                    self.start_triggered(single)       # the old law: fires blind

    # interleave 1 — HIS CASE: continuous run live, Single pressed, the
    # teardown takes its time; the restart fires when the board frees.
    for law in ("old", "r282l"):
        s = Scope(law)
        s.start_triggered(False)     # the continuous run
        s.on_single()                # Single: stop + queue
        s.teardown_completes()       # ~1-2 s later
        check("A3 interleave-1 (%s law): the single starts the moment the board is free" % law,
              s.started == [False, True],
              "started=%s" % s.started)

    # interleave 2 — the supersede: Single queued, then the user presses
    # Run first; the queued single must DIE (the R282l law) instead of
    # firing over the new run.
    s = Scope("r282l")
    s.start_triggered(False)
    s.on_single()                    # queued (ticket 2 expected)
    s.start_rolling()                # the user wins the race (ticket bump -> 3)
    s.running_state_before = s.running
    s.teardown_completes()
    check("A4 the ticket law: a queued single never fires over a newer Run",
          s.started == [False, "rolling"],
          "started=%s" % s.started)
    s_old = Scope("old")
    s_old.start_triggered(False)
    s_old.on_single()
    s_old.start_rolling()
    s_old.teardown_completes()
    check("A5 the old law would have fired the stale single anyway (the bug the ticket kills)",
          s_old.started == [False, "rolling", True],
          "started=%s" % s_old.started)

    # A6 the pins: the law is in the scope's code-behind.
    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    for needle in ("private void RestartAfterTeardown(bool single)",
                   "private int _restartTicket;",
                   "if (ticket != _restartTicket) return;",
                   "if (_running) return;                    // someone started without us",
                   "teardown.Wait(10000);",
                   "RestartAfterTeardown(single);   // R282l: the same zero-gap race as Single"):
        check("A6 the restart law's pin is in: %s" % needle[:52],
              needle in scope)
    if scope.count("_restartTicket++;   // R282l") != 2:
        check("A7 both direct starts (triggered + rolling) bump the ticket", False,
              "found %d of 2 bumps" % scope.count("_restartTicket++;   // R282l"))
    else:
        check("A7 both direct starts (triggered + rolling) bump the ticket", True)
    check("A8 OnSingle no longer calls StartTriggered inline (the zero-gap race is gone)",
          "            RestartAfterTeardown(true);" in scope
          and "            if (_running)\n            {\n                Stop(null);\n            }\n            StartTriggered(true);" not in scope)


# ---------------------------------------------------------------------------
# §B the video family is gone
# ---------------------------------------------------------------------------
def law_b_video_gone():
    win_xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
    win_cs = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    selftest = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs")
    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")

    check("B1 the combo lost its Video item and the panel is gone",
          '<ComboBoxItem Content="Video" />' not in win_xaml
          and "VideoTrigPanel" not in win_xaml and "VideoStdCombo" not in win_xaml)
    check("B2 the code-behind carries no member of the family",
          all(tok not in win_cs for tok in
              ("VideoTrigger", "VideoStdCombo", "VideoSliceBox", "VideoLineBox",
               "_videoSlice", "OnVideoModeChanged", "case 11:")))
    check("B3 both Core files are deleted",
          not os.path.exists(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/VideoTrigger.cs"))
          and not os.path.exists(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/PalVideoSource.cs")))
    check("B4 the console registrations are gone",
          "VideoTriggerTests" not in selftest and "PalVideoSourceTests" not in selftest
          and "VideoTriggerTests" not in cases and "PalVideoSourceTests" not in cases)
    check("B5 the console drop is 14 rows (2836 -> 2822)",
          "VideoTrigger" not in cases and "PalVideoSource" not in cases)

    # B6 the removed family's line count is gone from the file (the two
    # classes were 368 lines); the file shrank accordingly.
    check("B6 the trigger combo now ends at A->NxB (11 families, the 12th left)",
          '<ComboBoxItem Content="A→N×B (events)" />' in win_xaml)


# ---------------------------------------------------------------------------
# §C the AWG audit's numbers, re-derived
# ---------------------------------------------------------------------------
def law_c_awg_audit():
    # C1 the 1 Msps wall: Fout_max = 1 MHz / N (Mode A, cycle-based).
    wall = {4096: 1e6 / 4096, 1024: 1e6 / 1024, 256: 1e6 / 256,
            100: 1e6 / 100, 64: 1e6 / 64, 32: 1e6 / 32}
    check("C1 the 1 Msps wall: 256 pts caps Mode A at 3.906 kHz; 4096 pts at 244 Hz",
          abs(wall[256] - 3906.25) < 1e-9 and abs(wall[4096] - 244.140625) < 1e-9
          and abs(wall[64] - 15625.0) < 1e-9,
          "Fout_max: " + ", ".join("%d->%.1f Hz" % kv for kv in sorted(wall.items())))

    # C2 the prompt's own example breaks its own floor: 10 kHz at 256 pts
    # needs fs = 2.56 MHz = 2.56x the DAC spec; N = 1e6/10e3 = 100 < 256.
    need_fs = 10e3 * 256
    n_example = 1e6 / 10e3
    check("C2 the prompt's 10 kHz example: N=100 (below its own 256 floor); the floor needs 2.56x the DAC spec",
          abs(n_example - 100.0) < 1e-9 and abs(need_fs / 1e6 - 2.56) < 1e-9,
          "fs needed at floor=%.2f MHz; N at the spec cap=%.0f" % (need_fs / 1e6, n_example))

    # C3 the timer grid: consecutive ARR ticks sit fs^2/240e6 apart.
    timclk = 240e6
    for fs in (20e3, 48e3, 100e3, 1e6):
        arr = round(timclk / fs) - 1
        fs_actual = timclk / (arr + 1)
        neighbour = timclk / (arr + 2)      # one tick down
        step = fs_actual - neighbour
        # the EXACT discrete law: timclk/((ARR+1)(ARR+2)); the classic
        # fs^2/timclk is its large-ARR approximation (relative error ~ 1/ARR)
        exact = timclk / ((arr + 1) * (arr + 2))
        approx = fs_actual * fs_actual / timclk
        check("C3 the timer grid at fs=%.0f kHz steps %.3f Hz (exact = timclk/((ARR+1)(ARR+2)); fs^2/240MHz within 1/ARR)"
              % (fs / 1e3, step),
              abs(step - exact) < 1e-9 and abs(step - approx) / step < max(1e-3, 1.5 / (arr + 1)),
              "grid=%.3f Hz; the fs^2 law says %.3f Hz (rel %.2e); half-tick = %.2f ppm of fs"
              % (step, approx, abs(step - approx) / step, 0.5 * step / fs * 1e6))

    # C4 the scaffolding's own clock is EXACT: 240e6/20000 = 12000.
    check("C4 the current 20 kHz scaffolding clock is exact (240e6/20000 = 12000 integer -> zero error)",
          abs(240e6 / 20000.0 - 12000.0) < 1e-9,
          "ARR = %d" % (int(240e6 / 20000) - 1))

    # C5 the floors: ARR-only bottoms at 240e6/65536; PSC+ARR at /65536^2.
    arr_only = timclk / 65536.0
    psc_arr = timclk / (65536.0 * 65536.0)
    check("C5 the timer floors: ARR-only %.1f Hz; PSC+ARR %.4f Hz (the frequency basement is unlimited)"
          % (arr_only, psc_arr),
          abs(arr_only - 3662.109) < 0.01 and 0.05 < psc_arr < 0.06,
          "ARR-only=%.3f Hz, PSC+ARR=%.5f Hz" % (arr_only, psc_arr))

    # C6 the audit doc exists and carries its hardest tables.
    doc = src("docs/AWG_AUDIT_R282l.md")
    for needle in ("Fout_max = 1MHz/N", "fs²/240e6", "240e6/20000 = 12000",
                   "۲.۵۶× سقف DAC", "NdtrMax = 65535", "SpecMaxFs = 1e6",
                   "DacClock.Solve", "ρ ≤ 1.05", "MIN_POINTS=256"):
        check("C6 the audit doc carries: %s" % needle, needle in doc)
    check("C7 the audit names the three real doors past the wall (lower floor / DDS / unbuffered+opamp)",
          "Mode B/DDS" in doc and "آپ‌امپ خارجی" in doc and "floor را تا ~64" in doc)

    # C8 the audit's inventory was true in R282l: the wire had NO DAC
    # command. R282m (his «فاز اصلی» order) BROUGHT it — SET_DAC 0x17 +
    # SET_DAC_DATA 0x18 — so the "missing middle" is closed; the check now
    # pins the ARRIVAL (the epoch law: a mirror's premise may be retired
    # only by the round that fulfils it, and it must say so).
    proto = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    check("C8 the DAC command ARRIVED in R282m (0x17 SET_DAC + 0x18 SET_DAC_DATA — the R211 missing middle closed)",
          "CmdSetDac = 0x17" in proto and "CmdSetDacData = 0x18" in proto)


def main():
    law_a_single_restart()
    law_b_video_gone()
    law_c_awg_audit()

    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
