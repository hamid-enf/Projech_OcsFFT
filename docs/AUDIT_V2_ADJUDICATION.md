# Audit V2 — adjudication of the six reports (R709)

**Input:** `Agent_reports_v6.txt` (4,805 lines, 381 KB) — the six v2 audit
master-prompts of `docs/audit_prompts/`, each run by a separate agent on its own
branch from base `ff12ac1`, pasted into one file.
**This document:** one verdict per finding, reached **here, against this tree**,
not by re-reading the reports. Adjudicated at `be51fb0`.
**Rule applied to myself:** a report's number is not evidence. Either I
re-derived it from the repository, or the verdict says I did not.

---

## 1. What arrived

| # | Report | Slice | Lines in the file | Branch | Findings |
|---|---|---|---:|---|---|
| **A** | Audit V2-1 | LA: the sample and its clock (pin → TIM4 → DMA → ring → wire → host) | 2691–4805 | `arena/af58f99f` | 2 Critical · 2 Major · minors |
| **B** | Audit V2-2 | LA: edges, decode windows, the 28 decoders | 1–397 | `arena/4b5142cb` | 0 Critical · 2 Major · 7 Minor |
| **C** | Audit V2-3 | LA: display, limits, does the screen tell the truth | 398–1357 | — | 1 Critical · 4 Major · minors |
| **D** | Audit V2-4 | FFT library: Cortex-M correctness and constraints | 1358–1527 | — | 0 Critical · 4 Major |
| **E** | Audit V2-5 | FFT library **usage** (every call site outside `libs/FFT_lib/`) | 1528–2175 | `arena/90baed64` | 1 Critical · 8 Major |
| **F** | Audit V2-6 | Render bottlenecks: scope, FFT analyzer, spectrogram | 2176–2690 | — | 0 Critical · 8 ranked costs · 7 proposals |

All six honoured the audit-only rule: nothing outside their own report was
modified, and this tree carries no trace of them.

## 2. How a verdict was reached

| Verdict | Meaning |
|---|---|
| **CONFIRMED** | Re-derived here: the cited line says what the report says, **and** the consequence follows. Where a number was claimed, I recomputed it. |
| **CONFIRMED-IN-SOURCE** | The mechanism is in the code exactly as described, but its *precondition* is a runtime state this sandbox cannot enter (no board, no .NET, no display). |
| **CONFIRMED + CORRECTED** | The finding stands; a stated number, example or scope is wrong. The correction is in §4. |
| **ACCEPTED** | Anchors verified, reasoning sound, the measurement itself not re-run here. Honest shorthand for "I did not redo their harness." |
| **PLAUSIBLE / UNPROVEN** | A hypothesis with verified premises and no verified conclusion. |
| **REFUTED** | Checked and false. |

Environment: gcc 12.2.0, Python 3.11, no .NET, no display, no board.

---

## 3. Master verdict table

### A — the sample and its clock (firmware)

| ID | Claim | Verdict |
|---|---|---|
| **A/C-1** | `la_rle_pump_from_dbm` reads the DMA write cursor **once** (`enf_stm32_port.c:4153`) and then drains up to `safe_cap` samples without looking again; if the pump is slower than the sample clock the free-running DMA laps the reader *inside the call* and one ring's worth of wrong-lap samples ships as contiguous data with no seam | **CONFIRMED-IN-SOURCE → FIXED in R716** (§10) |
| **A/C-2** | `port_logic_quiesce` (`:3561`) sets `la_quiesced`, and the overrun test at `:4176` was gated on `la_quiesced == 0u`, so a stall just before `LOGIC_STOP` delivers a wrong-lap tail and reports `dropped = 0` | **CONFIRMED-IN-SOURCE → FIXED in R710** (§10) |
| **A/M-1** | past the cliff the pump eats the whole R614 slice (`enf_logic.c:593` peek → pump, slice test `:610-612`), one datagram per pass, loss reported late | **CONFIRMED-IN-SOURCE** |
| **A/M-2** | the profiler brackets the **poll-leg** reader (`:3915`/`:4005` around `port_logic_stream_read`) and the **push leg Live uses** carries no bracket, so `GET_PROFILE` cannot report the number that decides C-1 | **CONFIRMED → FIXED in R710** (§10) |
| **A/m-6** | `enf_sdram.ld`'s comment that SDRAM "is outside every region the Cube MPU_Config declares" is wrong | **CONFIRMED + sharpened** (§4.2) |
| **A/§5.3** | the board is saturated at 5 MS/s because the SDRAM is Shareable and therefore effectively non-cached | **PLAUSIBLE / UNPROVEN** (§5.1) |

### B — edges, windows, decoders

| ID | Claim | Verdict |
|---|---|---|
| **B/M-1** | the windowed merge ownership-filters rows (`LogicAnalyzerWindow.xaml.cs:6768` — *historical*, now `:6805`) but sums **every** `CountedWarning` with no ownership term (`:6707-6723` → `CountedWarning.Plus`, `IDecoder.cs:445-451` — both *historical*), so anything counted inside the 131,072-sample guard overlap is counted twice | **CONFIRMED — CLOSED BY R713** |
| **B/M-2** | a UART frame whose sampled stop-centre falls past its owner's slice is dropped with **no counter and no warning** (`UartBytes.cs:271`, `:290` — both *historical*, now `:350` and `:380`), and the sibling window can re-frame the tail into a phantom byte that *is* owned and displayed | **CONFIRMED-IN-SOURCE — THE SILENCE CLOSED BY R713** (both silent-drop paths verbatim; the phantom half is their harness, not re-run) |
| **B/MIN-4** | `CountedWarning.Plus()` silently returns `this` on a shape mismatch (`IDecoder.cs:445-451` — *historical*) | **CONFIRMED — CLOSED BY R713** (still refuses, no longer silent) |
| **B/MIN-7** | `SeamSafeRows.EnforceAndReport` has exactly **one** production call site (`:8077`); the trigger paths are seam-safe only by an implicit decoder-walk invariant | **CONFIRMED** (4 other call sites are all self-test) |
| **B/MIN-1,2,3,5,6** | retraction is capture-wide; the R603 notice sees only completed rows; `SamplesFor` quantises; the 8-samples/clock advisory is rate-dependent by construction; `transactionsSeen` also counts at record end | **ACCEPTED** |
| **B §1.1** | decode is **rate-invariant on delivered samples** — identical rows at 2/5/10 MS/s | **ACCEPTED** (negative result; their strongest work) |
| **B §2.2** | the decode window is bounded in **samples**, never in time: `1<<20` window, `1<<16` guard, 4,096 windows (`DeepDecodePlanner.cs:286/:298/:303`) | **CONFIRMED** |
| **B §5** | no decoder reads the LOD pyramid | **CONFIRMED** (`grep -riE "pyramid|edgestore" …/Core/Signals/` → **0** hits) |

### C — display and limits

| ID | Claim | Verdict |
|---|---|---|
| **C/C1** | the live decode window is silently clamped to the newest unbroken burst — `LiveRecord.cs:398` *(the line as the report cited it; R712 moved it)*, `cap = Min(maxSamples, _lastFrameSamples)` — so the decode-span control is inert whenever a seam lands in the span, while three on-screen sentences tell the reader to widen or narrow that span | **CONFIRMED → the clamp now has a name and the row prints it (R712, §10)**; the clamp itself is unchanged, because it is right |
| **C/M1** | the chart draws at most **240** decoder bands (`DigitalLaneChart.xaml.cs:303`), chosen by uniform subsampling (`DecoderBandPolicy.Limit`), and never says so | **CONFIRMED → FIXED R714** (the headline confesses when — and only when — the subsample cut) |
| **C/M2** | `MeasurementSuiteWindow.ApplyMeasurementPass` appends to `StatusText` on every live pass with no reset — R707's defect class in an unaudited window | **CONFIRMED → FIXED this round** |
| **C/M3** | `_lastDecodeMs` is overwritten in the apply path (`:8294`, `now − applyStartMs`) so `ms/pass` is UI-assembly time, not decode time; its remedy ("narrow the decode span") is inert for C/C1's reason | **CONFIRMED → FIXED R714** (the label now names view assembly and says the decode is not in it; the throttle's remedy was repointed at assembly) |
| **C/M4** | above `FastPoolThreshold = 65536` an overflowing lane's `_laneEdges` list stays empty, contradicting the safety comment at `:2767`; the field has no reader | **CONFIRMED → FIXED R715** (8 code references: 1 declaration, 1 init, 3 `Clear`, 2 `Add`, 1 alias — **no read**; deleted, and the comment re-grounded on `_retainedWords`) |
| **C §1.1** | `AutoResumeMaxSamples` cannot produce "uncertain clock/data": it is read at exactly one place, the window-close courtesy save | **CONFIRMED** (`:9967` declaration, `:10000` sole read, `:10013` the message) — this also closes the project's long-standing "two 2-millions" question: the host constant touches **no** decode path |

### D — the FFT library

| ID | Claim | Verdict |
|---|---|---|
| **D/M-1a** | the default analyzer backend is the quadratic reference DFT (`ffta_config.c:30` → `FFTA_BACKEND_PORTABLE_REFERENCE`; `ref_forward_real` is a bins × length double loop) | **CONFIRMED + severity corrected** (§4.4) |
| **D/M-1b** | THD+N sums powers in `float` | **ACCEPTED** |
| **D/M-2** | the backend-driven real inverse has incomplete mutation/scaling documentation | **ACCEPTED** (consistent with the project's own note that `FFTA_InverseRealFromComplexF32` destroys `spectrum`) |
| **D/M-3** | CMSIS and portable transforms are close, not bit-identical | **ACCEPTED** |

### E — FFT library *usage*

| ID | Claim | Verdict |
|---|---|---|
| **E/C1** | with the shipped defaults the board's FFT reports the **DC pedestal as the fundamental** | **CONFIRMED by independent re-run + CORRECTED** (§4.1, §5.2) → **REFUSED-AT-THE-READOUT in R711** (§10) — the engine is unchanged; the panel no longer prints a measurement it cannot stand behind |
| **E/M1** | the two "parity" engines do not analyse the same signal | **ACCEPTED** |
| **E/M2** | "Jacobsen (complex)" silently runs Window-matched — `case 2` is missing from `SelectedInterpolation()` | **CONFIRMED → FIXED this round**, and their proposed patch had a trap (§4.3) |
| **E/M3** | QUALITY SNR/ENOB collapse for Rect and Hamming on an off-bin tone | **ACCEPTED** — and visible in my own sweep: Rect ENOB 1.73, Hamming 4.98 at 755 Hz vs 16.4/16.5 bin-centred (§5.2 table B) |
| **E/M4** | THD reads 3.5 % higher on the board | **ACCEPTED** |
| **E/M5** | FlatTop is a different window on the two engines (13.32 dB apart) | **ACCEPTED** |
| **E/M6** | Gaussian σ: C# default 0.5, FFTA's `DefaultConfig` 0.4, FFTA's own window fallback 0.5 | **CONFIRMED** (`WindowFunctions.cs:71` = 0.5; `ffta_config.c:33` = 0.4f; `ffta_window.c:229` fallback 0.5f) |
| **E/M7** | ENOB has no upper sanity bound (52 bit from a 12-bit signal) | **ACCEPTED** — and the floor is as bad: my re-run prints **ENOB = −1.04 bit**, which is not a number any ADC can produce. R711 closes the FLOOR half on the board's readout only (a negative or NaN ENOB is refused there); the ceiling and the software path are still open |
| **E/M8** | the hardware-parity mode is unreachable at the shipped default block | **CONFIRMED → FIXED R715** (`BlockSizes = {4096,16384,65536,262144}`, `_blockIndex = 2` → 65536; refusal at `block > 16384` — the refusal stays and now names the two blocks that fit) |

### F — render bottlenecks

| ID | Claim | Verdict |
|---|---|---|
| **F/B1** | scope rolling legacy fold, 13.09 ms per line per rewrite at 2 M samples | **ACCEPTED** (anchor verified at `SimpleLineChart.xaml.cs:1746-1752`; cost not re-measured) |
| **F/B2, B7** | spectrogram deep-grid push 2.18 ms copy + 12.55 ms pool per tick; `CompactRing` 12.55 ms amortised | **ACCEPTED** (`SimpleHeatmapChart.xaml.cs:104` `DefaultCellBudget = 1,000,000`, `:512`, `:529` verified) |
| **F/B3, B6** | FFT power hold 3.3–3.6 ms + 2 MB LOH; modified-editor fit 0.54 ms + 1 MB LOH | **ACCEPTED** (`FftAnalyzerWindow.xaml.cs:258`, `:2003` verified) |
| **F/B4, B5, B8** | FFT commit baseline, DMM refresh, status/cursor tick work | **ACCEPTED** (note: `DmmAnalysis.cs` lives in `Core/Signals/`, not `Core/Analysis/`) |
| **F §7** | the §4 boundary holds — no measurement, cursor, export or FFT path reads the LOD pyramid | **ACCEPTED**, and independently consistent with B §5 above |

---

## 4. Corrections — where the reports are wrong

These are the reason this document exists.

### 4.1 E/C1's headline reproduction does not fail (but the finding does)

The report says: *feed `1.0·sin(2π·750t) + 1.65` at N = 4096, fs = 48000, Hann
→ `f0 = 5.859 Hz`, `A1 = 1.856250 V`, `ENOB = −1.04`*, and *"Rect is the only
window that survives"*.

I rebuilt their harness from the firmware's own config
(`firmware/enf/enf_fft_engine.c:155-207`, copied line for line) and ran it
(`tools/probes/ffta_dc_pedestal_probe.c`, §11):

* **750 Hz is exactly bin 64.0** (`750 · 4096 / 48000`). At that frequency
  **Hann does not fail**: `f0 = 750.000 Hz`, `A1 = 1.000000 V`, `ENOB = 16.48`.
* Their three Hann numbers reproduce **exactly** at **755 Hz** (bin 64.43):
  `f0 = 5.859`, `A1 = 1.8563`, `ENOB = −1.04`, `THD = 153.96 %`. Their stated
  tone is bin-centred; their measured tone was not.
* **"Rect is the only window that survives" is false.** At 755 Hz, Rect
  *and* Hamming survive; Hann, FlatTop, Blackman-Harris and Blackman fail.
* The finding is **worse** than reported in one direction and **narrower** in
  another: FlatTop, Blackman-Harris and Blackman fail **even on a bin-centred
  tone**, and FlatTop still fails when the tone (2.50 V) is **1.5× larger than
  the pedestal** — so "the offset beats the tone" is not the whole mechanism.
  Hann needs an off-bin tone, which is every real tone.

Verdict unchanged: **Critical, confirmed.** The board's own defaults are
`window = HANN`, `size = 4096`, `remove_dc = 0` (`enf_device.c:37-39`), and the
app ships `RemoveDcCheck` with no `IsChecked` (`FftAnalyzerWindow.xaml:225`).

### 4.2 A/m-6 is right, and the contradiction is sharper than stated

`firmware/enf/enf_sdram.ld:39-41` says SDRAM "is outside every region the Cube
`MPU_Config` declares by default, so it is CACHED by the default memory map."
The project's own Cube file declares **Region 1 at exactly `0xC0000000`, 32 MB**
(`projeh_ocs_fft.ioc:37`, `:46`, `:48`) — the SDRAM, cacheable **and
shareable**. So the comment is wrong about its own hardware twice over, and the
linker script is where a future maintainer will look.

One imprecision in the report, recorded for completeness: it says a grep for
`CACR`/`SIWT`/`FORCEWT` returns no hits. It returns hits — in the vendored
CMSIS-Core headers, which only *define* the bits. No project code **writes**
them, which is the claim that matters, and that is true.

### 4.3 E/M2's proposed patch would have introduced a second defect

The report proposes adding `case 2: return InterpolationMethod.Jacobsen;` and
keeping `default` as WindowMatched "for the null-combo case". But the
null-combo fallback is the ternary `InterpCombo != null ? … : 2` — it *is*
index 2. Add the case and the fallback stops reaching `default` and silently
becomes Jacobsen. The fix shipped here changes the fallback to `: 4`, naming the
index it always meant.

### 4.4 D/M-1a is true as an API fact and almost unreachable as a product fact

`FFTA_DefaultConfig` does hand back the O(N²) reference backend. But every
product call site overrides it: the firmware sets `FFTA_BACKEND_NATIVE_FAST`
(`enf_fft_engine.c:156`), the parity battery deliberately pins
`PORTABLE_REFERENCE`, and the C# product does not use the C library at all. It
is a footgun for a third-party SDK consumer, not a shipped slowness. Severity:
Major → **Minor in-product, Major as a library API decision**.

### 4.5 Smaller corrections

* **C/M4**: the report's enumeration of `_laneEdges` references lists the two
  `Add`s as `:1736-1746`; the second `Add` is at `:1369` (the other, chunked
  path). The count (8) and the conclusion (no reader) are right.
* **F/B5**: `DmmAnalysis.cs` is in `OcsFFT.Core/Signals/`, not `Core/Analysis/`.
* **B/M-2**: the report's title says "the R603 guard notice cannot see it" —
  correct, but the notice is also fed only by *owned, completed* rows
  (`:6769-6770`), so it is silent for the same reason the data is lost. Their
  MIN-2 already says this; the two are one finding, not two.

---

## 5. The three that decide the product

### 5.1 A/C-1 + A/C-2 — the firmware can ship wrong samples and call them good

This is the most serious thing in the six reports, and the part of it that lives
in the repository is **not in doubt**:

```
enf_stm32_port.c:4144  static void la_rle_pump_from_dbm(void)
                :4153      wpos = la_wpos_now(&la_dma_h);   <-- the only read
                :4168      safe_cap = (la_depth > 256u) ? (la_depth - 256u) : ...
                :4176      if (est_samples >= safe_cap || raw_avail > safe_cap)
                :4239      while (avail > 0u) { ... la_copy_contig_span ... }   <-- never re-reads
```

(Line numbers re-anchored after R710; `:4176` read
`if (la_quiesced == 0u && (...))` when this was written, which is the C-2
half — see §10. **C-1 itself is untouched:** the cursor is still read once
and the drain loop still never looks again.)

I verified by reading the whole function: between `:4153` and the end of the
drain loop there is **no second `la_wpos_now`** and no second clock read. The
barrier is therefore a statement about the instant it was taken, and the loop
that follows it is unbounded in time. If the pump is slower than the sample
clock, the conclusion is arithmetic, not opinion.

What is **not** established: that this board is in that regime. That needs
two numbers from the bench (§6). The report's SDRAM argument for why it would
be is built on premises I verified individually — Region 1 is Shareable
(`.ioc:46`), D-Cache is on (`:39`), nothing writes `CACR.SIWT`, FMC runs CAS 3
at `SDClockPeriod 2` (`:175`, `:189`) — and a conclusion nobody has measured.

**A/M-2 is the finding to act on first**, because it is the one that makes the
others decidable: the pump is the reader Live uses, and it carries no profiler
bracket, so `GET_PROFILE` *cannot* report its cost. One bracket turns a
two-month argument into a number.

**Done in R710** — and the bracket cost one more decision than the report
allowed for; see §10.

### 5.2 E/C1 — the board's FFT, re-measured here

`tools/probes/ffta_dc_pedestal_probe.c`, built against the real library, with
the firmware's exact config (N = 4096, fs = 48 kHz, `FFTA_BACKEND_NATIVE_FAST`,
`amplitudeUnit = PEAK`, `exclusionBins = ceil(ENBW)+4`, `enableDcRemoval = 0`):

**A — bin-centred tone, 1.00 V on the 1.65 V pedestal (750.00 Hz = bin 64.0)**

| Window | f0 | A1 | ENOB | peak bin | |
|---|---:|---:|---:|---:|---|
| Hann | 750.000 | 1.0000 | 16.48 | 64 | ok |
| FlatTop | **12.801** | **3.1955** | **−0.73** | **1** | wrong |
| Blackman-Harris | **9.045** | **2.3028** | **−0.91** | **1** | wrong |
| Blackman | **7.734** | **2.0778** | **−0.87** | **1** | wrong |
| Hamming | 750.000 | 1.0000 | 16.54 | 64 | ok |
| Rect | 750.000 | 1.0000 | 16.41 | 64 | ok |

**B — the same signal 5 Hz off bin (755.00 Hz = bin 64.43)**

| Window | f0 | A1 | ENOB | |
|---|---:|---:|---:|---|
| Hann | **5.859** | **1.8563** | **−1.04** | wrong — reproduces the report exactly |
| FlatTop | **12.801** | **3.1955** | **−0.73** | wrong |
| Blackman-Harris | **9.045** | **2.3028** | **−0.91** | wrong |
| Blackman | **7.734** | **2.0778** | **−0.87** | wrong |
| Hamming | 754.444 | 0.9231 | 4.98 | ok |
| Rect | 752.676 | 0.7466 | 1.73 | ok |

**D — tone *larger* than the pedestal (2.50 V on 1.65 V, off bin):** FlatTop
still reports `f0 = 12.801 Hz`, `ENOB = −1.25`. Every other window recovers.

Controls: with `Remove DC = ON`, Hann returns `750.000 / 1.000000 / 16.48`;
with no pedestal at all, the same. So the pedestal is the whole cause, and the
existing checkbox is the whole cure.

The mechanism is three shipped decisions meeting: the wire's volts law puts
0 V at `vref/2` (`enf_fft_engine.c:110`); `FFTA`'s peak detector rejects **only**
bin 0 (`ffta_peak.c:8`, `is_local_max`); and DC removal defaults to off by a
deliberate law ("DC is reported, never silently removed" — the tooltip at
`FftAnalyzerWindow.xaml:227`). Each is defensible alone. Together they print
`ENOB = −1.04` with a straight face.

**Cheapest honest fix** (and the one I recommend over defaulting the checkbox
on, which would break the R95 law): refuse the readout. **Shipped in R711 — §10.**
The C# path already has
this guard — `SpectrumQualityPreprocess.Clean` clears the DC pocket before the
peak search — so the board's numbers are the only unguarded ones. A negative
ENOB, or a peak bin inside the window's own main lobe of DC, is a refusal
condition, not a measurement.

### 5.3 C/C1 — the decode-span control the user cannot feel

`LiveRecord.cs:398` **as the reports found it** — the line has since moved and
the spelling has gone, see R712 below — was one line:

```csharp
int cap = _lastFrameSamples > 0 ? Math.Min(maxSamples, _lastFrameSamples) : maxSamples;
```

Everything the report builds on it follows: when a seam lands inside the span,
the decode window becomes the newest burst, the span control does nothing, and
the three sentences on screen (`:6973`, `:7023`, `:5476`) all name the span. I
verified all three strings.

And this is where the reports connect: **the seams whose arrival shrinks that
window are the same seams A/C-1 says the firmware emits when the pump saturates
above 2 MS/s.** Report C explains why the user sees a 1,164-sample decode
window; report A explains where the seam came from. Neither could see the other
half.

**Shipped in R712 — §10.** The clamp stays exactly as it is (loosening it would
re-open R179's spliced bursts); what changed is that the record now *publishes*
the run, and the coverage row prints `min(span, run)` with both numbers and
stops recommending a wider span when no span can help.

---

## 6. The work queue

Ranked by (damage × certainty) ÷ cost. "Proves it" is the test that closes it.

| # | Work | Where | Cost | Proves it | Status |
|---|---|---|---|---|---|
| **1** | **Bracket the pump** (A/M-2) — `ENF_PROF_BEGIN/END` around `la_rle_pump_from_dbm`'s drain | firmware, ~4 lines | XS | `GET_PROFILE` on the bench at 2 and 5 MS/s: cycles/sample × rate ≷ 1 decides C-1 and §5.3 together | **DONE R710** — on its own site, not slot 6 (§10) |
| **2** | **Latch the clock at quiesce** (A/C-2 Fix A) — measure against the latch instead of exempting quiesced reads | firmware | S | the port battery (285/285) + the R694 tests; their model says every wrong-sample count goes to 0 | **DONE R710** — battery 295/295 (§10) |
| **3** | **Refuse the board's FFT readout when the peak sits in the DC pocket** (E/C1) | App, one guard | S | the probe of §5.2: every window that reported the pedestal must refuse, every sound one must not | **DONE R711** — 12 of the probe's 24 rows refuse, the other 12 print (§10) |
| **4** | **Say `min(span, run)` on screen** (C/C1 stopgap) — name the run as a run before touching the clamp | App, strings | S | the coverage line stops contradicting itself | **DONE R712** — and the clamp is published from Core, not re-derived in the UI (§10) |
| **5** | **Anchor counted warnings to a sample** (B/M-1) — keep only owned anchors in the merge | Core, moderate | M | a synthetic transaction straddling the overlap must merge to 1, not 2 | **DONE R713** — the range travels into the decoder rather than being filtered at the merge; B/MIN-4 folded in (§10) |
| **6** | **Count the UART guard drop** (B/M-2) — the silent `continue` becomes a counted warning | Core, small | S | the dropped frame appears in the warning drawer instead of vanishing | **DONE R713** — all four segment-end refusals, anchored at the start bit (§10) |
| **7** | **Publish the band budget** (C/M1) — `chart shows 240 of N bands` | Charting + App | S | the headline stops implying the decoder found 1/N of the traffic | **DONE R714** — and it names the subsample as a subsample, gated so LOD thinning stays silent (§10) |
| **8** | **Relabel `ms/pass`** (C/M3) as UI assembly, and fix its remedy | App, strings | XS | — | **DONE R714** — the label says what is *not* in the number; the remedy now acts on assembly (§10) |
| **9** | **Delete `_laneEdges` or fill it in the pooled path** (C/M4) | Charting | S | the safety comment stops citing a field with no reader | **DONE R715** — deleted; the comment now cites `_retainedWords`, which is what actually backs the guarantee (§10) |
| **10** | **Clamp or explain the parity block** (E/M8) | App, one string | XS | the parity checkbox stops refusing at its own default | **DONE R715** — explained, *not* clamped: a silent clamp would break the parity it claims (§10) |
| **11** | Take the SDRAM traffic out of the pump (A §11 Fix C/D) | firmware, large | L | only worth doing **after** #1 says the pump is the problem | |

Items 1–2 and 11 are the only ones that can change what the hardware delivers.
Everything else changes what the product *says* — which is most of what the
last two rounds of complaints were actually about.

## 7. What only the board can settle

1. Whether the pump is slower than the sample clock at 5 MS/s (`GET_PROFILE`
   after queue item 1, or a custom 2.1 MS/s rate — if 2.1 is as bad as 5, the
   cliff is cost-per-sample, not a mode switch).
2. Whether his ≥5 MS/s captures contain four complete SCK periods per decode
   pass at all (B §9.1) — the single test that separates "the edges are gone"
   from "the decode ate them".
3. His configured glitch-filter width in µs versus the narrowest real pulse.
4. Whether the phantom UART byte (B/M-2) appears on his timing, or only in the
   transliteration.

## 8. Shipped in this round

| Fix | Finding | File |
|---|---|---|
| The measurement suite's supersede note is **rebuilt, not appended** | C/M2 | `MeasurementSuiteWindow.xaml.cs` |
| `case 2` returns **Jacobsen**, and the null-combo fallback moves to index 4 so it still means WindowMatched | E/M2 (+ §4.3) | `FftAnalyzerWindow.xaml.cs` |

Both are pinned by `tools/mirrors/mirror_r709_audit_adjudication.py`, which also
re-checks every anchor this document cites.

## 9. Method

* Every `file:line` in §3 was opened and read. Where a report cited a range, I
  read the range.
* E/C1 was re-measured, not re-read: `tools/probes/ffta_dc_pedestal_probe.c`
  builds against the shipped library and runs the firmware's own config.

  ```sh
  gcc -std=gnu99 -O2 -I libs/FFT_lib/include libs/FFT_lib/src/*.c \
      tools/probes/ffta_dc_pedestal_probe.c -o /tmp/dc_probe -lm && /tmp/dc_probe
  ```

* The firmware claims were checked against the source and the Cube `.ioc`; no
  model of the DMA was re-run, and no verdict here depends on one.
* What I did **not** do: re-run report F's C transliterations, report B's
  planner/merge harness, or report A's `h_ship` model. Those verdicts say
  ACCEPTED, and the reports carry their own harnesses.

---

## 10. Queue progress

### R710 — items 1 and 2 (firmware)

**Item 2, A/C-2 — the clock is latched with the cursor.** `port_logic_quiesce`
now stores `la_quiesce_us = port_now_us(NULL)` *before* it latches
`la_final_wpos` (time first is the conservative order: the estimate it feeds
can then only be smaller than what the cursor already proves). Every LA clock
read goes through `la_now_us_latched()` — the twin of the existing
`la_wpos_now()` — and the `la_quiesced == 0u &&` exemption is gone from both
readers. The estimate now stops because time stopped, not because the check
was turned off.

The audit's Fix A names two readers. There is a **third**: 
`port_logic_stream_consume` clamps `la_stream_last_us` against the wall clock,
and clamping against a clock that keeps running after the writer stopped lets
the sample clock claim production time that never happened. It is latched too.

Measured in the port battery (`firmware/enf/tests/run.sh`, **295/295**, plain
and ASan):

| Scenario (20 MS/s, 128-sample ring, 100 µs stall, then STOP) | before | after |
|---|---:|---:|
| poll leg, first read after quiesce — loss reported | `0` | **1936** |
| RLE leg, same stall — loss reported | `0` | **1876** |
| either leg, 6 ms of wall time later — loss reported | `0` | **0** |
| the same read with the guard armed but the clock *not* latched | — | `120000` (fabricated) |

1936 is the truth for that timeline: 100 µs at 20 MS/s is 2 000 samples
produced, of which 64 can still be proven present in the ring. The third row
is the half R694 was protecting and the fourth is what it cost to protect it
that way.

**Item 1, A/M-2 — the pump is measured, on a site of its own.** The report
asked for the existing slot 6: *"same slot, same index, no rename."* That is
the one instruction in the fix menu I did not follow, for two reasons.

1. Slot 6 brackets `port_logic_stream_read`. A 236-pair poll copy and a
   512-sample compress-and-queue pass are not the same unit of work, and one
   accumulator holding both reports a mean that describes neither.
2. This repository's own R705c gate requires slot 6 to be ENDed in **exactly
   one** place and that place to be `port_logic_stream_read`. The proposed
   edit turns a shipped mirror red — correctly.

The site list in `enf.h` is append-only forever, which is precisely the
sanctioned operation: `ENF_PROF_LOGIC_PUMP = 10`, `ENF_PROF_SITES` 10 → 11.
Nothing is renumbered and no host decode changes (no C# file references a
profile site by name; the wire carries the index).

**The unit law.** One observation is exactly `LA_PUMP_CHUNK_WORDS` (512) raw
samples — the copy out of the ring *and* the RLE push — and a partial tail
chunk is not sampled. That is what makes the site answer the question it was
added for: `mean / 512` is cycles per raw sample, with no second counter to
drift. Cost of getting that wrong, from the mirror's model of a 1 100-sample
pass at a synthetic 42 cycles/sample + 120 cycles/chunk: including the
76-sample tail drags the derived figure from 42.2 to **30.3 cycles/sample, a
28 % under-report** — of exactly the quantity C-1 turns on.

**What this does not do.** Item 1 makes C-1 *decidable on the bench*; it does
not make it false. **C-1 is fixed in R716** (§10, below), which is a
separate round with its own evidence. Item 11 (the SDRAM traffic) is addressed in the
same round by fixes C and D, but what the bench says still decides whether
that is enough to clear the cliff.

### R711 — item 3 (the App, and one new law in Core)

**E/C1 — the board's FFT readout refuses when its "fundamental" is the
pedestal.** The engine is untouched: it still computes exactly what it
computed yesterday. What changed is that the parity panel no longer prints a
metric block whose fundamental cannot be one.

**Why a refusal and not a default.** Ticking `remove_dc` on by default would
break the R95 law (*DC is reported, never silently removed*) and would quietly
move every number this panel has ever printed. A refusal changes nothing
anybody measured; it only stops the product asserting what it cannot know —
and it names the one-click cure.

**The law** (`OcsFFT.Core/Fft/BoardFftReadoutGuard.cs`, pure Core):

* the DC pocket is **the window's own lobe**, computed with the firmware's own
  expression — `(int)(enbw + 0.999) + 4`, capped 63, the transliteration of
  `enf_fft_engine.c`'s `metrics.exclusionBins`. So the refusal boundary *is*
  the engine's own definition of DC leakage: a peak the engine would have
  excluded as skirt anywhere else cannot also be the signal;
* it applies **only while DC is kept**. With Remove DC on, a low bin is a low
  tone — at 48 kS/s and N = 4096 a 50 Hz line *is* bin 4.3 — and the readout
  stands. The ambiguity this guard refuses exists only while the pedestal is
  still in the record, which is the board's shipped default;
* two more refusals ride the same guard: **bin 0** (the wire's "no peak
  found" — every metric below it was divided by a fundamental that does not
  exist) and a **negative or NaN ENOB** (E/M7's floor half);
* the **RMS survives** the refusal, because `enf_fft_engine.c` accumulates it
  from the raw window *before* the window and the DC removal touch the buffer.
  It is the one number here that does not depend on the peak.

**The pocket is measured, not chosen** (integrated from the coefficient table
in `WindowFunctions.cs`): Rect 5, Hann 6, Hamming 6, Blackman 6,
Blackman-Harris 7, **FlatTop 8** — the flat-top's lobe really is the widest,
which is why it is the one window that fails in all four scenarios, including
the one where the tone is 1.5× the pedestal.

**Proof, against the engine rather than against an opinion.** The mirror builds
`tools/probes/ffta_dc_pedestal_probe.c` with the real library, runs it, and
takes the 24 rows it produces as the fixture:

| | rows | peak bin | ENOB | the guard |
|---|---:|---:|---:|---|
| the engine reported the pedestal | **12** | all `1` | all < 0 | **refuses all 12** |
| the engine was sound | **12** | all `64` | all ≥ 0 | **prints all 12** |

No row was judged by hand: the separation is the engine's own output, and the
self-test card's copy of that table is re-measured against the live run on
every mirror pass.

**Gates.** Mirror `mirror_r711_board_fft_dc_pocket.py` **54/0**; ablation
**15/15** (a constant pocket, the lost "DC kept" condition, the dropped
early-return, a re-typed card row, an unregistered card, a mistyped window
coefficient, the flat-top's sign). Static battery **735 → 736**. Core self-test
gains `BoardFftDcPocketTests` (6 cards), registered in `SelfTest.cs`.

**Still open on this finding:** the firmware's own defaults are unchanged
(`enf_device.c:37-39`), `RemoveDcCheck` still ships with no `IsChecked`
(`FftAnalyzerWindow.xaml:225`), and the software analyzer's ENOB ceiling
(E/M7's other half) is untouched. R711 refuses a wrong readout; it does not
make the board measure a pedestalled channel correctly — only Remove DC or an
offset-free input does that.

### R712 — item 4 (the App, and one accessor in Core)

**C/C1 — the decode window says which of its two bounds is binding.** Nothing
about the slice changed. The window was always `min(span, run)`; only the span
was ever on screen.

**Why not simply loosen the clamp.** Because the clamp is right. It exists so
that no decoder reads across a seam and invents edges out of readout dead time
(R179), and the seams it defends against are the ones §5.1 shows the firmware
emitting when the pump saturates. The defect here is a *reporting* defect, and
the honest fix is to report.

**What shipped:**

* `LiveRecord.WindowCap(maxSamples, newestRunSamples)` — the clamp, once, as a
  `public static` law. It was spelled out inline in four methods and nowhere
  else, which is precisely why the UI had no way to say the same thing the
  slicer does. All four call sites now route through it;
* `LiveRecord.NewestUnbrokenRunSamples` — the number the record always knew and
  never handed out;
* the coverage row reads that bound **inside the same lock as the counts**
  (otherwise the sentence would describe two different instants), calls Core's
  clamp rather than re-deriving it, and prints:

  > `(!) window is min(span, run) = 300: the newest unbroken run is 300 of the 8,000,000 asked for — a seam ends it, and no decoder may read across one, so a wider span cannot reach past it`

* the old advice — *widen the decode span to reach the rest* — is now emitted
  **only when the seam is not the bound**. Telling a user to widen a span that
  cannot widen is the complaint, not the cure.

**The proof.** There is no .NET in this workspace, so
`mirror_r712_live_window_bound.py` **transliterates the ring** — append, trim,
eviction, tail, seam projection — and pins all fourteen C# expressions it
imitates back to `LiveRecord.cs` before it runs. It then replays the self-test
card's scenario through that simulator and requires the card to contain the
numbers the simulation *produced*:

| the scenario | the simulator says |
|---|---|
| 1,000 appended | run 1,000 |
| +500 gapless | run **1,500** — a continuation extends the run |
| mark a seam, +300 | run **300**, held **1,800** |
| ask for 8,000,000 | window **300**; gap-context 301 (one real lead-in), seam at index 1 |
| ask for 100 | window **100** — the *span* binds, and the row must not then blame the seam |
| 1,800 gapless into a 1,024-sample ring | run **1,024**, dropped 776 — a run cannot outgrow its ring |

Not one constant in `LiveWindowBoundTests` was chosen by hand. Change the
product's arithmetic and the pins fail; change a card's number and the
comparison fails.

**Gates.** Mirror **68/0**; static battery **736 → 737**; Core self-test gains
`LiveWindowBoundTests` (8 cards) registered in `SelfTest.cs`; `mirror_integrity`
and the project graph regenerated.

**Still open on this finding:** the three sentences the report counted are not
all closed — this round fixes the decode-coverage row; the `ms/pass` label is
queue item 8 and the live-status line's own wording is untouched. The clamp
still bites exactly as often as before: R712 makes it *visible*, not rarer.
Making it rarer means stopping the seams, which is §5.1's A/C-1 — still open.

### R713 — items 5 and 6 (Core, with one change in the App's merge)

**B/M-1 — a counted warning is owned by exactly one window.** The merge already
decided this question for rows: `if (!win.Owns(startSample)) continue;`. Every
window decodes the guard overlap so a transaction straddling a boundary can be
read whole, and exactly one window keeps the result. Counts had no such term,
so an event inside the 131,072-sample overlap was added twice and the operator
read a number the wire never produced.

**Why the fix is not a filter at the merge.** A count arrives there as a total
with no sample attached — `CountedWarning` carries invariant text and
quantities, nothing positional — so the merge cannot tell an overlap event from
an owned one. Carrying every occurrence's anchor out of the decoder would mean
turning twelve counters into twelve lists. The cheaper and more honest shape is
to send the question the other way: the window tells the decoder which samples
it will keep, and the decoder — which *does* know where each event happened —
counts only those.

**What shipped:**

* `DecoderConfig.RestrictCountsTo(start, end)` / `CountEverySample()` and
  `DecoderResult.CountsSample(sample)`. The interval is the **same half-open
  `[OwnedStart, OwnedEnd)`** `DecodeWindow.Owns` uses, so rows and counts cannot
  disagree at a boundary. The default is "count everything", which is why the
  `plan.Count <= 1` short-circuit is byte-identical to what it was — the law
  R625 and R627 were held to, and held to again here;
* the merge translates the window's range into **slice-local** coordinates
  (`win.OwnedStart - win.Start`), hands it over, and **restores it immediately**
  after the decode: the config belongs to the caller and outlives the merge, so
  an inherited range would silently under-count a later pass;
* every production producer of a counted warning adopts the range at its entry
  point — SPI (8 of the 12 call sites), JTAG, Parallel bus, Manchester, LIN,
  and now UART and Modbus. Each counted event is anchored at the sample the
  merge would have used for the row it would have become: a word at its first
  sample, a transaction at its CS assertion, a refused bit guide at its clock
  edge, a seam at the seam.

**B/M-2 — the UART guard drop is counted.** The shared walk refuses a frame
whose sampling points fall past the end of its segment. *That refusal is
right and is unchanged*: sampling across a gap would invent a byte out of
readout dead time. What was wrong is that it happened in silence — no counter,
no warning, and the R603 guard notice cannot see it either, because that notice
is fed only by owned, completed rows. A frame that produced no row was
invisible to every channel the window had.

All four segment-end exits now record the refusal in a `UartFrameDrops` ledger,
anchored at the **start bit** — the sample the row merge would have used to
decide who owns the byte. It is reported through the *counted* channel, so two
windows' refusals add rather than overwrite, and it is itself ownership-filtered
so the overlap is not counted twice. UART, Modbus (RTU and ASCII) and LIN all
ask for it; the old parameterless doors still exist for callers that do not.

**B/MIN-4 — `Plus()` no longer refuses in silence.** Two warnings sharing an
`Identity` have the same count arity by construction, so a shape mismatch is
unreachable — which is exactly why it must not be invisible if it ever happens:
the merge would be dropping a window's counts and still printing a confident
number. It still does not throw (a decode must not die of a warning); it sets
`PlusRefused`, and the merge says so and says which way the error runs — the
totals are **low**.

**The proof.** No .NET here, so `mirror_r713_counted_ownership.py` (A)
transliterates the merge, the two ownership predicates, the SPI seam count and
the UART frame geometry and runs them on the card's own fixtures; (B) reads the
laws out of the real sources with comments stripped; and (C) **interprets the
self-test card statement by statement** — it locates every `SelfTest.Check`,
applies each mutation where it occurs, and evaluates all 19 conditions against
the model. A condition it cannot parse is a failure, never a skip.

Writing the card is what caught two errors in it: the window that owns sample
2,000 is **B**, not the window that sees it first, and a `!x.Counts.Equals(null)`
guard is a control that cannot fail.

| the scenario | the model says |
|---|---|
| one seam at 2,000, windows `[0,2400)` owning `[0,2000)` and `[1600,4000)` owning `[2000,4000)` | both decode it — raw sum **2** (the defect) |
| the same pair, ownership-filtered | **1** — and the counter is B |
| every sample of the 400-sample overlap | owned exactly once: 0 double, 0 orphaned |
| a 10-bit frame starting at 1,160 in a 1,200-sample record | refused, counted once, anchored at **1,160** |
| a window owning `[0,1000)` | counts **0** of that refusal |

**Gates.** Mirror **109/0** (17 source laws, 19 interpreted card assertions);
ablation **20/20** — every mutation re-introducing a piece of the defect is
caught *and named*; static battery **737 → 738**; 262 neighbour checks run,
26 red, **all 26 red at HEAD too** (replayed by name in a detached worktree);
`mirror_r709` re-anchored under the maintenance law — four anchors that pinned
these very defects were **flipped** to assert the fix plus a control proving the
old text is gone, six were honest line shifts — and is back at **121/0**;
`mirror_r698`'s incomplete-frame mutant re-anchored (38/0).

**Still open on these findings:** the *phantom byte* half of B/M-2 — that a
sibling window re-frames the refused tail into a byte that **is** displayed —
remains their harness's claim, not re-run here. R713 makes the loss visible on
the window that suffers it; proving the phantom needs the two windows compared
side by side, which is a bench observation.

### R714 / R715 — items 7, 8, 9, 10: four sentences that described something else

Nothing in this pair changes a number the instrument produces. All four
findings are about a **sentence** — a headline, a label, a comment, a refusal —
that was describing something other than what its reader would take it for.
That is why they were ranked low and why they are closed together: each is
cheap, and left alone each quietly teaches the operator something false.

**Item 7 — the chart confesses its budget (C/M1, R714).** The digital chart
reduces decoder bands **twice**, and the two reductions deserve opposite
treatment. The first is LOD thinning: `minBandSeconds` doubles (at most twelve
times) until the surviving bands are wider than about eight pixels. A band
thinner than that cannot be told from its neighbour on a screen, so dropping it
costs the reader nothing and R714 leaves it **silent**. The second is
`DecoderBandPolicy.Limit`, which past 240 boxes keeps `bands[i * n / 240]` for
`i < 240`: a **uniform subsample**. It has no notion of an important band, so
an error band is discarded exactly as readily as an idle one — the mirror pins
this with the defect's own number: walking a marked band across a 1,000-band
record, it survives at **240 positions and is dropped at 760**.

So the chart now publishes what happened to it — `BandsOffered`, `BandsDrawn`,
`BandsSubsampled` and `BandBoxBudgetPublic` — and the App's headline says:

> `(!) chart shows 240 of 1,284 bands — past 240 boxes the chart keeps every
> (n/240)th band and drops the rest, so what you see is a UNIFORM SAMPLE, not a
> summary: an error band is as likely to be dropped as any other. Zoom in to
> resolve them, or read the row table, which holds all 1,284.`

The last clause is the useful part and it is true: the band index, the hover
readout and the row table all retain **every** band; only the drawing is
budgeted. The sentence is gated on `BandsSubsampled && drawn > 0 && offered >
drawn`, so an empty render, an uncut render and LOD-only thinning all stay
quiet, and the counters are reset at the **top** of `RenderBandsForViewport`,
before either early return — a stale "shows 240 of 50,000" outliving the
render that produced it would be worse than no count at all.

**Item 8 — `ms/pass` says which pass (C/M3, R714).** `_lastDecodeMs` is
`now - applyStartMs`, computed inside `ApplyDecodeResult`; the decode itself
ran on a worker and finished before that method was entered. The number is
**UI-thread view assembly**. A 400 ms decode whose results assemble in 12 ms
reports 12. R609's duty gate was never wrong to use it — what the gate bounds
is UI-thread occupancy, which is exactly this number — so only the label
changed, to `ms/pass building the view (UI thread; the decode itself runs off
it and is not in this number)`. The throttle's remedy changed too: it advised
narrowing the decode span, which cannot move a number measured after the decode
returned. It now points at the levers that do act on assembly — fewer decoder
instances, fewer lanes.

**Item 9 — a dead field stops vouching for a live guarantee (C/M4, R715).**
`_laneEdges` had one declaration, one initialisation, three `Clear()`s, two
`Add()`s, one alias and **no read**. Every pass filled sixteen growing lists
that were then discarded, and above `FastPoolThreshold = 65536` an overflowing
lane's list stayed empty, so even the write was not uniform. The queue offered
two cures; filling it in the pooled path is the wrong one, because pooling
exists precisely so that a large lane is **not** walked sample by sample, and
filling the list would reinstate that walk to feed a reader that does not
exist. The field is deleted.

The reason this ranked above a simple tidy-up is the comment beside it. The
pooling note claimed the cursor and the measurements never read block extrema
*because* `_laneEdges` is rebuilt exactly on every pass. **The claim is true;
the evidence was not.** The guarantee comes from `_retainedWords` — the hover
walk and the cycle averager index the retained samples directly and re-walk
them per query, which is why pooling the drawn line cannot reach them. Both
citations (the pooling note and the pixel-map note) now name the mechanism that
actually operates, with the withdrawn reason left visible so the next reader
sees why it was withdrawn.

**Item 10 — the parity refusal names its cure (E/M8, R715).** The board's FFT
arena stops at 16,384 points; the analyzer ships with `_blockIndex = 2`, i.e.
65,536. Ticking *hardware parity* therefore refused immediately, at a setting
the user had never chosen. The queue allowed clamping or explaining, and
**clamping is the wrong one**: running the board at a different block size from
the window would make the two spectra disagree for a reason that has nothing to
do with the hardware, and a parity view that silently breaks parity is the one
thing this feature may not do. So the refusal stands and now says what to
press — "pick 4096 or 16384 points and switch parity back on" — with the list
derived from `BlockSizes` rather than retyped, and the bound named once as
`HwParityMaxBlock` so the guard and its sentence cannot drift apart.

**Gates.** Mirror `mirror_r714_reported_budget.py` **94/0** across four layers
(the mechanism transliterated with controls, the C# read as *gates* with
comments stripped, the card interpreted in source order, and C7 proving those
assertions are two-sided); ablation **21/21** — every mutation that restores a
piece of any of the four defects is caught *and named*; self-test card
`ReportedBudgetTests` registered and run; static battery **738 → 739**.


### R716 — A/C-1, plus the three fixes the audit attached to it

**A/C-1 — the pump proves its barrier once and then drains blind.** The
reader establishes `raw_avail <= safe_cap` from a cursor read at the top of
the call and then copies up to 65,216 samples in 512-sample chunks without
looking at the cursor or the clock again. That proof is only true at the
instant the cursor was read. The DMA is free-running, so when the pump costs
more than one sample-period per sample it overtakes the reader *inside the
call*; from that moment the loop copies bytes the DMA has already
overwritten and pushes them **under the labels of the samples they
replaced**. The next call notices that a ring's worth of time has gone by
and queues a gap — but the gap lands *after* the mislabelled stretch, so the
host is told the splice is somewhere it is not.

Nothing on the wire can detect it. `Header.First` stays continuous, so the
host's own sequence arithmetic has no objection; the samples are not
corrupt, they are *real samples wearing the wrong timestamps*, each one the
truth exactly one ring later.

**The fix (Fix B).** The barrier is re-proved after each chunk's copy and
before its push, against two witnesses: the **cursor** (`raw` can only grow
while nothing is consumed, so a modulo distance that has *shrunk* below what
we still intend to read means the writer came round past us) and the
**clock** (if most of a ring's worth of time has passed since the reader's
own timestamp, the cursor's answer is ambiguous even when it looks sane). On
failure the chunk is discarded and the loop exits **without touching the
read cursor or the sample clock**, which hands the next call exactly the
state the existing shared overrun branch is written to resolve — so the loss
is declared in the right place, with its gap marker before the salvaged
suffix. The same barrier guards the poll leg's single copy.

The clock threshold is `(depth + safe_cap) / 2`, not `safe_cap`: the
stricter form fails two of this repo's own R670 checks on a 128-sample ring,
where `safe_cap` is most of the ring and a healthy drain can legitimately
straddle it.

**Measured.** A harness compiles the real `enf_stm32_port.c` and models the
only two things a PC lacks — a free-running DMA that writes the true sample
for each absolute index, and a per-sample pump cost charged at the cache
invalidate, which is where the reader actually spends its time. The metric
is the audit's own: a sample is **wrong** when the value delivered at an
absolute index disagrees with the truth at that index.

| rate | ns/sample | cost x rate | delivered | wrong at HEAD | wrong after R716 |
|---|---|---|---|---|---|
| 2 MS/s | 347 | 0.69 | 3,000,123 | 0 | 0 |
| 5 MS/s | 176 | 0.88 | 7,500,329 | 0 | 0 |
| 5 MS/s | 233 | 1.17 | 2,091,409 | **60,507** | **0** |
| 5 MS/s | 290 | 1.45 | 1,965,831 | **182,384** | **0** |
| 5 MS/s | 347 | 1.74 | 1,730,974 | **119,923** | **0** |
| 10 MS/s | 50 | 0.50 | 14,999,984 | 0 | 0 |
| 10 MS/s | 119 | 1.19 | 4,629,098 | **83,184** | **0** |
| 10 MS/s | 233 | 2.33 | 3,786,376 | **313,820** | **0** |

The cliff sits at `cost x rate = 1` and is vertical, as the audit said. On
every saturated row the board's reported loss now equals the samples that
are truly missing, **exactly**; the healthy rows are byte-identical to HEAD.
**R716 makes saturation honest — it does not make the board faster.**

**Fix F (A/m-1) — a cursor that moves backwards.** When the overrun is
decided by the clock alone, `keep` is bounded by `safe_cap`, which on a
shallow ring is *more* than is unread: the cursor jumps behind the reader,
those samples ship twice, and the always-report-one-lost clause adds a
phantom loss on top, leaving `Header.First` permanently wrong. R716 refuses
the rewind where no lap is possible — when the snapped estimate is shorter
than the ring, nothing has been overwritten, `raw_avail` *is* the unread
span, and the honest loss is what we choose not to carry, which may be zero.
Where a lap really is evidenced, the salvage is **unchanged**: the two
lapped rows in the harness are bit-identical to HEAD (`keep=960
dropped=68`, `keep=960 dropped=3146`), while four no-lap rows that rewound
by 104, 950, 3,936 and 65,116 samples no longer move the cursor at all.

**Fixes C and D (§5.3) — the same traffic, fewer bus accesses.** These do
not change a single delivered byte; they change what the pump costs, which
is the axis C-1 turns on. **C**: the open RLE run was three uncached SDRAM
accesses per *continuing* sample (load run, load word, store run) on a
90 MHz CAS-3 part whose two arrays are 131,072 bytes apart — the same bank,
different rows. It is now held in registers and written back when the run
ends, so a continuing sample costs no SDRAM at all. The queue is handed back
whole before anything that reads it, which is load-bearing: ablating that
write-back produces wrong samples under saturation (3 and 14 across two
rows), because an open run would otherwise grow straight across a gap
marker. **D**: Port-H byte mode read the ring one byte at a time; it now
reads aligned 32-bit words and folds the pack into a register shuffle, four
samples per bus access, with the head and tail handled separately.

**Gates.** Port battery **295 → 304**, green twice (plain `-O2` and
ASan/UBSan); host 718/718 and FFTA parity 205/205 + 208/208 unchanged.
Ablation **6/6**: every mutation that restores a piece of any of the four
defects is caught and named — five by the battery, and the sixth (Fix C's
write-back before a gap) by the saturation harness, which reaches a
64K-entry queue state the battery does not. The HEAD build fails the new C-1
row and passes everything else (301/302), which is what makes that row
evidence rather than decoration. Mirror `mirror_r716_read_barrier.py`;
`mirror_r710_latched_clock_and_pump_site.py` **83/1 → 88/0**, its three
"C-1 is STILL LIVE" pins flipped to their opposites with the superseded
assertions quoted in place.
