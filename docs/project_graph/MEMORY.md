# Project memory — historical engineering notes

> **Historical, not an authoritative current architecture or environment.**
> Some sections below describe an earlier checkout and assumptions that have
> since changed. For current acquisition/board status and verification limits
> read [ACQUISITION_HANDOFF_FA.md](../ACQUISITION_HANDOFF_FA.md) first. Check
> the actual source and project files before applying any rule below.

Everything an agent needs to work on ENF OcsFFT without asking, and
everything it needs in order not to repeat work that is already done.

This file is **curated**. It holds judgement, not inventory — the
inventory is generated next door. Keep it short enough to stay true.

---

## 1. What this product is

A bench instrument. An STM32H743 board carries the analog front end,
the digital lanes and the signal generation; a WPF desktop application
on the host drives it over Ethernet/serial, and both sides live in this
repository together with the DSP library, the firmware, and a
verification suite larger than the product.

The two halves are developed together and **their constants are
duplicated on purpose** — the host cannot read the firmware's header at
runtime. Every duplicated constant is therefore a contract, and
`04_INTERFACES_AND_FORMATS.md` cross-checks the ones that matter.

---

## 2. The laws

These are not preferences. Breaking one is a defect even if everything
still builds and every test still passes.

### 2.1 The display boundary (ledger §4)

| Consumer | Must read |
|---|---|
| cursor and readout | **source samples** |
| measurement (RMS, frequency, THD) | **source samples** |
| export (CSV, VCD, session) | **source samples** |
| FFT and any signal processing | **source samples** |
| **drawing a line on screen** | the envelope/pyramid is allowed |

The pyramid stores `float` values and does **not** keep the position of
an extremum inside its bucket — only the value. That is enough to draw
with and not enough to measure with. Crossing this boundary trades
correctness for speed, silently.

### 2.2 Layering

`OcsFFT.Core` has no WPF UI and does not depend on other solution projects;
its acquisition subsystem centers on `PlanarAcquisitionStore`, `PlanarLiveSession`,
and `PlanarChannelStreamSource` (`DeviceStreamSource` / `StreamPump` and experimental
`ENF2` paths have been removed). Transport contains `ITransport` and the STM32
`EnfDevice` / `EnfProtocol` implementation. Chart rendering is 100% native WPF /
`WriteableBitmap` split across `OcsFFT.Charting.Native`, `OcsFFT.Charting`, and
`OcsFFT.App/Controls/Native*` (`SciChart` has been completely removed). The DAG
is printed in `01_SYSTEM_MAP.md` and must stay acyclic.

### 2.3 Platform

- App, `OcsFFT.Charting`, and `OcsFFT.Charting.Native` target `net10.0-windows`;
  Core, Transport, Licensing, and Core.Tests target `net10.0`; projects keep
  portable `LangVersion` rules (`<= 7.3` syntax conventions where noted), x64,
  and UTF-8 BOM conventions matching sibling files. Consult the actual `.csproj`
  files and [BUILD.md](../BUILD.md) for prerequisites.
- Firmware is **portable C99**, `-std=c99 -Wall -Wextra -Werror`, no
  allocation, no mutable globals, ISR-callable.

### 2.4 Numerical

- **`float` is banned** from time, index, measurement, export and FFT
  paths. It is legal inside the drawing pyramid and inside the DSP
  library where the target justifies it.
- A sum of squares uses a widened or compensated accumulator. The naive
  Σx² is rejected.
- The CMSIS inverse **already applies 1/N**. Do not apply it twice.
- `FFTA_InverseRealFromComplexF32` **destroys its `spectrum` input.**

### 2.5 Data integrity

- **Never change a capture format or its validation order** without
  treating it as an ABI break.
- **A short `Stream.Read` is not EOF.** Loop.
- For a stream prefix, **READ == KEPT == RESUMED must be the same
  expression**, not merely the same value. A bounds constant may never
  double as a length. (R705k shipped exactly that bug: a header probe
  read `headerOffset + 4` bytes, kept `headerOffset`, and resumed at
  `+4` — every `.enfla` lost its opening brace and no file would open.)
- Nothing may be stitched across a **seam**. A row spanning one is a
  claim about two instants that were never adjacent on the wire.

### 2.6 Honesty on screen

- If a view crops, caps or summarises, **the user must be told.**
  Silent cropping is the defect class this product cares most about.
- A label may not claim more than it tests. If a readout says
  "MEASURED", something must have been measured.
- **A control is not a variable.** A producer that prefixes standing
  text must recognise *its own handwriting*; it may not snapshot the
  control and write its own output back into it. (R707: that loop grew
  the Logic Analyzer status line by 3,575 characters per second.)

---

## 3. How a round works

Every shipped change follows the same shape. Skipping a step is how the
defects above got in.

```
1. product edit        the smallest change that fixes the real defect
2. mirror              an executable spec in tools/mirrors/, with a
                       positive control that asserts the REAL defect
3. ablation            break the product on purpose; the mirror must catch
                       it. Read the failure TEXT, not just the count.
4. neighbour sweep     run every mirror naming the file you touched
5. gate                add the check to tools/static_checks.py
6. census              python3 tools/mirror_coverage.py (4-22 min)
7. integrity           python3 tools/mirror_integrity.py
8. ledger              a section in docs/OPTIMIZATION_LEDGER.md + a
                       history row + the gate counts
9. commit by exact path, push
```

**Stage exact paths. Never `git add -A`.** The working tree picks up
foreign modifications; `git reset --mixed origin/<branch>` is the
recovery.

---

## 4. The environment

| Fact | Consequence |
|---|---|
| SDK availability varies by sandbox | Inspect installed SDKs; portable shim probes are not a replacement for a product build |
| **The firmware and the FFT library DO compile for the host** | use that — it is real execution, not reading |
| A sandbox may lack Windows/WPF and hardware | report those tests as not verified, with the test named |
| No root; PEP 668 | always `/tmp/venv/bin/python`; the system `python3` has no NumPy |
| `/tmp` is wiped between sessions | re-create scratch scripts |
| `tools/static_checks.py --help` **times out at 300 s** | never run it; import with `sys.path.insert(0, 'tools')` + `importlib` |
| host gcc is 12.2.0; no clang, cppcheck or valgrind | host harnesses need `-std=gnu99` (`-std=c99` fails on `M_PI`) |
| the agent token cannot push `.github/workflows/**` | CI changes go through `tools/ci/` and the owner |
| `column` and `xxd` are absent | inspect bytes with Python |

**Encoding.** Several files carry a UTF-8 BOM and several do not, and
the difference is invisible in tool output. Assert the BOM state after
writing.

- **BOM:** `static_checks.py`, `EnfDeviceSelfTest.cs`, `LaSessionFile.cs`,
  `CaptureFile.Unified.cs`, `CaptureFile.cs`, `LogicAnalyzerWindow.xaml`
- **no BOM:** `LogicAnalyzerWindow.xaml.cs`, `SelfTestCases.cs`,
  `LogicLaws.cs`, `DigitalLaneChart.xaml.cs`, `LaneMeasurements.cs`,
  `Json.cs`

`LogicAnalyzerWindow.xaml.cs` mixes **272 literal `\uXXXX` escapes** with
**70 literal `·` and 284 literal `—`**, and both render identically.
Copy every search needle out of the file via `repr(...)`.

**XML comments may not contain `--`.** Use em dashes in XAML comments and
re-parse with `xml.etree` after every edit.

**Editing.** `edit_file` fails on whitespace drift and multi-line
`sed -i` silently no-ops. Use Python `str.replace` with
`assert count == 1`. Multi-line commit messages with apostrophes need
`git commit -F <file>`.

---

## 5. Failure modes that have actually happened here

Each of these cost a round. They are listed because they recur.

1. **My own mirror is the most likely source of a failure.** R707's
   first run was 33/3 and all three were mirror bugs. Traps: a threshold
   guessed instead of derived; a clause contradicting the one above it;
   a law about an *assignment* tested against a *symbol*; greping for a
   symbol's absence and hitting the comment that documents the absence
   (strip comments first); a needle that wraps across a line break.
2. **A failure message that states something false is as bad as a
   fabricated pass.** Read ablation message text, not just counts.
3. **A check that cannot fail is a fabricated pass** —
   `or True`, `and True`, `if False`, `check(True, ...)`.
   `tools/mirror_integrity.py` hunts these.
4. **Editing a method turns its fingerprint-pinning mirror red.** Expect
   it; re-run that mirror's own proof section *before* re-pointing the
   pin, then pin **both halves** of the new shape. Never relax a law to
   make a pin fit. A comment-only edit still moves a fingerprint.
5. **Get a baseline before blaming your own edit.** 16 of 17 battery
   failures in one audit were pre-existing. `git worktree add /tmp/base
   <pre-session-commit>` settles it in a minute.
6. **Check your own recorded "facts" before acting on them.** Session
   notes said `LaSessionFile.cs` had no BOM. It does.
7. **A benchmark whose result array is never read is deleted by `-O2`.**
   A suspiciously fast number is a dead-store until proven otherwise.
8. **Line numbers and IDs in any report lie.** Locate by `grep`.
9. **An audit can read the code correctly and still invert, misplace or
   understate the conclusion.** Re-derive before acting.
10. **Order is a behaviour, and order of validation is law.**

---

## 6. Rejected, with reasons on record

Do not propose these again without a measurement that overturns the one
on file.

**Measured and slower / pointless**

- fusing the 13 per-lane statistics passes into one loop — **2.7×
  slower** (342.96 ms vs 127.85 ms); per-sample branching destroys what
  thirteen tight loops get from the prefetcher
- branchless min/max — **0.88×**
- deferring the census's diagnostic tail — **0.01 ms**
- §11.9's 68-site `laneBit` hoist, §11.7's double-copy `ref uint[]`,
  §11.8's `idleRun`, §11.1's verbatim profile-branch deletion

**Correctness or contract**

- `float` in time / index / measurement / export / FFT
- re-applying `1/N` on the CMSIS inverse; "DC = bin 0 alone" in THD+N;
  the naive Σx²
- changing a capture **format** or its validation order
- treating a short `Stream.Read` as EOF
- fusing the checksum pass into extraction
- truncating or capping a growing hint instead of stopping the growth
- deleting the decoder caveats (move them, count them, never drop them)
- silently cropping the native preview
- re-adding the refusal of overrun payloads
- removing the monotonic fill in `BuildWindowIndex`
- deleting `MeasureEdgeList`, `MaxHoverWalk`, `_high`/`_low`/`RenderLane`
- moving the LA plane off `sid 0` (ABI)

**Tuning that was examined and declined**

- raising `LiveChartMaxTailSamples`, `FitMax`, `FreezeMax`
- bumping the C-4 poll budget; guarding inside a per-sample hot loop
- re-tuning the 236 `STREAM_READ` ceiling; changing the UDP stream's 340
  or `ENF_LOGIC_BLOCK_SCAN_MAX`
- adding an LA DMA ISR; renaming `ENF_PROF_LOGIC_ISR`
- hoisting R703's zoom condition; skipping `FlushViewportLanesNow`
- a palette chooser

---

## 7. Who is the authority on what

When two documents disagree, this table decides.

| Question | Authority |
|---|---|
| any file path, count or size | `06_INVENTORY.md` (generated) |
| a constant's current value | `04_INTERFACES_AND_FORMATS.md` (generated), which reads the source |
| the MCU, clocks, pins, memory | `03_HARDWARE_GRAPH.md` (generated), from the `.ioc` |
| what a round did and why | `docs/OPTIMIZATION_LEDGER.md` §13 |
| what was found and declined | `ReportLaFFT_v1.txt` (65 findings) |
| the FFT library's internals | `libs/FFT_lib/docs/` — it owns its own graph |
| which mirrors are wired/failing | `python3 tools/mirror_coverage.py` |
| the laws | **this file** |
| narrative and history | `docs/ARCHITECTURE.md`, `docs/REPO_MAP.md` — but not for numbers |

---

## 8. Open work, in one line each

Full detail in [`GAPS_AND_DEBT.md`](GAPS_AND_DEBT.md).

- **Decode collapses above 2 MS/s.** Good at 2, "a disaster" at 5 and
  10, protocol-agnostic. Six audit prompts are written for it in
  `docs/audit_prompts/` (v2 set). **Do not start debugging it without
  reading those** — they contain the evidence already gathered.
- The 16-sample FIFO hold-back above 2 MS/s was fixed on the STOP path
  in R694; **the RUN path is unaudited.**
- 7 mirrors fail on purpose and are recorded as such; the census fails
  if one of them starts *passing*.
