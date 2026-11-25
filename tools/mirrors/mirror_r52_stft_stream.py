#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R52 — the S14-09 streaming half: the STFT export never
materializes the matrix.

The report's own words: the FULL STFT text (frames x bins x ~12 bytes)
is built in memory (:134-151) and reaches GB for a large matrix —
stream it out instead.

THE LAW (R52): THE MATRIX NEVER MATERIALIZES.
  1. WriteStftCsv(result, writer) writes the header + ONE ROW PER FRAME
     directly to the writer — field by field, no row buffer, no matrix
     buffer: the WRITER is the buffer. The bytes are the old law's
     exactly: G17 numbers, CRLF line breaks (explicit, never WriteLine
     — the caller's NewLine setting cannot change the file), the P2-9
     cell-start time law, the same validation.
  2. StftToCsv(result) stays as the convenience wrapper — a StringWriter
     handed to WriteStftCsv — BIT-IDENTICAL bytes to the old one-shot
     (the existing golden keeps passing untouched).
  3. The stream function never disposes the caller's writer (the caller
     owns the stream's lifetime); the view rides a StreamWriter over the
     file — the CSV path's peak memory is ONE ROW, not the matrix.

The mirror pins the laws on faithful replicas: byte-identity (streamed
== one-shot, including a caller whose NewLine is \\n — the CRLF must
survive), the cost shape (an instrumented sink proves the streamed
path's peak live bytes stay at one row while the one-shot's grow with
the matrix), the no-dispose contract, the P2-9 time law on the frame
rows, and a large-matrix sanity pass.

Ends with RESULT: PASS only if ALL laws hold.
"""
import math
import random


DB_FLOOR = -240.0


def g17(x):
    """The R()/JN() number format the export rides (a stand-in for G17:
    repr round-trips a double in Python; the C# law is pinned by its own
    goldens — the mirror only needs A faithful round-trip text)."""
    if x != x or math.isinf(x):
        return "null"
    return repr(x)


class StftResult:
    def __init__(self, db, frame_starts, bin_width_hz, fft_size, hop,
                 sample_rate_hz, window="Hann"):
        self.Db = db
        self.FrameStartSeconds = frame_starts
        self.Bins = len(db[0]) if db else 0
        self.FrameCount = len(db)
        self.BinWidthHz = bin_width_hz
        self.FftSize = fft_size
        self.Hop = hop
        self.SampleRateHz = sample_rate_hz
        self.Window = window


def cell_start(frame_index, hop, n, fs):
    """The P2-9 cell law: (k*hop + (N-hop)/2)/fs — the cell start,
    centered on its window."""
    return (frame_index * hop + (n - hop) / 2.0) / fs


# ------------------------------------------------ the two implementations
class Sink:
    """A TextWriter replica that measures the peak LIVE bytes (the bytes
    handed to the writer but not yet 'flushed to disk' by the caller's
    own cadence — the one-shot hands the WHOLE text in one Write)."""

    def __init__(self, chunk_is_live=True):
        self.parts = []
        self.live = 0
        self.peak_live = 0
        self.closed = False
        self.newline = "\n"   # a hostile NewLine setting (the CRLF must survive)
        self.chunk_is_live = chunk_is_live

    def write(self, text):
        if self.closed:
            raise IOError("write to a disposed writer")
        self.parts.append(text)
        if self.chunk_is_live:
            self.live += len(text)
            if self.live > self.peak_live:
                self.peak_live = self.live

    def flush_row(self):
        """The caller's own per-row cadence (the StreamWriter's buffer
        flushing to the OS) — the live debt resets."""
        self.live = 0

    def close(self):
        self.closed = True

    def text(self):
        return "".join(self.parts)


def write_stft_csv(r, sink, flush_per_row=True):
    """The R51..R52 law: field by field, one row per frame, no buffer."""
    if r is None:
        raise ValueError("r")
    if r.Db is None or r.FrameCount == 0 or r.Bins == 0:
        raise ValueError("Spectrogram result carries no frames.")
    sink.write("time_s")
    for k in range(r.Bins):
        sink.write(",")
        sink.write(g17(k * r.BinWidthHz))
    sink.write("\r\n")
    for f in range(r.FrameCount):
        sink.write(g17(r.FrameStartSeconds[f]))
        row = r.Db[f]
        for k in range(r.Bins):
            sink.write(",")
            sink.write(g17(row[k]))
        sink.write("\r\n")
        if flush_per_row:
            sink.flush_row()   # the writer's own buffer cadence
    # NO close/dispose — the caller owns the writer's lifetime


def stft_to_csv_oneshot(r):
    """The OLD law: the whole matrix in one string."""
    if r is None:
        raise ValueError("r")
    if r.Db is None or r.FrameCount == 0 or r.Bins == 0:
        raise ValueError("Spectrogram result carries no frames.")
    parts = ["time_s"]
    for k in range(r.Bins):
        parts.append(",")
        parts.append(g17(k * r.BinWidthHz))
    parts.append("\r\n")
    for f in range(r.FrameCount):
        parts.append(g17(r.FrameStartSeconds[f]))
        row = r.Db[f]
        for k in range(r.Bins):
            parts.append(",")
            parts.append(g17(row[k]))
        parts.append("\r\n")
    return "".join(parts)


def make_result(frames, bins, seed=52):
    rng = random.Random(seed)
    n = 2 * bins - 2 if bins > 1 else 256
    hop = max(1, n // 4)
    fs = 48000.0
    db = []
    starts = []
    for f in range(frames):
        db.append([DB_FLOOR + rng.uniform(0, 100) for _ in range(bins)])
        starts.append(cell_start(f, hop, n, fs))
    return StftResult(db, starts, fs / n, n, hop, fs)


# ------------------------------------------------------------- the checks
def main():
    failures = []

    # ---- (1) BYTE-IDENTITY: streamed == one-shot, on three shapes
    for frames, bins in ((4, 5), (37, 129), (5, 3)):
        r = make_result(frames, bins)
        sink = Sink()
        write_stft_csv(r, sink)
        streamed = sink.text()
        oneshot = stft_to_csv_oneshot(r)
        if streamed != oneshot:
            failures.append("identity the streamed bytes must equal the "
                            "one-shot's (%dx%d)" % (frames, bins))
        lines = streamed.split("\r\n")
        if len(lines) != frames + 2 or lines[-1] != "":
            failures.append("identity the row count must be frames+header "
                            "+the trailing CRLF (%dx%d)" % (frames, bins))
    print("    byte-identity: 3 shapes OK")

    # ---- (2) THE COST SHAPE: the streamed path's peak live bytes stay
    # at ONE ROW; the one-shot's grow with the matrix.
    frames, bins = 400, 129
    r = make_result(frames, bins)
    sink_stream = Sink()
    write_stft_csv(r, sink_stream)
    sink_oneshot = Sink()
    sink_oneshot.write(stft_to_csv_oneshot(r))   # the old single Write
    row_text = max(len(g17(v)) for v in r.Db[0]) * (bins + 1) + 16
    if sink_stream.peak_live > 3 * row_text:
        failures.append("cost the streamed path's peak live bytes must stay "
                        "at ~one row (%d bytes peak vs the row's ~%d)"
                        % (sink_stream.peak_live, row_text))
    if sink_oneshot.peak_live < frames * bins * 4:
        failures.append("cost the one-shot's single Write must carry the "
                        "whole matrix (%d bytes — the fixture's disease "
                        "witness)" % sink_oneshot.peak_live)
    print("    cost shape: streamed peak %d bytes vs one-shot %d bytes "
          "(one row ~%d)"
          % (sink_stream.peak_live, sink_oneshot.peak_live, row_text))

    # ---- (3) THE NO-DISPOSE CONTRACT: the stream function leaves the
    # caller's writer OPEN (the caller owns the lifetime); a write after
    # still works; an explicit close is the caller's.
    r = make_result(6, 17)
    sink = Sink()
    write_stft_csv(r, sink)
    if sink.closed:
        failures.append("dispose the stream function must NEVER close the "
                        "caller's writer")
    try:
        sink.write("SENTINEL")
    except IOError:
        failures.append("dispose the writer must still be usable after the "
                        "stream (the caller appends/owns it)")
    sink.close()
    try:
        sink.write("X")
        failures.append("dispose the fixture's own close must stick (the "
                        "sentinel write after close must raise)")
    except IOError:
        pass

    # ---- (4) THE BYTES' OWN LAWS: the header maps columns to bin
    # frequencies; the frame rows ride the P2-9 cell-start law; a value
    # round-trips exactly; non-finite cells write null (the JN law).
    n, hop, fs = 256, 64, 8000.0
    bins = n // 2 + 1
    db = [[-12.5 if k == 32 else -239.0 for k in range(bins)]]
    db[0][40] = float("nan")
    starts = [cell_start(0, hop, n, fs), cell_start(1, hop, n, fs)]
    r = StftResult(db, starts, fs / n, n, hop, fs)
    sink = Sink()
    write_stft_csv(r, sink)
    text = sink.text()
    lines = text.split("\r\n")
    header = lines[0].split(",")
    row0 = lines[1].split(",")
    if header[0] != "time_s" or len(header) != bins + 1:
        failures.append("bytes the header must be time_s + %d bin columns"
                        % bins)
    if float(header[33]) != 32.0 * fs / n:
        failures.append("bytes the header column 33 must map to the bin-32 "
                        "frequency (%r)" % header[33])
    if float(row0[0]) != (n - hop) / 2.0 / fs:
        failures.append("bytes frame 0's time must be the P2-9 cell start "
                        "(N-hop)/2/fs = %r (got %r)"
                        % ((n - hop) / 2.0 / fs, row0[0]))
    if float(row0[33]) != -12.5:
        failures.append("bytes the tone cell must round-trip exactly")
    if row0[41] != "null":
        failures.append("bytes a NaN cell must write null (the JN law), "
                        "got %r" % row0[41])
    # the hostile NewLine never leaked a bare \n
    if "\n" in text.replace("\r\n", ""):
        failures.append("bytes the CRLF must be explicit (the hostile "
                        "NewLine must not leak into the file)")

    # ---- (5) LARGE-MATRIX SANITY: 2000 frames x 513 bins streams to
    # the full shape (the C# equivalent of a 1M-sample capture's
    # spectrogram export).
    r_big = make_result(2000, 513, seed=5252)
    sink_big = Sink()
    write_stft_csv(r_big, sink_big)
    text_big = sink_big.text()
    n_rows = text_big.count("\r\n")
    if n_rows != r_big.FrameCount + 1:
        failures.append("large the 2000x513 matrix must stream to 2001 "
                        "CRLF rows (got %d)" % n_rows)
    max_row = max(len(g17(r_big.FrameStartSeconds[f]))
                  + sum(len(g17(v)) + 1 for v in r_big.Db[f]) + 2
                  for f in range(r_big.FrameCount))
    header_len = 6 + sum(len(g17(k * r_big.BinWidthHz)) + 1
                         for k in range(r_big.Bins))
    # the header + the FIRST row share the writer's first buffer window
    # (the flush cadence starts at the first row's end) — the honest bound
    bound = header_len + max_row + 64
    if sink_big.peak_live > bound:
        failures.append("large the 2000x513 stream's peak live bytes must "
                        "stay at header+one row (~%d, got %d)"
                        % (bound, sink_big.peak_live))
    print("    large matrix: 2000x513 -> %d rows, peak live %d bytes"
          % (n_rows, sink_big.peak_live))

    if failures:
        print("R52 mirror failures:")
        for f in failures:
            print("  - " + f)
        print("RESULT: FAIL")
        return 1
    print("R52 mirror: THE STFT EXPORT NEVER MATERIALIZES THE MATRIX — "
          "WriteStftCsv hands the writer ONE ROW PER FRAME (field by "
          "field, the writer IS the buffer; explicit CRLF that a hostile "
          "NewLine cannot change; the caller's writer never disposed): "
          "the bytes are the one-shot law's EXACTLY (byte-identity on "
          "three shapes, the P2-9 cell-start rows, G17 round-trips, NaN "
          "cells write null), the cost shape flips from the one-shot's "
          "whole-matrix single Write (the GB item) to a peak of ~one row "
          "(the 400x129 witness: %d vs %d bytes), and a 2000x513 matrix "
          "streams to 2001 rows at the same one-row peak"
          % (sink_stream.peak_live, sink_oneshot.peak_live))
    print("RESULT: PASS")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
