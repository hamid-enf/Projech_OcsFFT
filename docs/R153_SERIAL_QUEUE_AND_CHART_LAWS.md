# R153 — the serial queue, the chart's end of data, and the crash that leaves evidence

His bench log opened this round with one hard failure (the device self-test
died on a 4096-point upload) and five reports: an intermittent close on the
**Single** button, serial interference between tools, the digital chart
drawing a slope after the data ends, zoom/pan/fit disagreeing, and the Apply
button hiding until the panel is widened. Plus the standing question about
the **Pattern Out** window. Every one of them is answered below.

---

## 1. The self-test crash — the sixth home of one number (fixed)

```
System.ArgumentOutOfRangeException: Points must be 1..1024, got 4096.
   at EnfPwmPatternRequest.BuildPayload()  (EnfProtocol.cs)
```

R152 raised the pattern table to **4096 points** and updated five homes of
that number (firmware `ENF_PAT_MAX_POINTS`, `PwmPatterns.MaxPoints`, the
mirror's `PAT_MAX`, and the two carrier comments). `EnfProtocol`'s
`PwmPatternMaxPoints` was the **sixth** home and the only one the R152 check
did not compare — so the app planned a 4096-point table and the carrier
refused it before a single byte went on the wire.

* `EnfProtocol.PwmPatternMaxPoints` is now `4096`.
* `check_r152_pattern_room_and_session` compares **all six** homes; a drift
  anywhere now fails the battery instead of reaching his bench.
* The device self-test keeps the 4096-point card (17 chunk frames, content
  verified by the FNV sum).

**Lesson pinned:** a raised ceiling is a repo-wide figure, not a local one.
Every home is compared, forever.

---

## 2. Serial interference — the command plane is a FIFO now

### The bug (real, and exactly as he suspected)

`EnfDevice` serialised commands with `lock (_commandLock)`. Two properties
of that lock are not enough:

1. **A monitor is mutual exclusion, not ORDER.** Thread A can arrive first
   and still lose the lock to thread B. The wire then carries B's command
   before A's — the opposite of the order the operator caused.
2. **An operation is not one frame.** A pattern upload is `1 + ceil(n/255)`
   frames (a 4096-point table is **17**). The lock was released between
   frames, so another thread's `SET_PWM` could land **between the plan frame
   and a data chunk** — and the board's staging is shared: the plan of one
   operation with the table of another, a `ST_PARAM` refusal, or a table
   that is not the table we think we sent. From the outside that is "another
   program closed" — exactly his report.

### The law now (his order: «سریال رو صف‌محور کن»)

* `EnterCommandQueue()` hands every caller a **ticket** in ISSUE order
  (`_queueLastIssued++`) and the wire serves `_queueNextTicket` — strictly
  0, 1, 2, … The ticket is taken **before** any wait, so admission is the
  cause's order, never the monitor's wake order.
* `BeginCommandBatch()` leases the wire across many frames. The lease is
  nestable, re-entrant for its owner, and everyone else queues behind it in
  ticket order.
* `SetPwmPattern` holds **one lease for the whole upload** — plan, every
  chunk, and the content verify. A foreign command cannot enter.
* `EnfDevice.CommandQueueDepth` is the honest gauge (a stuck upload is
  visible instead of looking like a freeze).
* The old `lock` stays inside the FIFO as the deepest safety net.

Pinned by a new device card: a second thread commands the same board while a
600-point upload (3 frames) is in flight — the plan and both chunks must be
**contiguous** on the wire, with no `SET_PWM` between them, and the queue
depth must return to zero.

**Honest limit:** the FIFO orders the commands the *app* issues. A second
terminal program writing to the same COM port is outside every law we can
enforce — Windows gives the first opener the port, and a second opener gets
`UnauthorizedAccessException` (the app reports that). If his "closed
program" was that other tool, it closed on ITS OWN port error, not ours.

---

## 3. The Single crash — what was found, what was fixed, and how we catch it

He cannot reproduce it on demand ("first time or tenth time"). This round
does three things: removes the two paths that could plausibly do it, and
makes the next occurrence **leave a file**.

### Found

* **`RenderPreview`/`SetViewWindow` never owned the X axis.** `DigitalLaneChart`
  declared `AutoRange="Always"`, and the range handler *returned early* when
  the new range "looked like" auto-range (a 10 % heuristic against a live
  extent). The axis therefore stayed in AUTO, and every later
  `Clear()` + per-lane `Append()` re-fitted the view to whatever data
  happened to be on the series **at that instant**. That transient partial
  extent is also the most likely author of the "mystery slope after the last
  sample", and the reason a zoom or a fit "stuck" only sometimes.
* **A render frame could run against a half-torn-down session.** Single in
  rolling mode is a `Stop()` (device teardown + stream stop) that can land
  between two composition frames. Any exception raised from a
  `CompositionTarget.Rendering` callback reaches the dispatcher outside any
  user action — the worst possible moment, and on the native half of the
  path it can take the process with it.

### Fixed

* The X axis **always** leaves `AutoRange` on a non-echo range change. The
  heuristic is gone.
* `ZoomExtents` (fit) is deterministic: it pushes the exact data window
  `[0, end]` instead of asking the auto-range engine to re-decide later.
* Every lane `Clear()` + `Append()` rides `SuspendUpdates()` — one update,
  never a half-emitted lane (the batch law the rest of the app already uses).
* The composition frame is wrapped: a render fault is **caught**, logged
  once per 5 s, and the frame is skipped. It can never reach the compositor.
* The Single path is wrapped and writes a breadcrumb per stage
  (`single: rolling: freezing…` etc.), so a native death still leaves the
  last stage on disk — `Log` flushes every line.

### Evidence for the next occurrence (`CrashWatch`)

`Enf.OcsFFT.Core.Diagnostics.CrashWatch` keeps a **200-entry first-chance
ring** (type, message, top four frames, throttled log echo). Both fatal
handlers now write `crash-<stamp>.txt` beside the daily log: the fatal
exception, its inner chain, and the ring that led to it. That file — not the
whole log — is what to send.

**Native faults write no managed report.** For those, Windows must be told
in advance:

```powershell
# once, elevated
powershell -ExecutionPolicy Bypass -File tools\diagnostics\Enable-CrashDumps.ps1
```

It turns on LocalDumps for `OcsFFT.App.exe` and names the folder
(`%LOCALAPPDATA%\CrashDumps`). Then reproduce the crash and send the newest
`.dmp` plus `crash-*.txt` and `ocsfft-<date>.log`.

---

## 4. The chart's END OF DATA (his «شیب منحنی به پایین»)

His verdict: after the signal ends the chart draws a descending curve — like
a capacitor emptying — and there is no way to see where the samples stop.
The rule now, in `DigitalLaneChart`:

* The data ends at a **known second** — the capture's own last sample.
  `ShowCapture` and `AppendStream` declare it themselves; the rack declares
  the preview's span explicitly.
* A **red dashed marker** plus a translucent **boundary band** sit exactly on
  that second, labelled `END OF DATA`.
* **Every view push is clamped to it.** The chart cannot be panned or zoomed
  past the last sample into the void, so nothing is drawn where there is no
  data. The clamp is a law, not a preference: `SetViewWindow`, the toolbar,
  the wheel and the fit all pass through it.
* `ClearAll` retires the marker with the data it marked.
* The visible-lane mask now rides the **output index** (the same number the
  word's bit and the rail name use), not the row's position in the panel.

---

## 5. The rack's layout (his verdict: Apply must be visible)

The identity line is a **three-column grid**: `[tick · name · duty %]` on the
left, a star spacer, and `[Inv · Apply]` **docked to the card's right edge**.
Apply is drawn at the default panel width because the label column gives way
(`TextTrimming`) instead of the button falling off the end. The gaps shrank
too (name column 118 → 96, duty box 58 → 46, 10 px margins → 5/6 px, card
padding 6 → 5), which is what he asked for: less air between the tick, the
time line, the duty cycle and Apply.

---

## 6. Pattern Out is retired

The separate 16-lane simulator is **no longer an entry point**. Its menu item
now opens **Digital Output** and says so. Everything worth keeping already
lives there, on the real pins, through the one board session:

| Pattern Out had | Now |
| --- | --- |
| an arbitrary 16-lane table | the **Formula** kind (`PatternFormula`, one shape per PWM period) |
| serial-stream playback | the **UART** kind (8N1, carrier = baud, escapes) |
| shape library | Sine (cycles) · Triangle · Saw up/down · Pulse train · Breathe · Stairs · Gamma sine · Heartbeat · Exponential · Random (seed) |
| a memory ladder | 1..4096 points (16 KiB per channel, 64 KiB pool, zero SDRAM) |

**Still honest-phased (unchanged):** I²C, SPI and I²S need a tri-state output
stage, an independent frame builder and a DMA burst family respectively — they
are named, not built. The three-phase DMAR burst remains the next firmware
phase. The PatternOut *window class* stays compiled (its Core generator is
used by the self-test) but has no door.

---

## 7. Battery

* static checks: **419/419**
* mirrors: `mirror_r151` **74/74**, `mirror_r148` **65/65**,
  `mirror_hw_proto selftest` **154/154**, `mirror_r149` **38/38**
* firmware C batteries: unchanged this round (no firmware edit)
* app version: **0.1.255**
