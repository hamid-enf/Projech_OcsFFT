# -*- coding: utf-8 -*-
"""R629 (C37) -- the frequency cell no longer dies on a fast timebase.

R592 MEASURED the defect: AdaptStaleReference asks `drives = rmax >=
mid+band && rmin <= mid-band` over the record window, and a window
shorter than one cycle cannot reach both rails however healthy the
signal is. The rebuild that followed zeroed _crossingCount, which
FrequencyHz needs two of; because the cadence counts SAMPLES, a fast
rate reached the next check long before two crossings could accumulate.
A 50 Hz sine at 1 MS/s on 1 ms/div blanked every tick for eight seconds.

This mirror runs the SAME model twice -- once with the R592 algorithm
and once with the R629 one -- so the fix is measured against the defect
rather than asserted, and it pins both rules in the C# source.
"""
import io, math, os, sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
R592 = os.path.join(ROOT, "tools", "mirrors", "mirror_r592_lowrate_frequency.py")
CS = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core",
                  "Signals", "RunningMeasurements.cs")

laws = []
def law(ok, name, detail=""):
    laws.append((bool(ok), name, detail))

# ---- the model, borrowed verbatim from the mirror that measured it ----
src = io.open(R592, encoding="utf-8").read()
ns = {}
exec(compile(src[:src.index('print("=" * 70)')], "r592-model", "exec"), ns)
Running, run_case = ns["Running"], ns["run_case"]


def install(fixed):
    """R592's adaptation, or R629's. Everything else is untouched."""
    def _adapt(self):
        if self.rec_window <= 0 or not self.ref_has or not self.record:
            return
        rmin, rmax = min(self.record), max(self.record)
        if rmax <= rmin:
            return
        ref_vpp = self.ref_max - self.ref_min
        if ref_vpp <= 0:
            self._rebuild(rmin, rmax)
            return
        mid = 0.5 * (self.ref_min + self.ref_max)
        band = 0.05 * ref_vpp
        drives = rmax >= mid + band and rmin <= mid - band
        have_pace = len(self.crossings) >= 2
        pace_stale = False
        if have_pace:
            med = self.median_interval()
            if med > 0 and self.samples_since_up > 3.0 * med:
                pace_stale = True
        if not fixed:
            if (not drives) or pace_stale:
                self._rebuild(rmin, rmax)
            return
        watched = (len(self.crossings) == 0
                   or self.samples_since_up <= self.rec_window)
        if pace_stale or ((not have_pace) and watched and (not drives)):
            self._rebuild(rmin, rmax)
    Running._adapt = _adapt


def sweep(fixed):
    install(fixed)
    out = {}
    for label, sig, rate, spd, secs in (
            ("healthy", 50.0, 925.0, 0.100, 6.0),
            ("925", 50.0, 925.0, 0.001, 6.0),
            ("3700", 50.0, 3700.0, 0.001, 6.0),
            ("1M", 50.0, 1.0e6, 0.001, 2.0)):
        r, rb, win = run_case(sig, rate, spd, seconds=secs)
        out[label] = (sum(1 for x in r if x == 0.0), len(r),
                      sum(1 for x in r if abs(x - sig) < 1.0), rb)
    return out


def dies(fixed, die_at=3.0, seconds=6.0, rate=925.0, spd=0.100):
    install(fixed)
    m = Running(int(math.ceil(rate * 10.0 * spd)))
    tick = max(1, int(rate * 0.05))
    after = []
    for i in range(int(rate * seconds)):
        t = i / rate
        m.add(0.0 if t >= die_at else math.sin(2 * math.pi * 50.0 * t))
        if i % tick == 0 and t > 4.0:
            after.append(m.frequency_hz(rate))
    return after


def shrinks(fixed, rate=925.0, spd=0.100):
    install(fixed)
    m = Running(int(math.ceil(rate * 10.0 * spd)))
    for i in range(int(rate * 8)):
        t = i / rate
        m.add((1.0 if t < 4.0 else 0.04) * math.sin(2 * math.pi * 50.0 * t))
    return m.frequency_hz(rate)


old, new = sweep(False), sweep(True)

# ---- the defect is still reproducible with the OLD rule --------------
law(old["1M"][0] == old["1M"][1] and old["1M"][2] == 0,
    "R592's algorithm still blanks EVERY tick at 1 MS/s -- the defect is "
    "measured here, not remembered",
    "blank %d/%d, good %d, rebuilds %d" % old["1M"])
law(old["925"][0] > 0 or old["3700"][0] > 0,
    "and it blanks at the slower rates too, just less often",
    "925 blank %d, 3700 blank %d" % (old["925"][0], old["3700"][0]))

# ---- and gone with the new one ---------------------------------------
law(new["1M"][0] == 0 and new["1M"][2] == new["1M"][1],
    "R629: at 1 MS/s on 1 ms/div every tick now reads the true 50 Hz",
    "blank %d/%d, good %d, rebuilds %d" % new["1M"])
law(new["925"][0] == 0 and new["3700"][0] == 0,
    "R629: the slower rates blank not at all",
    "925 %d/%d, 3700 %d/%d" % (new["925"][0], new["925"][1],
                               new["3700"][0], new["3700"][1]))
law(new["1M"][3] < old["1M"][3],
    "R629: and it stops churning the reference",
    "rebuilds %d -> %d" % (old["1M"][3], new["1M"][3]))
law(new["healthy"] == old["healthy"] and new["healthy"][0] == 0
    and new["healthy"][3] == 0,
    "R629 changes NOTHING for a window that already spanned the signal",
    "healthy %s" % (new["healthy"],))

# ---- and it did not sell the staleness detector to buy this ----------
law(all(v == 0.0 for v in dies(True)) and len(dies(True)) > 0,
    "R629: a signal that truly stops still blanks -- paceStale is "
    "deliberately left as the only amplitude-independent way to end an epoch",
    "%d readings after death, all zero" % len(dies(True)))
law(abs(shrinks(True) - 50.0) < 1.0,
    "R629: a signal that shrinks 25x while alive still re-references and "
    "keeps reading, because its up-crossings keep landing inside the window",
    "%.2f Hz" % shrinks(True))

# ---- the C# really implements both rules -----------------------------
cs = io.open(CS, encoding="utf-8-sig", newline="").read()
law("bool havePace = _crossingCount >= 2;" in cs,
    "rule 1 exists: having a measured pace is a named condition")
law("paceStale || (!havePace && windowWatchedItDrive && !drives)" in cs,
    "rule 1 bites: with a measured pace, the amplitude proxy cannot rebuild")
law("_samplesSinceUp <= (double)RecordCount()" in cs,
    "rule 2 exists: the proxy may only condemn what the record window watched")
law("_crossingCount == 0" in cs and "windowWatchedItDrive" in cs,
    "rule 2's one exception is explicit: nothing has ever driven it")
law("if (rmax <= rmin) return;" in cs,
    "the flat-window early return is untouched -- silence still belongs to "
    "the R275 guard, not to a rebuild")

bad = [(n, d) for ok, n, d in laws if not ok]
for n, d in bad:
    print("  [FAIL] " + n + (" -- " + d if d else ""))
for ok, n, d in laws:
    if ok:
        print("  [PASS] " + n + (" -- " + d if d else ""))
print("mirror_r629_c37_frequency_cell: %d/%d laws hold"
      % (len(laws) - len(bad), len(laws)))
sys.exit(1 if bad else 0)
