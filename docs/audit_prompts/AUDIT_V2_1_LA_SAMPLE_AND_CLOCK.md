# Audit master-prompt 1 of 6 — Logic Analyzer: the sample and its clock

**Target:** pin → TIM4 → DMA → ring → wire → host ring → `LogicBlock`.
**Question you own:** *was sample N actually taken at t = N / fs?*
**Depth:** 0 → 100. **Deliverable:** one report. **No code changes.**

---

## ABSOLUTE RULE — READ THIS BEFORE ANYTHING ELSE

**You may not modify a single line of code in this repository.**

Not a fix, not a typo, not a comment, not a formatting change, not a
"while I was there". Not even an obviously correct one-character
correction. This applies to every file tracked by git: C, C#, headers,
scripts, build files, documentation.

Your sole output is **one report**. The repository must be exactly as
you found it when you finish — `git status --porcelain` must show only
your new report file.

You may freely: read anything; compile and run code **in `/tmp`**,
including harnesses you write there; copy sources into `/tmp` and
modify *those copies* to prove a hypothesis; install tooling.

If you find a critical bug, the fix goes **in the report**, as a diff
or as prose. Someone else applies it.

---

## 0. The bug you are hunting

The user's words, verbatim in substance:

> In the logic analyzer, for sample rates above 2 Msample decoding does
> not work at all. I test on SPI — but it makes no difference what it
> is. At 2 Msample it is good. At 5 Msample or 10 Msample, above
> 2 Msample generally, it becomes a disaster: everything is "uncertain
> clock/data", over and over. It has not improved even 1 %.

Two things about that report deserve your attention before you read a
line of code.

**First, the threshold is exact.** He does not say "it degrades". He
says 2 MS/s is good and above it is a disaster. A clean step at a round
number is a *mode switch*, not a resource limit. Resource limits
degrade; mode switches cliff.

**Second, he says the protocol is irrelevant.** If SPI, UART and I²C
all fail the same way, the defect is almost certainly *below* the
decoders, in something all of them share: the samples, their timing, or
the sample rate they are told to assume.

## 1. The strongest lead in this repository

```c
/* firmware/enf/enf_stm32_port.c:3095 */
#define LA_DIRECT_MAX_RATE 2000000u
```

It is used to pick the DMA transfer mode, twice:

```c
/* :3228 and :3245 */
uint8_t use_fifo = (solved_rate > LA_DIRECT_MAX_RATE) ? 1u : 0u;
```

and to arm a read-back guard:

```c
/* :3379 */
la_fifo_hold = (circular != 0u && solved_rate > LA_DIRECT_MAX_RATE && depth >= 64u)
             ? 16u : 0u;
```

The comparison is **strictly greater**. At exactly 2 000 000 the LA runs
in direct mode; at 2 000 001 it runs in FIFO mode with a 16-sample
hold-back. That is precisely the boundary he describes, and it is in
firmware, not in a decoder.

**This is a lead, not a conclusion.** Your job is to establish what
actually changes across that boundary, and whether any of it can corrupt
sample timing or sample order. Specifically:

- What does FIFO mode change about *when* a sample lands in memory,
  about burst size, and about the relationship between the DMA write
  pointer and what a reader may safely read?
- `la_fifo_hold = 16` holds back 16 samples from streaming readers.
  R694 already repaired one defect here (at STOP the ring was torn down
  with those 16 still in it, so every capture above 2 MS/s silently lost
  its last 16 samples — see ledger §13 and `mirror_r694`). **R694 fixed
  the STOP path. Audit the RUN path with the same suspicion.** Is the
  hold-back applied consistently to every reader, on every wrap, and is
  the arithmetic right when the ring wraps *inside* the held region?
- Does FIFO mode change the effective burst/alignment such that a
  *partial* transfer can be observed? A half-written sample word is a
  bit pattern that never existed on the wire, and it would look exactly
  like "uncertain clock/data" to every decoder equally.

## 2. The second question: is the rate the rate?

`LogicLaws` (`OcsFFT.Core/Signals/LogicLaws.cs`):

| Constant | Value |
|---|---:|
| `MinRateHz` | 1 000 |
| `StandardMinRateHz` | 10 000 |
| `MaxRateHz` | 10 000 000 |
| `MaxPerfRateHz` | 20 000 000 |
| `TimerClockHz` | 240 000 000 |
| `MaxDepth` | 262 144 |

The sample clock is TIM4 divided from 240 MHz. **240 MHz divides exactly
by 2 MHz (÷120), by 5 MHz (÷48) and by 10 MHz (÷24)** — so the three
rates he names are all exactly representable and the obvious "the
divisor rounds" hypothesis is *not* available for them. Check it anyway,
for every preset: `PresetRatesHz` has twelve entries, and any rate whose
divisor does not divide 240 MHz evenly produces a real rate different
from the requested one.

Then ask the question that matters more:

**Does the host ever learn the ACTUAL rate, or does it assume the
requested one?** The firmware stores `la_actual_rate = solved_rate`.
Trace that value all the way to the `LogicCapture.SampleRateHz` the
decoders divide by. If a decoder computes bit cells using a nominal
10 MHz while the hardware sampled at something else, every timing test
in every decoder fails at once — and it would look exactly like what he
is seeing, at every protocol, with perfect sample data.

This is the single highest-value thing you can establish in this prompt.
State it as a yes or a no, with the chain of assignments that proves it.

## 3. Your primary slice

```
firmware/enf/enf_stm32_port.c     — TIM4, DMA, the ring, the FIFO switch
firmware/enf/enf_logic.c          — block/stream assembly, the software trigger
firmware/enf/enf_stream.c         — the streaming reader
firmware/enf/enf_ctl.c            — command dispatch
firmware/enf/enf.h, enf_internal.h
OcsFFT.Transport/EnfDevice.Logic.cs, EnfProtocol.cs, EnfDevice.cs
OcsFFT.Core/Signals/LogicBlock.cs, LogicLaws.cs, LogicAnalyzer.cs
```

Known wire constants, to save you the grep (verify them, do not trust
this table — it is a reading aid, not a source):

| Constant | Value | Where |
|---|---:|---|
| `ENF_MTU_PAYLOAD` | 1472 | `enf.h` |
| `STREAM_MAX_PAIRS` | 340 | `enf.h:820` |
| `BLOCK_MAX_PAIRS` | 240 | `enf.h:818` |
| `STREAM_READ_MAX_PAIRS` | 236 | `enf.h:837` |
| `POLL_MAX_BLOCKS` | 64 | `enf.h` |
| `ENF_LOGIC_BLOCK_SCAN_MAX` | 8192 | `enf.h:848` |
| `StreamSliceMaxSamples` | 8192 | `LogicLaws.cs:629` |
| edge FIFO depth | 1360 | firmware |

The host frame is 3 sync + VER + cmd + seq + len16 + payload + CRC16 =
**12 bytes** of overhead. The logic DMA is **circular, free-running, and
has no ISR**; the ring holds 3.28 ms at 20 MS/s. Above `MaxDepth`
(262 144) acquisition switches to continuous streaming
(`CmdLogicStreamArm` 0x21 / `CmdLogicStreamRead` 0x22).

## 4. The experiment that separates rate from depth

There are **two** different 2-million-shaped thresholds in this product
and they are not the same thing:

| | Value | Kind | Owner |
|---|---:|---|---|
| `LA_DIRECT_MAX_RATE` | 2 000 000 | **samples per second** | firmware (yours) |
| `AutoResumeMaxSamples` | 2 000 000 | **samples** | `LogicAnalyzerWindow.xaml.cs:9967` (prompt 3) |

A user capturing for one second at 10 MS/s crosses **both** at once.
That is why the report is ambiguous and why guessing is pointless.

**Run the cross:**

| Case | Rate | Depth | Crosses rate limit? | Crosses depth limit? |
|---|---:|---:|---|---|
| A | 2 MS/s | 1 M | no | no |
| B | 10 MS/s | 1 M | **yes** | no |
| C | 2 MS/s | 3 M | no | **yes** |
| D | 10 MS/s | 3 M | yes | yes |

If B fails and C passes, the defect is yours. If C fails and B passes,
hand it to prompt 3 immediately and say so in your summary. If both
fail, there are two defects and the product has been hiding one behind
the other. **Report which of these four you could actually run and which
you could only reason about.**

You cannot run them on hardware. You *can* run B and C against the
firmware compiled for the host — see §6.

## 5. Integer and timing hazards worth a specific look

- **Sample-index arithmetic at depth.** At 10 MS/s a 3-second capture is
  30 M samples. Hunt every `int` that holds a sample index, a byte
  offset derived from one, or a product of one with a width. The pattern
  `(int)(something * 4)` overflows at 536 870 911 — below the ceilings
  this product allows elsewhere.
- **`uint64` microsecond arithmetic** (`la_stream_rem_num`,
  `la_stream_last_us`, `port_now_us`). A rate solved as a rational can
  accumulate drift; check whether the remainder term is carried or
  dropped, and what happens across a wrap.
- **Sequence numbers and gaps.** A dropped block must be *reported*, not
  smoothed over. Check that a gap produces a seam the host records, and
  that the host's "zero counter" genuinely means zero — the UI already
  warns that it does not prove lossless capture, which suggests somebody
  already doubted it.
- **Order.** A ring read that races the writer can deliver samples out
  of order without losing any. Every decoder would then see impossible
  edges and report exactly "uncertain". Prove the read barrier.

## 6. Practical notes on this environment

- **There is no .NET toolchain in the sandbox.** You cannot build or run
  the C# side. Read it. If you can install .NET, that is a major win —
  try, and report the result either way.
- **The firmware DOES compile for the host.** That is what the test
  battery does, and it is your best experimental lever:
  `firmware/enf/tests/run.sh` (host battery, FFTA parity, port stub).
  Write a harness in `/tmp` that drives `enf_logic.c` and the port stub
  with synthetic data at multi-megasample depth, **at 2 000 000 and at
  2 000 001**, and diff the sample streams. That single diff is the
  centre of this prompt.
- Host builds need `-std=gnu99`, not `-std=c99` (`M_PI`). The firmware
  batteries use `-std=c99 -Wall -Wextra -Werror`.
- Read `.cs` files as `utf-8-sig`; several carry BOMs. `LaSessionFile.cs`,
  `CaptureFile*.cs` and `LogicAnalyzerWindow.xaml` have one;
  `LogicAnalyzerWindow.xaml.cs` does not.
- No hardware is attached. Anything needing a real board goes in "could
  not verify", **with the exact bench test that would settle it** — he
  has the board and will run it.

## 7. What is already closed — do not re-report

A previous audit of this product produced `ReportLaFFT_v1.txt` at the
repository root: 65 findings, **all now resolved or declined with a
recorded reason**. Read its acquisition sections so you do not spend
your round re-finding them, and read `docs/OPTIMIZATION_LEDGER.md` §13
for what was actually done.

Closed in your slice, among others: the poll-budget ceiling (R705h, now
answer-driven), the `sid 0` substitute law (R705i), the 236-pair stream
read ceiling (R705b), the edge-bandwidth bound (R705d), M-3's STOP-time
ring flush (R694 — the 16 samples above).

**Rejected, with reasons on record. Do not propose these again:**

- raising the C-4 poll budget;
- guarding inside a per-sample hot loop;
- changing the UDP stream's 340 or `ENF_LOGIC_BLOCK_SCAN_MAX`;
- re-tuning the 236 `STREAM_READ` ceiling;
- adding an LA DMA ISR (the DMA is deliberately free-running);
- renaming `ENF_PROF_LOGIC_ISR`;
- re-tuning `PollIdleMsFor` / `PollDrainReadsFor`;
- a poll-mode stop-time ring flush;
- moving the LA plane off `sid 0` (ABI).

If your evidence overturns one of these, say so explicitly and show the
measurement. A reversal with evidence is welcome; a re-proposal without
one wastes the round.

## 8. You may cross the boundary — and should

Your slice ends where packed samples become a data structure. If the
root cause runs past that line, **follow it** and say where it went.

Reasonable: reading `LogicEdgeStore`, a decoder's timing model, or the
window's rate plumbing to confirm what your layer handed over.
Not reasonable: auditing all 28 decoders, or the renderer. Those are
prompts 2 and 3; put them in **Handoffs**.

Nobody is allowed to see a flat line and stop because the next layer
belongs to somebody else.

## 9. Standards of evidence

Separate **confirmed** (reproduced, with the exact input and output)
from **suspected** (looks wrong, unproven) from **cannot verify here**.
Never present a reading of the code as though it were an observation of
behaviour.

If you write a harness and it disagrees with the firmware, **consider
first that your harness is wrong.** On the FFT side of this project, six
such disagreements were investigated and all six were harness errors.

Two specific traps, both of which have caught people on this codebase:

- A benchmark whose result array is never read is deleted by `-O2`.
  A suspiciously fast number is a dead-store bug until proven otherwise.
- A proof that models offsets but never moves a cursor is not a proof
  about streaming. That exact gap shipped a loader here that could not
  open a single file while its mirror stayed green.

## 10. Report format

Write to `docs/reports/AUDIT_V2_LA_SAMPLE_AND_CLOCK_<date>.md`.

```
1.  Summary                  — 10 lines, lead with the 2 MS/s verdict
2.  The 2 MS/s boundary      — what changes, exactly, and what it costs
3.  Is the rate the rate?    — the assignment chain, yes or no
4.  The rate/depth cross     — which of A–D you ran, and what they said
5.  Critical                 — loss, corruption, reordering, silent drops
6.  Major                    — overflow, timing drift, rate accuracy
7.  Minor
8.  Verified correct         — what you ruled OUT, explicitly
9.  Could not verify         — and the exact bench test that would settle it
10. Handoffs                 — findings belonging to prompts 2 or 3
11. Proposed solutions       — diffs or prose. NOT APPLIED.
12. Method                   — including every harness you wrote
```

Per finding: `file:line`, severity, reproduction, root cause, proposed
fix, **confidence**.

A finding that says "this looks suspicious" with no reproduction is
worth writing down — in the *suspected* section, labelled as such.

## 11. Final check

```sh
git status --porcelain
```

Only your new report under `docs/reports/` may appear.
