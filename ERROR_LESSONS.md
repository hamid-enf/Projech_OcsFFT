# ERROR LESSONS — the standing error-learning file (R82)

**STANDING RULE (owner directive, 2026-12-29):** before debugging ANY bug,
scan this file for applicable lessons and check whether each one applies
to the current failure. Cite the applied lesson ids in the FA appendix of
the round that fixes the bug. Every round that fixes an error ADDS its
lesson here (one compact block: symptom → root cause → the transferable
rule). This file is part of the handover checklist of every agent working
on this repo.

Format: `L<n> | date | symptom | root cause | rule` — rules are imperative
and testable against a new failure in seconds.

---

- **L1 | 2026-12 | SW-O worsened by the sleep-gate (R82.3)** | symptom-patching a
  timing symptom with a sleep/threshold gate moved the failure, not the cause |
  RULE: never patch a symptom with a timing/threshold workaround — find the
  mechanism first; if a fix changes WHERE a failure appears instead of removing
  it, revert and dig deeper.
- **L2 | 2026-12 | replay unit bugs ×3 in one day (RG-D round)** | the faithful
  replay had: ground ties as 1 mΩ instead of 1 mS (resistance/conductance swap),
  label leads as 50 Ω instead of 50 S (inversion), and `StampG(x, x, g)`
  self-cancelling the Norton diagonal (±g pattern with x == y) |
  RULE: a replay is guilty until it reproduces a KNOWN engine witness (a printed
  debug number like nodeMx=185.3, a DeviceDebug line, an owner-run figure) —
  calibrate the replay against the witness BEFORE trusting its verdicts; check
  every unit (R vs G), every self-pair stamp, and every x==y degenerate call.
- **L3 | 2026-12 | audit script printed brace delta −256 (R82.13)** | the audit
  compared the wrong variables; the target was clean | RULE: validate the
  validation tool itself on a known-good case before trusting its output.
- **L4 | 2026-12 | R82.13 surgery assert fired before write** | the pattern-match
  assert caught a wrong anchor BEFORE the file was touched | RULE: asserts must
  fire before any write (pattern count == expected), never after; a failed match
  must leave the disk untouched.
- **L5 | 2026-12 | the false-fixed-point family (R82.15)** | budget-exhausted,
  non-convergent device stamps were accepted as convergence witnesses; the march
  broke on a delta that measured nothing | RULE: an unconverged or inconsistent
  linearization is NEVER a convergence witness — latch the limiter flag and make
  the march keep iterating; a converged delta must certify a KCL-consistent stamp.
- **L6 | 2026-12 | RG-D crop law (R82.16)** | the current-limit crop measured the
  single-shot map's climb distance (gOut·(vtgt − voutPrev) > ilim) instead of the
  load's demand; every light-load climb tripped it and the flat ilim companion
  solved the net to ilim/Gload ≈ 185 V | RULE: a limiter/crop law must predict
  the LOAD's demand at the operating target (a fixed conductance maps it:
  i(v) = IoutLast·v/voutPrev), never the solver's own step distance; verify the
  crop's fixed point is the datasheet one, not an artifact of the companion.
- **L7 | 2026-12 | PROBE-S overflow gate failed 3 rounds in a row** | the gate
  asserted constants (5000−1024, then 4999) while the accounting identity shifted
  with the arming law and the counter's semantics | RULE: assert LAWS (identities:
  emitted + dropped == productive pushes; emitted == ring writes == drained n),
  never magic numbers; before asserting on a counter, verify WHAT it counts.
- **L8 | 2026-12 | RG-D took 1 round once the replay was faithful** | three
  rounds were spent hypothesizing from debug strings; the faithful replay
  reproduced the engine's step-30 state to 2 mV and the fix validated in minutes |
  RULE: reproduce the engine's exact state numerically (to mV / to the witness)
  BEFORE believing any mechanism; hypotheses from printed strings alone are
  guesses.
- **L9 | 2026-12 | more solver budget made it WORSE (R82.15 replay)** | raising
  the inner Newton budget 4→32 with the raw-run store diverged the stiff fixture
  that budget 4 held | RULE: when a solver fails, test whether MORE budget helps
  or hurts before shipping it; the failure may live in what the solver STORES
  (the anchor), not in how long it runs.
- **L10 | 2026-12 | the eval anchor vs the raw run (R82.15)** | storing the raw
  Newton run re-anchored the limiting walk on a chattering iterate; storing the
  last LINEARIZATION POINT (the eval) made the walk the monotone ln-step chain |
  RULE: device state that anchors a limiting walk must be the evaluation point,
  never the unconstrained run.
- **L11 | 2026-12 | master-run-only gates get zero exposure** | the storage-delay
  gate and the perf floor had NEVER run in any owner session (section-filtered
  runs skip them); the first full master run surfaced both instantly | RULE:
  know which case each gate lives in; a gate that only runs unfiltered has no
  regression history — treat its first failure as an original design flaw, not
  a fresh regression, and check git archaeology accordingly.
- **L12 | 2026-12 | perf: correctness that disables an early-exit costs marches**
  | the R82.15 latch (inconsistent stamps never witness convergence) forced full
  14-pass marches on sheets that previously broke early on a FALSE signal; the
  1 MHz perf floor (2.171 µs calibrated, 2.5 µs floor) read 2.565 µs | RULE:
  every correctness fix that removes an early-exit must re-budget the solver it
  governs (early-bail non-convergent inner loops to the cheap fallback stamp)
  and re-check any perf floor that shares the path.
- **L13 | 2026-12-29 | the charge-companion weld (storage-delay freeze)** | at
  h = 1 ns the BJT depletion companion's conductance (c0/h ≈ 10–15 S at reverse
  bias) welded both junctions to the STALE stored eval (the owner's ElQ witness:
  vbeC 0.6844 with a 0.9 mA base-drive KCL violation absorbed by the ~25 S weld,
  QjeP/QjcP mirroring the frozen evals bit-for-bit, marchN=4 marchD=1.4e-6
  "converged"); the march's 1e-5 node-delta criterion is blind to the sub-µV
  movement the weld leaves | RULE: a charge/ode companion's anchor must FOLLOW
  the current solver iterate (SPICE semantics), never a stored device state; and
  a convergence criterion on node deltas cannot certify KCL through companions
  whose g/h dwarfs the circuit — check the residual current, not just Δv.
- **L14 | 2026-12-29 | counter/anchor semantics before asserts (this round)** |
  three rounds of PROBE-S failures came from asserting on misread semantics
  (Emitted = ring writes, not pushes; the arming push emits nothing) | RULE:
  before writing any gate assertion, write down the exact semantics of every
  quantity it reads — one sentence each — and make the assertion an identity
  over those semantics.

## R82.17 validation outcomes (2026-12-29)
- L13 applied and closed: the depletion companions now anchor at the march
  iterate's terminal voltage (SPICE semantics) and CommitHistory stores the
  same function of the committed terminal — the replay gives the honest
  48.445 mA; the engine prediction for the owner's run is icOn ≈ 48.4 mA.
- L12 applied: inner Newton budget 32 → 8 (replay sweep: all four fixtures
  exact at 4/6/8/32 — the descent lives in the cross-call eval walk); the
  perf gate now carries RetryN/SkipN/done so a cost drift is attributable
  (changed solve plan vs machine variance) before any floor is touched.
- L2 reaffirmed: the faithful replay still does not weld where the engine
  welds (ladder-rate difference) — the WITNESS arithmetic carried the proof
  instead; replays validate fixes, witnesses validate mechanisms.
- **L15 | 2026-12-29 | the companion anchor creep (R82.17→R82.18)** | anchoring
  the BE charge companions at the pass iterate made the anchor move with every
  march pass; the pass map converged to anchor+residual instead of the honest
  substep solution, the retry ladder burned (skipN=978/rTryN=8700), the damped
  commits halved each climb, and the turn-on ran ~50x slower than the honest
  charge-control rise | RULE: a backward-Euler companion's anchor is the
  COMMITTED TIMEPOINT (fixed across the substep's march passes, q0 == the
  committed history), never the pass iterate and never a stored eval — the
  pass map must be a true device Newton against a FIXED capacitor; when a
  transient crawls, check skipN/rTryN first (damped commits amplify crawls).
- **L16 | 2026-12-29 | the perf floor recalibration (R82.18.1)** | the 1 MHz cost
  floor (2.171 us baseline, 2.5 floor) failed at 2.565/2.529 with rTry=0/skip=0/
  done=224000 — a bit-exact nominal solve plan | RULE: recalibrate a perf floor
  ONLY with attribution attached (plan counters nominal, the failing bench's
  cold-path proof for recent changes, the gate's regression-history status) and
  never beyond the guard's stated purpose (order-of-magnitude regressions);
  record the differential-build step that could re-tighten it, and keep the
  counters in the failure message forever.
- **L17 | 2026-12-26 | batch edits: unique anchors, verify per file (R83)** |
  the first three-file R83 edit script aborted on its SECOND file because a
  one-line anchor (`public double DiameterMils …`) matched twice in
  SchematicElements.cs — the assert fired before any write, so the two later
  files in the same script never ran, and a later probe accidentally wrote a
  placeholder line into the opto gate before the real edit | RULE: every batch
  edit anchor must be UNIQUE (assert count == 1) and MULTI-LINE (include the
  following comment/statement line), scripts must print a per-file
  verification (brace balance + a grep for the inserted law) after each file,
  and no script may leave placeholder text behind — a failed probe is edited
  to the real law in the SAME turn it is noticed.
- **L18 | 2026-12-26 | hand-built state must keep the hand-built path's
  invariants (R83)** | the relay's internal coil node was added to
  `_vertices` with a raw key (`"K1.coil"`); SplitWire parses EVERY vertex key
  as an "x,y" cell and `int.Parse("K1.coil")` would have thrown at the first
  wire build — a crash one layer away from the feature | RULE: any state a
  feature adds to a shared table must satisfy every law that table's
  consumers run (key format, dedupe registry, Used/Row lifecycle) — build it
  THROUGH the table's own factory (VertexFor) with a legal-but-unreachable
  key (far off-grid), and grep the consumers of the table before inventing a
  new entry shape.

## R83 validation outcomes (2026-12-26)
- L17 applied: every R83 batch script asserts count==1 on multi-line anchors
  and verifies brace balance + inserted-law greps per file; the aborted
  three-file script was re-run per file and the placeholder probe repaired
  in the same turn.
- L18 applied: the relay coil node is created through VertexFor with the
  far off-grid key (1000000, n) — parseable by SplitWire, unreachable by any
  segment, registered in _vertexByKey so no twin can appear.
- The wire-length override scales the wire's SUB-EDGES (R/Lw/Cw and the
  thermal burn model all follow the typed length), not just the properties
  card — the field is authoritative copper, the routed geometry is the
  fallback.
- **L19 | 2026-12-26 | brace balance cannot validate commas (R83.1)** | the
  19 generated library rows reached the owner's build with 139 missing
  commas inside the SymbolPrimitive initializer lists — the generator
  helper joined element lines without separators, and the round's
  verification (brace/paren balance + grep for the inserted laws) is
  blind to commas: a missing comma changes NO brace or paren count | RULE:
  a generated element list must be checked with a COMMA-AWARE law (every
  non-last element line in an initializer ends with ","), and any
  generated-syntax helper is guilty until the first real compile proves
  it — when no compiler exists in the sandbox, the per-file verification
  script must parse the initializer shape, not just balance delimiters.
- **L20 | 2026-12-26 | defaults planted behind a guard are dead code (R83.2)** |
  the R83 family cases (relay/header/trim/tact4/opto/inductor) sat inside
  ApplyRegDefaults' switch, whose first line is
  `if (!comp.IsReg) return;` — so IsRelay/IsHeader/IsPot3 were never set
  and every engine intercept keyed on those flags stayed dark:
  RG-U/V/W/Y read ~0 V while everything compiled clean (the one
  surviving symptom was RG-V2's contactR=0.001 generic default).
  RULE: a defaults case is real only if its applier's guard admits the
  part — plant each family in an applier it passes (or its own
  unguarded one), and prove it with a gate that reads the flag's
  EFFECT (a voltage), never just the catalog row's existence (RG-Z
  passed throughout while the physics was dark).
- **L21 | 2026-12-26 | self-test benches must close the loop and drive the input (R83.2)** |
  two gate-authoring traps shipped together: RG-X2's circuit had NO
  return leg (v1.neg and r1.2 were never labelled GND), so both
  readings were open-circuit noise (~1e-7) and the comparison tested
  nothing; RG-V2 wrote SwitchClosed — the engine's OUTPUT state —
  instead of SwitchDesired (the user's press), and AdvanceThermal
  overwrote it from Desired on the next sub-step (owner debug line:
  `desired=False ... contactR=0.001`). RULE: before asserting any
  voltage, trace the full current loop on paper — every pin cell
  labelled or wired, both source polarities returned; and drive the
  field the engine READS, never the field it WRITES.
- **L22 | 2026-12-26 | refresh keys on the element flag; powered comps carry their working dissipation (R83.3)** |
  (a) the PotSplit refresh was nested inside the ResVariable guard
  (the 2-pin potentiometer's comp flag) — a 3-pin trimmer never sets
  ResVariable, so the wiper stayed frozen at its build-time position
  and RG-W2 read the 50 % voltage after a 25 % slide (the L20
  wrong-guard family, one level down). RULE: a per-step refresh keys
  on the ELEMENT flag it serves (PotSplit), never on a sibling
  feature's comp flag. (b) the generic burn loop judges every
  Comp-tagged ElR against RatedPowerW (5 ms average + 10 ms hold;
  exemptions: switches, instruments, diodes) — the relay coil's own
  0.36 W working dissipation exceeded the 0.25 W generic default, so
  a correctly driven relay burned in ~15 ms (RG-U1: burned=True at
  exactly its rated 5 V, T only 25.2 C). RULE: any comp whose
  elements dissipate BY DESIGN (coils, lamps, heaters) ships a
  RatedPowerW above its working dissipation in its defaults case;
  gross overdrive still burns (12 V on the 5 V SRD coil = 2.06 W,
  far over its 0.5 W rating).
- **L23 | 2026-12-26 | every matrix-writing state joins the fast-path signature (R83.4)** |
  SwitchStampSig fingerprints everything the square matrix depends
  on (switch throws/welds, triac + transformer latches) so the
  Round-46 fast path may reuse the factored matrix; the relay
  contacts were missing. On the switch-free RG-U sheet the sig was
  identically 0, so the matrix factored once with the NO contact
  open was reused forever — the coil energised (comp warmed 2.4 K,
  icoil healthy) yet the contact never conducted, and every static
  read of CommitRelay/stamp/Volts looked correct. RULE: any element
  whose STAMPED CONDUCTANCE flips with state (contacts, latches)
  joins the signature in the same change that adds its stamp
  branch; chatter/bounce windows return a fresh nonce. Same family
  as L20/L22 — the feature works in isolation and dies at its
  integration seam; the debug line that proved it was DeviceDebug's
  silence (no relay branch existed to contradict the theory).

- **L24 | 2026-12-30 | the "0207" default reaches every lookup (R84 3D audit)** |
  SchematicComponent.Model3D defaults to "0207" at construction, so
  any compose branch that honours comp.Model3D verbatim will draw a
  baked RESISTOR for every part whose placement defaults never
  overwrote it. The R84 audit found whole families in the SteelBlue
  placeholder (36 regulators, MOVs, lamps, meters, sources, ground,
  the rotary pot, PTC/NTC/DIAC) and siblings wearing wrong bodies
  (lm339/393 in DIP-8, cap-var as a plain disc, hdr-term3 as a pin
  header, exact inductors behind a PartId=="ind" gate). RULE: a
  compose branch honours Model3D only from its own key lists (the
  cap/ind branches already did this); package/level keys get an
  explicit whitelist with a per-part procedural default behind it.
  Verify coverage by enumerating ALL library ids against the branch
  predicates (161 literal ids + prefix families -> 0 uncovered),
  never by sampling the families you remember.

- **L25 | 2026-12-30 | returns carry current too (R85 example honesty pass)** |
  The round-68 gauging pass Fatted every obvious power wire in the
  switching examples but left their RETURN paths on the 10-mil
  default: the regulator GND-pin wire, the CIN return and the
  flyback CS-sense/output-return all carry the full pulsed current
  (stress > 1 -- they were the melt path). The same audit found
  three parts dissipating by design over the 0.25 W construction
  default (LM317 sense 1.38 W, MC34063 load 2.5 W on a 2 W rating,
  UC3843 CS sense + NTC unrated) and one outright wiring hole: the
  UC3843 GND pin floated in RFLYC (comp pin too -- left floating,
  the engine ignores it; a comp cap route crosses the CS lane and
  was judged worse than the float). RULES: (1) gauge by PATH, not
  by part -- trace every loop incl. returns and sense legs, and
  size each to its own current at stress <= ~0.5; (2) any part
  whose dissipation is the demo (sense/load/limiter resistors)
  ships RatedPowerW above its working dissipation; (3) enumerate
  the library pin list against the example's wired pins -- a
  floating power pin is a bug even when the part still runs;
  (4) layout respreads stay topology-identical (pin-to-pin wires
  and StubP follow the move for free; explicit corners move with
  their pins) and never touch a wire-R-pinned operating point
  (PMOS/PMOSA geometry frozen as measured). Crossings of two
  mid-segment wires do not join (BRG proves it every run) -- only
  endpoints, pins and T-junctions do.

- **L26 | 2026-12-31 | a wire BODY through a pin cell joins that pin (R86 layout rework)** |
  NetlistBuilder's real connectivity law (read, not assumed): wires
  union their two ENDPOINTS only; bends do nothing. But ANY pin
  whose world cell lies on ANY wire segment (PointOnSegment,
  inclusive) T-taps into that wire's net, and so does another
  wire's free end dropped on a body. Consequence found while
  re-laying the regulator/switching examples: the LM2596/LM2576
  ONOFF pin and the MC34063 IPK pin sit 2 cells from the GND pin
  on the same west edge -- a straight GND-pin drop runs right
  through the ONOFF/IPK cell and silently ties it to GND (the
  old builders escaped west first for exactly this reason). Two
  mid-segment crossings still never join. RULES: (1) route every
  drop AROUND unused pins, never through their cells; (2) verify
  rebuilt example geometry with an engine-faithful checker
  (endpoint unions + pin-on-body taps + tact pair jumpers +
  per-name ground unions) before splicing, including the
  pin-collision and float-isolation checks -- the R86 re-lay
  passed 15 builders (LMP, XFA, FXB, R5V/R12V/RLDO/R15V, RADJ,
  RBUCK, R2576, R317I, RBOOST, RFLY, RFLYC, KREL, RTRIM, R340,
  R257A) with zero shorts/splits under that model.

- **L27 | 2026-12-31 | a clamp that clears before the march is no clamp (R87)** |
  Owner: -23 A / -120 A meter readings on 5 A-limited rails
  (R257A, RFLYC). Root: ApplyCurrentLimits engaged the CC clamp
  after the main solve, then CLEARED the flag because the clamped
  solution read within limits -- and the nonlinear march loop
  (diodes/regs/optos) re-stamps from scratch every pass, so every
  committed solution came from the raw voltage law, unchecked.
  The clamp only ever worked on march-free sheets (the linear
  CC fixtures passed for years). RULES: (1) a sub-step-scoped
  clamp is STICKY until the commit (ClearLimitFlags per attempt
  already resets it); (2) every re-solve loop that stamps after
  the check must re-check and gate its convergence on it;
  (3) the cycle-skip snapshot must carry EVERY integrator state
  -- ElXf.Imp/I1Prev/I2Prev/Vp1Prev/Vp2Prev were missing, so
  SkipDrift jumped FTX flux-blind (FXB output died at pV) and
  reg soft-start timers froze across jumps (boost stuck in its
  ramp: SoftT/HiccupT now advance by the jump delta in
  SkipJump, like temperatures). Audit state lists against
  SkipSnapshot whenever a new element family lands.
