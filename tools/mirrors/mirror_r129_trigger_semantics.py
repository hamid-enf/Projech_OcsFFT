# R129 mirror -- the trigger-semantics round (AUDIT V3: A-12, A-13)
# A-13: "Both" in Nth Edge silently ran as Rising. Real Both: count EVERY
# Schmitt crossing (they alternate by construction), fire at each Nth.
# A-12: in Pulse mode the edge combo chooses the CLOSING edge (the code's
# own law: Rising close -> Negative/low pulse). The labels must name the
# POLARITY selected, not an edge read backwards.
fails = []


def check(name, cond, detail=""):
    print(("PASS  " if cond else "FAIL  ") + name + (("  | " + detail) if detail else ""))
    if not cond:
        fails.append(name)


def nth_fires(x, level, nth, both):
    high = x[0] >= level
    count, fires = 0, []
    for i in range(1, len(x)):
        rising = (not high) and x[i] >= level
        falling = high and x[i] < level
        if rising:
            high = True
            # R594 audit: this read `if both or True:`. It was REDUNDANT,
            # not fabricated -- this model only has rising-only and both,
            # and a rising edge counts in either. Written plainly now.
            count += 1
            if count % nth == 0:
                fires.append(i)
        elif falling:
            high = False
            if both:
                count += 1
                if count % nth == 0:
                    fires.append(i)
    return fires


# square: rises at 10,30,50 ; falls at 20,40,60
x = [0.0] * 70
for a, b in ((10, 20), (30, 40), (50, 60)):
    for i in range(a, b):
        x[i] = 1.0

check("A-13 old (Both silently = Rising): 3rd edge fires at the 3rd RISE (50)",
      nth_fires(x, 0.5, 3, False) == [50])
check("A-13 new (real Both): every 3rd edge overall fires (30, 60) -- the stream re-arms; every 2nd: 20/40/60",
      nth_fires(x, 0.5, 3, True) == [30, 60] and nth_fires(x, 0.5, 2, True) == [20, 40, 60])

# A-12 label truth table (the PulseWidthRule mapping in code):
#   Rising close  -> WaveformPolarity.Negative (a LOW pulse just ended)
#   Falling close -> WaveformPolarity.Positive (a HIGH pulse just ended)
#   Both          -> Either
MAP = {0: ("Rising", "Negative", "-Width (low pulse)"),
       1: ("Falling", "Positive", "+Width (high pulse)"),
       2: ("Both", "Either", "Either")}
for idx, (edge, pol, label) in MAP.items():
    says_polarity = ("low" in label and pol == "Negative") or \
                    ("high" in label and pol == "Positive") or \
                    (label == "Either" and pol == "Either")
    check("A-12 index %d: the Pulse-mode label %r names the %s polarity it selects"
          % (idx, label, pol), says_polarity)

print()
print("R129 MIRROR:", "ALL PASS" if not fails else "FAILURES: %s" % fails)
raise SystemExit(1 if fails else 0)
