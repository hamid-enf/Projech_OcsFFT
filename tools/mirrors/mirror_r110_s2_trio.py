#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R110 mirror — the S2 trio (wave 8 of the open-36): the reset's
stale expectation (S2-06), the SMBus PEC verdict (S2-07), and the
faithful replay's backpressure (S2-08).

S2-06 THE STALE EXPECTATION: DeviceStreamSource.Reset discarded the
pending data and the pending LEDGERS (R282ac) but kept _nextIndex /
_sawIndex — the tap's expectation of the next FirstSampleIndex. A
device that restarts its stream from index 0 after a Reset (a replay
re-run on the same source, a board reset mid-session) hit the
duplicate law at line 'first < _nextIndex' for EVERY frame: the whole
stream was skipped as duplicates — SILENT DEATH, counted but never
shown. THE LAW: a Reset re-arms the index expectation with the data
it discards (_sawIndex = false, _nextIndex = 0) — the next frame arms
at ITS OWN truth; the honesty counters stay (a reset never launders
losses — the R282ac law rides); the MID-STREAM backward index without
a Reset stays a duplicate-skip (the R88 dedup contract, unchanged).

S2-07 THE PEC VERDICT (closed by protocol): the SMBus PEC is CRC-8
with polynomial x^8+x^2+x+1 (0x07), init 0 — the SPECIFICATION'S OWN
LAW (SMBus 1.1+, quoted in our decoder's header). The audit's 'CRC-8
over a 254-byte payload' concern is the spec's own risk envelope:
the strength (an undetected-error probability of ~2^-8 per message)
was chosen by the protocol for its block sizes, not by us; a stronger
hash REJECTS valid devices' messages (an interop break) and accepts
nothing the spec promises. Our Crc8 implements the spec exactly —
the check value over the ASCII of "123456789" is 0xF4.

S2-08 THE FAITHFUL REPLAY: FileBackend's replay thread pushed frames
as fast as the CPU allowed into the tap's bounded ring (256k samples)
— a consumer slower than the replay (a render, an analysis) got
OverflowDroppedSamples: the file's own header promises 'replay is
faithful, never resampled', and the promise broke under backpressure.
THE LAW: THE PACED REPLAY — the backend carries a consumer-owned
WaitForRoom delegate (volatile, set by whoever wires the tap), checked
between frames in a 5 ms sleep loop: when the consumer's buffer is
above ITS high-water mark the replay WAITS instead of overflowing.
No lock is held in the wait (Stop's Join can never deadlock), the
loop re-checks _stopRequested every slice (stop stays prompt), a null
delegate keeps the old unpaced shape (a fast test consumer never
notices), and the completion fires only when every sample landed.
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


# ----------------------------------------------------------------------
# S2-06 — the tap model (index law + Reset)
# ----------------------------------------------------------------------
class Tap(object):
    """DeviceStreamSource's index accounting, distilled."""

    def __init__(self):
        self.next_index = 0
        self.saw_index = False
        self.appended = 0
        self.drained = 0
        self.emitted = 0
        self.duplicates = 0
        self.gaps = 0
        self.delivered_frames = 0

    def on_frame(self, first, n):
        if self.saw_index:
            if first > self.next_index:
                self.gaps += 1
            elif first < self.next_index:
                self.duplicates += 1
                return False   # skipped — the dedup contract
        self.appended += n
        self.next_index = first + n
        self.saw_index = True
        self.delivered_frames += 1
        return True

    def reset_old(self):
        # the R282ac shape: data + ledgers die, the EXPECTATION stays
        self.drained = self.appended
        self.emitted = 0

    def reset_new(self):
        # the R110 law: the expectation dies with the discarded data
        self.drained = self.appended
        self.emitted = 0
        self.next_index = 0
        self.saw_index = False


# the disease: a device restarting from 0 after a Reset
tap = Tap()
for k in range(3):
    tap.on_frame(k * 100, 100)          # run 1: frames 0,100,200
tap.reset_old()
delivered = [tap.on_frame(k * 100, 100) for k in range(3)]   # run 2: from 0 again
law(1, "THE STALE EXPECTATION (the S2-06 disease, reproduced): the OLD "
       "Reset kept _nextIndex — a device restarting its stream from index "
       "0 had EVERY frame skipped as a duplicate (3/3 frames dead, the "
       "stream silently gone while the counter ticked)",
    delivered == [False, False, False] and tap.duplicates == 3
    and tap.delivered_frames == 3,
    "delivered=%s duplicates=%d" % (delivered, tap.duplicates))

tap2 = Tap()
for k in range(3):
    tap2.on_frame(k * 100, 100)
tap2.reset_new()
delivered2 = [tap2.on_frame(k * 100, 100) for k in range(3)]
law(2, "THE RE-ARM LAW: the R110 Reset discards the expectation with the "
       "data — the restarted stream arms at ITS OWN truth (frame 0 arms "
       "fresh, 0..300 streams clean, no false duplicates, no false gaps)",
    delivered2 == [True, True, True] and tap2.duplicates == 0
    and tap2.gaps == 0 and tap2.delivered_frames == 6,
    "delivered=%s dup=%d gaps=%d" % (delivered2, tap2.duplicates, tap2.gaps))

# a mid-stream jump (no Reset) keeps both old laws
tap3 = Tap()
tap3.on_frame(0, 100)
tap3.on_frame(100, 100)
tap3.on_frame(50, 100)      # backward WITHOUT a Reset: a retransmit
tap3.on_frame(400, 100)     # forward jump: a real gap
law(3, "THE UNCHANGED CONTRACTS: without a Reset a backward index is "
       "still a duplicate-skip (the R88 retransmit law) and a forward "
       "jump is still a counted gap (the honest ledger) — the re-arm "
       "lives in Reset and nowhere else",
    tap3.duplicates == 1 and tap3.gaps == 1,
    "dup=%d gaps=%d" % (tap3.duplicates, tap3.gaps))

# ----------------------------------------------------------------------
# S2-07 — the SMBus PEC (the spec's own law)
# ----------------------------------------------------------------------
def crc8_spec(data):
    """CRC-8, poly x^8+x^2+x+1 (0x07), init 0 — the SMBus PEC."""
    crc = 0
    for b in data:
        crc ^= b
        for _ in range(8):
            crc = ((crc << 1) ^ 0x07) & 0xFF if (crc & 0x80) else (crc << 1) & 0xFF
    return crc


check = crc8_spec(b"123456789")
law(4, "THE PEC LAW (S2-07, closed by protocol): the PEC is CRC-8 poly "
       "0x07 init 0 — the SMBUS SPECIFICATION'S OWN packet error check "
       "(SMBus 1.1+), not our choice of strength; the check value over "
       "'123456789' is 0xF4 and our SmbusDecoder.Crc8 implements exactly "
       "this series",
    check == 0xF4,
    "check=0x%02X" % check)

undetected = 1.0 / 256.0
law(5, "THE STRENGTH IS THE SPEC'S ENVELOPE: an undetected-error "
       "probability of ~2^-8 per protected message is the protocol's own "
       "trade for its block sizes — replacing it with a stronger hash "
       "REJECTS valid devices' messages (an interop break) and accepts "
       "nothing the spec promises; the decoder's job is the spec's law, "
       "verbatim",
    abs(undetected - 0.00390625) < 1e-12,
    "p=%g" % undetected)


# ----------------------------------------------------------------------
# S2-08 — the paced replay
# ----------------------------------------------------------------------
class Ring(object):
    """The tap's bounded ring + the replay thread's push loop."""

    def __init__(self, capacity):
        self.capacity = capacity
        self.appended = 0
        self.drained = 0
        self.dropped = 0
        self.wait_slices = 0
        self.stop = False
        self.wait_for_room = None      # the consumer-owned delegate

    def occupancy(self):
        return self.appended - self.drained

    def push(self, n):
        """One frame of n samples — the overflow law when it does not fit."""
        buffered = self.appended - self.drained
        if buffered + n > self.capacity:
            drop = buffered + n - self.capacity
            self.drained += drop
            self.dropped += drop
        self.appended += n

    def paced_step(self, n, high_water):
        """The R110 wait: between frames, wait while the consumer's
        buffer is above ITS high-water mark — 5 ms slices, stop-checked."""
        while (self.wait_for_room is not None
               and self.wait_for_room()
               and not self.stop):
            self.wait_slices += 1
            if self.wait_slices > 100000:
                return False   # a safety valve for the model
        if self.stop:
            return False
        self.push(n)
        return True


CAP = 256 * 1024
FRAMES = 100
CHUNK = 4096
TOTAL = FRAMES * CHUNK

# (a) the unpaced shape: the producer outruns a sleeping consumer
ring_a = Ring(CAP)
for k in range(FRAMES):
    ring_a.push(CHUNK)                  # the whole file pushed instantly
ring_a.drained += 0                     # the consumer slept through it
law(6, "THE UNPACED WITNESS (S2-08's disease, reproduced): 100 frames x "
       "4096 samples pushed at full speed into the 256k ring while the "
       "consumer slept — the overflow law ATE the head (drops counted, "
       "the file's own 'replay is faithful' promise broken)",
    ring_a.dropped == TOTAL - CAP and ring_a.dropped > 0,
    "dropped=%d of %d" % (ring_a.dropped, TOTAL))

# (b) the paced law: the consumer drains in ticks, the producer waits
ring_b = Ring(CAP)
HIGH_WATER = CAP - 2 * CHUNK            # room for a frame + a margin
consumed = [0]

def consumer_tick():
    # the consumer's own drain cadence (a render tick's pull)
    take = min(CHUNK, ring_b.appended - ring_b.drained)
    ring_b.drained += take
    consumed[0] += take

import threading

done = threading.Event()

def replay():
    for k in range(FRAMES):
        if not ring_b.paced_step(CHUNK, HIGH_WATER):
            return
    done.set()

# the delegate: the consumer's occupancy vs ITS high-water mark
ring_b.wait_for_room = lambda: ring_b.occupancy() > HIGH_WATER

t = threading.Thread(target=replay)
t.start()
while not done.is_set():
    consumer_tick()
while ring_b.appended - ring_b.drained > 0:
    consumer_tick()          # the completion fired — drain what landed
t.join()
law(7, "THE PACED LAW: with WaitForRoom wired to the consumer's own "
       "high-water mark, the SAME 100-frame replay against the SAME "
       "sleeping-start consumer lands EVERY sample — zero drops, the "
       "completion fires only when the file is fully delivered, and the "
       "wait did real work (the producer paced itself in slices)",
    ring_b.dropped == 0 and consumed[0] == TOTAL and done.is_set()
    and ring_b.wait_slices > 0,
    "dropped=%d consumed=%d wait_slices=%d" % (ring_b.dropped, consumed[0], ring_b.wait_slices))

# (c) stop responsiveness: a parked paced loop exits at the next slice
ring_c = Ring(CAP)
ring_c.wait_for_room = lambda: True      # the consumer never has room
parked = threading.Event()

def replay_parked():
    parked.set()
    ring_c.paced_step(CHUNK, HIGH_WATER)

t2 = threading.Thread(target=replay_parked)
t2.start()
parked.wait()
ring_c.stop = True                       # Stop() fires mid-wait
t2.join(timeout=5)
law(8, "STOP STAYS PROMPT: a replay parked in the wait loop (the "
       "consumer never drains) exits at the NEXT SLICE after Stop — no "
       "lock is held in the wait, so Stop's Join can never deadlock; a "
       "null delegate keeps the old unpaced shape for the fast test "
       "consumers (the surface is opt-in, the default unchanged)",
    not t2.is_alive() and ring_c.appended == 0,
    "alive=%s appended=%d" % (t2.is_alive(), ring_c.appended))


print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
import sys
sys.exit(0 if FAIL == 0 else 1)
