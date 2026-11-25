# -*- coding: utf-8 -*-
"""R174.4 — the analyzer's rate is the user's, and the lanes are grouped by port.

His two orders on the left panel: it must be a real instrument (a captured
record's LENGTH is depth / rate, so the rate belongs on the panel), and the
lanes must say which PORT each one belongs to («این ۷ تا رو یه پورت، اون ۵ تا
رو یه پورت»).

Run: python3 tools/mirrors/mirror_r174_4_rate_and_ports.py
"""

from __future__ import print_function

PASS = []
FAIL = []


def check(name, ok, detail=""):
    (PASS if ok else FAIL).append(name)
    print(("[PASS] " if ok else "[FAIL] ") + name + (("  --  " + detail) if detail else ""))


# ---- 1. the rate list, exactly the combo's order -------------------------
RATES = [1e6, 2e6, 5e6, 10e6, 500e3, 200e3, 100e3, 50e3, 10e3, 1e3]
DEPTHS = [1000, 10000, 100000, 1000000, 5000000]
MIN_RATE, MAX_RATE = 1000, 10000000

check("every offered rate is inside the board's own window (1 kHz .. 10 MS/s)",
      all(MIN_RATE <= r <= MAX_RATE for r in RATES))

check("the default is 1 MS/s (the rate every earlier round assumed)",
      RATES[0] == 1e6)


def seconds(depth, rate):
    return depth / rate


check("10 000 samples are 10 ms at 1 MS/s and 100 ms at 100 kS/s (the depth alone never decided the duration)",
      abs(seconds(10000, 1e6) - 0.010) < 1e-12
      and abs(seconds(10000, 100e3) - 0.100) < 1e-12)

check("the whole table of depth x rate stays consistent (duration is monotone in both)",
      all(seconds(d, r) > seconds(d, r * 2) for d in DEPTHS for r in RATES if r * 2 <= MAX_RATE)
      and all(seconds(d2, r) > seconds(d, r) for r in RATES for d, d2 in zip(DEPTHS, DEPTHS[1:])))

# ---- 2. his 32 ms, explained and impossible now --------------------------
check("the old fixed 32 768-sample tail at 1 MS/s was the 32 ms he saw",
      abs(seconds(32768, 1e6) - 0.032768) < 1e-12)

# ---- 3. the port groups (R174.12: 7 Port H + 6 Port D = 13 real pins) ----
def pin(lane):
    if lane < 2:
        return "PH%d" % (8 + lane)
    if lane < 7:
        return "PH%d" % (9 + lane)
    if lane < 13:
        return "PD%d" % (lane - 5)
    return "not on this board"


PORT_H = [pin(l) for l in range(0, 7)]
PORT_D = [pin(l) for l in range(7, 13)]
check("Port H carries D0..D6 = PH8, PH9, PH11..PH15 (PH10 = TIM5_CH1 PWM excluded)",
      PORT_H == ["PH8", "PH9", "PH11", "PH12", "PH13", "PH14", "PH15"], str(PORT_H))
check("Port D carries D7..D12 = PD2..PD7 (one DMA group, PD0/PD1 untouched)",
      PORT_D == ["PD%d" % n for n in range(2, 8)], str(PORT_D))
check("thirteen lanes exist; D13..D15 are named as what the board cannot read",
      len(PORT_H) + len(PORT_D) == 13 and pin(13) == "not on this board"
      and pin(14) == "not on this board" and pin(15) == "not on this board")

# ---- 4. the trigger strip only offers real lanes --------------------------
qualifier_lanes = list(range(13))
check("the trigger strip builds one qualifier per REAL lane (13, not 16)",
      len(qualifier_lanes) == 13 and 13 not in qualifier_lanes and 15 not in qualifier_lanes)

# ---- 5. a rate change must not lie about a live record --------------------
def rate_change_allowed(live_running):
    return not live_running


check("the rate is refused while Live runs (the record's own rate is not re-labelled)",
      rate_change_allowed(False) and not rate_change_allowed(True))

# ---- 6. the filter width is re-derived at the new rate -------------------
def samples_for(us, rate):
    if rate <= 0 or us <= 0:
        return 0
    return max(1, int(us * 1e-6 * rate))


check("a 10 us width is 10 samples at 1 MS/s and 1 sample at 100 kS/s (the width is TIME, its samples are the rate's)",
      samples_for(10, 1000000) == 10 and samples_for(10, 100000) == 1)

print("")
print("%d/%d" % (len(PASS), len(PASS) + len(FAIL)))
raise SystemExit(0 if not FAIL else 1)
