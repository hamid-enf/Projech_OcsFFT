# Audit master-prompts

Two generations live here. **Use the v2 set** unless you are reading
history.

---

## v2 — the current set (six prompts, 2026-11-04)

Six prompts, each written to be handed to a separate agent. They can
run concurrently and in any order. Every one is a full 0 → 100 audit of
its slice, and **none of them may modify a line of code** — the only
artefact each produces is a report under `docs/reports/`.

| # | Prompt | Slice |
|---|---|---|
| 1 | [`AUDIT_V2_1_LA_SAMPLE_AND_CLOCK.md`](AUDIT_V2_1_LA_SAMPLE_AND_CLOCK.md) | pin → timer → DMA → wire: **is a sample taken when the host thinks it is?** |
| 2 | [`AUDIT_V2_2_LA_EDGES_AND_DECODE.md`](AUDIT_V2_2_LA_EDGES_AND_DECODE.md) | samples → edges → decode windows → rows, and the 28 decoders |
| 3 | [`AUDIT_V2_3_LA_DISPLAY_AND_TRUTH.md`](AUDIT_V2_3_LA_DISPLAY_AND_TRUTH.md) | the LA window, the limit ladder, and whether the screen tells the truth |
| 4 | [`AUDIT_V2_4_FFT_LIBRARY_ON_TARGET.md`](AUDIT_V2_4_FFT_LIBRARY_ON_TARGET.md) | `libs/FFT_lib` **as it runs on a Cortex-M** |
| 5 | [`AUDIT_V2_5_FFT_USAGE_IN_SYNC.md`](AUDIT_V2_5_FFT_USAGE_IN_SYNC.md) | the product's **use** of that library, in the modes actually shipped |
| 6 | [`AUDIT_V2_6_RENDER_BOTTLENECKS.md`](AUDIT_V2_6_RENDER_BOTTLENECKS.md) | rendering cost in Oscilloscope / FFT Analyzer / Spectrum |

### What prompts 1–3 are for

One reported defect, split three ways:

> *"At 2 Msample decoding is good. At 5 and 10 Msample it is a
> disaster — constantly `uncertain` clock/data. It has not improved
> even 1 %."*

Tested on SPI; the reporter says the protocol is irrelevant, which is
the most informative sentence in the complaint: **a fault that ignores
the protocol is below the protocol.**

```
  pin ─► timer ─► DMA ─► wire ─► edges ─► windows ─► rows ─► screen
  └──────── prompt 1 ─────────┘ └───── prompt 2 ─────┘ └─ prompt 3 ─┘
       "are the samples real?"   "is the decode right?"  "is the view honest?"
```

The seams are **where the data changes form**: raw packed samples become
edges (1 | 2), and verified rows become pixels (2 | 3). Each seam is a
place where one agent can prove *the data was still correct when it left
me*. Three such proofs localise the bug even if no single agent finds
it, and each prompt says so explicitly.

### The two 2-million thresholds — read this before splitting work

There are **two** constants equal to 2 000 000 in this product and they
are **different quantities**. Conflating them has already cost time.

| | Value | Kind | Site | Prompt |
|---|---:|---|---|---|
| `LA_DIRECT_MAX_RATE` | 2 000 000 | samples **per second** | `firmware/enf/enf_stm32_port.c:3095` | 1 |
| `AutoResumeMaxSamples` | 2 000 000 | **samples** | `LogicAnalyzerWindow.xaml.cs:9967` | 3 |

`LA_DIRECT_MAX_RATE` is compared **strictly greater** (`:3228`, `:3245`,
`:3379`): 2 000 000 S/s takes the direct path; 2 000 001 takes the FIFO
path **plus a 16-sample hold-back**. A clean step at a round number is a
**mode switch, not a resource limit** — and the reporter's "good at 2,
disaster at 5" is exactly a clean step at a round number.

Capturing one second at 10 MS/s crosses *both* thresholds at the same
instant, which is why prompt 1 runs a 2×2 cross of rate against depth
(2 MS/s × 1 M, 10 MS/s × 1 M, 2 MS/s × 3 M, both) to separate them.

### The limit ladder, which no single layer owns

| Constant | Value | Prompt |
|---|---:|---|
| `LogicLaws.MaxDepth` | 262 144 | 1 |
| `AutoResumeMaxSamples` | 2 000 000 | 3 |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 | 2 |
| `FitMax` / `FreezeMax` | 5 000 000 | 3 |
| `MaxHoverWalk` | 500 000 | 3 |
| `LiveChartMaxTailSamples` | 1 048 576 | 3 / 6 |
| `FastPoolThreshold` | 65 536 | 6 |

Above 262 144 samples acquisition switches to continuous streaming
(`CmdLogicStreamArm` 0x21 / `CmdLogicStreamRead` 0x22).

### What prompts 4 and 5 are for

The FFT work is split at the library boundary, deliberately:

- **4** audits `libs/FFT_lib/` *as it runs on the target* — float/double
  discipline, accumulator width, alignment, stack depth, ISR-safety,
  numerical round-trip. A library can be correct on x86 and wrong on a
  Cortex-M.
- **5** audits every call site **outside** the library — and its
  flagship question is one prompt 4 cannot ask: **this product has two
  FFT engines**, a native FFTA bridge and a pure-C# mirror, and the user
  is never told which computed the spectrum on screen. Do they agree, in
  every shipped mode?

A library can be perfectly correct and still be called wrongly; a
contract can be perfectly documented and still be unenforceable. The
seam between 4 and 5 is where that lives, and both prompts are told to
hand findings across it.

### What prompt 6 is for

Not a bug — a cost question. It is the only prompt hunting frame time
rather than a reported defect, and it carries the project's two
hardest-won measurements as a warning against unmeasured proposals:
fusing 13 per-lane passes into one was **2.7× slower**, and an obvious
deferral moved **0.01 ms**.

## Rules common to all six

**No agent may modify any code.** Stated at the top of every prompt, in
the strongest terms available. Each may read anything, and may compile,
run and mutate *copies* in `/tmp`. Every prompt ends with
`git status --porcelain` as a self-check.

**No agent is boxed in.** Each has a defined primary slice and explicit
permission to follow a root cause outside it, plus a required
*Handoffs* section. None may see a flat line and stop because the next
layer is somebody else's.

**Evidence is graded** — confirmed / suspected / cannot verify here —
and each prompt names the exact bench test that would settle what it
cannot. There is no .NET, no display and no hardware in the sandbox,
but **the firmware and the FFT library both compile for the host**, so
each prompt points at what *can* be executed, usually by transliterating
the suspect arithmetic into `/tmp` and running it at scale.

**Nothing already closed may be re-reported.** Every prompt carries a
"do not re-report" section pointing at `ReportLaFFT_v1.txt` (65
findings, all resolved or declined with a recorded reason) and
`docs/OPTIMIZATION_LEDGER.md` §13, plus the list of proposals already
rejected **with measurements** in that slice.

**Harness-first scepticism.** Every prompt states it: if your harness
disagrees with the shipped code, suspect the harness. Six such
disagreements on this project were investigated and all six were
harness errors. Two named traps recur: a benchmark whose result is
never read is deleted by `-O2`, and two transliterations can share one
misreading of a constant — so read constants out of the source file.

## Collecting the results

Reports land in `docs/reports/`, named
`AUDIT_V2_<SLICE>_<date>.md`. Each prompt specifies its own filename.
Reports are additive — none rewrites another.

---

## v1 — the previous set (four prompts)

Superseded by v2, kept because the reports written against them cite
them. v1 split the logic analyzer three ways and gave the FFT library
one prompt; v2 re-splits the LA around *the data's form* rather than
the file layout, splits the FFT work into library-vs-usage, and adds
rendering cost as its own slice.

| # | Prompt | Slice |
|---|---|---|
| 1 | [`AUDIT_1_FFT_LIBRARY.md`](AUDIT_1_FFT_LIBRARY.md) | `libs/FFT_lib` — full 0→100 audit |
| 2 | [`AUDIT_2_LA_ACQUISITION.md`](AUDIT_2_LA_ACQUISITION.md) | pin → firmware → wire → `LogicBlock` |
| 3 | [`AUDIT_3_LA_STORAGE_DECODE.md`](AUDIT_3_LA_STORAGE_DECODE.md) | edge store, LOD pyramid, 28 decoders, files |
| 4 | [`AUDIT_4_LA_RENDER_UI.md`](AUDIT_4_LA_RENDER_UI.md) | renderer, display options, the UI window |
