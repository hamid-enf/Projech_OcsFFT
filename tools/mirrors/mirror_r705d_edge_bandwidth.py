# -*- coding: utf-8 -*-
"""R705d mirror -- LA acquisition M-5: the wall is edges per second.

M-5 measured the push leg at 20 MS/s against `alternate` -- one
transition every sample, the case RLE cannot compress -- and got
78.56 MB/s = 628 Mbit/s, 607 datagrams for 240 000 samples. The same
20 MS/s with `quiet`/`uart`/`spi`/`busy` (one edge per eight samples)
cost 2.08 MB for 4 M samples and ran clean.

Its conclusion is what this round ships: "The wall is not a sample-rate
limit. It is RLE's inability to compress a dense signal multiplied by
the rate. Any user-facing guidance expressed as 'max sample rate' is
wrong; the honest bound is edges per second."

LogicLaws.StreamBytesPerSecond / MaxRateForLink / StreamFitsLink are
that arithmetic. They clamp nothing -- the firmware's limits already
work -- they let a caller say the true thing instead of the false one.

THE CALIBRATION, AND ITS ONE HONEST CAVEAT. The law computes DEMAND:
what the capture asks the link for. M-5's sparse figure was measured in
a clean regime where demand equals throughput, and the law lands within
1.1 % of it. M-5's dense figure was measured in an OVERLOADED regime --
the same report says refusals begin at 3 MS/s and are catastrophic from
4 -- so the 78.56 MB/s is what survived, not what was asked for. Demand
must therefore be GREATER, and the law gives 82.29 MB/s. Section C
checks that relationship rather than pretending the two numbers should
match, because a model tuned to agree with a throughput measured under
loss would be tuned to the wrong quantity.

Run:  /tmp/venv/bin/python tools/mirrors/mirror_r705d_edge_bandwidth.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
LAWS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                    "Signals", "LogicLaws.cs")
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")

# --- M-5's measured figures, quoted ------------------------------------
M5_DENSE_MBPS = 78.56          # MB/s, 20 MS/s, 1 edge/sample, UNDER REFUSAL
M5_DENSE_DATAGRAMS = 607       # for 240 000 samples
M5_DENSE_SAMPLES = 240000
M5_DENSE_BYTES_PER_DG = 1357
M5_DENSE_SAMPLES_PER_DG = 340
M5_SPARSE_MB = 2.08            # MB for 4 M samples at 1 edge/8, CLEAN
M5_SPARSE_SAMPLES = 4000000
M5_HEADLINE_CAP_MSPS = 3.2     # 100 Mbit, fully toggling
FAST_ETHERNET = 100000000

PASS = 0
FAIL = 0


def check(ok, label, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS  " + label)
    else:
        FAIL += 1
        print("FAIL  " + label + ("   [" + detail + "]" if detail else ""))


def read(path):
    with io.open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def strip_cs_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"//[^\n]*", "", text)


def const_of(text, name):
    m = re.search(r"public const (?:int|long) " + re.escape(name)
                  + r"\s*=\s*([0-9+*\- ]+)L?;", text)
    return eval(m.group(1)) if m else None


src = strip_cs_comments(read(LAWS))
h = read(ENF_H)

RLE_PAIR = const_of(src, "RlePairBytes")
MTU = const_of(src, "StreamMtuPayload")
OVERHEAD = const_of(src, "StreamDatagramOverheadBytes")
PAIR_CAP = const_of(src, "StreamMaxPairsPerDatagram")
LINK = const_of(src, "FastEthernetBitsPerSecond")

# A missing constant must FAIL LOUDLY, not crash. An ablation that kills
# the interpreter reports nothing at all, which reads exactly like a
# mirror that found no problem. Every arithmetic section below divides by
# these, so they are checked before anything uses them.
_MISSING = [name for name, value in (
    ("RlePairBytes", RLE_PAIR),
    ("StreamMtuPayload", MTU),
    ("StreamDatagramOverheadBytes", OVERHEAD),
    ("StreamMaxPairsPerDatagram", PAIR_CAP),
    ("FastEthernetBitsPerSecond", LINK),
) if value is None]
if _MISSING:
    print("=" * 70)
    print("R705d -- M-5: the honest bound is edges per second, not samples")
    print("=" * 70)
    print("\nFAIL  LogicLaws no longer declares: " + ", ".join(_MISSING))
    print("FAIL  M-5's law is gone, so user-facing guidance has no honest "
          "bound to quote and would fall back to 'max sample rate', which "
          "is the false statement this round removed")
    print("\n" + "=" * 70)
    print("PASSED: 0   FAILED: %d" % (len(_MISSING) + 1))
    print("=" * 70)
    sys.exit(1)


# --- the transliteration ------------------------------------------------

def stream_bytes_per_second(rate_hz, samples_per_edge):
    if rate_hz <= 0.0:
        return 0.0
    if samples_per_edge < 1.0:
        samples_per_edge = 1.0
    pairs_per_second = rate_hz / samples_per_edge
    pairs_per_datagram = (MTU - OVERHEAD) / float(RLE_PAIR)
    if pairs_per_datagram > PAIR_CAP:
        pairs_per_datagram = PAIR_CAP
    if pairs_per_datagram < 1.0:
        pairs_per_datagram = 1.0
    datagrams_per_second = pairs_per_second / pairs_per_datagram
    return pairs_per_second * RLE_PAIR + datagrams_per_second * OVERHEAD


def max_rate_for_link(samples_per_edge, link_bits):
    if link_bits <= 0:
        return 0.0
    if samples_per_edge < 1.0:
        samples_per_edge = 1.0
    probe = 1000000.0
    at_probe = stream_bytes_per_second(probe, samples_per_edge)
    if at_probe <= 0.0:
        return 0.0
    return probe * ((link_bits / 8.0) / at_probe)


def stream_fits_link(rate_hz, samples_per_edge, link_bits):
    return stream_bytes_per_second(rate_hz, samples_per_edge) * 8.0 <= link_bits


print("=" * 70)
print("R705d -- M-5: the honest bound is edges per second, not samples")
print("=" * 70)

# ---------------------------------------------------------------- A
print("\n--- A. the constants come from the firmware, not from here ---")

check(RLE_PAIR == 4, "an RLE pair is 4 bytes (u16 offset + u16 value)",
      repr(RLE_PAIR))
check(MTU == 1472 and "#define ENF_MTU_PAYLOAD      1472" in h,
      "the MTU payload matches ENF_MTU_PAYLOAD", repr(MTU))
check(OVERHEAD == 12 + 3 + 7 + 17,
      "the per-datagram overhead is 12+3+7+17 = %d, exactly the breakdown "
      "in enf.h's ENF_LOGIC_STREAM_MAX_PAIRS comment" % OVERHEAD)
check("12+3+7+17 + 340*4 = 1399" in h,
      "...and that comment is still there to be checked against")
m = re.search(r"#define ENF_LOGIC_STREAM_MAX_PAIRS (\d+)u", h)
check(bool(m) and int(m.group(1)) == PAIR_CAP,
      "the pairs-per-datagram cap is the firmware's own %r" % PAIR_CAP,
      "firmware says %s" % (m.group(1) if m else None))
check(LINK == FAST_ETHERNET, "100 Mbit is spelled in bits", repr(LINK))

# ---------------------------------------------------------------- B
print("\n--- B. the datagram shape M-5 measured ---")

bytes_per_dg = OVERHEAD + PAIR_CAP * RLE_PAIR
check(PAIR_CAP == M5_DENSE_SAMPLES_PER_DG,
      "samples per datagram in the dense case: %d, and M-5 measured ~%d"
      % (PAIR_CAP, M5_DENSE_SAMPLES_PER_DG))
check(abs(bytes_per_dg - M5_DENSE_BYTES_PER_DG) / float(M5_DENSE_BYTES_PER_DG) < 0.05,
      "bytes per datagram: %d against M-5's measured %d (within 5%%, and "
      "above it because a measured average includes partial datagrams)"
      % (bytes_per_dg, M5_DENSE_BYTES_PER_DG))
check(bytes_per_dg == 1399,
      "which is exactly the 1399 B enf.h computes for a full datagram")

# the MTU is NOT the binding constraint -- the pair cap is
mtu_pairs = (MTU - OVERHEAD) // RLE_PAIR
check(PAIR_CAP < mtu_pairs,
      "the pair cap (%d) binds before the MTU would (%d), which is why "
      "M-5 saw ~340 and not ~%d samples per datagram"
      % (PAIR_CAP, mtu_pairs, mtu_pairs))

# ---------------------------------------------------------------- C
print("\n--- C. CALIBRATION against M-5's two measured regimes ---")

# SPARSE: clean, so demand == throughput. This is the real calibration.
sparse_bytes = stream_bytes_per_second(20e6, 8.0) * (M5_SPARSE_SAMPLES / 20e6)
sparse_mb = sparse_bytes / 1e6
err = abs(sparse_mb - M5_SPARSE_MB) / M5_SPARSE_MB
check(err < 0.05,
      "CLEAN regime: %.3f MB for 4 M samples at 1 edge/8, against M-5's "
      "measured %.2f MB -- %.1f%% apart" % (sparse_mb, M5_SPARSE_MB, err * 100))

# DENSE: measured under refusal, so the law must be ABOVE it.
dense_mbps = stream_bytes_per_second(20e6, 1.0) / 1e6
check(dense_mbps > M5_DENSE_MBPS,
      "OVERLOADED regime: the law asks for %.2f MB/s, which must EXCEED "
      "M-5's measured %.2f MB/s because that figure is what survived a "
      "run the same report calls catastrophic -- demand is not throughput"
      % (dense_mbps, M5_DENSE_MBPS))
check((dense_mbps - M5_DENSE_MBPS) / M5_DENSE_MBPS < 0.10,
      "...and exceeds it by only %.1f%%, so the model is calibrated, not "
      "merely inequality-satisfying"
      % ((dense_mbps - M5_DENSE_MBPS) / M5_DENSE_MBPS * 100))

# a dense capture cannot cost less than one pair per sample, ever
check(stream_bytes_per_second(20e6, 1.0) / 20e6 >= RLE_PAIR,
      "sanity: at one edge per sample the cost is at least %d bytes/sample "
      "(%.2f) -- M-5's quoted 3.4 bytes/sample is BELOW the floor RLE can "
      "achieve, which is itself evidence that figure was taken under loss"
      % (RLE_PAIR, stream_bytes_per_second(20e6, 1.0) / 20e6))

# ---------------------------------------------------------------- D
print("\n--- D. the headline M-5 wants quoted ---")

cap_dense = max_rate_for_link(1.0, FAST_ETHERNET)
check(abs(cap_dense / 1e6 - M5_HEADLINE_CAP_MSPS) < 0.3,
      "100 Mbit caps a fully-toggling capture at %.2f MS/s; M-5 says ~%.1f"
      % (cap_dense / 1e6, M5_HEADLINE_CAP_MSPS))

cap_sparse = max_rate_for_link(8.0, FAST_ETHERNET)
check(cap_sparse > 20e6,
      "at one edge per eight samples the SAME link clears 20 MS/s (%.1f "
      "MS/s) -- the dial position is not the thing that decides"
      % (cap_sparse / 1e6))
check(cap_sparse / cap_dense > 7.0,
      "the honest bound moves by %.1fx across edge density alone, which is "
      "why 'max sample rate' cannot be stated as a constant"
      % (cap_sparse / cap_dense))

# M-5's sweep: clean at 2, refusals begin at 3, catastrophic from 4
check(stream_fits_link(2e6, 1.0, FAST_ETHERNET),
      "the sweep reproduces: 2 MS/s dense fits (%.1f Mbit/s)"
      % (stream_bytes_per_second(2e6, 1.0) * 8 / 1e6))
check(stream_bytes_per_second(3e6, 1.0) * 8 / FAST_ETHERNET > 0.95,
      "3 MS/s dense sits at %.0f%% of the link -- M-5 says refusals BEGIN "
      "here, which is what the edge of a link looks like"
      % (stream_bytes_per_second(3e6, 1.0) * 8 / FAST_ETHERNET * 100))
check(not stream_fits_link(4e6, 1.0, FAST_ETHERNET),
      "4 MS/s dense does not fit (%.1f Mbit/s) -- M-5 says catastrophic"
      % (stream_bytes_per_second(4e6, 1.0) * 8 / 1e6))

# ---------------------------------------------------------------- E
print("\n--- E. the law's own shape ---")

# linear in rate at fixed density, which is what makes MaxRateForLink exact
ratios = []
for rate in (1e6, 5e6, 13e6, 20e6):
    ratios.append(stream_bytes_per_second(rate, 4.0) / rate)
check(max(ratios) - min(ratios) < 1e-9,
      "cost per sample is independent of rate at a fixed density, so "
      "MaxRateForLink's single probe is exact rather than approximate")

# and MaxRateForLink inverts StreamBytesPerSecond
bad = []
for spe in (1.0, 2.0, 8.0, 64.0, 1000.0):
    r = max_rate_for_link(spe, FAST_ETHERNET)
    if abs(stream_bytes_per_second(r, spe) * 8 - FAST_ETHERNET) > 1.0:
        bad.append(spe)
check(not bad,
      "MaxRateForLink is the exact inverse: feeding its answer back "
      "saturates the link precisely, at every density tested", repr(bad))

# degenerate inputs cannot produce nonsense
check(stream_bytes_per_second(0.0, 1.0) == 0.0,
      "a zero rate costs nothing")
check(stream_bytes_per_second(1e6, 0.5) == stream_bytes_per_second(1e6, 1.0),
      "a density below one edge per sample is clamped, not extrapolated -- "
      "there is no such signal")
check(max_rate_for_link(1.0, 0) == 0.0, "a zero link carries nothing")

# monotonic: sparser is never more expensive
costs = [stream_bytes_per_second(10e6, spe) for spe in (1, 2, 4, 8, 16, 64)]
check(all(costs[i] > costs[i + 1] for i in range(len(costs) - 1)),
      "cost falls strictly as the signal gets sparser, across six densities")

# ---------------------------------------------------------------- F
print("\n--- F. this is guidance, not a clamp ---")

check("MaxRateForLink" in src and "StreamFitsLink" in src,
      "all three helpers exist")
for name in ("StreamBytesPerSecond", "MaxRateForLink", "StreamFitsLink"):
    body = src[src.find(name):src.find(name) + 1200]
    check("throw" not in body,
          "%s throws nothing -- it answers a question, it does not refuse "
          "a capture" % name)
check(const_of(src, "MaxRateHz") == 10000000
      and const_of(src, "MaxPerfRateHz") == 48000000,
      "normal 10 MS/s and Max-Perf TIM4 / 5 request ceiling have explicit bounds; "
      "the M-5 guidance does not prove board capacity")

# ---------------------------------------------------------------- G
print("\n--- G. drift: this mirror TRANSLITERATES, so it must notice edits ---")

import hashlib


def body_of(text, signature):
    at = text.find(signature)
    if at < 0:
        return ""
    start = text.find("{", at)
    depth = 0
    for i in range(start, len(text)):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start:i + 1]
    return ""


def statements(body):
    return [re.sub(r"\s+", " ", p).strip()
            for p in re.split(r"[;{}]", body) if p.strip()]


for sig, name, want_fp, want_n in (
    ("public static double StreamBytesPerSecond", "StreamBytesPerSecond",
     "2d58523b676dc70c", 8),
    ("public static double MaxRateForLink", "MaxRateForLink",
     "17f907a3950bd6e5", 7),
    ("public static bool StreamFitsLink", "StreamFitsLink",
     "bec765e0a6995528", 1),
):
    b = body_of(src, sig)
    st = statements(b)
    got_fp = hashlib.sha256("|".join(st).encode("utf-8")).hexdigest()[:16]
    check(got_fp == want_fp and len(st) == want_n,
          "%s is the C# this mirror transliterates (%d statements, %s)"
          % (name, want_n, want_fp),
          "C# CHANGED: %d statements / %s -- re-derive the Python above, "
          "re-run sections C and D against M-5's measured figures, and only "
          "then re-pin" % (len(st), got_fp))

print("\n" + "=" * 70)
print("PASSED: %d   FAILED: %d" % (PASS, FAIL))
print("=" * 70)
sys.exit(1 if FAIL else 0)
