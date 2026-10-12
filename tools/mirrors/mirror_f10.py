#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_f10 — THE STFT-FEED ALLOCATION ROUND (F-10, the cloud+GPT
audit's P2 item). The audit's anchor: «StftStreamer.Feed در هر فراخوانی
و هر فریم allocation دارد … اول شمارش frames/feed, bytes allocated,
Gen0/1/2 و duration را ثبت کنید. سپس API کم‌allocation پیشنهاد دهید:
frame sink/callback, pooled rows… مالکیت بافرها باید شفاف باشد؛ آرایهٔ
pooled نباید پیش از مصرف UI دوباره استفاده شود.»

THE FACTS, voted on the code before a line moved: every Feed() call
allocates one List and every frame one double[bins] (StftStreamer's
row build). The _buf/_re/_im/_lastPhase work buffers are ALREADY
reused. THE OWNERSHIP FACT the audit itself warned about: the live
path's rows CROSS THREADS (Feed on the drain worker -> LiveRowBatch ->
the UI's async consumption) — a row handed to the UI cannot be pooled
by the streamer without risking reuse-before-consumption; the rows ARE
the payload, their allocation is the data's own crossing cost (and the
R282ar bench verdict already acquitted GC: gen2 median 0.0/s — the
wall was the drain on the UI thread, not the allocator).

THE LAW (the audit's own two steps, drawn honestly):
  * STEP 1 — MEASURE: the allocation census ON THE STREAMER
    (RowsAllocated: the crossing rows, list law only) and the live
    run's STOP names it — frames, rows, MB (the hint + a named log
    line). The bytes law: rows * bins * 8.
  * STEP 2 — THE LOW-ALLOCATION API, scoped where it is SAFE:
    FeedFrames(samples, offset, count, rowBuffer, frameSink) — the
    FRAME-SINK law, ZERO streamer allocations in the steady state (the
    caller's buffer, reused every frame; the callback fires once per
    frame with the GLOBAL frame index). The ownership contract is
    explicit: the row is valid only INSIDE the callback; a consumer
    that keeps a row copies it. The LIVE PATH STAYS ON THE LIST LAW —
    its rows cross threads; pooling them before the UI consumes them
    is the exact hazard the audit named.
  * ONE loop, both laws (bit-identical by construction — there is no
    second copy of the frame numerics).

The proofs: the scheduler twin (chunk-independent frame grid), the
census arithmetic (the audit's own numbers question answered), the
ownership identity law (sink rows share identity, list rows are
distinct), the parity law (both laws produce identical values — the
twin computes the rows and runs both storage laws), and the frame-index
law (the sink's index is the batch grid's k)."""

import math
import sys

import numpy as np

DB_FLOOR = -240.0
FAILURES = []
COUNT = [0]


def check(name, cond, detail=""):
    COUNT[0] += 1
    tag = "PASS" if cond else "FAIL"
    print("[%s] %s%s" % (tag, name, (" — " + detail) if detail else ""))
    if not cond:
        FAILURES.append(name)


# ----------------------------------------------------------------------
# the scheduler + frame twin (StftStreamer's law)
# ----------------------------------------------------------------------

HANN = (0.5, -0.5)


class StreamerTwin:
    """The twin of StftStreamer: the staging buffer + the hop scheduler +
    the per-frame numerics, with BOTH row laws (list vs sink) on ONE
    loop — the same structure the C# rides."""

    def __init__(self, n, hop, window=HANN):
        self.n = n
        self.hop = hop
        self.buf = [0.0] * n
        self.buf_count = 0
        self.frames_emitted = 0
        self.samples_consumed = 0
        self.rows_allocated = 0
        self.bins = n // 2 + 1
        self.w = np.array([sum(c * math.cos(2 * math.pi * i * k / n) for i, c in enumerate(window))
                           for k in range(n)])
        self.cg = self.w.sum() / n

    def _produce_row(self, samples):
        """One frame's dB row (the batch numerics)."""
        x = np.array(samples) * self.w
        X = np.fft.fft(x)
        half = self.n // 2
        mag = np.abs(X[:half + 1])
        scale = np.full(half + 1, 2.0 / self.n)
        scale[0] = 1.0 / self.n
        scale[half] = 1.0 / self.n
        amps = mag * scale / self.cg
        db = np.maximum(20.0 * np.log10(np.maximum(amps, 1e-300)), DB_FLOOR)
        return db

    def feed_core(self, samples, rows, row_buffer, frame_sink):
        """The ONE loop. rows is a list (the LIST law) or None; row_buffer
        is the caller's buffer (the SINK law) or None."""
        taken = 0
        count = len(samples)
        self.samples_consumed += count
        while True:
            need = self.n - self.buf_count
            if need > 0 and taken < count:
                take = min(need, count - taken)
                self.buf[self.buf_count:self.buf_count + take] = samples[taken:taken + take]
                self.buf_count += take
                taken += take
            if self.buf_count < self.n:
                break
            if rows is not None:
                row = np.empty(self.bins)          # the crossing row (counted)
                self.rows_allocated += 1
            else:
                row = row_buffer                    # the caller's, reused
            row[:] = self._produce_row(self.buf[:self.n])
            if rows is not None:
                rows.append(row.copy())
            elif frame_sink is not None:
                frame_sink(row, self.frames_emitted)
            self.frames_emitted += 1
            keep = self.buf_count - self.hop
            if keep > 0:
                self.buf[0:keep] = self.buf[self.hop:self.hop + keep]
            self.buf_count = keep

    def feed(self, samples):
        rows = []
        self.feed_core(samples, rows, None, None)
        return rows

    def feed_frames(self, samples, row_buffer, frame_sink):
        before = self.frames_emitted
        self.feed_core(samples, None, row_buffer, frame_sink)
        return self.frames_emitted - before


# ----------------------------------------------------------------------
# the proofs
# ----------------------------------------------------------------------

def main():
    n, hop = 1024, 256
    fs = 10000.0
    total = 20000
    t = np.arange(total)
    signal = np.sin(2 * math.pi * 500 * t / fs) + 0.25 * np.sin(2 * math.pi * 1234.5 * t / fs)

    # F1 — THE SCHEDULER LAW: the frame grid is chunk-INDEPENDENT (the
    # frames, their order and their values), whatever the chunking —
    # and both row laws ride it identically.
    whole = StreamerTwin(n, hop)
    rows_whole = whole.feed(signal)
    chunked = StreamerTwin(n, hop)
    rows_chunked = []
    pos = 0
    for size in (137, 1, 999, 256, 4096, 3, 512, 10000, 4076):   # adversarial chunking
        chunk = signal[pos:pos + size]
        rows_chunked.extend(chunked.feed(chunk))
        pos += size
        if pos >= total:
            break
    if pos < total:
        rows_chunked.extend(chunked.feed(signal[pos:]))
    same = (len(rows_whole) == len(rows_chunked)
            and all(np.array_equal(a, b) for a, b in zip(rows_whole, rows_chunked)))
    expected_frames = 1 + (total - n) // hop
    check("F1 the scheduler law: %d frames over %d samples in %d chunks — "
          "identical rows whatever the chunking (frame k covers [k*hop, k*hop+N); "
          "the expected count %d)"
          % (len(rows_whole), total, 9, expected_frames),
          same and len(rows_whole) == expected_frames,
          "the staging buffer's invariant: fewer than N staged after every call")

    # F2 — THE PARITY LAW: the sink law's rows are bit-identical to the
    # list law's (ONE loop, the twin of the C# structure).
    sink_streamer = StreamerTwin(n, hop)
    sink_rows = []
    row_buffer = np.empty(sink_streamer.bins)

    def sink(row, index):
        sink_rows.append((index, row.copy()))    # the consumer COPIES to keep — the contract
    pos = 0
    while pos < total:
        size = 389                                  # a chunking different from F1's
        chunk = signal[pos:pos + size]
        sink_streamer.feed_frames(chunk, row_buffer, sink)
        pos += size
    parity = (len(sink_rows) == len(rows_whole)
              and all(sink_rows[i][0] == i for i in range(len(sink_rows)))
              and all(np.array_equal(sink_rows[i][1], rows_whole[i]) for i in range(len(rows_whole))))
    check("F2 the parity law: the sink law (chunks of 389, the caller's buffer) "
          "produces the SAME %d frames, bit-identical, with the GLOBAL frame "
          "index delivered at each" % len(sink_rows),
          parity,
          "one loop, two storage laws — never a second copy of the numerics")

    # F3 — THE OWNERSHIP IDENTITY LAW: the sink law hands the SAME
    # buffer every frame (reuse — the copy-to-keep contract is real);
    # the list law's rows are DISTINCT objects (they cross threads).
    identities = []

    def sink_id(row, index):
        identities.append(id(row))
    probe = StreamerTwin(n, hop)
    buf = np.empty(probe.bins)
    probe.feed_frames(signal[:n * 3], buf, sink_id)
    list_probe = StreamerTwin(n, hop)
    list_rows = list_probe.feed(signal[:n * 3])
    check("F3 the ownership law: the sink hands the SAME buffer every frame "
          "(%d frames, %d distinct identities — REUSE, valid only inside the "
          "callback) while the list law's rows are DISTINCT (%d/%d — they "
          "cross threads, they ARE the payload)"
          % (len(identities), len(set(identities)), len(list_rows),
             len(set(id(r) for r in list_rows))),
          len(set(identities)) == 1 and len(identities) == 1 + (3 * n - n) // hop
          and len(set(id(r) for r in list_rows)) == len(list_rows),
          "a pooled row handed to the UI before consumption is the exact "
          "hazard the audit named — the live path stays on the list law")

    # F4 — THE CENSUS ARITHMETIC (the audit's own numbers question):
    # frames/feed, bytes/frame, the steady-state totals — and the sink
    # law's ZERO.
    list_only = StreamerTwin(n, hop)
    list_only.feed(signal)
    sink_only = StreamerTwin(n, hop)
    buf4 = np.empty(sink_only.bins)
    sink_only.feed_frames(signal, buf4, lambda row, idx: None)
    bytes_per_row = sink_only.bins * 8
    mb = list_only.rows_allocated * bytes_per_row / (1024.0 * 1024.0)
    frames_per_sec = fs / hop
    mb_per_sec = frames_per_sec * bytes_per_row / (1024.0 * 1024.0)
    check("F4 the census arithmetic: the list law allocated %d rows = %d B "
          "each = %.2f MB over %d frames; the sink law allocated %d — ZERO. "
          "At the live cadence (fs %g, hop %d = %.1f frames/s) the crossing "
          "cost is %.2f MB/s — real but small against the R282ar verdict "
          "(gen2 median 0.0/s: the allocator was never the wall)"
          % (list_only.rows_allocated, bytes_per_row, mb, list_only.frames_emitted,
             sink_only.rows_allocated, fs, hop, frames_per_sec, mb_per_sec),
          list_only.rows_allocated == len(rows_whole)
          and sink_only.rows_allocated == 0
          and 0.1 < mb_per_sec < 10.0,
          "bytes = rows * bins * 8 — the law the stop hint and the log line ride")

    # F5 — THE FRAME-INDEX LAW: the sink's index is the batch grid's k
    # (frame k covers [k*hop, k*hop+N)) — a tone placed to land its
    # peak in frame k's window reads at the row the index named.
    k_probe = 30                           # frame 30's window [7680, 8704) — inside the 20000-sample run
    tone_at = k_probe * hop + n // 2          # the center of frame 300's window
    tone = np.zeros(total)
    f0 = 40 * fs / n                          # bin 40 exactly
    idx = np.arange(max(tone_at - n, 0), min(tone_at + n, total))
    tone[idx] = np.sin(2 * math.pi * f0 * np.arange(len(idx)) / fs)
    k_streamer = StreamerTwin(n, hop)
    got = []

    def k_sink(row, index):
        if index == k_probe:
            got.append(int(np.argmax(row)))
    buf5 = np.empty(k_streamer.bins)
    k_streamer.feed_frames(tone, buf5, k_sink)
    check("F5 the frame-index law: the sink's index is the batch grid's k — "
          "a tone at the CENTER of frame %d's window reads its peak at bin "
          "%d in exactly the row index %d delivered"
          % (k_probe, 40, k_probe),
          len(got) == 1 and got[0] == 40,
          "frame k covers [k*hop, k*hop+N) — the same grid the batch "
          "analyzer and the P2-9 cell labels ride")

    # F6 — THE HONEST BOUNDARY: the sink's row is OVERWRITTEN by the
    # next frame (the copy-to-keep contract is not decoration) — a
    # consumer that keeps the reference without copying watches it
    # change underfoot.
    keeper = StreamerTwin(n, hop)
    buf6 = np.empty(keeper.bins)
    kept = [None, None]

    def keep_nocopy(row, index):
        if index in (0, 1):
            kept[index] = row                  # NO copy — the hazard itself
    keeper.feed_frames(signal[:n + hop], buf6, keep_nocopy)
    check("F6 the honest boundary: the un-copied reference CHANGES underfoot "
          "(frame 0's kept row now equals frame 1's — the reuse is real, "
          "the contract's copy is mandatory)",
          kept[0] is not None and kept[1] is not None
          and np.array_equal(kept[0], kept[1]) and kept[0] is kept[1],
          "the same buffer handed every frame — the contract's teeth")

    # F7 — THE OWNERSHIP TEST'S OWN DRIVE (the user's runtime round):
    # the C# self-test's exact sequence, twinned. The first draft fed
    # the second call at offset 0 — the WRONG samples — and its 13-cycle
    # fixture was exactly 256-periodic, so no row could differ
    # meaningfully. The fixture now carries a non-integer rider and the
    # feed advances honestly: [0,384) then [384,512).
    aperiodic = np.array([0.7 * math.sin(2 * math.pi * 13.0 * i / 256.0)
                          + 0.2 * math.sin(2 * math.pi * 29.7 * i / 256.0)
                          for i in range(4096)])
    ref7 = StreamerTwin(256, 128)
    ref_rows = ref7.feed(aperiodic)
    hazard7 = StreamerTwin(256, 128)
    hbuf = np.empty(hazard7.bins)
    un_kept = [None]

    def keep_frame0(row, index):
        if index == 0:
            un_kept[0] = row                  # NO copy — the hazard itself
    hazard7.feed_frames(aperiodic[0:384], hbuf, keep_frame0)   # frames 0 and 1
    more7 = hazard7.feed_frames(aperiodic[384:512], hbuf, lambda row, index: None)   # frame 2 — the honest continuation
    check("F7 the ownership drive (the C# test's own sequence, twinned): the un-copied reference IS the working buffer, now holding frame 2's values BIT-FOR-BIT — and DIFFERENT from frame 0's (the aperiodic fixture's whole point; the first draft's offset-0 re-feed built frame 2 from the head, not the continuation)",
          more7 == 1 and un_kept[0] is hbuf
          and np.array_equal(hbuf, ref_rows[2])
          and not np.array_equal(hbuf, ref_rows[0]),
          "frames fed by the second call: %d" % more7)

    print()
    if FAILURES:
        print("FAILED: %d of %d" % (len(FAILURES), COUNT[0]))
        for f in FAILURES:
            print("  - " + f)
        return 1
    print("ALL %d PROOFS PASS" % COUNT[0])
    return 0


if __name__ == "__main__":
    sys.exit(main())
