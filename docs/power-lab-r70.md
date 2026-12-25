# Power Lab — Round 70: isolated example grounds + layout pass

Two owner asks after the clean R69 run (741/0): (1) examples whose
grounds must be isolated were not — every unnamed ground glyph is
the common node 0, so the transformer examples' secondaries were
hard-tied to their primaries; (2) example wiring still jogged and
stepped where a straight run was possible.

## Isolated grounds (XFA, FXB)

The secondary return grounds in both transformer examples are now
named **SGND** — a galvanically isolated reference domain (the
R67 named-ground law: same name = one net via 1 mΩ ties,
different names = separate island datums). The primary grounds
stay unnamed (the deck's node 0). The isolation is now testable:
lift the SGND glyphs and the secondary still works against its
own local reference; short SGND to the primary ground and the
warning fires ("the copper shorts them"). New self-test checks
build both decks and assert the SGND glyphs sit on the `SGND`
net while a primary glyph sits on `0`. Example texts say so.

## Layout pass

Rewritten with every rail on its pin row (straight runs, minimal
corners): OPA/OPF/OPG (shared follower sheet — top rail, input
line and output line are now corner-free; the feedback loop stays
under the chip), OPB (Rf drops land on the output/in- columns),
OPH (vref rises one clean column; the pull-up stands vertical at
the output pin; LED branch straight through), PMOSA (one shared
+12 rail with two taps, the input cap directly under the gate
pin, grounds just below their pins instead of a far row), XFA
(the primary arch is gone; both winding pairs run straight).
One-cell step fixes: BCC/BCF/BDAR/BJCB/MCGA (divider top shifted
one cell so the base/gate wire is straight), PNP (vm2 tip lands
straight on the collector), IGB (collector jog lands on the c
row), TRI (load shifted one cell — MT2 run straight), FXB
(pulse source aligned to the series resistor row). PMOS is
deliberately untouched: its source-lead lane length is pinned
by the Vsd band comment (R65.5).

Safety net: a Python union-find over pin-to-pin wires proves
every rewritten builder has the IDENTICAL net partition and
part set as before (only placements/corners moved), and a
pin-cell collision scan confirms no two components' pins share
a cell. Rendered audits (bends/crossings) improved across the
board: OPA 11→6 bends, XFA 9→5, OPH 9→4, PMOSA crossings 2→0,
OPB 8→2. The remaining micro-steps are structural (the op-amp
out/in- span mismatch, the PMOS b→s loop, PMOS's pinned lane).
