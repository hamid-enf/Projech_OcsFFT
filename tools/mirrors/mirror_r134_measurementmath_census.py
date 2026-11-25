# R134 mirror -- the MeasurementMath orphan census
# Following the money on the R127 note "the FFT-phase refinement is
# the named future step" (for Delay's flat-peak regime) led here:
# MeasurementMath.Delay/Phase -- and Area/Overshoot/Preshoot -- have
# ZERO production callers. The live measure path is
# RunningMeasurements (streaming, per channel); Frequency serves
# DmmAnalysis; Statistics/GateWindow/TopBase serve the scope autoset
# family; Median rides inside Frequency. Polishing the orphans
# (FFT-phase) would be decoy work -- the D-01 disease in mirror
# image. This census is mechanical: a production caller appearing
# for an orphan (or vanishing for a live one) flips it and forces a
# fresh adjudication. Rules: a call is `MeasurementMath.<Name>(`
# outside SelfTest and outside MeasurementMath.cs itself, OR an
# unqualified <Name>( inside MeasurementMath.cs beyond its own
# definition lines (real internal use).
import os
import re

fails = []
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")

LIVE = {  # name -> why it is live (documentation only)
    "Statistics": "scope measure path",
    "GateWindow": "scope measure path",
    "TopBase": "autoset / measures",
    # R654: AN ORPHAN CAME BACK, which is the direction this census was
    # built to notice and the direction it had never once reported. The
    # full auto-set (F2) has to answer "how many periods fit on the
    # screen", and that is Frequency's whole job -- so AutoSetPlan calls
    # it and the orphan web Phase -> Frequency -> Median now has a
    # production root. Median rides inside Frequency, so it is live too:
    # a web is entered at one node, not member by member.
    "Frequency": "the full auto-set's time base (R654/F2)",
    "Median": "inside Frequency, which the auto-set calls (R654/F2)",
}
# The orphan WEB: Phase -> Delay (a self-contained cluster, no
# production root) + three standalones.
# (DmmAnalysis does NOT call Frequency -- it carries its own engine
# under a comment claiming "same engine, one truth", which is a
# prose claim, not a call; the live counter is RunningMeasurements.)
ORPHANS = ("Area", "Delay", "Phase", "Overshoot", "Preshoot",
           "AddMeasurement")


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read(path):
    with open(path, encoding="utf-8-sig") as f:
        return f.read()


mm_path = os.path.join(SRC, "OcsFFT.Core", "Signals", "MeasurementMath.cs")
mm = read(mm_path)

prod_texts = {}
for dp, _dn, fns in os.walk(SRC):
    for fn in fns:
        if fn.endswith(".cs") and "SelfTest" not in dp and fn != "MeasurementMath.cs":
            p = os.path.join(dp, fn)
            prod_texts[os.path.relpath(p, SRC)] = read(p)


def production_callers(name):
    pat = re.compile(r"MeasurementMath\.%s\s*\(" % name)
    return [p for p, t in prod_texts.items() if pat.search(t)]


def internal_uses(name):
    defs = len(re.findall(r"public static [^\n=]*\b%s\s*\(" % name, mm))
    all_calls = len(re.findall(r"\b%s\s*\(" % name, mm))
    return all_calls - defs


for name in sorted(LIVE):
    callers = production_callers(name)
    internal = internal_uses(name)
    check("LIVE: %s has a production consumer (%s)"
          % (name, LIVE[name]),
          len(callers) >= 1 or internal >= 1,
          "files=%s internal=%d" % (callers, internal))

for name in ORPHANS:
    callers = production_callers(name)
    internal = internal_uses(name)
    # Delay's internals: the 4-arg overload calls the 5-arg, and
    # Phase calls Delay -- the orphan pair referencing ITSELF does
    # not constitute a consumer.
    check("ORPHAN (documented, deliberate): %s has no production caller" % name,
          callers == [],
          "callers=%s (internal orphan-web uses=%d)" % (callers, internal))

# every public static of the file is classified (no third bucket)
declared = set(re.findall(
    r"public static [A-Za-z<>\[\]]+ ([A-Z]\w+)\s*\(",
    mm))
classified = set(LIVE) | set(ORPHANS)
check("the census classifies EVERY public static in MeasurementMath.cs",
      declared == classified,
      "declared=%s | unclassified=%s" % (sorted(declared),
                                         sorted(declared - classified)))
check("the orphans carry the honest no-consumer note in their XML docs",
      mm.count("No production consumer as of R134") >= 8,
      "found %d" % mm.count("No production consumer as of R134"))

print()
print("R134 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
