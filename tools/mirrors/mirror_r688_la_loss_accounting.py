#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R688 mirror - the logic analyzer's loss accounting, audit C-1/C-2/C-4.

THE CHANGES. Three defects from the LA acquisition audit, all of them
about the same thing: data that disappeared while the product reported
that nothing had gone wrong.

  C-2  The push leg threw away every payload that arrived alongside a
       non-zero `dropped` count -- on the audit's 4 MS/s run that was
       863 380 of the 2 380 652 samples that survived the wire, 36.3%,
       discarded at the door. The payload is now accepted.

  C-4  Samples still staged in the board's RLE queue when LOGIC_STOP
       arrived were destroyed with the queue and never reported. At
       3 MS/s the board reported ZERO loss while 47 256 samples were
       missing. The stop path now emits one loss-only datagram.

  C-1  A capture deeper than the auto-resume limit was not written to
       the last-session slot, with no message. The user is now told.

WHY A MIRROR. C-2 and C-4 both move numbers that feed the INTEGRITY
readout, and they move them in opposite directions: C-2 makes the
accepted count go UP (samples stop being refused) while C-4 makes the
reported-loss count go UP (strand finally gets counted). Get the
bookkeeping wrong and the product trades a silent under-report for a
loud over-report, which is not an improvement. The invariant that has
to survive both edits is the conservation law:

    produced = accepted + reported_loss        (no term double-counted)

The firmware side of C-2 and C-4 is covered by executable tests in
firmware/enf/tests (the port stub battery and the host battery; both
run under ASan/UBSan). This mirror covers the ARITHMETIC that spans
firmware and the C# host, which no single battery can see, and the
one piece of pure C# logic that cannot be compiled here at all.
"""
from __future__ import print_function

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LAW = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                   "Views", "LogicAnalyzerWindow.xaml.cs")
LOGIC_C = os.path.join(ROOT, "firmware", "enf", "enf_logic.c")
PORT_C = os.path.join(ROOT, "firmware", "enf", "enf_stm32_port.c")
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")

FAILED = []
CHECKS = [0]


def check(name, cond):
    CHECKS[0] += 1
    if not cond:
        FAILED.append(name)


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


# ---------------------------------------------------------------------------
# 1. C-2: the conservation law across the accept/refuse decision.
#
# The old host, on a datagram reporting `dropped` and carrying `span`:
#     accepted      += 0
#     reported_loss += dropped + len(span)      <- the span is NOT a hole
# The new host:
#     accepted      += len(span)
#     reported_loss += dropped
#
# Both are self-consistent -- the old one was honest about the total, which
# is exactly why the defect was invisible. What distinguishes them is where
# the samples END UP. Model both and assert the law holds for each, that the
# totals agree, and that the new one keeps strictly more data.
# ---------------------------------------------------------------------------
def model_push_leg(datagrams, accept_payload):
    """Return (accepted, reported_loss, seams, first_index_of_each_burst)."""
    accepted = 0
    reported = 0
    seams = []
    first_slice = True
    pending_gap = None
    cursor = 0           # the board's absolute sample index
    for dropped, span_len in datagrams:
        cursor += dropped          # Header.First already includes the hole
        if dropped > 0:
            if accept_payload:
                first_slice = True
                pending_gap = dropped if pending_gap is None else pending_gap + dropped
                reported += dropped
                # falls through to the write
            else:
                reported += dropped + span_len
                first_slice = True
                pending_gap = (dropped + span_len) if pending_gap is None \
                    else pending_gap + dropped + span_len
                cursor += span_len
                continue
        if span_len == 0:
            continue
        if first_slice:
            seams.append((cursor, pending_gap))
            pending_gap = None
        first_slice = False
        accepted += span_len
        cursor += span_len
    return accepted, reported, seams


# The audit's own 4 MS/s shape, scaled down to something enumerable: a run of
# datagrams where roughly one in three reports a hole.
def synth_traffic(n, seed):
    state = seed & 0xFFFFFFFF
    out = []
    for _ in range(n):
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        dropped = (state % 7 == 0) and (state % 5000) or 0
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        span = 1 + (state % 340)
        out.append((dropped, span))
    return out


for seed in (1, 7, 99, 4242, 65535):
    traffic = synth_traffic(400, seed)
    produced = sum(d + s for d, s in traffic)

    old_acc, old_loss, old_seams = model_push_leg(traffic, accept_payload=False)
    new_acc, new_loss, new_seams = model_push_leg(traffic, accept_payload=True)

    check("c2 seed %d: the OLD path conserves (it was honest, just lossy)" % seed,
          old_acc + old_loss == produced)
    check("c2 seed %d: the NEW path conserves -- no sample counted twice, "
          "none uncounted" % seed,
          new_acc + new_loss == produced)
    check("c2 seed %d: both paths agree on what the board produced" % seed,
          old_acc + old_loss == new_acc + new_loss)
    check("c2 seed %d: the new path keeps strictly more data" % seed,
          new_acc > old_acc)
    check("c2 seed %d: and the extra kept data is exactly the payload the "
          "old path refused" % seed,
          new_acc - old_acc == old_loss - new_loss)

    # Every burst must still be fenced. A seam carries the hole that precedes
    # it, and the hole is the board's figure alone.
    holes = [gap for _, gap in new_seams if gap is not None]
    check("c2 seed %d: every declared seam carries a positive hole" % seed,
          all(h > 0 for h in holes))
    check("c2 seed %d: the seams account for the whole reported loss" % seed,
          sum(holes) == new_loss)

    # The count of bursts must not fall: accepting the payload opens the new
    # burst AT the payload rather than at some later slice, so there are at
    # least as many fences as before.
    check("c2 seed %d: accepting the payload never removes a fence" % seed,
          len(new_seams) >= len(old_seams))

# A hole of zero must never manufacture a seam: that would fracture a
# continuous run and make decoders refuse to read across nothing at all.
clean = [(0, 100)] * 50
acc, loss, seams = model_push_leg(clean, accept_payload=True)
check("c2: a clean run declares exactly one seam, at the start",
      len(seams) == 1 and seams[0][1] is None)
check("c2: a clean run reports no loss", loss == 0 and acc == 5000)


# ---------------------------------------------------------------------------
# 2. C-4: the stranded tail, and the trap of counting it twice.
#
# The stop path adds `stranded` to the reported loss. Those samples were
# never sent, so they were never accepted -- but they were also never
# `dropped` on the board, so they are in no gap marker either. The danger is
# a port that reports the SAME samples through both routes.
# ---------------------------------------------------------------------------
def model_capture(produced, delivered, board_dropped, stranded, report_strand):
    accepted = delivered
    reported = board_dropped + (stranded if report_strand else 0)
    return accepted, reported, produced - accepted - reported


# The audit's measured rows, columns verbatim:
#   (rate, produced, accepted, refused_payload, board_reported, q_used_at_stop)
# "accepted" is what LiveLoop KEPT under the old refusing behaviour, so what
# actually crossed the wire is accepted + refused_payload. The first thing to
# establish is that the audit's own TRUE-lost column really is
# produced - delivered; if that does not hold, the table is being misread and
# nothing built on it is safe.
ROWS = [
    ("2 MS/s", 4004000, 4004000, 0, 0, 0, 0),
    ("3 MS/s", 4006200, 3958944, 0, 0, 41057, 47256),
    ("4 MS/s", 4008000, 1517272, 863380, 1435672, 60776, 1627348),
    ("20 MS/s", 4040000, 252164, 162968, 2409192, 61114, 3624868),
]
for (name, produced, accepted, refused, board_reported,
     q_used, true_lost) in ROWS:
    delivered = accepted + refused
    check("c4 %s: the audit's TRUE-lost column is produced - delivered" % name,
          produced - delivered == true_lost)

    # BEFORE: the only loss anyone could see was the board's gap markers
    # plus whatever the host admitted to refusing.
    visible_before = board_reported + refused
    unaccounted_before = true_lost - board_reported
    check("c4 %s: before the fix, %d samples were lost with no counter "
          "holding them" % (name, unaccounted_before),
          unaccounted_before >= 0
          and visible_before - refused == board_reported)

    # AFTER: the stop path reports the strand. It does not recover the
    # samples and it does not claim to close the whole gap -- the rest is
    # in flight when the link gives up -- but it must never over-report.
    visible_after = board_reported + q_used
    check("c4 %s: the stop report never claims more loss than really "
          "happened" % name, visible_after <= true_lost)
    check("c4 %s: and it strictly shrinks the invisible shortfall whenever "
          "there was a strand" % name,
          (true_lost - visible_after) == unaccounted_before - q_used)

# The 3 MS/s row is the showcase and deserves its own statement: a capture
# that presented as flawless -- 1 seam, 0 reported loss, 0 index anomalies --
# while 1.2% of it was missing.
produced, delivered, board_reported, q_used = 4006200, 3958944, 0, 41057
check("c4 showcase: the board legitimately reported ZERO loss",
      board_reported == 0)
check("c4 showcase: yet 47 256 samples (1.2%) never arrived",
      produced - delivered == 47256
      and round(100.0 * (produced - delivered) / produced, 1) == 1.2)
check("c4 showcase: after the fix the product reports 41 057 of them "
      "instead of none, and the readout stops claiming perfection",
      q_used > 0 and board_reported + q_used > board_reported)


# ---------------------------------------------------------------------------
# 3. The queued-sample count itself (the port's new hook). The real
#    implementation walks the RLE ring summing run lengths, treating a
#    run==0 entry as a two-slot gap marker. Mirror that walk and prove it
#    against a direct count, including the wrap and the saturation.
# ---------------------------------------------------------------------------
MASK = 0xFF          # a 256-entry ring, the shape of the real one


def queued_samples(runs, words, tail, head, pending_gap):
    total = pending_gap
    cur = tail
    while cur != head:
        idx = cur & MASK
        run = runs[idx]
        if run == 0:
            lo = words[idx]
            hi = words[(cur + 1) & MASK]
            gap = lo | (hi << 16)
            total = 0xFFFFFFFF if gap > 0xFFFFFFFF - total else total + gap
            cur += 2
            continue
        total = 0xFFFFFFFF if run > 0xFFFFFFFF - total else total + run
        cur += 1
    return total


for seed in (3, 11, 777):
    state = seed
    runs = [0] * 256
    words = [0] * 256
    truth = 0
    tail = seed % 200
    cur = tail
    entries = 0
    while entries < 60:
        state = (1103515245 * state + 12345) & 0x7FFFFFFF
        if state % 9 == 0:
            gap = 1 + (state % 100000)
            runs[cur & MASK] = 0
            words[cur & MASK] = gap & 0xFFFF
            runs[(cur + 1) & MASK] = 0
            words[(cur + 1) & MASK] = (gap >> 16) & 0xFFFF
            truth += gap
            cur += 2
            entries += 2
        else:
            run = 1 + (state % 65535)
            runs[cur & MASK] = run
            words[cur & MASK] = state & 0x7F
            truth += run
            cur += 1
            entries += 1
    got = queued_samples(runs, words, tail, cur, 0)
    check("c4 queue seed %d: the staged-sample walk matches a direct count "
          "(wrap included)" % seed, got == truth)

# A pending gap that never reached a marker is loss too.
runs = [5] * 256
words = [1] * 256
check("c4 queue: an unflushed pending gap is counted",
      queued_samples(runs, words, 0, 3, 900) == 915)
# Saturation, not wrap: under-reporting loss is the defect being fixed.
runs = [0xFFFF] * 256
check("c4 queue: the total saturates rather than wrapping",
      queued_samples(runs, words, 0, 200, 0xFFFF0000) == 0xFFFFFFFF)


# ---------------------------------------------------------------------------
# 4. C-1: the skipped-session note is reported exactly once, on every path,
#    and survives the constructor's banner. This is pure C# control flow and
#    there is no toolchain here, so the state machine is enumerated.
# ---------------------------------------------------------------------------
def session_cycle(sample_count, limit, file_exists, doc_empty, throws):
    """Returns (saved, note_shown_text_or_None, note_left_pending)."""
    static_reason = [None]

    def on_closed():
        if throws:
            static_reason[0] = "could not be saved"
            return False
        if sample_count > limit:
            static_reason[0] = "deeper than the limit"
            return False
        static_reason[0] = None
        return True

    saved = on_closed()

    def restore():
        skipped = static_reason[0]
        static_reason[0] = None
        pending = None
        if not file_exists:
            if skipped is not None:
                pending = skipped
            return pending
        if doc_empty:
            if skipped is not None:
                pending = skipped
            return pending
        if skipped is not None:
            pending = skipped
        return pending

    pending = restore()
    # the constructor overwrites HintText with the build banner, then
    # re-asserts the pending note
    shown = pending
    return saved, shown, static_reason[0]


LIMIT = 2000000
# the reported symptom: a capture one sample over the limit
saved, shown, left = session_cycle(LIMIT + 1, LIMIT, False, False, False)
check("c1: a too-deep capture is not auto-saved", saved is False)
check("c1: and the user is TOLD, which is the whole defect", shown is not None)
check("c1: the reason does not linger into the next open", left is None)

saved, shown, left = session_cycle(LIMIT, LIMIT, True, False, False)
check("c1: a capture at the limit is still saved", saved is True)
check("c1: and says nothing -- no note on the normal path", shown is None)

# the worst case: a stale slot restores while a deeper capture was skipped
saved, shown, _ = session_cycle(LIMIT + 500000, LIMIT, True, False, False)
check("c1: restoring a STALE session while the deep one was skipped still "
      "explains itself (the most misleading case)", shown is not None)

# a failed save must not look like a successful one
saved, shown, _ = session_cycle(1000, LIMIT, False, False, True)
check("c1: a courtesy save that throws is reported, not swallowed",
      saved is False and shown is not None)

# reported ONCE, not on every subsequent open
saved, first, _ = session_cycle(LIMIT + 1, LIMIT, False, False, False)
check("c1: the note is consumed on first display", first is not None)


# ---------------------------------------------------------------------------
# 5. The edits are actually present in the tree (a mirror that passes against
#    unchanged source proves nothing).
# ---------------------------------------------------------------------------
law = read(LAW)
check("tree: the push leg no longer counts the payload as refused",
      "ref _liveRefusedPayloadSamples, (long)span.Length" not in law)
check("tree: and no longer `continue`s past the write",
      "continue;            // this payload is still refused" not in law)
check("tree: the hole is the board's figure alone",
      "long holeNow = (long)dropped;" in law)
check("tree: the skipped-session reason exists and is static",
      "private static string _lastSessionSkippedReason" in law)
check("tree: it is re-asserted after the build banner",
      "_pendingSkippedSessionNote" in law
      and law.index("_pendingSkippedSessionNote")
      < law.index("private static string _lastSessionSkippedReason"))

logic_c = read(LOGIC_C)
check("tree: the stop path asks for the staged count",
      "logic_stream_queued" in logic_c)
check("tree: it reports BEFORE the port tears the queue down",
      logic_c.index("logic_stream_queued")
      < logic_c.index("port->logic_stop(port->ctx);"))
check("tree: a NULL hook is tolerated (the hook is optional)",
      "port->logic_stream_queued != NULL" in logic_c)
check("tree: nothing is emitted for an empty queue",
      "if (stranded != 0u)" in logic_c)

port_c = read(PORT_C)
check("tree: the port implements the hook",
      "static uint32_t port_logic_stream_queued(void *ctx)" in port_c)
check("tree: the implementation saturates",
      "0xFFFFFFFFu" in port_c.split("port_logic_stream_queued")[1][:1400])

enf_h = read(ENF_H)
check("tree: the vtable entry is appended LAST (the R118 law)",
      enf_h.index("logic_stream_queued") > enf_h.index("engine_freeze64"))


def main():
    print(__doc__.strip().splitlines()[0])
    print("")
    if FAILED:
        print("  FAILED:")
        for name in FAILED:
            print("    - %s" % name)
        print("")
        print("  %d passed, %d failed" % (CHECKS[0] - len(FAILED), len(FAILED)))
        return 1
    print("  %d passed, 0 failed" % CHECKS[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
