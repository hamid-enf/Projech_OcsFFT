# R137 mirror -- independent verification of StftAnalyzer's framing
# laws (our own audit; his section B never arrived): the frame-count
# formula, the per-frame amplitude law (window / packed FFT / the
# 1-vs-2-over-N scale / coherent gain / the -240 floor), the P2-9
# cell-label law, the removeDc order (mean BEFORE window), the R91
# non-finite hole row, and MagToDb. The frame loop is ported from
# StftAnalyzer.cs; the physics is judged by numpy.
import math

import numpy as np

fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


DB_FLOOR = -240.0
COEFFS = {"Rect": [1.0], "Hann": [0.5, -0.5], "Hamming": [0.54, -0.46]}


def window(kind, n):
    idx = np.arange(n, dtype=float)
    w = np.full(n, COEFFS[kind][0])
    for k, c in enumerate(COEFFS[kind][1:], 1):
        w = w + c * np.cos(k * 2.0 * np.pi * idx / n)
    return w


def stft(samples, fs, kind, n, hop, remove_dc=False):
    L = len(samples)
    assert n >= 8 and (n & (n - 1)) == 0 and 1 <= hop <= n and L >= n
    frames = 1 + (L - n) // hop
    bins = n // 2 + 1
    w = window(kind, n)
    cg = float(np.mean(w))
    db = []
    labels = []
    nonfinite = 0
    for f in range(frames):
        start = f * hop
        seg = np.array(samples[start:start + n], dtype=float)
        if remove_dc:
            seg = seg - np.mean(seg)
        frame = seg * w
        labels.append((start + (n - hop) / 2.0) / fs)
        if not np.all(np.isfinite(frame)):
            db.append(np.full(bins, np.nan))
            nonfinite += 1
            continue
        spec = np.fft.rfft(frame)
        row = np.empty(bins)
        for k in range(bins):
            mag = abs(spec[k])
            scale = (1.0 / n) if (k == 0 or k == bins - 1) else (2.0 / n)
            amp = mag * scale / cg
            row[k] = max(20.0 * math.log10(amp), DB_FLOOR) if amp > 0 else DB_FLOOR
        db.append(row)
    return frames, bins, db, labels, nonfinite


# ---- 1. the frame-count formula over a grid ------------------------------
for L, n, hop in ((4096, 1024, 256), (4096, 1024, 1024), (10000, 512, 128),
                  (1024, 1024, 512), (1031, 256, 100), (8192, 2048, 1)):
    frames, bins, _, _, _ = stft(np.zeros(L), 48000.0, "Hann", n, hop)
    want = 1 + (L - n) // hop
    last_end = (frames - 1) * hop + n
    check("frames(L=%d,N=%d,hop=%d) = %d; last frame ends at %d <= L"
          % (L, n, hop, want, last_end),
          frames == want and bins == n // 2 + 1 and last_end <= L < last_end + hop)

# ---- 2. a steady bin-centered tone reads its amplitude in EVERY frame -----
fs = 48000.0
n_idx = np.arange(16384, dtype=float)
for kind in ("Rect", "Hann", "Hamming"):
    tone = 0.5 * np.cos(2 * np.pi * 40 * n_idx / 1024)
    frames, bins, db, labels, _ = stft(tone, fs, kind, 1024, 256)
    want_db = 20 * math.log10(0.5)
    worst = max(abs(db[f][40] - want_db) for f in range(frames))
    peak_bins = {int(np.argmax(db[f])) for f in range(frames)}
    check("%s: tone reads -6.0206 dB at bin 40 in all %d frames (worst %.2g dB)"
          % (kind, frames, worst), worst < 1e-9 and peak_bins == {40})

# ---- 3. the label law (P2-9) ------------------------------------------------
frames, bins, db, labels, _ = stft(np.zeros(8192), fs, "Hann", 1024, 256)
ok = all(abs(labels[f] - (f * 256 + (1024 - 256) / 2.0) / fs) == 0.0
         for f in range(frames))
check("labels: (f*hop + (N-hop)/2)/fs -- the cell centered on its window", ok)
frames2, _, _, labels2, _ = stft(np.zeros(8192), fs, "Hann", 1024, 1024)
check("labels: N == hop keeps the plain start labels (offset 0)",
      all(abs(labels2[f] - f * 1024 / fs) == 0.0 for f in range(frames2)))

# ---- 4. silence and the floor ------------------------------------------------
frames, bins, db, _, _ = stft(np.zeros(4096), fs, "Hann", 1024, 512)
check("silence: every cell exactly the -240 floor (bit-exact)",
      all(np.all(db[f] == DB_FLOOR) for f in range(frames)))
tiny = 1e-15 * np.cos(2 * np.pi * 40 * n_idx / 1024)
_, _, db_t, _, _ = stft(tiny, fs, "Rect", 1024, 1024)
check("a 1e-15 tone (-300 dB) clamps to the floor, never below it",
      min(float(np.min(r)) for r in db_t) >= DB_FLOOR)

# ---- 5. removeDc: the mean leaves BEFORE the window --------------------------
sig = 2.0 + 0.5 * np.cos(2 * np.pi * 40 * n_idx / 1024)
_, _, db_keep, _, _ = stft(sig, fs, "Hann", 1024, 1024, remove_dc=False)
_, _, db_rm, _, _ = stft(sig, fs, "Hann", 1024, 1024, remove_dc=True)
check("DC kept: bin0 reads 20log10(2) = %.4f dB" % (20 * math.log10(2.0)),
      abs(db_keep[0][0] - 20 * math.log10(2.0)) < 1e-9)
check("removeDc: bin0 is the floor and the tone is untouched",
      db_rm[0][0] == DB_FLOOR and abs(db_rm[0][40] - 20 * math.log10(0.5)) < 1e-9)

# ---- 6. the R91 hole row -------------------------------------------------------
sig2 = np.cos(2 * np.pi * 40 * n_idx / 1024)
sig2[1500] = np.nan                      # inside frames 2..5 (hop 256, N 1024)
frames, bins, db_h, _, nf = stft(sig2, fs, "Hann", 1024, 256)
touched = [f for f in range(frames) if f * 256 <= 1500 < f * 256 + 1024]
ok = all(np.all(np.isnan(db_h[f])) for f in touched)
ok = ok and all(np.all(np.isfinite(db_h[f])) for f in range(frames) if f not in touched)
check("NaN sample -> hole rows exactly in the %d frames that contain it (count %d)"
      % (len(touched), nf), ok and nf == len(touched))

# ---- 7. MagToDb ------------------------------------------------------------------
def mag_to_db(mag, reference, floor):
    r = reference if reference > 0 else 1.0
    return [max(20.0 * math.log10(m / r), floor) if m > 0 else floor for m in mag]


got = mag_to_db([1.0, 0.5, 0.0, 10.0], 2.0, -120.0)
want = [-6.020599913279624, -12.041199826559248, -120.0, 13.979400086720376]
check("MagToDb: 20log10(mag/ref) floored; ref<=0 means 1.0",
      all(abs(a - b) < 1e-12 for a, b in zip(got, want))
      and mag_to_db([1.0], 0.0, -120.0)[0] == 0.0)

print()
print("R137 MIRROR: " + ("ALL PASS" if not fails else "FAILURES: %s" % fails))
raise SystemExit(1 if fails else 0)
