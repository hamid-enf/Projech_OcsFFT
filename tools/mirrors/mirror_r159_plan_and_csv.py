#!/usr/bin/env python3
"""R159 mirror — the plan document, the raw-record CSV, the resume slots.

Transcribed from:
  Core/Signals/RackPlanText.cs     (Describe / CcrOf)
  Core/Capture/LogicCsvExport.cs   (SaveRunLength / SaveSamples / StrideFor)

The laws:
  1. the CCR in the plan is the solver's law: round(duty/100 * (ARR+1)),
     with an N output inverted (period - high)
  2. the document names every timer's PSC/ARR and every pin's duty/CCR, plus
     the pattern size and the dead time when they exist
  3. the run-length CSV is LOSSLESS: the first sample + one row per change
  4. the uniform grid honours its stride and always carries the last sample
  5. StrideFor keeps a deep record near the row budget
  6. the document is deterministic (no locale, no clock)
"""
import sys

passed = 0
failed = 0


def law(n, title, ok, why=""):
    global passed, failed
    if ok:
        passed += 1
        print("PASS  %s" % title)
    else:
        failed += 1
        print("FAIL  %s%s" % (title, ("  [" + why + "]") if why else ""))


# ------------------------------------------------------------ the plan law
def ccr_of(duty_percent, arr, negative=False):
    fraction = min(1.0, max(0.0, duty_percent / 100.0))
    period = arr + 1
    high = int(fraction * period + 0.5)
    high = min(period, max(0, high))
    return period - high if negative else high


def describe(groups, timer_hz, title=""):
    out = ["ENF PWM RACK PLAN"]
    if title:
        out.append("title: " + title)
    out.append("timer clock: %s MHz" % ("%.3f" % (timer_hz / 1e6)).rstrip("0").rstrip("."))
    timers = 0
    rows = 0
    for g in groups:
        timers += 1
        out.append("")
        head = "TIM%d  target %s Hz" % (g["timer"], ("%.3f" % g["target"]).rstrip("0").rstrip("."))
        if g.get("refused"):
            head += "  REFUSED: " + g.get("refusal", "the clock cannot make this frequency.")
        else:
            head += ("  PSC %d  ARR %d  actual %s Hz  error %s ppm"
                     % (g["psc"], g["arr"], ("%.4f" % g["actual"]).rstrip("0").rstrip("."),
                        ("%.3f" % g["ppm"]).rstrip("0").rstrip(".")))
        out.append(head)
        for r in g["rows"]:
            rows += 1
            line = "  %-6s CH%d%s  duty %s %%  CCR %d" % (
                r["pin"], r["channel"], "N" if r.get("negative") else " ",
                ("%.3f" % r["duty"]).rstrip("0").rstrip("."),
                ccr_of(r["duty"], g["arr"], r.get("negative", False)))
            if r.get("invert"):
                line += "  invert"
            if not r.get("enabled", True):
                line += "  DISABLED"
            if r.get("pattern", 0) > 0:
                line += "  pattern %d pts" % r["pattern"]
            if r.get("dead", 0) > 0:
                line += "  dead %s ns" % ("%.1f" % r["dead"]).rstrip("0").rstrip(".")
            out.append(line)
    out.append("")
    out.append("total: %d timer(s), %d output(s)" % (timers, rows))
    return "\n".join(out) + "\n"


print("R159 — the plan document and the raw-record CSV\n")

law(1, "the plan's CCR is the solver's law: 7.5 % of ARR 14999 is 1125",
    ccr_of(7.5, 14999) == 1125, str(ccr_of(7.5, 14999)))
law(2, "50 % is 7500 either way; an N output inverts (15000 - 7500 = 7500)",
    ccr_of(50, 14999) == 7500 and ccr_of(50, 14999, True) == 7500)
law(3, "an asymmetric duty on an N inverts the reference (25 % -> 75 % high on main)",
    ccr_of(25, 14999) == 3750 and ccr_of(25, 14999, True) == 11250,
    "%d / %d" % (ccr_of(25, 14999), ccr_of(25, 14999, True)))
law(4, "100 % is the whole period (15000) and 0 % is zero",
    ccr_of(100, 14999) == 15000 and ccr_of(0, 14999) == 0)
law(5, "out-of-range duties clamp instead of wrapping",
    ccr_of(-20, 14999) == 0 and ccr_of(250, 14999) == 15000)

group = {"timer": 16, "target": 16000, "psc": 0, "arr": 14999,
         "actual": 16000, "ppm": 0,
         "rows": [{"pin": "PB8", "channel": 1, "duty": 7.5},
                  {"pin": "PB9", "channel": 1, "duty": 50, "negative": True,
                   "invert": True, "pattern": 1024, "dead": 500}]}
doc = describe([group], 240000000.0, "self-test rack")
law(6, "the document carries PSC/ARR per timer",
    "PSC 0  ARR 14999" in doc)
law(7, "and CCR per pin", "CCR 1125" in doc and "CCR 7500" in doc)
law(8, "and the pattern size and dead time when they exist",
    "pattern 1024 pts" in doc and "dead 500 ns" in doc)
law(9, "the N channel is named as such", "CH1N" in doc)
law(10, "the totals line counts timers and outputs",
    "total: 1 timer(s), 2 output(s)" in doc)
law(11, "the document is deterministic (two runs are identical)",
    describe([group], 240000000.0, "self-test rack") == doc)


# --------------------------------------------------------------- the CSV
def run_length_words(words):
    rows = [(0, words[0])]
    previous = words[0]
    for i in range(1, len(words)):
        if words[i] != previous:
            rows.append((i, words[i]))
            previous = words[i]
    return rows


def grid_rows(count, stride):
    rows = list(range(0, count, stride))
    last = count - 1
    if last >= 0 and last % stride != 0:
        rows.append(last)
    return rows


def stride_for(count, max_rows):
    if max_rows < 2:
        max_rows = 2
    if count <= max_rows:
        return 1
    return -(-count // max_rows)


print()
words = [0] * 50 + [1] * 50 + [0] * 50 + [1] * 50
rl = run_length_words(words)
law(12, "the run-length CSV is lossless: the first sample + one row per change",
    len(rl) == 4 and [r[0] for r in rl] == [0, 50, 100, 150], str(rl))
law(13, "every row carries the sample index and the bus word",
    all(isinstance(a, int) and isinstance(b, int) for a, b in rl))
law(14, "the uniform grid honours the stride and appends the last sample",
    grid_rows(200, 50) == [0, 50, 100, 150, 199], str(grid_rows(200, 50)))
law(15, "a last sample that IS on the grid is not written twice",
    grid_rows(201, 25)[-1] == 200 and len(grid_rows(201, 25)) == 9,
    str(grid_rows(201, 25)[-3:]))
law(16, "StrideFor keeps a 5 M-sample record near the 200 k row budget",
    stride_for(5000000, 200000) == 25, str(stride_for(5000000, 200000)))
law(17, "a short record needs no decimation",
    stride_for(1000, 200000) == 1 and stride_for(5000, 200000) == 1)

print("\n%d passed, %d failed" % (passed, failed))
sys.exit(0 if failed == 0 else 1)
