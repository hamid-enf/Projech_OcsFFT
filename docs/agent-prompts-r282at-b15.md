# R282at-B15 — the X-timing agent wave (three prompts + the evidence dossier)

The user's testimony (2026-10-09, the normal-mode session — his words,
kept close to verbatim):

> «چنل یک و چنل دو بی‌اندازه نیستن طول محور ایکسشون — واجی با اینکه
> خاموششون هم نکردم، فقط فرکانس‌هاشون فرق می‌کنه (50Hz در برابر 1kHz).
> تایم دیویژن روی 500ms است؛ چنل یک تقریباً از یک‌دهم تا یک‌پونزده
> [ثانیه] — شیفت به عقب ثابت است: هر دو با هم تکون می‌خورن، فقط
> انگار چنل یک زودتر شروع کرده، عقب‌تر است. بعد از روشن‌کردن دوباره
> تا چند ثانیهٔ اول با هم برابرن؛ وقتی به حوالی ۵-۶ ثانیه رسید،
> اختلاف و دریفت پیدا می‌کنن. پوزیشن ایکس چنل یک را بردم روی 100ms —
> مرزتر شدن، بهتر شدن. شکم می‌رود به اینجا که با تایم دیویژن بالا
> پایین + خاموش/روشن کانال، جایی طول داده‌ها با هم برابر نمی‌شود،
> تایمینگ به مشکل می‌خورد، و کرش می‌کند.»

His ask: investigate the X-timing subsystem FULLY first, then debug
again. His standing rules apply unchanged: **«بدون عدد، نه نظریه»**
(no theories without numbers), numbered cards, audit-only for this
analytical round — NO product code changes by the agents; the product
round lands only after the reports.

---

## THE EVIDENCE DOSSIER (shared by all three agents)

### D1 — The symptom, structured

- Two rolling channels, SAME sample rate (one wire, one clock), different
  signal frequencies (CH1 = 50 Hz, CH2 = 1 kHz per the bench census
  `meas=`).
- Their DRAWN windows have UNEQUAL horizontal extents: CH1 starts
  earlier (extends further left); both track the live edge together
  (they move as one); the relative offset is CONSTANT in time.
- After a (re)start the first seconds are ALIGNED; the divergence
  appears at ~5-6 s and then persists.
- Moving CH1's X-position selector to +100 ms IMPROVED the alignment
  (a manual, per-channel compensation partially cancels the offset).
- No channel was toggled in the first observation; only frequencies
  differ.

### D2 — THE METER GAP (this wave's first discovery, verify it)

The census fields that watch X placement are all END-based:

- `xe=` — BuildCensusXe (OscilloscopeWindow ~7040): each channel's drawn
  END behind the live edge (TryGetLiveEdgeX − TryGetDrawnWindow.latest).
- `xdrift=` — DrawnWindowSpreadMs (~7110): the spread between the
  channels' drawn window ENDS.
- `xq=` — the axis right edge minus the live edge (~6810, the R282g
  quake meter).

`ScopeChart.TryGetDrawnWindow(ch, out latest, out spanSeconds)` ALREADY
RETURNS each line's drawn span — but NO census field prints the
per-channel SPAN. A symptom of "same ends, different STARTS" is
invisible to xe/xdrift/xq by construction. During the crash benches the
ends were aligned: the 945-line B13 bench has xe=0/0ms ×141, xe=0/4 or
4/0ms ×41, xdrift=0ms ×139 / 4ms ×43 — while the user's screen (a
different session) shows a ~1 s start offset. **Both facts can be true
at once.** The wave must confirm this gap by reading the code.

### D3 — Prior art (the repo's own history — read before theorizing)

- **R282ac** (the honest-hole round): his «بیشتر چنل یک» blink got two
  roots FIXED — the sewn feed (staging under the pump appended the
  post-gap chunk behind the pre-gap tail; the phase jump was visible on
  the 10 kHz wave, invisible on 1 kHz) and the R280 mirror wipe. The
  fix: the segment ledger (EmitWireIndex), the epoch table, and
  RenderStreamWindow's per-epoch min/max fold with NaN holes.
- **The I3 arithmetic** (an old verdict): a 16 ms skew was measured
  EQUAL on both channels — at 10 kHz it is 16% of the period (a visible
  jump), at 1 kHz 1.6% (invisible). "The shift was never CH1's — only
  its VISIBILITY was." The CURRENT symptom claims unequal LENGTHS, not
  unequal lag — decide carefully whether I3 applies or this is new.
- **R282c** (his CH1 X-shift): the census exonerated wire and drain
  (lock=0, drop=0, wire=0g, pull= equal) — "the hunt moves to the
  render/index side" — and set the rule: no more theories without
  numbers.
- **R282g**: the xq= quake verdict (the axis frozen up to six frames).

### D4 — Code anchors (all in this repo, HEAD e7ab280+)

- `SimpleLineChart.RenderStreamWindow(int line, double windowSeconds,
  double endOffsetSeconds, int budget, int sincFactor)` — line ~540:
  one snapshot under the line's leaf mirror gate (MirrorView: scalars +
  deep-copied epoch table + a linear ring view), then the fold OUTSIDE
  the gate; per-epoch bucket grid; stride from the window; NaN pairs
  for holes; budget-capped pair count.
- `SimpleLineChart.ReanchorStream(int line, double tOffsetSeconds)` —
  line ~363; `_streamTOffset[line]` at ~890 (remembered for mid-run
  offset changes).
- `OscilloscopeWindow._chanSkew[ch]` (~610, set ~2046 from the device's
  deskew) + `ApplyXPosition(ch)` (~1239):
  `ScopeChart.ReanchorStream(ch, _chanSkew[ch] + XPosSeconds(ch))` —
  the per-channel horizontal machinery the user's +100 ms rode.
- The mirror law: `MirrorMaxCapacity = 4,194,304` samples/line (at
  1 MS/s that is 4.19 s of history — NOTE the proximity to his 5-6 s
  divergence onset; at 100 kS/s it is 41.9 s), `_mirrorStart/_mirrorHead/
  _mirrorCount`, the epoch table (`ep=` counts per channel), grow-in-
  place via `GrowStreamMirrorCapacity(RollingMirrorTarget())`.
- The stall/hide/rejoin law (B11): a plateaued channel's frozen series
  leaves the live view past the sick threshold; the first live pull
  rebuilds it in ONE census (`stall=H/R`). The B13 bench printed
  `stall=0/2` and `stall=1/0`.
- FIFO-ONCE (B13, current): every run starts BOTH render series at the
  fixed 2,097,152-pair ceiling; no mid-run series swap exists anymore.
- The budget law: `StreamDrain.PointsPerTick` / the profile's
  ScopeMaxPointsPerRender — the rewrite's pair cap per pass.

### D5 — The numeric record (preserved logs)

- `docs/logs/bench-2026-10-09-r282at-B13-fifo-death-945lines.log` —
  the FIFO-ONCE bench that died twice: xe=0/0 ×141, xe=0/4|4/0 ×41,
  xdrift=0 ×139|4 ×43; xq mostly 0..13 ms; 214 knob lines all
  `fifo=2.10 Mpts fixed`; mem bounded; two deaths (t=54 s abrupt,
  t=171 s the FEEE), 6 freezes, 106 wire-gap bursts.
- `docs/logs/bench-2026-10-09-r282at-B13-dump-transcript-886lines.log`
  — the dump: the GC plan_phase walk desynced at 24 unparseable bytes
  between a dead AutomationPeer[64] and a live marked [128]; rdx = a
  sample-like double 3.8 MB away inside the receive thread's allocation
  context.
- `docs/logs/bench-2026-10-06-r282at-B12-pageheap-358lines.log`,
  `.../bench-2026-10-06-r282at-B12b-resampler-102lines.log` — the
  earlier deaths; the B12b pre-death session printed
  **xq=-992..-111 ms** once (a ~1 s axis-edge anomaly — the same order
  of magnitude as the user's on-screen offset; what does it mean?).
- `ocsfft-2026-10-06.log` (the user's live file) holds the newest
  session's tail.

### D6 — The machine facts

Windows 10 19045, 8 logical procs, .NET Framework 4.8.1 RTM CLR
(4.8.9310.0, unserviced since Aug 2022), touchscreen/pen present (the
touch stack — wisp.dll, penimc2_v0400.dll, tiptsf.dll,
textinputframework.dll — loads in every session on this machine).
Every known death happened under an attached debugger (VS: the 00:49
FEEE with the text-engine frame; WinDbg: the 00:56 death the dump
captured). A clean-EXE control bench (card B31 session 1) was run by
the user in normal mode — the crash outcome is NOT yet reported; the
X-offset observation above comes from that session.

---

## AGENT 1 — the span audit: where unequal lengths are born

You are auditing a WPF oscilloscope's rolling-mode render placement.
The user sees two same-rate channels whose DRAWN windows have unequal
horizontal extents (CH1 starts ~1 s earlier, constant, appearing at
~5-6 s into the run, partially cancellable by CH1's X-position).
Every census meter that watches X placement is END-based (xe=, xdrift=,
xq=) — none prints the per-channel drawn SPAN that TryGetDrawnWindow
already returns. Your job: find every code path that can make two
lines' drawn spans differ, and rank them by fit to the symptom.

Method (file:line or it didn't happen):

1. Trace the per-line span end to end: RenderRollingLiveView →
   RenderStreamWindow(line, windowSeconds, endOffsetSeconds, budget,
   sincFactor) → the bucket grid (left/right/stride/buckets) → the
   per-epoch fold → what the series finally holds. Write the ALGEBRA of
   "same end, different start": span = f(windowSeconds, mirror held,
   epoch holes, endOffset/skew, budget exhaustion, stride, FIFO
   overflow, the left-edge rule). Which terms are per-line?
2. For each per-line term, decide: can it produce a CONSTANT ~1 s
   offset? Appearing at ~5-6 s? Surviving without channel toggles?
   Partially cancellable by a +100 ms per-channel offset? Rank.
3. The mirror capacity law: MirrorMaxCapacity = 4,194,304 samples per
   line. At 1 MS/s that is 4.19 s of retention; the user's divergence
   onset is ~5-6 s. Compute the onset at his actual rate (unknown —
   treat 100 kS/s and 1 MS/s both) and say whether the cap can clip ONE
   channel's span but not the other's, and what would keep the ends
   aligned while the starts differ.
4. The epoch table: a channel with wire holes carries more epochs; does
   the per-epoch fold shorten its drawn span (holes are NaN pairs — do
   they shorten the SERIES' x extent or only break the line)? Check
   what `ep=` printed in the benches per channel.
5. ReanchorStream/_streamTOffset/_chanSkew: exactly what does a mid-run
   re-anchor do to the NEXT fold's left edge? Does ApplyXPosition's
   skew+xpos ride per-line into the grid?
6. Specify the missing meter precisely (audit-only — you do NOT change
   code): a `span=` census field printing each line's drawn
   spanSeconds and the window's own seconds — one line each — and the
   exact decision table it buys (span<window on one line only = which
   family).

Deliver: the ranked candidate list with the algebra, the code
citations, the onset arithmetic, and the meter spec.

## AGENT 2 — the forensic numbers: every span proxy in the record

You read logs, not theories. Extract from EVERY preserved bench log
(D5) the per-census values of xe=, xq=, xdrift=, ser=, vis=, ep=,
mir=, xw=, box=, srs=, adv= — per rung and correlated with the event
timeline (Timebase knob lines, stall=H/R, wire-gap bursts, freeze
WARNs, run starts).

Answer with tables:

1. In the B13 death bench, were the drawn ENDS ever unequal beyond
   4 ms? (The distributions say no — confirm and quantify.)
2. The B12b outlier xq=-992..-111 ms: pin its census row, its rung,
   the knob/stall/wire events within ±5 s, and read the code
   (OscilloscopeWindow ~6810, ~7638) for what xq measures — is a
   -992 ms axis-right-edge the same family as the user's +1 s
   start-offset, or its mirror image, or unrelated?
3. The ser=/vis= pair per rung (points drawn vs visible budget): does
   any rung show one channel's pair count implied-different? ser= is
   per-channel or worst-of? (Read the emission code and say.)
4. The 5-6 s constant hunt: list every constant/law in the D4 anchor
   set whose value lands in 4-7 s at the bench rates (the 4.19 M
   mirror cap at 1 MS/s; the B11 sick threshold — find its value in
   code; the retention quantum; anything else). Which of them can
   fire at ~5-6 s WITHOUT a channel toggle?
5. The stall ledger: every stall= row in every log — which channel,
   when relative to the visible symptoms, and what the rejoin did to
   the drawn edge afterwards.

Deliver: the tables, the xq=-992 verdict, the ranked 5-6 s constants,
and a "what the record already proves / cannot yet see" summary
(the span gap being the known blind spot).

## AGENT 3 — the crash adjacency: is the span defect the poisoner's accomplice?

The crash record (D5, the dump): the GC's plan_phase walk desynced at
24 unparseable bytes between automation arrays, then swallowed a
sample-like double (167.334 s / 3.577 V) as a method-table pointer
3.8 MB into the receive thread's allocation context. The receive
thread allocates ~5,428 datagrams/s (4 MB/s). The user's hypothesis:
the X-timing mismatch (unequal lengths under churn) is where the
crash lives. Your job: audit what the churn paths do to the render
series mid-run and whether a per-line timing divergence amplifies
exactly the structures that died.

Method:

1. The three churn paths, step by step with allocations counted:
   the timebase knob ladder (the 214 knob lines of the B13 bench),
   the X-position selector (ApplyXPosition → ReanchorStream), the
   channel toggle (hide → rejoin rebuild). For each: what mutates the
   XyDataSeries (Clear? Append? count), what allocates (per event,
   per second at the bench cadence), what touches native code
   (SciChart's append/resample path — the 2,529-DllImport native
   module in BOTH renderer arms).
2. The series rewrite cadence in the benches (rwr=44-52/s ×2ch):
   with UNEQUAL per-line point counts (the span defect), does the
   per-epoch fold produce different pair counts per line — and does
   the budget cap interact with the fold so that one line's rewrite
   appends while the other's clears (a cadence beat)?
3. The NaN law (B13's F-12 fixed ContainsNaN=true): with per-epoch
   NaN pairs, does the native resampler's NaN path allocate or behave
   differently on the hole-heavy line? (This is a hypothesis
   generator only — you cannot run the native code; say what the
   SciChart public contract documents about NaN in FIFO series and
   cite it.)
4. The verdict format: for each audited path — audit-clean (managed,
   bounds-checked, lock-guarded) vs native-touching; and ONE ranked
   list: which churn×divergence interaction most plausibly stresses
   gen0 allocation and the structures the dump caught. Numbers or
   "cannot determine from the record" — no theories without numbers.

Deliver: the allocation ledger per churn path, the cadence-beat
analysis, the NaN/native notes with citations, and the ranked list.

---

## The report-back contract (all agents)

- Findings as `file:line` citations or log-line quotes; every claim
  carries a number or a code citation; an explicit "could not verify"
  section for the rest.
- NO product code changes — audit-only. Propose patches as text
  (the product round lands after the reports, as its own numbered
  round with its own static/mirror pins).
- End with: (a) your top candidate for the visible span offset,
  (b) the single cheapest next number that would kill or confirm it.


---

## D7 — THE CLEAN-EXE SESSION (arrived after the wave was armed — DECISIVE, read first)

The user ran the never-run control (card B31 session 1): the app
launched directly from bin\Debug\net472\Enf.OcsFFT.App.exe, NO
debugger (zero attach markers in the log), on the touchscreen machine.
Preserved: docs/logs/bench-2026-10-09-r282at-B32-cleanexe-death-353lines.log.

**Verdict 1 — debugger-independence PROVEN.** The process died the
same death on the clean EXE: run 2 (2ch/100kS/s, win 5 s at start)
under a rapid timebase ladder (30 knob turns in 48 s, bouncing
500 µs <-> 10 s/div) — last line 11:23:44.329 (knob -> 100 ms/div,
t=99 s, mem=1060/822 MB), no finals, no teardown, NO freeze WARNs in
run 2 at all, and ZERO wire-gap bursts in run 2 (run 1 at 1 MS/s had
~100+). The death came with a CALM receive path and no warnings. The
VS/WinDbg tooling theory is dead; the poison lives in the process.

**Verdict 2 — the UIA walk is REAL, CONTINUOUS, and debugger-free.**
The B14 detector fired 8 throttled lines: ask #1 at 11:20:00.5, #10 at
+0.6 s, #100 at +10 s, #1000 at +24 s, #2000 at +95 s, #3000/#4000/
#5000 through run 2 — **5,000 chart peer asks in 220 s = 22.7 asks/s
sustained**, through idle, frozen view, and both runs. Yet the chart
is fenced (null peer) and it STILL died — so either the walk on OTHER
controls' peers carries the poison, or the walk is innocent. The
dump's AutomationPeer[64->128] arrays belonged to some OTHER subtree
(the chart's peer was never created by B14's build).

**Verdict 3 — the user's rate A/B confirms the rate-dependent law.**
At 1 MS/s the ~1 s start-offset shows (divergence ~5-6 s); at
100 kS/s he saw NO drift (the mirror cap holds 4.19 M samples = 4.19 s
at 1 MS/s but 41.9 s at 100 kS/s). Agent 1's mirror-cap candidate is
now the one to beat. Note also run 2's transient: xe=0/100ms and
xdrift=100ms at t=1-6 s healing to 0 by t=10 s (a rung-transition
END-difference that heals — different from the persistent START
difference the user sees at 1 MS/s).

**New mysteries for the wave:**

- **ep=7/1 and 9/1** — CH1's mirror carried 7-9 EPOCHS vs CH2's 1,
  acquired in run 2's FIRST 10 s with ZERO wire-gap WARNs (the WARN
  counts wire-level dseq gaps; the epochs say CH1's stream holed
  anyway), then **ep reset to 1/1 at ~t=50-54 s** — exactly when the
  first knob turn of run 2 landed (11:22:56.373 = t=50.6 s). What
  resets an epoch table on a knob? (GrowStreamMirrorCapacity?
  A series rebuild? Find it.) CH2 never holed. Why does CH1 alone?
- **xq= extreme negatives at the big rungs**: xq=-464..110551 ms at
  t=1 s (the axis right edge 110 s behind the live edge at RUN START),
  -1872..11, -2801..-1809 (t=29 s, 50 s window), -2490..-1530 (t=63 s,
  100 s window). The axis falls SECONDS behind the live edge at the
  rungs where the window (100 s at 100 kS/s = 10 M samples) exceeds
  what the 4.19 M mirror can hold. Read what xq= measures and whether
  this is the honest "not enough history yet" or a placement defect.
- **mem peaked 1443/1213 MB** at t=54 s (the highest observed yet;
  run 2 grew the mirror to 4.19 M/ch) then dropped to 793/325 by
  t=59 s. The death came at 1060/822. Bounded, but the peak is new
  territory — worth a growth law check.
- Run 1 (1 MS/s, the user's offset session, 500 ms/div with pos-x
  +100 ms on CH1): ~100+ wire-gap bursts, asks throughout, no death
  in run 1 — the death came in run 2 at 100 kS/s under the ladder.

Agent assignments unchanged; D7 feeds agent 1 (the epoch/xq/mirror
laws), agent 2 (the numbers above are your head start — verify and
extend them from the log), agent 3 (the calm-wire death + the asks
while fenced).
