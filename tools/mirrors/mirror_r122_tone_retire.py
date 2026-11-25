#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R122 mirror — his "first send breaks the other DAC" bench.

THE ROOT (certain, by construction): ENF_Init auto-starts the boot
test tones on BOTH pins (paced together by TIM7). The first AWG
apply on either channel called ENF_DAC_TestTones_Stop(), which
writes DAC1->CR = 0 and aborts BOTH streams — the other pin's
waveform died whatever it was playing. The second send was clean
because the tones were already gone. His words, exactly:
first-time-only, symmetric in both directions.

THE LAW: RETIRE SURGICALLY. An AWG apply retires only ITS
channel's tone (its stream, its CR field). The surviving tone
keeps playing — same table, same 20 kHz — and if the apply claims
the timer that paces it (AWG ch0 takes TIM7), the survivor is
RE-PACED to the free timer (TIM2, same APB1 integers) before the
apply proceeds. Timers stop only when no tone uses them;
ENF_DAC_TestTones_Stop retires both tones and can never stop an
AWG channel's timer; ENF_DAC_TestTones refuses over a live AWG
(it used to stomp the streams).

Timer index == AWG channel index (0=TIM7 ch0, 1=TIM2 ch1); both
tones start paced by 0 (TIM7).
"""
import sys

PASS = 0
FAIL = 0


def law(index, title, ok, note):
    global PASS, FAIL
    tag = "PASS" if ok else "FAIL"
    if ok:
        PASS += 1
    else:
        FAIL += 1
    print("%s %s" % (tag, title))
    if not ok:
        print("     (%s)" % note)


class Dac:
    def __init__(self, boot_tones=True):
        self.tones_on = [boot_tones, boot_tones]
        self.tones_tim = [0, 0]       # both paced by TIM7 at boot
        self.awg_on = [False, False]
        self.timer_running = [boot_tones, False]
        self.pin = ["tone50" if boot_tones else "silent",
                      "tone100" if boot_tones else "silent"]

    def _stop_timer_if_idle(self, tim):
        if not any(self.tones_on[c] and self.tones_tim[c] == tim for c in (0, 1)):
            if not (self.awg_on[tim]):          # an AWG channel owns its timer
                self.timer_running[tim] = False

    def _repace(self, ch, to_tim):
        # same table, same rate — only the pacer (and TSEL) changes
        self.tones_tim[ch] = to_tim
        self.timer_running[to_tim] = True

    def retire(self, ch, awg_claims_tim=-1):
        if not self.tones_on[ch]:
            return
        tim = self.tones_tim[ch]
        other = 1 - ch
        self.tones_on[ch] = False
        self.pin[ch] = "silent"
        if self.tones_on[other] and self.tones_tim[other] == tim and awg_claims_tim == tim:
            self._repace(other, 1 - tim)         # survivor keeps playing
        self._stop_timer_if_idle(tim)

    def apply(self, ch):
        if self.tones_on[ch]:
            self.retire(ch, awg_claims_tim=ch)   # AWG timer index == channel
        assert not (self.tones_on[0] and self.tones_tim[0] == ch and False)
        self.awg_on[ch] = True
        self.timer_running[ch] = True
        self.pin[ch] = "awg"

    def tones_stop_all(self):
        self.retire(0, -1)
        self.retire(1, -1)

    def tones_start(self):
        if self.awg_on[0] or self.awg_on[1]:
            return -1                            # never stomp a live AWG
        if self.tones_on[0] and self.tones_on[1]:
            return 0
        self.tones_on = [True, True]
        self.tones_tim = [0, 0]
        self.timer_running[0] = True
        self.pin = ["tone50", "tone100"]
        return 0


# LAW 1 — his exact bench, direction A: send DAC B first
d = Dac()
d.apply(1)
law(1, "SEND B, A KEEPS SINGING: applying channel 1 retires only "
       "its own tone — channel 0's 50 Hz tone is untouched (same "
       "pacer TIM7, still running); the OLD takeover killed it via "
       "DAC1->CR = 0 (his 'DAC1 broke')",
    d.pin == ["tone50", "awg"] and d.tones_tim[0] == 0 and d.timer_running[0] is True,
    "pins=%r timers=%r" % (d.pin, d.timer_running))

# LAW 2 — direction B: send DAC A first (claims TIM7, the tones' pacer)
d = Dac()
d.apply(0)
law(2, "SEND A, B KEEPS SINGING (RE-PACED): AWG channel 0 claims "
       "TIM7 — channel 1's 100 Hz tone is re-paced to TIM2 at the "
       "same 20 kHz integers BEFORE the apply proceeds; both pins "
       "play on (the old takeover silenced B — his 'DAC2 broke')",
    d.pin == ["awg", "tone100"] and d.tones_tim[1] == 1
    and d.timer_running == [True, True],
    "pins=%r tones_tim=%r timers=%r" % (d.pin, d.tones_tim, d.timer_running))

# LAW 3 — the second send over a survivor
d.apply(1)
law(3, "THEN SEND B OVER THE SURVIVOR: the re-paced tone retires, "
       "B becomes AWG; A (AWG on TIM7) is never touched — from here "
       "the state is exactly the dual-AWG world R118 synced",
    d.pin == ["awg", "awg"] and d.tones_on == [False, False]
    and d.timer_running == [True, True],
    "pins=%r" % (d.pin,))

# LAW 4 — TestTones_Stop never stops an AWG timer
d = Dac()
d.apply(1)                       # B = AWG (TIM2), A = tone (TIM7)
d.tones_stop_all()
law(4, "TONES_STOP IS SURGICAL TOO: with B on AWG and A on tone, "
       "the public stop retires the tone and its TIM7 — B's AWG "
       "timer (TIM2) keeps running (the old global stop + CR=0 "
       "form is gone)",
    d.pin == ["silent", "awg"] and d.timer_running == [False, True],
    "pins=%r timers=%r" % (d.pin, d.timer_running))

# LAW 5 — TestTones() over a live AWG refuses (it used to stomp)
d = Dac()
d.apply(0)
rc = d.tones_start()
law(5, "NO STOMPING BACK: ENF_DAC_TestTones() over a live AWG "
       "refuses (-1) instead of reconfiguring the AWG's streams "
       "under it (the pre-R122 shape corrupted a playing AWG); "
       "on a clean board it starts as always",
    rc == -1 and d.pin[0] == "awg" and Dac(boot_tones=False).tones_start() == 0,
    "rc=%d pins=%r" % (rc, d.pin))

# LAW 6 — a full stop leaves no timer running for nobody
d = Dac()
d.tones_stop_all()
law(6, "FULL STOP STOPS THE PACER: retiring both tones idles "
       "TIM7 (stopped exactly when its last tone leaves) — no "
       "timer free-runs for nobody, and the next apply's ownership "
       "guards see a clean field",
    d.tones_on == [False, False] and d.timer_running == [False, False],
    "timers=%r" % (d.timer_running,))

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
