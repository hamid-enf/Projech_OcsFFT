# R132 mirror -- the D-01 decoy deletion census (AUDIT V3, section K)
# PulseWidthTrigger and RuntTrigger had ZERO production constructions
# (the live doors are WaveformRuleStream per family) yet kept full
# SelfTest sections and audit attention -- classic decoys. The deletion
# is safe iff: (1) no production file constructs/references them,
# (2) the file's LIVE members (WindowTrigger, EdgeStreamTrigger, and the
# PulseCondition/RuntDirection/WindowEvent enums the UI stores) survive,
# (3) no test/check still names the deleted classes in a way that would
# resurrect or mis-pin them. This census is the executable spec.
import os
import re

fails = []
ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def read_all_cs():
    out = {}
    for dp, _dn, fn in os.walk(SRC):
        for f in fn:
            if f.endswith(".cs"):
                p = os.path.join(dp, f)
                with open(p, encoding="utf-8-sig") as fh:
                    out[os.path.relpath(p, SRC)] = fh.read()
    return out


cs = read_all_cs()
DEAD = ("PulseWidthTrigger", "RuntTrigger")
ALIVE = ("WindowTrigger", "EdgeStreamTrigger", "PulseCondition",
         "RuntDirection", "WindowEvent")

for name in DEAD:
    hits = [p for p, t in cs.items() if re.search(r"\b%s\b" % name, t)]
    check("ABSENT: \\b%s\\b appears in no production or test .cs" % name,
          hits == [], "hits: %s" % hits)

adv = cs.get(os.path.join("OcsFFT.Core", "Signals", "AdvancedTrigger.cs"), "")
for name in ALIVE:
    check("SURVIVES: %s still defined in AdvancedTrigger.cs" % name,
          re.search(r"(class|enum) %s\b" % name, adv) is not None)

# the enums the UI depends on are really still consumed there
scope = cs.get(os.path.join("OcsFFT.App", "Views", "OscilloscopeWindow.xaml.cs"), "")
check("the live doors the enums serve still consume them (UI fields)",
      "_pulseCondition" in scope and "_runtDirection" in scope)
check("EdgeStreamTrigger still constructed by the scope (it was never a decoy)",
      "new EdgeStreamTrigger(" in scope)

# the unified engine that REPLACED the decoys is intact
tc = cs.get(os.path.join("OcsFFT.Core", "Signals", "TriggerCombo.cs"), "")
check("the unified replacement (WaveformRuleStream) intact",
      "class WaveformRuleStream" in tc)

print()
print("R132 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
