# Audit master-prompt 2 of 4 — Logic Analyzer: acquisition and transport

**Your slice:** from the pin on the board to a decoded `LogicBlock` in
host memory. Firmware capture, the wire protocol, framing, streaming,
reassembly.
**Deliverable:** one report. No code changes.

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change. Your
sole output is **one comprehensive report** documenting bugs and
proposed solutions. The repository must be unmodified when you finish.

You may read anything, compile and run experiments **in `/tmp`**
(including copies of source files you modify there to test a
hypothesis), install tooling, and write your report. A fix you are
certain about goes in the report as a diff, not into the tree.

---

## 0. The bug you are hunting

**The digital section is severely buggy, and the logic analyzer input
falls apart above roughly 2 million samples.** Nobody knows yet
whether that is visual, software, hardware, or a mix. Three agents are
auditing in parallel across different slices; you have the first one.

"Falls apart" is deliberately vague because the reporter could not
characterise it further. Part of your job is to make it precise: at
what sample count exactly, on which path, with what symptom, and is
the data already wrong when it arrives or only wrong when drawn?

**Your slice owns the question: is the data correct on arrival?**
If you prove the bytes reaching `LogicBlock` are correct at 4 Msample,
you have narrowed the problem enormously for the other two agents, and
that negative result is a first-class finding. Say so clearly.

## 1. Your primary slice

| Layer | Files |
|---|---|
| Firmware capture | `firmware/enf/enf_logic.c`, `enf_ctl.c`, `enf_device.c`, `enf.h` |
| Protocol | `OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs` (2640 L) |
| Device transport | `EnfDevice.cs` (3866 L), `EnfDevice.Logic.cs` (1383 L), `EnfDevice.Decode.cs` (465 L) |
| Block model | `OcsFFT.Core/Signals/LogicBlock.cs` (459 L) |
| Rules and limits | `OcsFFT.Core/Signals/LogicLaws.cs` (602 L) |
| Live ingest | `OcsFFT.Core/Capture/LiveIngestBuffer.cs` (702 L) |

## 2. The strongest lead — a limit conflict around your bug

These constants are all in the live code **right now**:

| Constant | Value | Location |
|---|---:|---|
| `LogicLaws.MaxDepth` | **262 144** | `LogicLaws.cs:27` |
| `AutoResumeMaxSamples` | **2 000 000** | `LogicAnalyzerWindow.xaml.cs:9414` |
| `CapturePyramidSlot.MaxSamples` | **4 000 000** | `CapturePyramidSlot.cs:28` |
| `FitMax` | **5 000 000** | `LogicAnalyzerWindow.xaml.cs:2710` |
| `FreezeMax` | **5 000 000** | `LogicAnalyzerWindow.xaml.cs:5240` |
| `LogicBlock.MaxPairs` | 240 | `LogicBlock.cs:59` |
| `LogicBlock.MaxStreamPairs` | 340 | `LogicBlock.cs:62` |

A single block caps at **262 144 samples**, but the UI will accept a
capture five million long. So anything larger is served by a different
mechanism: **continuous gapless streaming**, `CmdLogicStreamArm`
(`0x21`) and `CmdLogicStreamRead` (`0x22`), with a push leg and a poll
leg (`EnfDevice.Logic.cs:506-562`, `800`, `990-993`).

**The reported failure threshold (~2 M) sits between 262 144 and
5 000 000 — inside the streaming regime, and exactly at
`AutoResumeMaxSamples`.** That is either the cause or a coincidence
worth eliminating in your first hour.

Questions that follow directly:

- At what exact sample count does behaviour change? Find the
  threshold empirically, do not assume it is 2 000 000.
- How are streamed chunks stitched? Is there an off-by-one at the
  seam, a dropped chunk, a duplicated sample, a timestamp that does
  not advance monotonically?
- `EnfDevice.Logic.cs:425` carries a comment about datagram ordering
  being guaranteed on one leg but **the poll leg (`LOGIC_STREAM_READ`)
  being different**. Read that comment and its surrounding code
  carefully. Ordering assumptions that hold for push and not for poll
  are exactly the kind of thing that only shows up under sustained
  load — which is what a multi-megasample capture is.
- The `dropped` out-parameter is threaded through the stream read
  path. Who consumes it? Is a drop reported to the user, silently
  tolerated, or silently corrupting the sample index?
- Does the push queue have a bounded capacity? What happens when it
  fills — block, drop oldest, drop newest? At 20 MS/s the producer is
  very fast.

## 3. Integer narrowing

`LogicBlock.cs` lines **199, 216, 255** cast `Header.Samples` to
`int`:

```csharp
int need  = LogicLaws.PackedBytes((int)Header.Samples, Header.PackedBits);
int count = (int)Header.Samples;
```

`PackedBytes` itself is safe — it computes in `long` and returns 0 on
overflow. But a `return 0` on overflow is a silent failure that the
caller may read as "no bytes needed". **Trace what happens to a
`PackedBytes` result of 0.** And check the type and range of
`Header.Samples`: if it is `uint` or `ulong`, the three casts are a
real hazard; if the value can only ever be ≤ `MaxDepth`, they are
safe and should be documented as such.

Be precise about which of these is true. "Could overflow in theory"
is not a finding; "overflows at N = X, here is the capture that does
it" is.

## 4. Firmware side

- `ENF_TAG_LOGIC_RATE` (`0x50`, u32 S/s) and `ENF_TAG_LOGIC_DEPTH`
  (`0x51`, u32 samples) — is depth validated on the firmware side
  against what the board can actually hold, or trusted from the host?
- Slot 6 is named `ENF_PROF_LOGIC_ISR`, and **the name is wrong** —
  corrected here after the audit's own M-4 established it. There is no
  LA capture ISR: the logic DMA runs free in circular mode and nothing
  interrupts on it. The slot brackets `port_logic_stream_read()`, the
  RLE drain, in **thread** context. Ask the right question of it: the
  drain is bounded by how often the main loop reaches it, not by an
  interrupt deadline, so at 20 MS/s compare the drain's period against
  the ring's 3.28 ms of depth — not against an ISR budget.
- Rate presets claim to divide the 240 MHz TIM4 clock with **zero
  remainder** (`LogicLaws.cs:29-33`). Verify every preset in the
  ladder. A non-integer divisor means the real sample rate differs
  from the displayed one, and every decoded timing is then wrong by a
  constant factor — which would look like a decoder bug to the agent
  auditing decoders.
- Does the board signal buffer overrun / sample loss at all? If there
  is no overrun flag on the wire, the host cannot distinguish a clean
  capture from a lossy one, and that is a design-level finding.

There is a host-side firmware test battery:

```sh
/tmp/venv/bin/python tools/firmware_host_battery.py
```

It compiles the firmware for the host and runs ~700 checks. Use it as
a regression oracle for your hypotheses — but note it has passed
consistently, so whatever the bug is, **it is not covered there**.
Identifying the specific coverage hole is itself a finding.

## 5. You may cross the boundary — and should

Your slice is where you start, not a fence. **If the root cause of a
symptom lies outside it, follow it.** The explicit instruction is
that you must not be the agent who sees a flat line and stops because
the renderer belongs to someone else.

Reasonable:
- following a corrupted sample into `LogicEdgeStore` or the decoders
  to see how it manifests
- opening the UI file to find how a capture is requested and how the
  depth control is bounded
- checking whether the renderer's input is already wrong — one
  afternoon reading `NativeLogicSlice.cs` to rule your slice *in* or
  *out* is well spent

Not reasonable: auditing all 28 decoders, or reviewing XAML layout.
Those belong to prompts 3 and 4. When you cross, say so in the report
and hand the finding over explicitly — write it under a heading the
other agent will find.

If you can prove the data arriving in `LogicBlock` is byte-correct at
4 Msample, **state that as a headline conclusion.** It redirects the
whole investigation.

## 6. Practical notes on this environment

- **There is no .NET toolchain in the sandbox.** You cannot build or
  run the C# code. Read it. If you can install .NET, that is a major
  win — try, and report the result either way.
- Read `.cs` files as `utf-8-sig`; several have BOMs.
- The firmware **can** be compiled for the host (that is what the
  battery does). This is your best experimental lever: write a harness
  in `/tmp` that drives `enf_logic.c` with synthetic data at
  multi-megasample depth and watch the framing.
- No hardware is attached. Anything requiring a real board must be
  listed in "could not verify" with the exact test you would run.

## 7. Standards of evidence

Separate **confirmed** (reproduced, with the exact input and output)
from **suspected** (looks wrong, unproven) from **cannot verify
here**. Never present a reading of the code as if it were an
observation of behaviour.

If you write a test harness and it disagrees with the firmware,
consider first that your harness is wrong. In recent rounds on the
FFT side, six such disagreements were investigated and **all six were
harness errors.**

## 8. Report format

Write to `docs/reports/AUDIT_LA_ACQUISITION_<date>.md`.

```
1. Summary                    — 10 lines, lead with the 2 Msample verdict
2. The 2 Msample question     — what you established, precisely
3. Critical                   — data loss, corruption, silent drops
4. Major                      — overflow, ordering, rate accuracy
5. Minor
6. Verified correct           — what you ruled OUT, explicitly
7. Could not verify           — and why; what hardware test would settle it
8. Handoffs                   — findings belonging to prompts 3 or 4
9. Proposed solutions         — diffs or prose. NOT APPLIED.
10. Method
```

Per bug: `file:line`, severity, reproduction, root cause, proposed
fix, confidence.

## 9. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
