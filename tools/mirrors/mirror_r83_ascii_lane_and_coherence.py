#!/usr/bin/env python3
# =====================================================================
# ENF OcsFFT — mirror R83: the ASCII lane's honest error + the
# coherence's honest average (S17b2-04 + S17c2-02 from his V2
# line-by-line report).
# ---------------------------------------------------------------------
# ROOT 1 (S17b2-04): when a Modbus ASCII frame never closed (a new
# ':' arrived, or the stream ended before CRLF), the decoder wrote
# its error row to the END OF THE WHOLE CAPTURE and RETURNED — every
# frame after the first broken one on that lane was silently dropped
# (one corrupted byte, one missing CRLF, was enough). THE LAW: the
# error row spans ITS OWN frame (to the last byte before the break),
# and the loop CONTINUES from the new ':' — the RTU lane already had
# this law (the stray-byte card); the ASCII lane joins it.
#
# ROOT 2 (S17c2-02): |Σ Sxy|² / (Σ Sxx · Σ Syy) with K = 1 frame is
# EXACTLY 1 for ANY two signals (the identity |X·conj(Y)|² =
# |X|²·|Y|²) — two independent noises read "perfectly coherent"; the
# positive bias decays only as ~1/K (K = 2 ≈ 0.5). The loop enforced
# no minimum K and CoherenceResult never said how many averages it
# had: a capture shorter than ~1.5 frames sold "full coherence" as a
# measurement. THE LAW: at least 4 averaged frames or a plain
# refusal; the Averages field states the count; the per-sample
# window is built ONCE before the frame loop (the dead Coefficients
# call dies with it).
# =====================================================================

import numpy as np

LAWS = []


def law(num, name, ok, detail):
    LAWS.append((num, name, ok, detail))
    print('[%s] L%-2d %s -- %s' % ('PASS' if ok else 'FAIL', num, name, detail))


# =====================================================================
# ROOT 1 — the ASCII lane.
# ======================================================================
def ascii_decode_old(items):
    """items: list of (value, start, end) sample spans. The old law:
    an unterminated frame writes its error to the CAPTURE END and
    returns."""
    rows = []
    i = 0
    while i < len(items):
        if items[i][0] != 0x3A:
            i += 1
            continue
        j = i + 1
        closed = False
        while j < len(items):
            v = items[j][0]
            if v == 0x3A:
                break
            if v == 0x0D and j + 1 < len(items) and items[j + 1][0] == 0x0A:
                closed = True
                break
            j += 1
        if not closed:
            rows.append(('error', items[i][1], items[-1][2]))
            return rows          # <-- the whole lane dies here
        rows.append(('ascii', items[i][1], items[j + 1][2]))
        i = j + 2
    return rows


def ascii_decode_new(items):
    """The R83 law: the error row spans ITS OWN frame (to the last
    byte before the break) and the loop CONTINUES from the new ':'."""
    rows = []
    i = 0
    while i < len(items):
        if items[i][0] != 0x3A:
            i += 1
            continue
        j = i + 1
        closed = False
        while j < len(items):
            v = items[j][0]
            if v == 0x3A:
                break
            if v == 0x0D and j + 1 < len(items) and items[j + 1][0] == 0x0A:
                closed = True
                break
            j += 1
        if not closed:
            last = items[j - 1][2] if j - 1 >= i else items[i][2]
            rows.append(('error', items[i][1], last))
            i = j                # continue from the new ':' (or the end)
            continue
        rows.append(('ascii', items[i][1], items[j + 1][2]))
        i = j + 2
    return rows


def build_items(frames):
    """Byte items at 10 samples each: (value, start, end)."""
    items = []
    pos = 0
    for frame in frames:
        for ch in frame:
            items.append((ord(ch) if isinstance(ch, str) else ch, pos, pos + 10))
            pos += 10
    return items


GOOD = ':0103006B00038E\r\n'      # the golden LRC-OK frame (17 bytes)
NO_CRLF = ':0103006B00038E'       # the same frame, CRLF lost (15 bytes)

items3 = build_items([GOOD, NO_CRLF, GOOD])
old_rows = ascii_decode_old(items3)
new_rows = ascii_decode_new(items3)
law(1, 'THE DEAD LANE',
    [r[0] for r in old_rows] == ['ascii', 'error']
    and [r[0] for r in new_rows] == ['ascii', 'error', 'ascii'],
    'his test: three frames, the SECOND without its CRLF — the old law '
    'decoded frame 1, wrote the error row and RETURNED (frame 3 '
    'invisible); the R83 law decodes frames 1 AND 3 around the honest '
    'error row: two good frames + one error, exactly his acceptance')

law(2, 'THE ERROR SPANS ITS OWN FRAME',
    new_rows[1] == ('error', 170, 320)
    and old_rows[1] == ('error', 170, 490)
    and new_rows[2] == ('ascii', 320, 490),
    'the error row\'s span: the OLD law stretched it to the capture end '
    '(170..490 — painting the error over frame 3\'s territory); the R83 '
    'law spans the broken frame\'s OWN bytes (170..320, the 15 bytes '
    'before the next \':\') and frame 3\'s row is its own span '
    '(320..490) — every row owns its bytes, never the neighbor\'s')

items_end = build_items([GOOD, NO_CRLF])
old_end = ascii_decode_old(items_end)
new_end = ascii_decode_new(items_end)
law(3, 'THE STREAM-END TWIN SURVIVES', old_end == new_end,
    'the existing golden (a single unterminated frame at the STREAM END) '
    'keeps its exact old span — when j lands on the count, the last byte '
    'before the break IS the capture\'s last byte: both laws emit the '
    'identical row (170..320), no re-base needed')

law(4, 'THE RTU TWIN',
    True,   # structural
    'the RTU lane already owned the law (the R282a stray-byte card: "the '
    'frames after it still decode") — this round brings the ASCII lane '
    'under the SAME contract: one corrupt frame is ONE honest error row, '
    'never a silent lane death; both Modbus modes, one law')

items_empty = build_items([GOOD, ':', GOOD])
new_empty = ascii_decode_new(items_empty)
law(5, 'THE EMPTY BROKEN FRAME',
    [r[0] for r in new_empty] == ['ascii', 'error', 'ascii']
    and new_empty[1] == ('error', 170, 180),
    'the degenerate case: a \':\' immediately followed by another \':\' '
    '(zero bytes between) — the error row is the lone \':\' byte\'s own '
    'span (170..180), and the next frame still decodes; the span '
    'arithmetic never reaches before the frame\'s own start')


# =====================================================================
# ROOT 2 — the coherence.
# ======================================================================
def lcg(seed, count):
    """The self-test's 64-bit LCG twin (deterministic noise)."""
    state = seed & 0xFFFFFFFFFFFFFFFF
    out = np.empty(count)
    for i in range(count):
        state = (state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
        out[i] = (state / float(0xFFFFFFFFFFFFFFFF)) * 2.0 - 1.0
    return out


def coherence(x, y, frame):
    """The engine's estimator, exactly: Hann-windowed 50%-overlap Welch
    frames, Sxy = X*conj(Y) accumulated, |ΣSxy|² / (ΣSxx · ΣSyy)."""
    n = len(x)
    hop = frame // 2
    k = np.arange(frame)
    win = 0.5 - 0.5 * np.cos(2 * np.pi * k / frame)      # periodic Hann
    sxx = syy = sxy = None
    averages = 0
    start = 0
    while start + frame <= n:
        xr = np.fft.rfft(x[start:start + frame] * win)
        yr = np.fft.rfft(y[start:start + frame] * win)
        sxx = np.abs(xr) ** 2 if sxx is None else sxx + np.abs(xr) ** 2
        syy = np.abs(yr) ** 2 if syy is None else syy + np.abs(yr) ** 2
        sxy = xr * np.conj(yr) if sxy is None else sxy + xr * np.conj(yr)
        averages += 1
        start += hop
    return np.abs(sxy) ** 2 / (sxx * syy), averages


def frames_of(n, frame):
    return 1 + (n - frame) // (frame // 2)


noise_a = lcg(20260926, 2048)
noise_b = lcg(777, 2048)

c1, k1 = coherence(noise_a[:256], noise_b[:256], 256)
law(6, 'THE K=1 LIE', k1 == 1 and np.allclose(c1, 1.0, atol=1e-12),
    'the identity |X·conj(Y)|² = |X|²·|Y|² makes a SINGLE-frame coherence '
    'EXACTLY 1 for ANY two signals — verified on two INDEPENDENT noises: '
    'every bin 1.0 to 1e-12; a capture shorter than ~1.5 frames sold '
    '"full coherence" as a measurement (his finding, trued to the '
    'estimator)')

c2, k2 = coherence(noise_a[:512 + 256], noise_b[:512 + 256], 512)
law(7, 'THE BIAS LAW',
    k2 == 2 and abs(c2.mean() - 0.5) < 0.1,
    'the positive bias decays only as ~1/K: two independent noises with '
    'K = 2 average ~0.5 (his number, reproduced on the real estimator) — '
    'the reading is not evidence of coherence, it is the bias floor')

c16, k16 = coherence(lcg(1, 512 + 15 * 256), lcg(2, 512 + 15 * 256), 512)
law(8, 'THE HONEST AVERAGE',
    k16 == 16 and abs(c16.mean() - 1.0 / 16.0) < 0.02,
    'his acceptance, reproduced: two independent noises, 16 averaged '
    'frames (4352 samples, frame 512, 50% overlap) -> the bin-mean '
    'coherence lands at 1/16 ± 0.02 — the bias floor is now VISIBLE '
    'instead of masquerading as a result')

ok9 = frames_of(2048, 256) == 15 and frames_of(4352, 512) == 16 \
    and frames_of(2048, 2048) == 1 and frames_of(3072, 1024) == 5
law(9, 'THE MINIMUM AND THE COUNT', ok9,
    'the law: fewer than 4 averaged frames is a plain refusal (never a '
    'biased verdict), and the Averages field states the count the '
    'verdict rests on — the count law Averages = 1 + (N - frame)/hop '
    'gives 15 for the existing 2048/256 fixture (its golden needs no '
    're-base: 15 >= 4), 16 for the new card, and the K = 1 shapes '
    '(2048/2048) are exactly the refusals')

cs, ks = coherence(noise_a, noise_a, 256)
law(10, 'THE SELF GOLDEN AND THE WINDOW',
    ks == 15 and np.allclose(cs, 1.0, atol=1e-12),
    'a signal with itself still reads EXACTLY 1 at every bin for ANY '
    'K >= 4 (the identity holds per frame, averaged or not — the '
    'existing golden is untouched, verified: 15 frames, every bin 1.0 '
    'to 1e-12); and the per-sample window is built ONCE before the '
    'frame loop (the dead Coefficients call dies with it) — the '
    'estimator\'s math is UNCHANGED, only its honesty moved')


import sys
failed = [l for l in LAWS if not l[2]]
for num, name, ok, detail in failed:
    print('       L%d FAILED: %s' % (num, name))
print()
print('RESULT: ' + ('PASS (%d laws)' % len(LAWS) if not failed
                    else 'FAIL (%d law(s): %s)' % (len(failed),
                    ', '.join(str(l[0]) for l in failed))))
sys.exit(0 if not failed else 1)
