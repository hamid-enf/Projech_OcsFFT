#!/usr/bin/env python3
"""mirror_r205.py — the Python twin of the R205 PSK/APSK engine.

The B9 continuation: the PSK and APSK modulation families beside the
R200 square-QAM engine — the same quality contract (unit average
power, EVM rms referenced to 1.0, MER against the RECEIVED power,
Gray-label reference-aided BER, nearest-point decisions with ties to
the lowest index).

M-PSK (order 2..32, powers of two): the points on the unit circle at
theta_m = 2*pi*m/M; labels = the binary-reflected Gray of m — a full
cyclic Gray (adjacent AND wraparound differ exactly 1 bit, because
gray(2^k - 1) = 2^(k-1)).

APSK (16 and 32 only — honest refusal otherwise), the DVB-S2-style
geometry with per-ring Gray labels:
  16-APSK: 4 inner @ r=1, 45 deg + 90k   +  12 outer @ r=gamma
  32-APSK: 4 @ 1 (45+90k) + 12 @ gamma1 (15+30k) + 16 @ gamma2
           (11.25+22.5k)
normalized to unit average power (the common scaling keeps the ring
RATIO exactly gamma).  Labels: the 4-rings carry {0,1,3,2} (cyclic
Gray), the 16-rings 16+gray (cyclic Gray), the 12-rings the 12
remaining 4-bit values in Gray-run order — adjacent-in-ring differ 1
bit with EXACTLY ONE seam (a 12-cycle is impossible in the 4-bit
hypercube; the DVB bit table is a stated later epoch).

Closed-form pins: a rotation by eps gives evm = 2*sin(eps/2) exactly
(|e^j eps p - p| = 2 sin(eps/2) |p|, rms|p| = 1); a uniform scale
(1+delta) gives evm = delta exactly and MER = 20log10(1+delta).
"""
import math

M_PSK_ORDER = "The PSK order must be a power of two between 2 and 32."
M_APSK_ORDER = "The APSK order must be 16 or 32."
M_GAMMA_LEN = ("The 16-APSK needs one ring ratio; the 32-APSK needs "
               "two.")
M_GAMMA = "The APSK ring radii ratios must be greater than 1."
M_LEN = "The I and Q arrays must have equal length."
M_EMPTY = "The symbol stream is empty."
M_FINITE = "The symbol values must be finite."
M_REF_LEN = ("The reference labels must have the same length as the "
             "symbol stream.")

RING4 = [0, 1, 3, 2]
RING12 = [6, 7, 5, 4, 12, 13, 15, 14, 10, 11, 9, 8]
RING16 = [16 + (p ^ (p >> 1)) for p in range(16)]


def gray(p):
    return p ^ (p >> 1)


def popcount(v):
    c = 0
    while v:
        v &= v - 1
        c += 1
    return c


def ideal_psk(order):
    if order not in (2, 4, 8, 16, 32):
        raise ValueError(M_PSK_ORDER)
    pts_i = [math.cos(2.0 * math.pi * m / order) for m in range(order)]
    pts_q = [math.sin(2.0 * math.pi * m / order) for m in range(order)]
    labels = [gray(m) for m in range(order)]
    return pts_i, pts_q, labels


def ideal_apsk(order, gammas):
    if order not in (16, 32):
        raise ValueError(M_APSK_ORDER)
    if gammas is None or len(gammas) != (1 if order == 16 else 2):
        raise ValueError(M_GAMMA_LEN)
    for g in gammas:
        if not (g > 1.0):
            raise ValueError(M_GAMMA)
    rings = [(4, 1.0, math.pi / 4.0, math.pi / 2.0, RING4),
             (12, gammas[0], 0.0 if order == 16 else math.pi / 12.0,
              math.pi / 6.0, RING12)]
    if order == 32:
        rings.append((16, gammas[1], math.pi / 16.0, math.pi / 8.0,
                      RING16))
    total = sum(cnt * r * r for cnt, r, _, _, _ in rings)
    scale = 1.0 / math.sqrt(total / order)
    pts_i = []
    pts_q = []
    labels = []
    for cnt, r, start, step, ring_labels in rings:
        for p in range(cnt):
            ang = start + step * p
            pts_i.append(scale * r * math.cos(ang))
            pts_q.append(scale * r * math.sin(ang))
            labels.append(ring_labels[p])
    return pts_i, pts_q, labels


def analyze_points(i, q, pts_i, pts_q, labels, order, ref):
    if i is None or q is None or len(i) != len(q):
        raise ValueError(M_LEN)
    n = len(i)
    if n == 0:
        raise ValueError(M_EMPTY)
    for v in i + q:
        if v != v or v in (float("inf"), float("-inf")):
            raise ValueError(M_FINITE)
    if ref is not None:
        if len(ref) != n:
            raise ValueError(M_REF_LEN)
        for v in ref:
            if v < 0 or v >= order:
                raise ValueError("The reference label " + str(v)
                                 + " is out of range for the order "
                                 + str(order) + ".")
    k = order.bit_length() - 1
    decided = [0] * n
    sum_e2 = 0.0
    sum_r2 = 0.0
    for s in range(n):
        best = 0
        best_d = None
        for m in range(order):
            dx = i[s] - pts_i[m]
            dq = q[s] - pts_q[m]
            d = dx * dx + dq * dq
            if best_d is None or d < best_d:
                best_d = d
                best = m
        decided[s] = best
        ex = i[s] - pts_i[best]
        eq = q[s] - pts_q[best]
        sum_e2 += ex * ex + eq * eq
        sum_r2 += i[s] * i[s] + q[s] * q[s]
    evm = math.sqrt(sum_e2 / n)
    evm_db = 20.0 * math.log10(evm) if evm > 0.0 else float("-inf")
    mer_db = 10.0 * math.log10((sum_r2 / n) / (sum_e2 / n)) \
        if sum_e2 > 0.0 else float("inf")
    bits_total = n * k
    if ref is not None:
        errors = sum(popcount(labels[decided[s]] ^ ref[s])
                     for s in range(n))
        ber = errors / float(bits_total)
    else:
        errors = 0
        ber = float("nan")
    return {"decided": decided, "evm": evm, "evm_db": evm_db,
            "mer_db": mer_db, "bit_errors": errors,
            "bits_total": bits_total, "ber": ber}


def analyze_psk(i, q, order, ref):
    pts_i, pts_q, labels = ideal_psk(order)
    return analyze_points(i, q, pts_i, pts_q, labels, order, ref)


def analyze_apsk(i, q, order, gammas, ref):
    pts_i, pts_q, labels = ideal_apsk(order, gammas)
    return analyze_points(i, q, pts_i, pts_q, labels, order, ref)


def throws(fn, message):
    try:
        fn()
    except ValueError as ex:
        return ex.args[0] == message
    return False


def main():
    passed = 0
    failed = 0

    def check(ok, label):
        nonlocal passed, failed
        if ok:
            passed += 1
            print("PASS  " + label)
        else:
            failed += 1
            print("FAIL  " + label)

    # ---- the PSK geometry ----
    for order in (2, 4, 8, 16, 32):
        pi_, pq_, pl_ = ideal_psk(order)
        okpow = all(abs(pi_[m] ** 2 + pq_[m] ** 2 - 1.0) < 1e-15
                    for m in range(order))
        okgray = all(popcount(pl_[m] ^ pl_[(m + 1) % order]) == 1
                     for m in range(order))
        if not (okpow and okgray):
            check(False, "psk geometry order %d" % order)
            break
    else:
        check(True, "the PSK circles: unit power and a FULL cyclic Gray "
              "(adjacent + wraparound = 1 bit), orders 2..32")
    pi4, pq4, pl4 = ideal_psk(4)
    check(all(abs(pi4[m] - [1.0, 0.0, -1.0, 0.0][m]) < 1e-15
              and abs(pq4[m] - [0.0, 1.0, 0.0, -1.0][m]) < 1e-15
              for m in range(4)) and pl4 == [0, 1, 3, 2],
          "the QPSK table: (1,0) (0,1) (-1,0) (0,-1), labels 0 1 3 2")

    # ---- the closed-form pins ----
    n = 40
    base_i = [pi4[s % 4] for s in range(n)]
    base_q = [pq4[s % 4] for s in range(n)]
    base_ref = [pl4[s % 4] for s in range(n)]
    rc = analyze_psk(base_i, base_q, 4, base_ref)
    check(rc["evm"] == 0.0 and rc["evm_db"] == float("-inf")
          and rc["mer_db"] == float("inf") and rc["ber"] == 0.0,
          "the clean QPSK stream: EVM 0, MER +inf, BER 0")

    for order, eps in ((4, 0.05), (8, 0.05), (32, 0.04)):
        pio, pqo, plo = ideal_psk(order)
        ri = [math.cos(eps) * pio[s % order]
              - math.sin(eps) * pqo[s % order] for s in range(n)]
        rq = [math.sin(eps) * pio[s % order]
              + math.cos(eps) * pqo[s % order] for s in range(n)]
        rr = analyze_psk(ri, rq, order, [plo[s % order] for s in range(n)])
        law = 2.0 * math.sin(eps / 2.0)
        ok = abs(rr["evm"] - law) < 1e-15 and rr["ber"] == 0.0 \
            and abs(rr["mer_db"] + rr["evm_db"]) < 1e-12
        if not ok:
            check(False, "rotation law order %d (evm %r vs %r)"
                  % (order, rr["evm"], law))
            break
    else:
        check(True, "the rotation law: EVM = 2sin(eps/2) exactly, BER 0, "
              "MER = -EVM dB (power preserved) - QPSK/8PSK/32PSK")

    # the one-position rotation: send the point of (m+1) mod 4 under
    # the reference of m - every symbol decides one ring position off,
    # and the Gray labels cost a DETERMINISTIC 6 of 8 bits (no trig
    # fragility: the same ideal points are reused). NOTE: an exact
    # float TIE on the decision boundary is not constructible on the
    # trig-generated circle (the ideal points carry 1-ulp residues,
    # e.g. cos(pi/2) = 6.1e-17) - the tie-to-lowest-index rule (the
    # strict-< scan) is stated in the contract and pinned where the
    # coordinates ARE exact, in the R200 QAM engine's own mirror.
    ri = [pi4[(s + 1) % 4] for s in range(4)]
    rq = [pq4[(s + 1) % 4] for s in range(4)]
    rt = analyze_psk(ri, rq, 4, pl4)
    print("      one-position rotation: decided %r  errors %r  ber %r"
          % (rt["decided"], rt["bit_errors"], rt["ber"]))
    check(rt["decided"] == [1, 2, 3, 0] and rt["bit_errors"] == 4
          and rt["ber"] == 0.5,
          "the one-position rotation: decided m+1 everywhere and the "
          "cyclic Gray costs exactly 1 bit per symbol (4/8, BER 0.5)")

    # one symbol moved to its neighbor: 1 bit (Gray), BER = 1/(N*k)
    mi = list(base_i)
    mq = list(base_q)
    mi[7] = pi4[0]      # symbol 7 rides m3; m0 is its ring ADJACENT
    mq[7] = pq4[0]      # (m1 would be the DIAGONAL - two bits, not one)
    rm = analyze_psk(mi, mq, 4, base_ref)
    check(rm["bit_errors"] == 1 and rm["ber"] == 1.0 / 80.0,
          "one symbol moved to its neighbor: exactly 1 bit (Gray), "
          "BER = 1/(N*k)")

    # ---- the APSK geometry ----
    g = 3.0
    ai, aq, al = ideal_apsk(16, [g])
    p2 = [ai[m] ** 2 + aq[m] ** 2 for m in range(16)]
    avg = sum(p2) / 16.0
    r1 = math.sqrt(p2[0])
    r2 = math.sqrt(p2[4])
    print("      16APSK avg power %.17f  r2/r1 %.17f (gamma %r)"
          % (avg, r2 / r1, g))
    check(abs(avg - 1.0) < 1e-15 and abs(r2 / r1 - g) < 1e-15
          and sorted(al) == list(range(16)),
          "the 16-APSK geometry: unit average power, ring ratio = gamma "
          "exactly, labels partition 0..15")
    seams = sum(1 for p in range(12)
                if popcount(al[4 + p] ^ al[4 + (p + 1) % 12]) != 1)
    seams4 = sum(1 for p in range(4)
                 if popcount(al[p] ^ al[(p + 1) % 4]) != 1)
    check(seams4 == 0 and seams == 1,
          "the 16-APSK labels: the 4-ring is cyclic Gray (0 seams), the "
          "12-ring carries exactly ONE seam (stated)")

    ac = analyze_apsk(ai, aq, 16, [g], al)
    check(ac["evm"] == 0.0 and ac["ber"] == 0.0,
          "the clean 16-APSK stream: EVM 0, BER 0")

    delta = 0.03
    sc = analyze_apsk([v * (1.0 + delta) for v in ai],
                      [v * (1.0 + delta) for v in aq], 16, [g], al)
    check(abs(sc["evm"] - delta) < 1e-15 and sc["ber"] == 0.0
          and abs(sc["mer_db"] + sc["evm_db"]
                  - 20.0 * math.log10(1.0 + delta)) < 1e-12,
          "the scale law: a uniform (1+delta) gives EVM = delta exactly, "
          "MER + EVM dB = 20log10(1+delta) (the received power grew)")

    eps = 0.05
    rot = analyze_apsk(
        [math.cos(eps) * ai[m] - math.sin(eps) * aq[m] for m in range(16)],
        [math.sin(eps) * ai[m] + math.cos(eps) * aq[m] for m in range(16)],
        16, [g], al)
    check(abs(rot["evm"] - 2.0 * math.sin(eps / 2.0)) < 1e-15,
          "the 16-APSK rotation law: EVM = 2sin(eps/2) (rms|p| = 1)")

    g1, g2 = 2.4, 3.2
    a3i, a3q, a3l = ideal_apsk(32, [g1, g2])
    p3 = [a3i[m] ** 2 + a3q[m] ** 2 for m in range(32)]
    avg3 = sum(p3) / 32.0
    rr1 = math.sqrt(p3[0])
    rr3 = math.sqrt(p3[16])
    seams16 = sum(1 for p in range(16)
                  if popcount(a3l[16 + p] ^ a3l[16 + (p + 1) % 16]) != 1)
    check(abs(avg3 - 1.0) < 1e-15 and abs(rr3 / rr1 - g2) < 1e-15
          and sorted(a3l) == list(range(32)) and seams16 == 0,
          "the 32-APSK geometry: 4+12+16, unit power, ratio gamma2 exact, "
          "labels partition 0..31, the 16-ring is cyclic Gray")
    a3c = analyze_apsk(a3i, a3q, 32, [g1, g2], a3l)
    flip_i = list(a3i)
    flip_q = list(a3q)
    flip_i[5] = a3i[6]
    flip_q[5] = a3q[6]
    a3f = analyze_apsk(flip_i, flip_q, 32, [g1, g2], a3l)
    check(a3c["evm"] == 0.0 and a3f["bit_errors"] == 1
          and a3f["ber"] == 1.0 / 160.0,
          "the 32-APSK stream: clean EVM 0; one neighbor flip = 1 bit, "
          "BER = 1/(32*5)")

    # ---- the refusals ----
    check(throws(lambda: analyze_psk([0.0], [0.0], 64, None), M_PSK_ORDER)
          and throws(lambda: analyze_psk([0.0], [0.0], 3, None), M_PSK_ORDER)
          and throws(lambda: analyze_psk([0.0], [0.0], 1, None), M_PSK_ORDER),
          "refusal: the PSK order must be a power of two between 2 and 32")
    check(throws(lambda: analyze_apsk([0.0], [0.0], 8, [2.0], None),
                 M_APSK_ORDER)
          and throws(lambda: analyze_apsk([0.0], [0.0], 64, [2.0, 3.0],
                                          None), M_APSK_ORDER),
          "refusal: the APSK order must be 16 or 32")
    check(throws(lambda: analyze_apsk([0.0], [0.0], 16, [3.0, 4.0], None),
                 M_GAMMA_LEN)
          and throws(lambda: analyze_apsk([0.0], [0.0], 32, [3.0], None),
                     M_GAMMA_LEN),
          "refusal: the ring-ratio count (one for 16, two for 32)")
    check(throws(lambda: analyze_apsk([0.0], [0.0], 16, [1.0], None),
                 M_GAMMA)
          and throws(lambda: analyze_apsk([0.0], [0.0], 16, [0.5], None),
                     M_GAMMA),
          "refusal: the ring radii ratios must be greater than 1")
    check(throws(lambda: analyze_psk([0.0, 1.0], [0.0], 4, None), M_LEN)
          and throws(lambda: analyze_psk([], [], 4, None), M_EMPTY)
          and throws(lambda: analyze_psk([float("nan")], [0.0], 4, None),
                     M_FINITE),
          "refusal: the shared stream contracts (length, empty, finite)")
    check(throws(lambda: analyze_psk([0.0, 1.0], [0.0, 1.0], 4,
                                     [0, 0, 0]), M_REF_LEN)
          and throws(lambda: analyze_psk([0.0], [0.0], 4, [5]),
                     "The reference label 5 is out of range for the "
                     "order 4."),
          "refusal: the reference contracts (length, range)")

    print("\n%d/%d" % (passed, passed + failed))
    return failed


if __name__ == "__main__":
    raise SystemExit(main())
