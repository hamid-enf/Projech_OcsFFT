# Audit master-prompts

Four prompts, each written to be handed to a separate agent. They can
run concurrently and in any order.

| # | Prompt | Slice |
|---|---|---|
| 1 | [`AUDIT_1_FFT_LIBRARY.md`](AUDIT_1_FFT_LIBRARY.md) | `libs/FFT_lib` — full 0→100 audit |
| 2 | [`AUDIT_2_LA_ACQUISITION.md`](AUDIT_2_LA_ACQUISITION.md) | pin → firmware → wire → `LogicBlock` |
| 3 | [`AUDIT_3_LA_STORAGE_DECODE.md`](AUDIT_3_LA_STORAGE_DECODE.md) | edge store, LOD pyramid, 28 decoders, files |
| 4 | [`AUDIT_4_LA_RENDER_UI.md`](AUDIT_4_LA_RENDER_UI.md) | renderer, display options, the UI window |

Prompts 2–4 cover the logic analyzer chain end to end:

```
  hardware ──► transport ──► decode/encode ──► rendering ──► display
  └──── prompt 2 ─────┘   └──── prompt 3 ───┘  └──── prompt 4 ──────┘
```

## Why this split

The seams are **where the data changes form**, not where the files
happen to sit:

- **2 | 3** — raw packed samples become edges. Everything before is
  bytes on a wire; everything after is a data structure.
- **3 | 4** — summarised data becomes pixels. Everything before is
  arithmetic you can verify numerically; everything after is visual.

That matters because the reported failure (*"the logic analyzer input
falls apart above ~2 Msample"*) could originate in any of the three,
and each seam is a place where one agent can prove the data was still
correct when it left them. Three such proofs localise the bug even if
no single agent finds it.

Each prompt is also sized to roughly the same reading load: prompt 2
is ~9 000 lines of transport plus firmware, prompt 3 is ~4 000 lines
of core plus 28 decoders, prompt 4 is ~15 000 lines dominated by one
enormous file.

## Rules common to all four

**No agent may modify any code.** Stated at the top of every prompt.
The only artefact each produces is a report under `docs/reports/`.
Every prompt ends with `git status --porcelain` as a self-check.

**No agent is boxed in.** Each has a defined primary slice and
explicit permission to follow a root cause outside it, with a
"reasonable / not reasonable" boundary and a required *Handoffs*
section for findings that belong to another prompt. None of them is
allowed to see a flat line and stop because the next layer is
somebody else's.

**Evidence is graded.** Every prompt requires findings to be split
into confirmed / suspected / could-not-verify. The sandbox has no
.NET and no display, so prompts 2–4 cannot run the application; each
says so plainly and points at what *can* be tested — usually by
porting the suspect arithmetic into `/tmp` and running it at scale.

## Known leads, shared across prompts 2–4

The limit ladder, which no single layer owns:

| Constant | Value | Owner |
|---|---:|---|
| `LogicLaws.MaxDepth` | 262 144 | prompt 2 |
| `AutoResumeMaxSamples` | **2 000 000** | prompt 4 |
| `CapturePyramidSlot.MaxSamples` | 4 000 000 | prompt 3 |
| `FitMax` / `FreezeMax` | 5 000 000 | prompt 4 |
| `MaxHoverWalk` | 500 000 | prompt 4 |

Above 262 144 samples the acquisition path switches to continuous
streaming (`CmdLogicStreamArm` 0x21 / `CmdLogicStreamRead` 0x22). The
reported ~2 M threshold sits inside that regime and exactly on
`AutoResumeMaxSamples`.

## Collecting the results

Reports land in `docs/reports/`. Each prompt specifies its own
filename. Reports are additive — none of them rewrites another.
