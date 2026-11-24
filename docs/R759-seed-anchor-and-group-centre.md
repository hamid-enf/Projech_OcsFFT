# R759 — The two Round-1 regressions the self-test caught

The 8,099/2 run named exactly two failures, both in
`App/SelfTest/NativeChartingTests.cs` (`SharedAdcMirrorPhase`, R595/C38):

* `:785` "repeated UI deskew snapshots preserve the acquisition-group centre;
  only a real knob change moves the trace"
* `:787` "mirror history uses first retained epoch and integrated rate, not
  absolute wire index or newest-rate multiplied by total count"

Both are **regressions introduced by Round 1**, not outdated expectations.
The Round-1 rewrite reason was right; two of its expressions were wrong.

---

## Defect 1 — `MirrorXLocked` applied only the UI KNOB, not the group centre

`SetLineSkew` is the knob path:

```csharp
shift = tSkewSeconds - _lineUserSkewSeconds[line];
_lineUserSkewSeconds[line] = tSkewSeconds;   // the KNOB alone
_lineSkewSeconds[line] += shift;             // KNOB + group centre
```

The feed carries `xOffset = di.XOffsetSeconds[ch] + groupCentreR634`
(`OscilloscopeWindow.xaml.cs:14585`) into `tSkewSeconds`, and the feed writes
`_lineSkewSeconds[line] = tSkewSeconds` at the end of `FeedStreamMirror`. So
`_lineSkewSeconds` is the sample's true instant offset and
`_lineUserSkewSeconds` is only the operator knob.

Round 1 wrote `ApplyUserOffset(axisSeconds, _lineUserSkewSeconds[line])`,
which **silently discarded the group centre**. At 1 kHz the trace sat a
constant 0.2 ms left of where the feed said it was — and repeated deskew
snapshots could never restore it, because the lost term was never the knob.

Fix: apply `_lineSkewSeconds[line]`. The offset still rides AFTER the axis,
so a knob still cannot enter the shared mapping.

## Defect 2 — `Seed` anchored at 0 instead of `firstIndex * dx`

Round 1 seeded the axis with `StartSeconds = 0`. X therefore became a function
of `index - firstIndex`, not of `index`:

```
old law   X(idx) = idx*dx + tSkew                      (absolute)
Round 1   X(idx) = idx*dx + tSkew - firstIndex*dx      (one constant error)
```

`firstIndex` is the device's own absolute wire counter, so every real run was
drawn `firstIndex*dx` to the left of its true instant. The R595/C38 case that
caught it feeds one chunk at wire 1,000,000 / 1000 Hz and asserts an origin of
`1000.0 s`; Round 1 reported `0`.

Fix: `StartSeconds = firstIndex * secondsPerSample`. On a contiguous stream
this is now **bit-identical** to the pre-R755 per-line accumulator — the
rewrite changed *who answers* (one shared function) and not *what is drawn*.

The product is guarded: `Seed` runs on the acquisition feed, so a non-finite
anchor degrades to a run-relative origin rather than throwing out of
`FeedStreamMirror`.

---

## What did NOT change

* `Break` still anchors on the axis' own value at the break index, so a break
  cannot introduce an offset.
* A channel's missed datagram still opens **no** break (same `dx` ⇒ `Break`
  returns false), so a loss stays a hole and never becomes a shift.
* The deskew knob still rides after the axis.
* Lock order is unchanged: every `_sharedAxisGate` acquisition happens inside
  a `_mirrorGates[line]` block, never the reverse.

## Verification

Three Core cases were added (R759). Each was simulated against the old and the
new code before being written:

| case | old code | new code |
|---|---|---|
| `Seed(1000000, 1e-3)` origin `1000.0`, `X(1000099) = 1000.099` | **FAIL** | PASS |
| `Seed(0, 1e-3)` keeps `X == idx/rate` exactly | PASS | PASS |
| `Seed(long.MaxValue, 1e300)` must not throw | **FAIL** (throws) | PASS |

The first and third are genuine regression tests. The second is not a proof of
the fix — it proves the fix has no side effect on the ordinary case, which is
worth stating plainly.

## Honest note on the overflow guard

The guard needs `dx > 1.9e289 s/sample`, i.e. a rate below ~5e-290 Hz. No
acquisition does that, and ten years at 10 MS/s stays finite. It is not dead
code — `FeedStreamMirror` only requires `rate > 0` and finite, so the path is
reachable — but it is a clerical guard, not an operational one. It exists
because the alternative is a throw on the acquisition feed.

---

## Do NOT "fix" the other three sites

Four places in `NativeScopeChart` read a skew field. Only **one** was wrong.
The group centre must be counted exactly once, and the static path already
carries it inside `t0`:

| path | reads | correct? |
|---|---|---|
| `SetLineData` origin (line 918) | `_lineUserSkewSeconds` | **yes** — `t0` already includes `_displayGroupCenterSeconds` (`OscilloscopeWindow` 5551, 8206); adding it again would double it |
| `SetCaptureSparseData` (1077) | `_lineUserSkewSeconds` | **yes** — same reason |
| `MirrorXLocked` (3748) | `_lineSkewSeconds` | **this was the bug** — the live feed carries `XOffset[ch] + groupCentreR634` into `tSkew`, which becomes `_lineSkewSeconds` at 1375 |
| `MirrorXLocked` fallback (3765) | `_lineSkewSeconds` | **yes** — already correct |

The asymmetry is deliberate: the static path receives its group centre through
the caller's `t0`, the live path receives it through `tSkew`. Both must land
in X exactly once. A future edit that "unifies" these four reads would
double-count the static trace.

---

## Check-count reconciliation — CLOSED (was open, now exact)

`report.txt:1706` (the R753 build) says `Self-test: passed 8077, failed 0`.
That binary **already contained R753**, so 8077 is the baseline.

I originally tallied only my four rounds and got `8077 + 19 = 8096`, five
short of the 8101 the run reported, and recorded the gap as unexplained.
**The missing five were R754.** That commit (`0484190`, "bound the channel
lead") landed *after* the build that produced `report.txt`, so it falls in the
same interval as the four rounds and I had left it out of the tally.

The count now closes exactly, with nothing rounded:

| | |
|---|---|
| `report.txt` baseline (includes R753) | 8077 |
| R754 — bound the channel lead | +5 |
| R755 — one shared time axis | +7 |
| R756 — live window bounded in time | +4 |
| R757 — disk layer | +4 |
| R758 — long-indexed envelope index | +4 |
| **predicted for the user's 4th build** | **8101** |
| **measured** | **8101** (`Passed 8099, Failed 2`) |
| R759 — the two regressions above | +3 |
| **predicted for the 5th build** | **8104** |
| **measured** | **8104** (`Passed 8104, Failed 0`) |

The lesson worth keeping: I verified the checks **I** added and assumed
everything unaccounted for was an anomaly in someone else's tree. It was a
commit of my own, one week older, that I had stopped counting. The arithmetic
was never wrong — the inventory was.

## Check-count reconciliation (an open question, not a solved one)

`report.txt:1706` (the R753 build) says `Self-test: passed 8077, failed 0`.

Rounds 1-4 added, counted in the current source: R755 **7**, R756 **4**,
R757 **4**, R758 **4** = **19**. So the prediction was `8077 + 19 = 8096`.

The user's fourth build reported `Passed: 8099  Failed: 2` — **8101** checks,
five more than the arithmetic accounts for.

I have not explained those five. They are **not** caused by the two defects
above (both are value assertions inside existing cases, so fixing them cannot
change a count). Candidate explanations, none verified:

1. The `8077` baseline was measured on a build that differs from the current
   tree for reasons outside these four rounds — the user builds
   `D:\Projech_OcsFFT\git4\OcsFFT_Solution`, not this branch.
2. Some check is emitted inside a loop. No R75x case is, so this would have to
   be a pre-existing case touched by a round-1..4 edit.
3. An edit changed a check count indirectly through a helper.

**The two failures are fully explained regardless**, because both were found by
reading the test bodies and both reproduce in simulation. The count gap is a
separate discrepancy and is recorded here rather than quietly rounded away.

**Prediction for the next run: 8104 checks, 0 failed.** If the total is not
8104, the gap above is real and still open.
