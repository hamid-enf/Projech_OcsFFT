# What this project does NOT have

> **Historical audit, not a current inventory.** Acquisition and native
> charting have evolved significantly: `SciChart`, legacy
> `DeviceStreamSource`/`StreamPump`, and experimental `ENF2` have been
> completely removed. Live acquisition now runs on `PlanarLiveSession` /
> `PlanarAcquisitionStore` / `PlanarChannelStreamSource`, and all desktop
> charts render natively on WPF / `WriteableBitmap`. Read the
> [current handoff](../ACQUISITION_HANDOFF_FA.md); confirm each item in
> source before treating it as current, and note that 3 MS/s lossless board
> throughput still requires real-hardware bench verification.

The honest other half of the map. Everything here is a known gap,
recorded on purpose so that nobody re-discovers it as if it were news
and nobody assumes it is covered.

Curated. When one of these closes, delete the entry and say where in
the ledger it closed.

---

## 1. Open defects

### 1.1 Logic Analyzer decode collapses above 2 MS/s — OPEN, highest priority

Reported by the owner, in his words: at 2 MS/s decoding is good; at 5
and 10 MS/s it is *"افتضاح"* — constantly `uncertain` clock/data, and it
has **not improved even 1 %**. Tested on SPI; he says the protocol is
irrelevant, which is the most informative sentence in the complaint,
because a fault that ignores the protocol is below the protocol.

**Do not start debugging this from scratch.** Six audit prompts in
`docs/audit_prompts/` (the **v2** set) carry the evidence already
gathered, including:

- there are **two** constants equal to 2,000,000 and they are
  **different quantities** — `LA_DIRECT_MAX_RATE` is samples per second
  in the firmware, `AutoResumeMaxSamples` is a count of samples in the
  host UI. One second at 10 MS/s crosses both at once;
- `LA_DIRECT_MAX_RATE` is compared **strictly greater**, so 2,000,000
  takes the direct path and 2,000,001 takes the FIFO path plus a
  16-sample hold-back. A clean step at a round number is a **mode
  switch**, not a resource limit;
- 240 MHz divides exactly by 2, 5 and 10 MHz, so "the divisor rounds"
  is **not** available as an explanation for the three rates he named;
- two untested hypotheses with full reasoning: a decode window bounded
  in *samples* holds proportionally fewer signal *periods* as the rate
  rises, and the glitch filter is specified in µs but may be applied in
  samples.

### 1.2 The FIFO hold-back on the RUN path is unaudited

R694 found that the 16-sample hold-back applied above 2 MS/s was never
undone at STOP, so every capture above that rate silently lost its last
16 samples. **R694 fixed the STOP path.** The RUN path has never been
audited, and it is the path that matters for live decode.

---

## 2. What has never been verified, and why

| Claim | Status | What would settle it |
|---|---|---|
| The C# in this tree compiles | **Not proven locally.** There is no .NET in the agent sandbox | the CI leg (`.github/workflows/build-and-selftest.yml`) or the owner's bench |
| The C# behaves as the mirrors say | Proven only by transliteration into Python | the in-product self-test on a real build |
| Rasterisation cost | **Never measured.** Every performance number in the ledger stops at the point where coordinates are produced | a profiler on the owner's machine; audit prompt 6 counts the work analytically instead |
| Anything requiring the board | Cannot be run here | the bench |

Speed numbers in the ledger come from C benchmarks, not from .NET.

---

## 3. Native charting & rendering optimizations

- **SciChart fully retired:** `libs/SciChart` and legacy `SimpleLineChart` /
  `SimpleHeatmapChart` wrappers were removed; all product instruments render
  through `OcsFFT.Charting.Native`, `OcsFFT.Charting`, and `OcsFFT.App` native
  controls (`NativeScopeChart`, `NativeFftChart`, `NativeScopeHeatmap`,
  `NativeHeatmapPlot`).
- **Rasterization & render policy active:** Dense traces on `NativeScopeChart`,
  `NativeFftChart`, and `NativeScopeHeatmap` rasterize into reusable `Bgra32`
  `WriteableBitmap` buffers with `BitmapScalingMode.NearestNeighbor`, cached
  DPI / graticules / clips / `FormattedText`, scratch pooling in heatmap
  adapters, `SoftwareRender` (`RenderOptions.ProcessRenderMode`), and
  `NativeRenderPolicy.MaxFps` pacing.
- **`NativeUniformSpectrum` / `NativeUniformAnalog`:** Proven helper math in
  `OcsFFT.Charting.Native` remains decoupled for Chart Lab comparison.
- **Unmeasured on Windows hardware:** Real GPU/WPF composition timings and
  live board 3 MS/s throughput require profiling on a Windows `.NET 10`
  bench machine.

---

## 4. Verification debt

- **7 mirrors fail on purpose** and are recorded with a reason:
  `r281` (22/23), `r282ai` (M7), `r282an` (M2), `r282ao` (M1+M2),
  `r282ap` (M5), `r282at` (9), `r282v` (300 s timeout). The census fails
  if one of them starts **passing** — a recorded failure that silently
  heals is as much a drift as one that silently appears.
- **44 mirrors are not named by the battery.** They are executed only by
  the census, so between censuses they assert whatever the code looked
  like the day they were written and nothing says so.
- **10 mirrors are retired** with a written reason and are not executed.
  A superseded mirror is rewritten, never deleted.
- `mirror_r640_mirror_coverage` exits 1 standalone — pre-existing, and
  the census records it.
- **No gate runs the census automatically.** It takes 4–22 minutes, so
  it is a per-round manual step. A round that skips it can ship an
  unwired or silently-healed mirror.

---

## 5. Documentation debt

- `docs/REPO_MAP.md` and `docs/ARCHITECTURE.md` carry **stale numbers**
  (REPO_MAP: 269 `.cs` files / 185,779 lines / 260 mirrors; the tree
  holds 546 / 308,687 / 431). They are kept for their narrative and
  history. **Where they disagree with `docs/project_graph/` on a
  number, the graph is right.**
- `docs/` holds 365 files, of which ~90 are per-round progress briefs.
  There is no index of which are current. The project graph deliberately
  does not try to classify them.
- Several round briefs describe designs that were later replaced; only
  the ledger records the replacement.

---

## 6. Disclosed shortcuts still in the product

Each was a deliberate choice, recorded rather than hidden.

- **R707** labels standing hint text `"before this decode — "` rather
  than cleaning it up at all 147 `HintText` call sites in that file.
- **R705d** — the edge bound is enforced but not quoted in the UI.
- **R705e** — the RLE-header mask's provenance is an ABI constraint, so
  it was documented rather than changed.
- **R705i** — the LA plane stays on `sid 0`; moving it is an ABI break.
- **R697** — a window-limited `f avg` / `duty avg` is shown unlabelled.
- **R705j2** — `m3` was examined and declined.

---

## 7. Structural weak points (no defect filed — yet)

- `OscilloscopeWindow.xaml.cs` is **20,801 lines** and
  `LogicAnalyzerWindow.xaml.cs` is **~11,400**. Size is not a defect,
  but the top of that list is where defects have hidden longest, and a
  change there is hard to review.
- `tools/static_checks.py` is one file carrying **732 checks**. Its
  `--help` times out at 300 s, which is itself a symptom.
- The host and the firmware duplicate constants by necessity. The
  cross-check table in `04_INTERFACES_AND_FORMATS.md` covers eight of
  them; **it does not cover all of them.** Adding a cross-check is a
  cheap, high-value contribution.
- The project graph itself covers *structure*. It does not model
  **call graphs** inside the C# — the FFT library has one for its C,
  nothing equivalent exists for the 308,687 lines of C#.
