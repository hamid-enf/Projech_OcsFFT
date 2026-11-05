# ROUNDS R587 ONWARD — the rolling round log

**Why this file exists.** Up to R586 every round produced its own
`THREE_SESSION_PROGRESS_*.md`. There are **67 of them, nearly all dated
2026-11-03**, and `docs/` reached **336 files / 26 MB**. Reading the project
started costing more than changing it. From R587 the round log is *this one
file*, newest round at the top. The per-round files stay where they are as
history; nothing is deleted.

---

## R603 — a record is not a window: the Logic Analyzer's deep decode

**His order ended the test campaign and named the real work:** «از حوزه این
تست های کوچیک خارج بشیم … بخش عمده باگ های ما توی بخش لاجیک آنالایزر هست که
بیشتر از 1 مگا سامپل دیگه خوب کار نمیکنه توی دیکد کردن … دیکد کردن رو ببریم
سمت سخت افزار … بحث از دست نرفتن داده … یه منو هم براش در نظر بگیر.»

### What was actually wrong (read, not guessed)

`LogicAnalyzerWindow.RunDecodersCore()` had exactly two decode shapes, and
neither of them is a RECORD.

**D1 — the live decode was a hard 250,000-sample tail.**
`private const int LiveDecodeMaxSamples = 250000;` fed
`_liveRecord.LatestContiguousWithGapContext(...)`. The retention record
(`Core/Capture/LiveRecord.cs`) offers budgets of **100 MB / 1 GB / 10 GB /
100 GB** — 26.2 M to 26.9 G samples. At 1 MS/s the decoder saw **0.25 s** of
that, and the table still just said "rows".

The multiplier nobody had named: **the producer caps inside the decoders are
PER DECODE CALL.** `ObservedClockBitGuide.MaxAnnotations = 8192` (I2S, PS/2)
and `JtagDecoder.MaxShiftBits = 65536` are spent by the first few
milliseconds of a deep capture and then produce nothing for the rest of it.
That is why a bigger buffer was never the fix and why *windowing* is: each
window gets its own cap.

**D2 — the clock stopped once the ring wrapped.** Both the live chart
(`t0 = (count - tail.Length) / rate`, L4059) and the decode offset
(`liveTimeOffset = (heldCount - words.Length) / snapshotRate`) computed time
from `LiveRecord.Count` ALONE. Count stops growing the moment the budget is
reached, while the stream keeps running — so every timestamp was
`DroppedSamples / rate` seconds too early and the axis froze in place. The
record had tracked `_dropped` since R170; it simply never handed it out.

### The engine — `Core/Signals/DeepDecodePlanner.cs` (429 lines)

A deep record is decoded as a SEQUENCE of bounded windows. Each window is
four sample indices, `Start <= OwnedStart < OwnedEnd <= End`:

* `[Start, End)` — what the decoder reads.
* `[OwnedStart, OwnedEnd)` — whose rows this window KEEPS.
* `LeadIn = OwnedStart - Start` — re-synchronisation room, so a decoder
  dropped into the middle of a byte does not emit that byte twice.
* `LeadOut = End - OwnedEnd` — completion room, so a frame that STARTS
  inside the owned range FINISHES inside the same window.

The owned ranges tile the record exactly, so the union of the kept rows is
the same set a single infinite-memory decode would have produced, for every
frame no longer than `Guard + 1` samples. `Stride = Budget - 2*Guard`.

The shipped defaults are a **1 Mi-sample window** and a **64 Ki guard**, and
that pair was chosen for one reason: the owned stride is then **917,504**
samples, so **any capture at or below 917,504 samples produces a one-window
plan and takes the old single-pass path byte for byte.** That zone contains
both `LogicLaws.MaxDepth` (262,144 — every capture the board itself can
take) and the 250,000-sample live cap being removed. The windowing engages
exactly where he said the instrument breaks — above about one megasample —
and nowhere else. Cost on a 10 MSa record: 11 windows, 11,310,720 samples
read for 10,000,000, **13.1%** — measured, not estimated.

A seam is a hard wall: no window ever spans two hardware bursts, because
splicing them would invent an edge that never happened on the wire.

### The mirror refuted the author again

`tools/mirrors/mirror_r603_deep_decode.py` — **19,309 laws, EXIT 0**, written
before the C#. Its brute single-pass reference (frames laid end to end,
restarting at each seam) is what proves L6: decode every window in
isolation, keep a row only when its window owns the start sample, and the
union equals the truth exactly — 0 holes, 0 duplicates, with **76 frames
genuinely straddling an owned boundary** across the fixtures (the
anti-vacuity counter).

The 10 MSa sample-work golden was **guessed 11,424,768 and is really
11,425,408** — the eleventh round running in which the arithmetic beat the
author's head-count.

Two laws exist only because the merge is the weak point:

* **L16** — sample → seconds → sample must be exact, because a decoder
  reports SECONDS and the merge has to recover an index to decide ownership.
  144 points over the whole preset rate ladder: 0 mismatches.
* **L17** — a decoder may report a frame start half a sample late. Ownership
  still has to be unique. It is: both neighbouring windows apply the SAME
  bias to the SAME physical sample and land on the same absolute index, so
  the bias moves a boundary and never the uniqueness. Verified for biases
  {0, 0.5, -0.25, 0.49, -0.5} over 240 rows.

### What changed in the window

* `LiveRecord.OldestAbsoluteSample` / `NewestAbsoluteSampleExclusive` /
  `NewestSampleSeconds(rate)` — the base the ring always knew.
  `TotalAppended == Dropped + Count` is now an asserted invariant.
* `RunDecodersCore()` builds a `DeepDecodePlan` over the decode capture,
  using seams from `LogicFilter.BuildSeamIndexArray` so the plan and the
  slices can never disagree.
* `DecodePlanned(...)` runs every PROTOCOL decoder over the plan's windows
  and merges by ownership. **A capture of 57,344 samples or fewer produces a
  one-window plan and takes the old single-pass path byte for byte** — the
  change is scoped to deep records only.
* The `ActivityDecoder` keeps its own deliberate 250 k prefix rule (it is the
  overview scan) and is explicitly excluded from the plan.
* `liveTimeOffset` now includes `absoluteBase`.

### The menus he asked for (`LogicAnalyzerWindow.xaml`, the decode bar)

* **decode span** — `newest 250 k` (the old hard-wired limit, kept as a
  choice) / `1 M` / **`8 M` (default)** / `64 M` / `whole record`. A FROZEN
  capture is never restricted by it: its depth is already the depth he asked
  for.
* **when memory fills** — `rotate oldest (ring)` (today's behaviour, drops
  counted) or **`stop — lose nothing`**, which ends the capture on the first
  sample that would be lost, so the record kept is provably complete.
  Enforced in `OnLiveTick` before anything is drawn.
* **a coverage line** that prints `N decode windows · X of Y samples (Z%)`
  and the word **INCOMPLETE** when the plan does not reach the whole record.
  The table may no longer say "rows" when it means "rows from the last
  quarter second".

### Honest status

Compiled: **no** — there is still no .NET toolchain in the sandbox. The
planner's arithmetic is proved twice (an independent Python model and 57 C#
assertions that reproduce its goldens), the C# is BOM-correct, brace- and
paren-balanced, CS0165-clean (the `out` inside a `?:` arm was caught and
pre-initialised), and the XAML parses as well-formed XML. Expected
self-test: **6676 → 6733** (+57).

### The half that would have made things worse
Fixing the decode time base alone would have been a NET LOSS. The rows would
have carried honest absolute times while the axis beneath them still counted
only held samples — a row at 26.4644 s on an axis that stops at 0.25 s is
worse than two consistent lies. So every home of the defect went in the same
change: the decode offset, the live tick's `t0`/`end`, the **Fit** view (which
drew the fitted window at `0.0` even though `droppedPlusSkipped`, the absolute
index of its first drawn sample, was already computed two lines above it for
the segment offset) and the **measurement-region card**, which reads its
region off the chart's own clock.

### The 1-megasample wall itself
`OnLiveTick`'s `Math.Min(1048576L, zoomSamples)` is almost certainly the
literal wall in his report. The cap is KEPT — 1,048,576 samples is 4 MB of
lane words per repaint, and a renderer asked for ten million points at the
live tick rate does not draw a truer picture, only a slower one. What is gone
is the silence: the literal is now `LiveChartMaxTailSamples`, and a zoom that
asks for more is told, in the live status line, exactly how much it is seeing
**and that decode is not capped the same way**. After this round a drawing
limit and a decoding limit are different things, and the instrument says
which one it just hit.

Hardware decode is designed, not built: see `docs/HARDWARE_DECODE_R603.md`.

---

## R602 — the battery RUNS, and a cursor that may not snap across a break

**First, the number that ends six rounds of "unverified".** The owner
built the fixed tree and ran the suite:

```
Core self-test — Passed: 6650   Failed: 0
```

The pre-campaign baseline was **6423 / 0**, so the campaign has added
**+227 assertions and broken nothing**. Of those 227, exactly **172**
belong to the engine battery: 172 `CoreSelfTest.Check*` call sites in
`NativeChartingTests.cs`, and a brace-depth scan confirms **not one of
them sits inside a loop**, so the call-site count is the runtime count.
The remaining 55 come from R588–R594, whose four new test files hold 121
call sites between them — the 6423 baseline evidently already contained
part of that work. Every `تأییدنشده` marker on rows R595–R601 in
`docs/PROGRESS_TABLE.md` is now retired.

Six engine areas went from written-blind to **executed and green**.

**Now the seventh area: `NativeDigitalEdges`** — the lookup behind "drag
the cursor and it clicks onto the transition". It is the most dangerous
helper in the engine, because its output is read as a **measurement**. A
cursor that lands on a transition tells the operator *the edge is HERE*,
and every timing number they then write down inherits that claim. So the
file carries three contracts, and the third exists purely to refuse.

**What an edge is, and is not.** An actual 0/1 change between two
adjacent supplied samples. Equal neighbours are not an edge. A sample
marked `BreakBefore` is not an edge. A non-finite neighbour is not an
edge — unknown is never a transition. The edge is reported at the
**later** sample's time, so the earliest edge a lane can report is its
**second** sample; index 0 has no predecessor and can never be one.
`maxDistance` is inclusive and may be zero. On a tie the **earlier**
sample wins.

**`TryNearestCovered` is the honest one.** It first demands that the
cursor's *own* interval be known: if the segment bracketing the cursor
carries a break or a non-finite end, nothing is snapped at all. It then
walks outward only through known segments.

The contrast needed a **deliberately non-uniform lane** — even spacing
makes every break look symmetric and hides the difference completely. On
`x = [0, 10, 20, 30, 40, 41, 50, 60]` with a break before sample 5, a
cursor at 44 with a 15-unit radius:

| lookup | answer | why |
|---|---|---|
| `TryNearest` | **40.0** | distance 4 — it crosses the break without noticing |
| `TryNearestCovered` | **50.0** | distance 6 — 40 is on the far side of the break |
| cursor at 40.5 | **refused** | the cursor's own interval *is* the broken one |

**What is cross-checked rather than restated.** `TryNearestCore` is not a
scan: it binary-searches for its first candidate and breaks out early,
and both shortcuts are chances to be wrong. The mirror therefore carries
an **independent exhaustive reference** and an **independent definition
of the covered window** that expands through the whole known run with no
radius shortcut at all. Over 1200 random queries on 40 generated lanes:
**0 disagreements** for both. The C# side repeats the brute-force
comparison in-process against the same seed and draw order, so the
counts are a cross-language pin: 1200 queries, 264 covered answers, 936
refusals, and the plain lookup strictly nearer **7** times.

That last number matters. It makes the companion law — *the covered
lookup may refuse or fall back but may never invent an edge nearer than
the plain one found* — **non-vacuous**: the fall-back provably happens.

**The mirror refuted the author again, the eleventh round running.** The
draft of L10c claimed that killing sample 10 with a gap pushes the cursor
onto the edge at 12. It does not: the gap leaves the edges at 8 and 12
**equidistant**, and the tie rule hands it to the earlier one. 8.0.

`tools/mirrors/mirror_r602_native_edges.py` — 27 laws, EXIT 0. C# side
+26 assertions; the battery is now **198** across seven engine areas.

## R601 — the first real compile, and the one trap it found

**For six rounds this battery was written blind.** There is no .NET
toolchain in the sandbox where R595–R600 were authored; every law was
pinned by a Python mirror and shipped unbuilt, with each round's report
saying so in as many words. On R599 the owner finally ran the compiler of
record. It returned **exactly one error**, and it was not in R599:

```
NativeChartingTests.cs(982,29): error CS0165: Use of unassigned local variable 'back'
```

**The trap is in R596's navigation round trip**, and it is a good one,
because the code reads as though it cannot possibly be wrong:

```csharp
NativeViewport half, back;
bool trip = NativeNavigation.TryZoomX(start, fitMin, fitMax, 0.25, 0.5, out half)
         && NativeNavigation.TryZoomX(half,  fitMin, fitMax, 0.25, 2.0, out back);
Check(trip && Math.Abs(back.XMin - 2.0) < 1e-12, "...");
```

`trip` can only be true if the second call ran, so `back` must be
assigned — that is the human reading, and it is correct about the
*runtime*. It is not how C# decides. A local is definitely assigned after
`a && b` only if it is definitely assigned after `a` **alone**, because
the right operand may be skipped. The compiler never consults the value of
`trip`. So the read is refused, and the whole App project with it.

**The fix** gives `back` an explicit initial value and leaves the law
exactly as it was. `trip &&` still guards the read, and the zero viewport
is not the expected answer (2.0, not 0.0), so the initial value cannot
manufacture a pass — it can only fail louder.

**What the failed build nevertheless proved.** A C# compilation reports
every definite-assignment error it finds, not the first. One error across
1582 lines and ~172 assertions means **both target frameworks accepted
everything else** — six engine areas of self-test code, written against a
library this sandbox cannot even reference, type-checked clean on the
first attempt. That is the first external verification this campaign has
had. The assertions still have not *run*.

**`tools/cs_definite_assignment.py` — a lint where no compiler can go.**
Mirrors catch wrong *laws*; nothing here caught wrong *C#*. This tool
reads the one trap above and is deliberately separate from
`static_checks.py`, like `tools/mirror_integrity.py`, so it stays cheap
enough to run after every edit.

It was calibrated the only honest way — against code that is known to
compile. The first draft reported **124 hazards** across a solution that
builds cleanly, every one of them the legal guard idiom:

```csharp
if (!TryFinite(entry, "left", out left) || !TryFinite(entry, "top", out top))
    return null;                      // both ARE definitely assigned below
```

When a `||` chain is false, every operand has run. Two corrections brought
it to zero: look only at statements that **assign the boolean to a local**
(not `if`/`while` guards), and treat `&&`/`||` as short-circuiting the
`out` only when the operator sits at a **shallower nesting depth** — which
clears an `||` inside a `delegate { }` passed as an earlier argument, the
last false positive in `OscilloscopeWindow`.

Result: **494 files scanned, 0 hazards** on the fixed tree; the pre-fix
file still reports `back` and nothing else; three synthetic controls (the
`||` guard, a read inside the same `&&` chain, an `||` inside a delegate
body) are correctly left alone. The tool's header states its limits
plainly: it does not model `if` headers, ternaries, loops or types, and a
clean run means one trap is absent, nothing more.

**Shipped with R600** (the spectrum display path), because every commit on
this branch must build.

## R600 — the spectrum display path: a bar beside a hole shows nothing

**The sixth engine area, and the one where an instrument is most tempted
to lie.** `NativeSpectrumBars`, `NativeSpectrumInspector`,
`NativeSpectrumSlice` and `NativeFrequencyTicks` — 215 lines across
three files — had **zero** executable coverage. Three temptations, three
refusals, all now pinned.

**1. The bar erases a peak it had already found.** A screen column is
narrower than the bin grid, so something must be dropped. Each of the at
most **48** buckets reports the **largest supplied bin** inside it —
never an average, never an interpolation. But where a gap touches the
column, the bar reports **nothing at all**: `Gap = true`,
`HasValue = false`, `Peak = 0.0`. The masking runs *after* the peaks are
collected and **overwrites** them. In the fixture, bucket 6 holds a
perfectly good finite bin at `(x=6, y=6)` and the builder still refuses
to show it, because a hole two buckets away bled into it. **One unknown
bin masks five buckets** (6 through 10): a hole raises **two** gap events
— entering it and leaving it — and each is widened by one neighbour on
either side. A record **seam** with every level finite raises only one
event and masks four.

**`+Infinity` is a hole, not a skipped sample.** `IsFinite()` rejects
infinity exactly as it rejects `NaN`, so an infinite level opens the same
gap. In the second fixture a single `+Infinity` at x=2 erases the finite
bins at x=1 and x=3 as well — **not one bar survives**.

**2. The zoom honours what the analyzer STORED.** `NativeSpectrumSlice`
windows by binary search over the actual stored frequencies, never by
recomputing `bin_index * bin_width`. The two disagree: an **accumulated**
0.1 Hz grid has already parted company with the multiplied one **by bin
6** (`0.5999999999999999` against `0.6000000000000001`), so a window
asked for at `6*width` legitimately starts at **bin 7**. Both ends are
inclusive, `FirstBin`/`TotalBins` preserve the original identity, and
**8192 visible bins is accepted while 8193 is refused, not cropped**.

**3. The frequency unit follows the CARRIER, not the bandwidth.** This is
the exact opposite of `NativeTimeTicks` (R597), which picks its unit from
the **span**. A **ten hertz** window around a 1 MHz carrier stays labelled
in **MHz** (`1 MHz`, `1.0000025 MHz`, …) instead of flipping to Hz. The
two axis layers deliberately disagree. A quiet consequence: **GHz is
reachable at exactly one magnitude** — `NativeTrace.CoordinateLimit` caps
an axis at 1e9, so only an endpoint of exactly ±1e9 ever selects it.

**Also pinned** (mirror `mirror_r600_native_spectrum.py`, **100 laws,
exit 0**): the far edge **clamps into the last bucket** rather than
overflowing · a tie in `TryMaxKnown` retains the **earlier** bin · an
infinite level is never reported as a maximum, and an all-unknown window
returns no index at all · recentring leaves the chosen bin **visible** in
all 400 sweep cases and exactly centred wherever the pan was not clamped ·
a tick scaling to `-0.0004` is labelled **`0 kHz`**, never `-0` · and the
three layers **disagree about what a legal spectrum is** — the inspector
and the slice both refuse a trace whose first frequency is negative,
while `NativeSpectrumBars.Build` has no such guard and renders it.

**The mirror refuted the author for the tenth round running.** The first
draft of L3 claimed that finite bins either side of a `+Infinity` still
report their peaks, and proved it with a fixture that contained the
infinity. They do not — the infinity opens a gap that erases them. The
fixture disproved its own law, and the law was split in two. A second
draft asserted that `TryMaxKnown`'s early `break` could abandon a scan
on a non-monotonic trace; that trace is **unconstructable**, because
`NativeTrace` refuses any X array that is not strictly increasing. It was
replaced with an equivalence proof against a full scan over 600 probes.
Both refutations are recorded in the mirror, not deleted from it.

The battery is now **172 checks** over six engine areas.

**Gates:** mirrors R595 (11), R596 (14), R597 (10), R598 (13), R599 (18),
R600 (100) exit 0 · `mirror_integrity` clean · static **543/543 EXIT=0** ·
`verify_checkout` CURRENT, every marker token verified CONTIGUOUS before
writing. Stamp **R282.600 / 0.1.600**. **C# UNVERIFIED.**

## R599 — XY, where a circle must stay a circle

**The fifth engine area.** Lissajous figures, I/Q constellations,
transfer curves. XY carries one duty the time-domain path never has: it
must preserve its **aspect ratio**, or a circle is drawn as an ellipse
and the instrument lies about the signal.

**The aspect law, pinned.** `NativeXyAspect.TryFit` takes
`scale = min(width/XSpan, height/YSpan)` — the SAME scale on both axes,
which is the entire point — and then CENTRES the result. A square
viewport in a 400x200 area draws a **200x200 square at Left = 100**, not
a stretched 400x200 rectangle. A 2:1 viewport in a square area draws
**400x200 at Top = 100**. Nothing below the 8-unit minimum is drawable,
and an extreme aspect (1e6 : 1) is **refused rather than drawn as a
one-pixel hairline**.

**Also pinned** (mirror `mirror_r599_native_xy.py`, **18 laws, exit 0**):
XY accepts a **single** pair, unlike the analog record which needs two —
one dot is a legitimate constellation · a non-finite member is not a
refusal but "no pair" · normalisation puts min at 0, centre at 0.5, max
at 1 with both bounds inclusive · a hole yields no point AND severs the
line · the survivors keep their **original `SampleIndex`** (0 and 3, not
0 and 1) — which is what lets a readout name the real sample · an
explicit break severs exactly one link · a pair outside the viewport
yields no point yet the line may still cross the screen · the density
grid is a fixed **48 x 32** that CLAMPS the far edge into the last cell
instead of running off the array, and repeated hits stack in one cell ·
the hit test measures distance in **screen** units, caps the radius at
64 inclusive, and **on a tie retains the FIRST input sample**.

**The mirror refuted the author once more.** The first draft of the
screen-distance law queried `(0.5, 0.5)` — which IS one of the points,
so the distance was zero at every scale and the law could not be seen.
The mirror failed it; the query moved off the point.

The battery is now **120 checks** over five engine areas.

**Gates:** mirrors R595 (11), R596 (14), R597 (10), R598 (13), R599 (18)
exit 0 · `mirror_integrity` clean · static **543/543 EXIT=0** ·
`verify_checkout` CURRENT (61 markers), with every marker token verified
CONTIGUOUS before writing it — the R598 lesson. Stamp
**R282.599 / 0.1.599**. **C# UNVERIFIED.**

## R598 — the battery reaches the Logic Analyzer's own lanes

**The fourth engine area, and the one with a history.**
`NativeLogicSlice.FromVisibleWords` turns captured bus WORDS into
drawable lanes. It is the DISPLAY half of the subsystem whose
acquisition P0 was closed back in R588 — and it had no coverage at all.

**The finding worth keeping.** The engine binary-searches the visible
window on `index / fs` and deliberately refuses to multiply the
endpoints by `fs`. The source says why in a comment; this round proves
it with the project's own number: at the board's **3700 Hz**,
`(31/3700) * 3700` is **30.999999999999996**, not 31. Anything that
multiplies an endpoint by the sample rate lands on the wrong sample.
The first draft of this law used `fs = 3` and claimed a divergence that
does not exist — `(1/3)*3` is exactly 1.0 — and **the mirror failed it**.
The real counter-example was then searched for, not guessed.

**Also pinned:** both window endpoints are INCLUSIVE (10..20 ms at
1 kS/s is **eleven** samples, not ten) · a lane is its BIT and nothing
else · the mask decides which lanes EXIST, so unselected lanes are
absent rather than drawn blank · an explicit seam breaks the line only
**strictly inside** the window, so index 0 and an out-of-range seam are
ignored · `RecordBreaks` counts each seam **once, not once per displayed
lane** · a uniform segment length seams on multiples measured in
**absolute capture indices**, and the offset shifts them by exactly
itself (4, 12, 20 — the first draft forgot the third and the mirror
caught that too) · an **empty** seam array OVERRIDES the uniform length,
because explicit beats implicit · eleven refusals including a mask bit
above `laneCount`, which is unauthorized even though the word carries it
· and more than 8192 visible samples is **refused, never cropped
silently**, with exactly 8192 accepted.

The battery is now **97 checks** over four engine areas.

**Gates:** mirrors R595 (11), R596 (14), R597 (10), R598 (13) exit 0 ·
`mirror_integrity` clean · static **543/543 EXIT=0** · `verify_checkout`
CURRENT (57 markers). Stamp **R282.598 / 0.1.598**. **C# UNVERIFIED.**

## R597 — the engine battery learns what the eye reads (axis ticks)

**The third engine area.** R595 covered the projection spine (what
becomes pixels), R596 the navigation (what the hands do), and this
covers what the eye READS. A tick label is the one part of a scope the
user takes as literal truth, so the failure mode here is not a crash: it
is a chart calmly showing two ticks both labelled `1.0`, or a label off
by more than the gap between its neighbours.

**The law, read from the source.** `NativeAxisTicks.Create` tries 4,
then 2, then 1 subdivisions and takes the first whose values are
strictly increasing. `values[last]` is **exactly max** — not
`min + span`, which would accumulate its own rounding. It then searches
digits 0..15 for the **fewest digits that still tell the truth**: every
label, parsed back, must be strictly increasing AND within
`minStep * 0.01` of its value. Failing all sixteen it falls back to G17
round-trip labels. `NativeTimeTicks` picks the unit from the SPAN
(`>=1 s`, `>=1 ms`, `>=1 us`, else ns), reruns that digit search on the
SCALED values, and rewrites a `-0` to `0`.

**Pinned** (mirror `mirror_r597_native_ticks.py`, **10 laws, exit 0**):
`0..1` gives `0, 0.25, 0.5, 0.75, 1` · `0..4` needs no decimals at all ·
a symmetric axis labels its centre a plain `0` · the endpoints stay
exact (`-7.25..12.5` ends on `12.5`) · across **500 random ranges, zero
labels lie, zero collide, zero endpoints drift** (all 500 land on the
five-tick layout) · the refusals · the unit table with each boundary
belonging to the LARGER unit, so exactly 1 ms reads in ms rather than
1000 us · a 10 ms window reads `0 / 2.5 / 5 / 7.5 / 10 ms` · a window
straddling zero never prints `-0` · and across **400 random time ranges**
every label carries its unit and converts BACK to its own tick within a
hundredth of the step.

**A risk stated plainly rather than hidden.** The mirror's `Fixed`
models .NET's `ToString("0.###")`, which rounds half AWAY FROM ZERO,
while Python rounds half to EVEN; the model uses `decimal` with
`ROUND_HALF_UP` to match. Formatter fidelity **cannot be verified here**
(no .NET), so the battery pins only a handful of clean label strings and
otherwise leans on the PROPERTY laws, which hold whatever the formatter
prints. If a pinned string is going to break on the owner's machine, it
will be one of those few.

**The guard earned its keep.** The first draft of this very mirror
contained an accidental `... if False else True` — the exact pattern
R594-audit and R596 spent two rounds removing. `tools/mirror_integrity.py`
caught it immediately. That is what the guard is for.

The battery is now **76 checks** over three engine areas.

**Gates:** mirrors R595 (11), R596 (14), R597 (10) exit 0 ·
`mirror_integrity` clean · static **543/543 EXIT=0** · `verify_checkout`
CURRENT (53 markers) · inventory 104, C37 the only open C row. Stamp
**R282.597 / 0.1.597**. **C# UNVERIFIED.**

## R596 — the engine learns zoom and pan; the corpus is finally clean (C39)

**Two things closed.**

**C39 — the last fabricated witness is gone.** Eleven of the remaining
twelve constructs were corpses: a dead `if False` branch whose live side
was already right. One of those corpses was interesting — `r278:369`'s
dead branch hid a **broken format string** (`"...start 500, pre 500" % l`
against a template with no placeholders) that would have raised
`TypeError` the moment it ran. The twelfth was real. `mirror_r31.py:150`
ended its condition with `and False`, so `bad += 1` could never fire.

**Why that one could not simply be unmasked.** Unmasking it FAILED, and
the reason is the R31 bug itself: in the frozen region `ladder_old`
returns **`None`**, because the pre-R31 back-off loop never terminates —
that freeze is the defect R31 fixed. The line was comparing an integer
against `None`. There is no old answer to compare against there, which
is presumably why somebody reached for `and False` instead of deleting
the line. The honest replacement is `ladder_bisect`: an **independent**
reference that finds the old loop's *intent* — the first `div >= div0`
whose actual rate fits under the cap — by bisection on a monotone
predicate, borrowing none of the closed form's `div_min` algebra. That
makes it a real check of `ladder_new` rather than a restatement of it.
**mirror_r31 now passes across 50 378 (req,cap) pairs, frozen region
included.**

`tools/mirror_integrity.py` now reports **no fabricated-pass constructs**
across all 288 mirrors. Corpus health: **269 of 288 pass**; the 19
failures are unchanged pre-existing source-scanning drift, tracked
separately.

**The engine gains its second area: navigation.** R595 covered the
projection spine — what becomes pixels. R596 covers what the user's
hands do to it, which in a scope is where the FELT bugs live: a zoom
that drifts off its anchor, a pan that quietly changes the span, a wheel
that escapes the record.

Pinned, all mirrored first by `mirror_r596_native_navigation.py`
(**14 laws, exit 0**): the browsable domain is the fit widened by **2x
its span on each side**, clamped to the lab limit — proved through where
a huge pan parks (`[26,30]` and `[-20,-16]` for a 4-wide window on a
0..10 fit) · a pan never leaves the domain and never changes its span
unless the clamp bites (**422 trials, 422 moved, 0 clamped**) · **zoom
holds its anchor** — the data coordinate under the cursor does not move
when nothing clamps (**600 trials, 75 clamped, 0 drift**) · zooming in
forever stops at **fitSpan/10000**, not at `MinimumSpan` — the floor is
relative to the RECORD, not to the lab · zooming out stops at the whole
domain · zoom in then out by the reciprocal returns **exactly** where it
began · and the refusal set: an anchor outside 0..1, a zero/negative/
infinite factor, a NaN shift, a window already outside the domain, and a
fit thinner than MinimumSpan.

The battery is now **58 checks** over two engine areas.

**Gates:** mirrors R595 (11) and R596 (14) exit 0 · `mirror_integrity`
clean · static **543/543 EXIT=0** · `verify_checkout` CURRENT (49
markers) · inventory 104 entries, **C38 FIXED-R595, C39 FIXED-R596**.
Stamp **R282.596 / 0.1.596**. **C# UNVERIFIED** — the owner's machine
compiles.

## R595 — the in-house engine gets a battery, and R594 is refuted (C38)

**The refutation first, because it is the finding.** R594 wrote down that
closing C38 needed a NEW public registration hook on `SelfTest`, since
`RunCase` is private. That was wrong. `SelfTest.RegisterExternal(name,
section, run)` has been public since **R213** — `SelfTest.cs:103`,
lock-guarded by `ExternalGate`, idempotent by name, run under the same
per-case crash guard, and honouring the R213 section filter. `App.xaml.cs`
was already calling it four times. **Nothing was missing but a
registrant.** The half of R594's diagnosis that WAS true is the build
graph: Core (`net472;net10.0`) cannot reference Charting.Native
(`net472;net10.0-windows`), so the battery has to be App-side.

**Shipped.** `OcsFFT.App/SelfTest/NativeChartingTests.cs`, registered from
`App.xaml.cs` under *Platform & system*.

**The method that makes this battery worth more than usual.** The C# and
the mirror run the **same 64-bit LCG**, so they walk byte-identical
pseudo-random grids and the C# asserts the mirror's exact TOTALS instead
of the weaker "it agrees with itself": **2400 probes, lowerTotal 23135,
upperTotal 23907**; and over 40 randomized envelope scenarios
**visible 523 / ranges 258 / gaps 281 / masked 167**.

**Covered:** `NativeTrace` constants and predicates · `NativeViewport`
validity including the *inclusive* 1e-9 boundary · **ten** constructor
refusals · `XAt` closed form, with the running-sum drift measured at
**3.95e-10 s** over 262143 steps · closed-form bounds vs brute force ·
the uniform-vs-dense envelope equivalence · the bin clamp seen THROUGH
the envelope, because `BinOf` is private · `Build`'s four refusals · and
the R591/R593 tie, where `Dx = D/3700` turns out to be **bit-equal** to
`1/effectiveRate` at every supported dial.

**The mirror refuted its own author again** — the fourth consecutive
round. L8's first draft carried an algebraically meaningless clause and
the mirror failed it before a line of C# existed. The bit-equality law
above is what replaced it.

**Gates:** mirror `mirror_r595_native_battery.py` **11 laws, exit 0** ·
static **543/543 EXIT=0** · `verify_checkout` CURRENT (45 markers) ·
inventory 104 entries, C38 **FIXED-R595**. Stamp **R282.595 / 0.1.595**.
**C# UNVERIFIED** — no .NET toolchain here; the owner's machine compiles.

## R594-AUDIT — the witnesses themselves (C39)

**Trigger.** R594's own mirror was written with an `or True` in it. I caught
it in my own code, removed it, and then grepped the corpus: nine more.
That made every number this project has ever reported suspect, so the
audit came before any new feature.

**Method.** Unmask the construct, run the mirror, and believe whatever
comes out. Three of the nine were benign — a docstring in `mirror_r41`, a
redundant `if both or True` in `mirror_r129` (that model only has
rising-only and both, so a rising edge counts either way), and an
expression in `mirror_r27` overwritten two lines later. Six were real.
Four of those six passed the moment they were unmasked, including
`mirror_r115`, whose comment claimed "the golden differs" — it does not.
The masks were mostly cargo cult.

**The two that mattered.** `mirror_r113_compile_round.py` asserted
FNV-1a(01 02 03) = `0xcbf29ce484222296` behind an `if False`; the real
digest is **`0xd0aa6218672cf5ab`**. `mirror_r106_la_acquisition.py`
compared `tail[3]` with itself via `448 if False else tail[3]`; the real
examined count is **400**. Both constants were wrong and neither check
could ever have failed.

**Two more were bad test design, not bad law.** `mirror_r240`'s clamp
fixture `[0,100,1]` returns −0.005025125628140704, so the ±0.5 clamp was
never reached and `== 0.5` was unsatisfiable; it now saturates on both
sides (`[1,1,0]` → 1.0/0.5, `[0,1,1]` → −1.0/−0.5) plus a pass-through pin
proving the clamp never fabricates a bound — **15/16 → 18/18**.
`mirror_r95`'s "no colons" proxy for a leaked `D:\` path could not pass,
because the legitimate hint text contains `# TODO:` and `e.g.:`; it is now
a real drive-letter regex. `mirror_r174_2` had a vacuous `all()` and
`mirror_r147` compared CRC drivers over an EMPTY generator — that one now
does 64 random payloads, table vs bitwise.

**Guard.** `tools/mirror_integrity.py` — standalone, sub-second, 7 rules.
Deliberately NOT a case inside `static_checks.py`, so it costs nothing to
run. It reports **12 remaining constructs**, including `mirror_r31.py:150`
whose branch ends in `and False:` and therefore never executes.

**Corpus health, measured:** 287 mirrors, **268 pass / 19 fail**. The 19
are pre-existing and mostly source-scanning mirrors asserting on literal
code text that has since evolved, plus `mirror_hw_proto.py`, which is a
CLI tool needing a `mode` argument and not a mirror at all. They get the
same treatment the literal-token static checks got in R593: strengthened,
never deleted.

**Gates:** static **543/543 EXIT=0**, `verify_checkout` CURRENT, inventory
104 entries. No product code changed, so the stamp stays **R282.594**.
Logged as **C39 · P1**.

## R594 — the native engine learns the shape a scope actually has

**Standing order:** «موتور گرافیکی خودمون رو هم همواره توسعه بدیم … بعد فاز بعدیمون اینکه این موتور گرافیکی خودمون رو جایگزین اسکی چارت میکنیم» — keep developing our own engine; the next phase replaces SciChart with it.

### The gap

`NativeDenseAnalog` stores an **explicit X array** and `NativeEnvelopeProjection.Build` finds the visible span with two binary searches. That is correct for an arbitrary scatter of points and wrong for an oscilloscope: a scope trace is always a **uniform grid**, so the X array is N redundant doubles and the binary search re-derives an index that is closed-form arithmetic.

### What shipped — `NativeUniformAnalog.cs`

- A dense analog record carrying `X0` + `Dx` instead of an X array. `XAt(i) = X0 + i*Dx`, deliberately **not** a running sum — a running sum accumulates rounding error across a megapoint record.
- `NativeUniformProjection.LowerBound/UpperBound` in **closed form**, each with an O(1) correction loop, because `(x - X0)/Dx` can land a hair either side of an exact integer and the only acceptable answer is the one the binary search would have given.
- `NativeUniformProjection.Build` — the same envelope, same NaN/break masking, and **deliberately the identical `BinOf` expression**. Any "faster" rearrangement of that arithmetic would move pixels.

**Structural wins (no timing is claimed — there is no compiler here):** at the lab's 262 144-sample ceiling the X array alone is exactly **2 097 152 bytes (2 MB)** that this record never allocates, and each bounds lookup drops from **18 binary-search probes to O(1)**.

### And it is where the time origin belongs

A decimated low-rate trace does not start at the trigger: every output sample is a boxcar average whose true instant is the group **centre**. Carrying that as `X0` makes R591/R593's offset **structural** — the record cannot be drawn at the wrong instant because a caller forgot to add it. The 1 kS/s dial's decimated trace is exactly `X0 = 0.405405 ms`, `Dx = 1/925 s`.

### Witness

`tools/mirrors/mirror_r594_uniform_envelope.py`, exit 0: **4 800 closed-form bounds compared against the binary search** (including viewport edges landing exactly on samples) and **120 envelopes compared bin-for-bin** against the explicit-X path — **0 differences**. The binding rule is that this is not a different picture, only a cheaper one.

### Two findings this round surfaced

1. **C38 (P1, new):** the native engine has **zero** automated coverage, and the build graph is why — under `EnableNet10`, Core targets `net10.0` while Charting.Native targets `net10.0-windows`, so a `ProjectReference` from Core is **illegal**. Attempting it would have broken the build. The fix is a public registration hook on `SelfTest` plus a battery in the App, which already references both. **This must close before SciChart is replaced.**
2. **Nine mirrors in `tools/mirrors/` contain `or True`**, which makes a check pass unconditionally. One was in this round's own first draft and was removed. The rest are unaudited and some are plainly fabricated witnesses.

## R593 — triggered mode runs below the board's floor (C04)

**The complaint, from R270:** «سامپل ریت در فرکانس های پایین تر در حالت تریگر اجرا نمیشه» — *"at lower sample rates it won't run in triggered mode."*

R269 refused and told the truth. R270 lifted the refusal for **rolling** — the board runs at its 3.7 kS/s floor and the scope averages every D samples into one — but left **triggered** refusing, with a reason stated in the source:

> "its pre/post window counts live on the RAW grid and decimation would change their meaning mid-flight."

**That objection is true of a LIVE STREAM and dissolves at a BUFFER boundary.** A triggered window is finite and complete before anything is drawn. So this round changes `TriggeredAcquisition` **not at all**: the capture asks the raw grid for `pre*D` and `post*D` samples, and the window is boxcar-averaged once the buffer has *closed*.

### What shipped

- **`src/OcsFFT.Core/Signals/TriggeredDecimation.cs`** — `FactorFor` (`ceil(3700/fs)`, the *same* factor rolling uses, so the two paths cannot drift), `Plan` (raw counts in `long` before the `int` fields, so D=74 cannot wrap), `Decimate`, `TriggerIndexAfter`, `DecimateResult`, and `GroupCenterOffsetSeconds` *delegated* to R591 rather than re-derived.
- **`SelfTest/TriggeredDecimationTests.cs`** — ~27 checks in 7 sections, registered in `SelfTest.cs`.
- **Four App edits** in `OscilloscopeWindow.xaml.cs`: the refusal lifted; the `_decimFactor = 1` clobber at the triggered start **removed** (it would have captured at 3700 S/s while the axis claimed the dial's rate — a second enforcement point that a refusal-only fix would have missed); the two capture calls scaled by `capDecim`; and the closed buffer decimated.
- **The refusal that is physics survives.** D multiplies raw depth: a 64 Ki window at the 50 S/s dial asks for **4 849 664 raw samples per channel**. That is now refused *by name*, against a 16 Mi/channel cap — the same 512 MB four-channel budget R588 adopted for the LA.

### Measured (`tools/mirrors/mirror_r593_triggered_decimation.py`, 15 checks, exit 0)

| dial | D | effective | 512 pre + 1536 post asks | returns |
|---|---|---|---|---|
| 1000 S/s | 4 | 925.0000 S/s | 2048 + 6144 = 8192 raw | exactly 512 / 1536, trigger at 512 |
| 100 S/s | 37 | 100.0000 S/s | — | — |
| 50 S/s | 74 | 50.0000 S/s | — | — |
| ≥ 3700 | 1 | unchanged | identity | the same object, bit-identical |

A 50 Hz sine captured at the dial that used to refuse reconstructs at **50.0000 Hz** from the decimated buffer. Noise falls as 1/√D (measured ×0.1144 at D=74 against the theoretical ×0.1162), and D=74 buys **+3.1047266828144746 bits**.

### The trap the mirror caught

The first-draft witness asserted that the sample at the trigger still reads ~0 on a 50 Hz sine. **It reads 0.126446201546.** That is not an error — it is the group's *average*, and the average's true instant is `(D-1)/2 = 1.5` raw samples after the trigger. The naive reading is wrong by **0.12645 in amplitude and 0.405405 ms in time**. This is why the path inherits R591's `GroupCenterOffsetSeconds`: there is one time-origin law, used twice, not a second one invented here.

**Unverified:** no .NET compiler exists in the agent's sandbox, so the C# is unbuilt. Expect roughly **+27 checks** on the next local run.

## R591 — the low-rate path stops being silent: the group centre and the bits

**Stamp:** `R282.591` · `0.1.591` · 2026-11-04

### First: the self-test went green

His bench run, on the real build:

```
Core self-test — Passed: 6423   Failed: 0
```

**Zero failures** — the first fully green self-test in this project's history,
and confirmation that R589's two claims hold on a real compiler: the
`ArgumentException` that had been aborting the R584 battery is gone, and
`DeepRing`'s 26 new loss-accounting checks all pass against the mirror's
measured values. Five R584 checks that had been silently unreachable now run
too. Hardware test: OK.

### This round: two confirmed P1s from the bug inventory

`docs/BUG_INVENTORY_R271.md` carries two entries about the low-rate path, both
`CONFIRMED` and both untouched:

- **C05** — `AverageDecimate` stamps the group's **START**, not its centre.
  `result[j] = mean(raw[j·D .. j·D+D−1])` is stamped at the group's first raw
  sample, but a boxcar's mass sits at its centroid. Every decimated sample is
  `(D−1)/2` raw samples **early**: a constant offset on the whole trace.
- **C06** — the decimation announcement **omits the resolution gain**. Boxcar
  averaging buys `0.5·log2(D)` bits; the app stated the rate law and never the
  vertical payoff, so the user could not see what the mode is *for*.

### A refinement the inventory missed

The group is **not** `D` wide. The scope's own wire-anchor arithmetic is

```csharp
rawPerOutput = 1;
if (DecimFactor > 1)            rawPerOutput *= DecimFactor;
if (AcquireMode == HighRes)     rawPerOutput *= 2;      // <-- HighRes doubles it
```

So C05's `(D−1)/2` **understates the offset whenever HighRes is on**. Measured:
×4 alone is 0.405 ms; ×4 **with HighRes is 0.946 ms** — more than double, not
double, because the `−1` sits inside the halving.

### The numbers, measured

From `tools/mirrors/mirror_r591_decimation_geometry.py` (exit 0):

| dial | span | early by | buys |
|---|---|---|---|
| ×4 | 4 | **0.405 ms** | +1.0000 bits |
| ×4 + HighRes | 8 | **0.946 ms** | +1.5000 bits |
| ×37 (100 S/s) | 37 | **4.865 ms** | +2.6047 bits |
| ×74 (50 S/s floor) | 74 | **9.865 ms** | +3.1047 bits |
| ×74 + HighRes | 148 | **19.73 ms** | +3.6047 bits |

Both of the inventory's bench figures reproduce exactly (`~0.4 ms`, `~4.9 ms`).

**Why it hid for ~590 rounds:** the offset is *always* under half an output
period — proven for every dial and both HighRes states. It is a sub-pixel error
on screen. It is only visible when you correlate the trace against something
else, which is precisely when it matters.

### What was deliberately NOT done, and why

The obvious fix is to shift the stamp. **I did not touch the wire anchor**, and
that was a judgement call worth recording.

That anchor is an **integer output index** under a deliberate continuity law
(R26/V2 S6-03): *"on a continuous raw stream the output start IS the previous
output end; a gap is declared only when the RAW grid jumped."* The comment
beside it documents what rounding it cost last time — at D=3 with 64-sample
slices the starts read `0, 21, 43(!), 64` against ends `21, 42, 65`, producing
a **false `NoteGap(1)` on a continuous stream every few chunks**, cutting the
FFT's `ReadNew` and jittering the mirror's epochs.

Injecting `(span−1)/2` into that index re-creates exactly that bug class. The
correction is a **time origin (x0) in seconds**, not an index shift — and with
no C# compiler here, blind-editing the single most timing-critical path in the
app to buy 4.9 ms would have been a bad trade. So this round delivers the law,
proven and reusable, and the instrument now *states* the offset instead of
hiding it. A documented constant is a calibration figure; a silent one is a lie.

### What landed

`Core.Signals.DecimationGeometry` — `GroupSpan`, `GroupCenterOffsetSeconds`,
`ResolutionGainBits`, `OutputRateHz`, `Describe`. The low-rate announcement now
appends:

> *Each output sample is the mean of 37 raw samples: that buys +2.60 bits of
> resolution, and its true measurement instant is 4.865 ms after the sample's
> own timestamp (the group centre).*

### The mirror caught me three times

`0.5·log2(37)` is **2.604726682…**, not the `2.6051` I typed from memory — and
my first correction (`2.604723`) was wrong too. Three drafts, three rejections,
before a witness was allowed into the battery. That is the discipline working
exactly as intended; R584's bug entered the tree because nothing did this.

### Files

| file | change |
|---|---|
| `src/OcsFFT.Core/Signals/DecimationGeometry.cs` | **new** — the proven law |
| `src/OcsFFT.Core/SelfTest/DecimationGeometryTests.cs` | **new** — 24 checks |
| `src/OcsFFT.Core/SelfTest/SelfTest.cs` | battery registered |
| `src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs` | announcement states both numbers |
| `tools/mirrors/mirror_r591_decimation_geometry.py` | **new** — 22 witnesses, exit 0 |
| `tools/verify_checkout.py` | 7 R591 markers |

---

## R590 — the 8-bit ADC bug: a scope reading 1.65 V where the truth is 2.47 V

**Stamp:** `R282.590` · `0.1.590` · 2026-11-04

### Why this round exists

CI is off (the private repo's free Actions minutes ran out, so run #2 onward
never started). But the firmware **does** compile here, with gcc, in 24
seconds, under `-Wall -Wextra -Werror` *and* AddressSanitizer + UBSan. So this
round went where proof is actually available.

The target came from `docs/DEBUGS_V011_REFERENCE_2026-11-02.md` §223, which had
been sitting open:

> RAW 8-bit is now **0/256 mismatch** — fixed. But **MINMAX, AVG, SKIP, RMS and
> SUM still mismatch**, the diagnostic still exits 1, and *"the aggregate format
> is shared for 8 and 16 bit and does not declare its scale contract."*

### One line, three victims

`enf_stm32_port.c`, `port_engine_sample()`:

```c
if (resolution >= 8u && resolution < 16u) raw = (uint16_t)(raw << (16u - resolution));
v = (int16_t)((uint16_t)raw ^ 0x8000u);          /* left-aligned i16 */
return (resolution == 8u) ? (int16_t)(v >> 8) : v;   /* <-- the bug */
```

At 8 bits the **sample source** handed out a narrowed `[-128, 127]` code.
Exactly one consumer compensated:

| consumer | reads the narrowed code | result |
|---|---|---|
| legacy RAW packer + host `raw[i] * 256.0` | compensates | **correct** |
| MINMAX / AVG / SKIP / RMS / SUM | no | **256× too small** |
| on-board FFT (`enf_fft_volts`) | no | **256× too small** |
| packed RAW v1 | no | **escapes to 16-bit, and 256× small** |

The aggregate wire is resolution-*independent* — `ENF_WindowWireBytes` returns
2 or 4 bytes for MINMAX/AVG/SKIP/RMS/SUM regardless of resolution, and only RAW
consults `resolution`. So the host decodes aggregates as

```csharp
double code = sums != null ? sums[i] / (double)pending.SumK   // RawI8 NEVER applied
    : pending.RawI8 ? raw[i] * 256.0 : raw[i];                // only here
```

and nothing ever re-widened them.

Packed RAW is the third casualty and the most quietly expensive: it escapes to
16 bits whenever `(v & 0xFF) != 0`, and a narrowed code has a non-zero low byte
for **255 of 256 codes**. The bandwidth saving essentially never happened.

### The measured damage

From `tools/mirrors/mirror_r590_adc8_scale.py` (exit 0):

- A **3/4-rail DC input** read through 8-bit AVG: **1.6468 V measured, 2.4654 V
  true — 0.82 V of error.**
- MINMAX at 8-bit spanned **1.6372 .. 1.6500 V** instead of **0 .. 3.2744 V**.
  The instrument reported a 13 mV window where the signal actually filled the
  whole rail.
- The on-board FFT saw a peak `|code|` of **128** instead of **32768**.
- Packed RAW: **255 of 256** codes forced the 16-bit escape; now **0**.

**And why nobody caught it at the bench:** code 128 is the bug's *only* fixed
point. Mid-scale left-aligns to `0x8000`, which offset-binary maps to signed
`0`, and `0 >> 8` is still `0`. A DC-at-half-rail sanity check — the most
natural thing to try — sees **nothing wrong**. That is exactly why the old
reference note says *"RMS and the value 128 need separate investigation"*.

### The fix: the narrowing belongs to the packer, not the source

The source now returns the left-aligned i16 at every resolution; the RAW packer
takes the high byte:

```c
out[o++] = (uint8_t)(((uint16_t)v >> 8) & 0xFFu);   /* enf_stream.c */
```

Properties, each proven in the mirror:

1. **The legacy RAW wire byte is bit-identical** for all 256 codes — no host
   change, no protocol change, no compatibility break.
2. Aggregates land on the correct scale, so the host's existing
   `sums[i] / SumK` decode is suddenly right.
3. Packed RAW stops escaping.
4. The on-board FFT gets honest volts.
5. **AVG/RMS regain real averaging precision** — averaging two adjacent 8-bit
   codes now recovers the half-LSB midpoint (128) instead of snapping to the
   1-code grid. The narrowing had been throwing the averaging gain away.
6. Resolutions 10/12/14/16 are bit-identical before and after; the narrowing
   was an 8-bit-only special case.

### What the battery caught — twice

This round's two mistakes were both *mine*, and both were caught by execution
rather than by review:

- The mirror rejected my claim that mid-scale AVG shows the error. It doesn't;
  128 is the fixed point. The witness now asserts that *as the law*.
- The C battery rejected my new port-stub check `engine_sample(0,0,8) == 0`. An
  8-bit conversion lands **right-aligned as 0..255** in the halfword, so
  mid-scale is `0x80`, not `0x8000`. The witness now pins that convention too.

`test_port_stub.c`'s single `engine: 8-bit resolution shifts` check pinned the
*old* convention. Per the standing rule it was **strengthened, not deleted** —
one check became four, proving left-alignment, real quantization, mid-scale and
full-scale.

A genuine gap also closed: **all ten `ENF_PackWindow` calls used resolution 16**,
so the 8-bit RAW packer had no test at all. It has three now.

### Verification (all executed locally, this round)

| battery | result |
|---|---|
| `firmware/enf` host tests | **295/295** |
| the same under **ASan + UBSan** | **295/295** |
| FFTA parity (2 backends) | **34/34** ×2 |
| port stub tests | **217/217** |
| `mirror_r590_adc8_scale.py` | exit 0 |

### Files

| file | change |
|---|---|
| `firmware/enf/enf_stm32_port.c` | the source stops pre-narrowing at 8-bit |
| `firmware/enf/enf_stream.c` | the RAW packer takes the high byte |
| `firmware/enf/tests/test_host.c` | **+3** — the first 8-bit RAW packer tests |
| `firmware/enf/tests/stubs/test_port_stub.c` | 1 check → 4, pinning the new law |
| `tools/mirrors/mirror_r590_adc8_scale.py` | **new** — 13 witnesses, exit 0 |
| `tools/verify_checkout.py` | 6 R590 markers |

**Host C# is deliberately untouched** — `RawI8` occurs in only three places,
all in the decode path, and no fixture pinned the old wrong aggregate values.
The fix needs a **firmware flash** to reach the board; the PC side needs
nothing.

---

## R589 — the first CI verdict in the project's history, and the first real bug it caught

**Stamp:** `R282.589` · `0.1.589` · 2026-11-04

### The headline: a machine finally compiled this code

For ~300 rounds every claim of "it builds" was an unverified assertion typed by
an agent with no compiler. R588's CI workflow went live and **run #1 reported
back**:

```
commit 80e8ecd · run #1 · branch arena/62dd0a63-projech-ocsfft
build:     **success**        <-- the whole solution, Windows, net472
self-test: **failure**        Passed: 6369   Failed: 1   (core)
                              Passed: 6391   Failed: 1   (runner total)
runner build tag: ENF OcsFFT — core self-test build R282.588 · 2026-11-04
```

Two facts from that, both worth stating plainly:

1. **R588's C# compiles.** `LiveIngestBuffer`, the eight edits to
   `LogicAnalyzerWindow.xaml.cs`, the 46-check battery — a real MSBuild on a
   real Windows runner accepted all of it. The triple-buffered ingest is no
   longer a claim.
2. **All 46 R588 checks passed.** Verified by grepping the published
   `report/console-log.txt`: 46 `R588:` checks, zero of them in a `[FAIL]`.

### The one failure was not R588's — and it is exactly the disease

```
— Digital pattern table (R584)
  [PASS] R584: a counter of four counts zero to three
  [FAIL] UNCAUGHT in Five fronts: cursors, table ops, patterns, continuation
         (R584) — System.ArgumentException: The counter needs at least one state.
```

The offending witness, `FiveFrontBatteryTests.cs` L105:

```csharp
SelfTest.Check(PatternTable.Counter(0).Length == 0,
    "R584: a counter of zero asks for nothing", "empty");
```

And the product, `PatternOut.cs` L123-128:

```csharp
public static uint[] Counter(int count)
{
    if (count < 1) throw new ArgumentException("The counter needs at least one state.");
```

**The product is right.** It refuses a zero-state counter exactly as its
sibling `WalkingOne` refuses zero lanes — consistent, defensible, honest. The
*test* was the lie: written by eye at R584, never executed, asserting a return
value the method cannot produce.

This is the single most useful thing that could have happened. The very first
automated run found a guessed expected value — the precise failure mode the
mirror discipline exists to kill.

### The hidden damage: an uncaught throw silently truncates a battery

It threw, so the R584 battery **aborted at line 105**. Every check below it —
the walking-one lanes, the UART frame, the block continuation, the cursors —
**never ran at all**, for however many rounds. The counts looked healthy
because skipped checks are invisible: they are not failures, they are nothing.
A battery can be two-thirds dead and still report green.

Fixed by asserting the honest behaviour:

```csharp
SelfTest.CheckThrows<ArgumentException>(
    delegate { PatternTable.Counter(0); },
    "R589: a counter of zero states is REFUSED, not silently empty");
```

Run #2's count should now rise by more than one — the revived R584 checks plus
R589's own battery. If any of those revived checks fail, they were already
broken and merely unreachable.

### R589's own work: the scope's deep ring stops losing samples in silence

His standing question — *"does the ADC path keep every sample?"* — has three
answers in the scope, and one of them was a silence:

| ring | caps at | counted? |
|---|---|---|
| `LiveRecord` | user budget | yes, since R170 |
| `ScopeTapChannel` | 1<<19 /ch | yes (`overflowDropped`, `GapSeq`, `WireGapMark`) |
| **`ScopeAcquisition.DeepRing`** | its capacity | **NO — wrapped in total silence** |

`DeepRing` backs `_deepBuffer`, `_persistRings`, `_xyRings`, the 512-deep
`_trendRing` and `ScopeTapHub`'s ring. A scope that had quietly forgotten half
its deep history looked identical to one that had kept all of it.

Three additive members — `TotalAppended`, `DroppedSamples`, `Overflowed`.
**Behaviour is unchanged**: still wraps, still keeps the newest, still never
shifts. It can now *tell you*.

The semantics that required a decision:

- **`RemoveHead` is a consumer drain, not a loss.** Never counted. The freed
  slots refill with no phantom drop.
- **An oversized chunk loses twice** — everything held is evicted *and* the
  chunk's own head never lands. Both are counted.
- **Exactly full is not a loss.** 4 into a 4-ring drops 0.
- **`Clear()` resets the books**, not just the pointers.

Every expected value in `DeepRingLossTests.cs` came from
`tools/mirrors/mirror_r589_deepring_loss.py` (9 scenarios, exit 0), not from
the keyboard. Measured witnesses, including the ones worth arguing with:

- 20 × 64 Ki into a 1 Mi ring → appended 1 310 720, **dropped 262 144**.
- Fuzz, seed 589, 3000 ops: `46722 − 43803 − 2822 = 97` — the books balance.
- The tap's 1<<19 ceiling in seconds: **0.146 s** at 3.58 MS/s, 0.074 s at
  7.06 MS/s, **0.050 s** at 10.43 MS/s tri-phased. That is the real depth of
  the scope's "deep" history at full rate, and it is now a number he can
  disagree with instead of a mystery.

### A defect in the CI harness itself, found by reading its own output

`SelfTest` writes through `Console.Write` with **no newlines** — the captured
log is one enormous line. The workflow's `Get-Content | Where-Object` parsing
therefore swallowed the entire run into the `build tag:` field and printed
`## FAILURES … none - Failed: 0` **while a real failure existed**. A reporting
layer that hides failures is worse than none.

Rewritten in `tools/ci/build-and-selftest.yml` to regex the raw text:
`[regex]::Matches($raw, 'Passed:\s*(\d+)\s+Failed:\s*(\d+)')` for the counts,
`'\[FAIL\](?:(?!\[PASS\]|\[FAIL\]).){0,400}'` for every failure wherever it
sits, plus a guard that shouts if `Failed: N > 0` yet no `[FAIL]` was matched.
**This file must be re-copied to `.github/workflows/` by hand** — the agent's
token still cannot write that path.

### Files

| file | change |
|---|---|
| `src/OcsFFT.Core/Signals/ScopeAcquisition.cs` | `DeepRing` + 3 counters, 5 edits, behaviour unchanged |
| `src/OcsFFT.Core/SelfTest/DeepRingLossTests.cs` | **new** — 8 scenarios, 20 checks, all mirror-derived |
| `src/OcsFFT.Core/SelfTest/FiveFrontBatteryTests.cs` | the R584 lie replaced with `CheckThrows` |
| `src/OcsFFT.Core/SelfTest/SelfTest.cs` | `RunCase("DeepRing loss accounting (R589)", …)` |
| `tools/mirrors/mirror_r589_deepring_loss.py` | **new** — 9 scenarios, exit 0 |
| `tools/verify_checkout.py` | 8 R589 markers at the head |
| `tools/ci/build-and-selftest.yml` | log parsing rewritten |

---

## R588 — the logic analyzer stops losing samples (his order, finally actioned)

**Stamp:** `R282.588` · `0.1.588` · 2026-11-04

### What he asked for, and when

> «منطقی نیست که دیتا از دست بره … حافظه که زیاد داریم. از بافر حلقوی بیا به
> double buffer یا حتی triple buffer. تأخیر در نمایش مهم نیست، از دست رفتن
> دیتا مهمه.»
>
> *"Losing data makes no sense — we have plenty of memory. Move from the
> circular buffer to double or even triple buffering. A delay in the DISPLAY
> does not matter; losing DATA does."*

This has been a standing order for many rounds and was **never an active work
item**. R587's state-of-the-project report named that as failure #4. R588
actions it.

### The real loss site — it was not the ring

The first thing the audit killed was the obvious suspect. `LiveRecord` (the
100 MB … 100 GB retention ring) is **not** where samples were disappearing: it
only rotates when the user's own budget is full, and it counts every sample it
rotates out (`DroppedSamples`).

The loss was one layer upstream, in the hand-off:

```
board --UDP--> parser thread --> _logicPushQueue  (HARD CAP: 16384 events)
                                      |
                                      v
                 LA live worker: Parse + RLE Expand + ushort->uint widen + Append
                                      |   <-- takes _liveGate
                                      v
                                 LiveRecord
                                      ^
                                      |   <-- the UI takes the SAME _liveGate
                                 chart repaint, LatestContiguous, status line
```

The live worker is a **single thread** that did every expensive thing inline
and then blocked on the very lock the UI holds while rendering. Arithmetic at
the board's fastest logic rate:

| quantity | value |
|---|---|
| push rate at 20 MS/s, ~472 samples/event | **~42 000 events/s** |
| host queue cap (`LogicPushQueueCap`) | **16 384 events** |
| UI stall needed to overflow it | **~390 ms** |

One slow repaint over about four tenths of a second was enough. After that
`EnfDevice` refuses the whole stream until re-arm:

> *"Logic push queue overflowed on the host; retained events were drained,
> N event(s) rejected; missing sample count and continuity are unknown."*

That is exactly the sample-drop / sequence-discontinuity / queue-overflow trio
in his `error.txt`. It is a **single-buffer problem**: the producer could not
make progress unless the consumer was keeping up.

### What shipped

**`OcsFFT_Solution/src/OcsFFT.Core/Capture/LiveIngestBuffer.cs`** — the triple
buffer he asked for, by name.

```
[ fill block ]  ->  [ ready queue ]  ->  [ free pool ]
 producer-owned      published, FIFO      recycled
```

* The producer **never waits for the consumer**. It copies into a block it owns
  outright (no lock) and takes the gate only to publish a full block and pick
  up a free one — an O(1) reference swap.
* When the free pool is empty the producer **allocates a new block instead of
  dropping a sample**. That is the whole point of his order: a stalled consumer
  costs RAM and display latency, never data.
* Growth is bounded by an explicit **hard in-flight budget (512 MB default,
  ≈6.7 s of slack at 20 MS/s)** so a wedged consumer cannot OOM the app.
  Crossing it is counted and printed — never silent.
* **Seams are preserved exactly.** A discontinuous write starts a fresh block,
  so every published block is one contiguous segment with a single `IsSeam`
  flag that replays into `LiveRecord.Append(w, n, seam)` one-for-one.
  `LiveRecord` itself was **not modified**.

**Wiring in `LogicAnalyzerWindow.xaml.cs`** — all three live legs (UDP push,
circular-DMA poll fallback, and the finite-slice leg) now write to the ingest
buffer instead of locking `_liveGate`:

| site | before | after |
|---|---|---|
| push leg hot loop | `lock (_liveGate) { Append }` per event | `_liveIngest.Write(...)`, no lock |
| poll leg hot loop | `lock (_liveGate) { Append }` per slice | `_liveIngest.Write(...)`, no lock |
| gap with no payload | `lock (_liveGate) { MarkNextAppendDiscontinuous() }` | `firstSlice = true` — rides the buffer **in stream order** instead of racing ahead of queued samples |
| board rate | `_liveRate` written under the lock | `Interlocked` latch, applied at drain |
| worker, end of batch | — | `Flush()` + `DrainLiveIngest(false)` → `Monitor.TryEnter`, **skips if the UI is rendering** |
| UI status / chart | read the record directly | `DrainLiveIngest(true)` first — the UI is taking the lock anyway, so it pays the drain and guarantees the backlog always lands |
| `StopLive` | froze the record as-is | flushes + drains **before** anything reads it, so stopping no longer discards up to a block of real samples |

The status line now states its own position out loud: `staged N`,
`buffer grew N×`, and `INGEST BUDGET FULL: N refused` if it ever happens.

### The witnesses were MEASURED, not guessed

This is the deliberate fix for the pattern that cost the last several rounds.
The sandbox has no C# compiler, so expected values were written by eye and
ENF's bench was the first compiler the code ever met — 6283/8, 6288/3, 6325/2,
6336/2, and **every one of those failures was a wrong expected value, not a
product bug**.

So: **`tools/mirrors/mirror_r588_live_ingest.py`** transcribes the same
semantics in Python and *executes* the scenarios. Every number in
`SelfTest/LiveIngestBufferTests.cs` is that mirror's printed output.

```
$ python3 tools/mirrors/mirror_r588_live_ingest.py      -> exit 0
```

| scenario | measured witness |
|---|---|
| sub-floor budget raised | 0 → **192 bytes / 48 samples** |
| ctor pre-allocation | **3 blocks**, free pool 2 |
| 100 samples @ block 16 | **6 ready** before flush, **7** after, 7 segments, seams `[T,F,F,F,F,F,F]` |
| seam placement | segments **(8, seam)**, **(4, seam)** |
| stalled consumer, 128 samples, 640 B budget | dropped **0**, growth **5**, allocated **8**, peak **128** |
| ceiling: offer 160 into a 64-sample budget | accepted **64**, refused **96**, refusals **1**, ready **3** |
| recovery after drain | refused **0** |
| interleaved fuzz, 408 141 samples | received **408 141**, dropped **0**, in order |

`LiveIngestBufferTests.Run` is registered in `SelfTest.cs` and adds **36
checks**. If the battery and the mirror ever disagree, the mirror is the one
that actually ran — re-run it before touching product code.

### Oscilloscope audit (his second question: "does the ADC path lose samples?")

**Yes, in two places, and one of them is silent.** His suspicion was correct.

1. **`ScopeAcquisition.DeepRing` — silent overwrite, no accounting at all.**
   `AddRange` wraps and overwrites with **no `DroppedSamples`, no
   `TotalAppended`, no overflow flag** — unlike `LiveRecord`, which counts
   everything it evicts. `OscilloscopeWindow._deepBuffer[ch].AddRange(chunk)`
   is therefore a path where data can vanish with nothing on screen saying so.
   This violates the project's own no-fake-data rule.

2. **`ScopeTapChannel.RingCapacity = 1 << 19` = 524 288 samples per channel.**
   At the single-ADC ceiling of 3.58 MS/s that is **0.146 s** of history. Any
   consumer slower than ~7 Hz starts losing samples. This one *is* counted
   (`overflowDropped`, `GapSeq`, `WireGapMark`), so it is honest — but it is
   still loss, and the same `LiveIngestBuffer` is the remedy.

Not fixed this round — the LA was the named order and the scope deserves its
own round rather than a rushed second refactor in a file that cannot be
compiled here. **Queued as the first item of R589.**

### Verification run in-sandbox

| check | result |
|---|---|
| `tools/mirrors/mirror_r588_live_ingest.py` | exit 0, all invariants hold |
| `tools/static_checks.py` | **all 543 checks passed, EXITCODE=0** |
| `tools/ledger_check.py` | 40 / 89 / 33, no problems |
| `tools/verify_checkout.py` | CURRENT |
| `firmware/enf/tests/run.sh` | 214/214 |
| C# compile | **not possible here** — see R587 §5.0 and the CI note below |

Three static failures were raised by this round's own edits and all three were
fixed before commit: missing UTF-8 BOM on the new sources (the `edit_file`
tool strips BOMs — watch for this), the R279 permanent check that guards
`tools/ci/console-selftest.yml` (restored byte-identical), and the R282v dead-
code census catching an unused `WaitTake` overload (removed, along with the
now-pointless `Monitor.PulseAll`).

---

## R587 — state of the project

See **`docs/STATE_OF_THE_PROJECT_2026-11-04.md`** (Persian): what the project
is, where it actually stands against a verified health baseline, why progress
had been slow, and the proposed P0–P3 order.

**CI (R587 §5.0, carried into R588).** `tools/ci/build-and-selftest.yml` is
ready: a Windows leg that builds the **whole solution including the WPF App**
and runs the Core self-test, plus a 1×-cost Linux leg for the static battery,
the firmware C tests and the mirrors. Both publish their verdict to a git
branch (`ci/selftest`, `ci/static`) so the result is readable with a plain
`git fetch` — no Actions UI, no Actions API token.

**It is still not active.** The agent token may not write `.github/workflows/`,
so activation is a one-time copy by the repo owner:

```bash
git pull
mkdir -p .github/workflows
cp tools/ci/build-and-selftest.yml .github/workflows/
git add .github/workflows/build-and-selftest.yml
git commit -m "ci: activate build + self-test"
git push
```

Note that an earlier agent left the same kind of harness at **R279**
(`tools/ci/console-selftest.yml`) and it was never activated. Roughly 300
rounds of blind-compiled test witnesses followed. This is the single highest-
leverage five minutes available on this project.
