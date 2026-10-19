#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R118 mirror — his dual-DAC bench verdict.

THE CASE: two DAC channels applied at separate moments (CH0 via
"send to board" on A, CH1 later on B) run at an arbitrary relative
PHASE — each Apply starts its own timer (TIM7 / TIM2) at its own
wall-clock instant, so the phase between the outputs is whatever
delay fell between the two commands, modulo the period. And
applying one channel could GLITCH the other (crosstalk), though the
whole path measured per-channel clean — except ONE shared-register
write on every apply: DAC1->MCR = 0 (the MODE bits for BOTH
channels; the RM says MODE is written only while the channel is
disabled).

THE LAWS (this mirror models the protocol/port state machine; the
host test rides the same laws in C; the register physics is the
scope's to judge on his bench):

LAW 1 — PHASE IS A COMMAND, NOT AN ACCIDENT: a SYNC frame restarts
every RUNNING channel from sample 0 at one instant (stop both
timers, abort + re-arm both DMA streams at the buffer start, zero
both counters, start both back-to-back). After sync, the phase
origin is common by construction. Unequal frequencies still share
ONLY t=0 (each keeps its own period — drift after is arithmetic,
not a bug; the UI says so).

LAW 2 — SYNC TOUCHES ONLY THE RUNNING: a stopped channel is never
started by sync (silence stays silent); the echo's SYNCED mask
names exactly the channels that were restarted (the device's own
truth, not the host's hope). Sync with nothing running is an honest
no-op (mask 0), not an error.

LAW 3 — THE WIRE STAYS FORWARD-COMPATIBLE: SYNC is a new tag in a
new frame kind; old frames (config/stop/chunk) are byte-untouched;
the echo GAINS one tag (the mask) that an old host skips by the TLV
law; an old FIRMWARE refuses the channel-less sync frame (ST_PARAM
— "every frame names its channel"), so a new host fails honestly
on old firmware instead of pretending. A build without the engine
(NULL hook) answers ST_PARAM (the established honest refusal).

LAW 4 — SHARED REGISTERS ARE WRITTEN ONCE: MCR (both channels'
MODE) is written only when it is not already the value the engine
runs (0): `if (DAC1->MCR != 0) DAC1->MCR = 0;` — the other
channel's live MODE bits are never rewritten mid-flight (the one
non-channel-local write on the apply path, closed).

LAW 5 — THE DIAG STOPS LYING: the once-per-second DAC line printed
"NOT STARTED" whenever TestTones were off — even with the AWG
running. It now reports the AWG state (on-mask, points, NDTR,
counters) when the AWG is up; NOT STARTED means nothing runs.
"""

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


# ======================================================================
# The model: two timer-paced channels (phase in seconds from each
# channel's OWN start instant), the sync restart, the mask.
# ======================================================================
class DacPair:
    def __init__(self):
        self.running = [False, False]
        self.points = [0, 0]
        self.period = [0.0, 0.0]     # seconds per table cycle
        self.started_at = [0.0, 0.0]

    def apply(self, ch, points, sample_hz, now):
        # a fresh apply starts ITS timer NOW — the phase origin is the
        # wall-clock instant of this command (the bench complaint)
        self.running[ch] = True
        self.points[ch] = points
        self.period[ch] = points / float(sample_hz)
        self.started_at[ch] = now

    def stop(self, ch):
        self.running[ch] = False

    def phase_deg(self, ch, now):
        if not self.running[ch]:
            return None
        return ((now - self.started_at[ch]) % self.period[ch]) / self.period[ch] * 360.0

    def sync(self, now):
        mask = 0
        for ch in (0, 1):
            if self.running[ch] and self.points[ch] > 0:
                self.started_at[ch] = now      # DMA + counter restart at one instant
                mask |= 1 << ch
        return mask


d = DacPair()
d.apply(0, points=1000, sample_hz=1_000_000, now=0.000)     # A applied at t=0
d.apply(1, points=1000, sample_hz=1_000_000, now=0.00037)   # B 370 us later (his clicks)
p0, p1 = d.phase_deg(0, 0.01), d.phase_deg(1, 0.01)
offset = (p0 - p1) % 360.0
law(1, "THE COMPLAINT, MEASURED: equal plans applied 370 us apart "
       "sit at an arbitrary phase (370 us mod the 1 ms period = "
       "133 deg) — before R118 there was no command that could "
       "define the phase at all",
    abs(offset - 133.2) < 0.5,
    "offset=%r" % offset)

mask = d.sync(now=0.02)
p0, p1 = d.phase_deg(0, 0.0204), d.phase_deg(1, 0.0204)
law(2, "PHASE IS A COMMAND (LAW 1): SYNC restarts both from "
       "sample 0 at one instant — equal plans read phase-locked "
       "from then on; the echo's mask names both channels (3)",
    mask == 3 and abs(p0 - p1) < 1e-9,
    "mask=%d p0=%r p1=%r" % (mask, p0, p1))

d2 = DacPair()
d2.apply(0, points=1000, sample_hz=1_000_000, now=0.0)      # 1 kHz
d2.apply(1, points=500, sample_hz=1_000_000, now=0.0)       # 2 kHz
d2.sync(now=1.0)
# at t = sync + one CH0 period, CH0 is back at 0 deg; CH1 ran two cycles -> 0 too
p0, p1 = d2.phase_deg(0, 1.001), d2.phase_deg(1, 1.001)
p1_early = d2.phase_deg(1, 1.00025)                          # a quarter of CH0's period in
law(3, "UNEQUAL FREQUENCIES SHARE ONLY t=0 (the honest caption): "
       "after sync both start together; one CH0 period later CH0 is "
       "at 0 deg and CH1 (2x rate) has done two turns — also 0; in "
       "between they pass through every offset (arithmetic, not drift-bug)",
    min(p0, 360.0 - p0) < 1e-6 and min(p1, 360.0 - p1) < 1e-6 and abs(p1_early - 180.0) < 1e-6,
    "p0=%r p1=%r p1@T/4=%r" % (p0, p1, p1_early))

d3 = DacPair()
d3.apply(0, points=100, sample_hz=100_000, now=0.0)
mask = d3.sync(now=0.5)
law(4, "SYNC TOUCHES ONLY THE RUNNING (LAW 2): one channel "
       "playing -> mask 1; the stopped channel is NEVER started "
       "by sync (silence stays silent)",
    mask == 1 and d3.running[1] is False,
    "mask=%d running=%r" % (mask, d3.running))

mask = DacPair().sync(now=0.0)
law(5, "SYNCING SILENCE IS AN HONEST NO-OP: mask 0, ST_OK — the "
       "UI can say 'nothing was playing' from the device's own echo; "
       "it is never sold as an error or faked as success",
    mask == 0,
    "mask=%d" % mask)

# the protocol gates (the C core's decisions, modeled)
def dac_command(tags, hook):
    """tags: dict; hook: None (no engine) | callable -> mask | -1."""
    if "sync" in tags and ("points" in tags or ("enable" in tags and not tags["enable"])):
        return "ST_PARAM"          # sync never rides a config/stop frame
    if "sync" in tags:
        if hook is None:
            return "ST_PARAM"      # no engine on this build — honest
        m = hook()
        if m < 0:
            return "ST_PARAM"
        return ("ST_OK", m)
    if "channel" not in tags:
        return "ST_PARAM"          # the OLD law: every frame names its channel
    return "ST_OK"

law(6, "THE WIRE STAYS FORWARD-COMPATIBLE (LAW 3): a sync tag on a "
       "config or stop frame refuses (one frame, one intent); a "
       "channel-less frame WITHOUT sync still refuses by the old law "
       "— so NEW host + OLD firmware fails honestly (ST_PARAM, named "
       "by RequireOk), never a fake sync",
    dac_command({"sync": 1, "points": 100}, lambda: 3) == "ST_PARAM"
    and dac_command({"sync": 1, "enable": 0, "channel": 0}, lambda: 3) == "ST_PARAM"
    and dac_command({}, lambda: 3) == "ST_PARAM"
    and dac_command({"channel": 1, "points": 100}, lambda: 3) == "ST_OK",
    "the gate table moved")

law(7, "NO ENGINE, NO PRETENSE: a build without the sync hook (NULL "
       "port) refuses ST_PARAM like every unimplemented DAC verb; a "
       "port refusal (-1) surfaces the same way — the core never "
       "invents a mask",
    dac_command({"sync": 1}, None) == "ST_PARAM"
    and dac_command({"sync": 1}, lambda: -1) == "ST_PARAM"
    and dac_command({"sync": 1}, lambda: 3) == ("ST_OK", 3),
    "the refusal table moved")

# the MCR write-once (LAW 4)
class Mcr:
    def __init__(self):
        self.value = 0x00010001      # some non-zero power-on/mode residue
        self.writes = 0

    def apply_old(self):
        self.value = 0               # the old law: unconditional, both channels' bits
        self.writes += 1

    def apply_new(self):
        if self.value != 0:
            self.value = 0
            self.writes += 1

m = Mcr()
for _ in range(5):
    m.apply_old()
old_writes = m.writes
m = Mcr()
for _ in range(5):
    m.apply_new()
law(8, "SHARED REGISTERS ARE WRITTEN ONCE (LAW 4): five applies "
       "wrote the shared MCR five times (rewriting the OTHER "
       "channel's live MODE bits mid-flight — the one non-local "
       "write on the path); the write-once form lands one write "
       "and leaves the running twin's register image untouched",
    old_writes == 5 and m.writes == 1 and m.value == 0,
    "old=%d new=%d" % (old_writes, m.writes))

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
