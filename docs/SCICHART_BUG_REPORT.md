# Bug report: managed-heap corruption in SciChart WPF data-ingestion path (Append with large double[] payloads)

> **Historical archive note:** SciChart WPF SDK (`libs/SciChart`) and all `SimpleLineChart`/`SimpleHeatmapChart` wrappers have been **completely removed** from this repository. All desktop charts now run on the first-party native WPF / `WriteableBitmap` engine (`OcsFFT.Charting.Native`, `OcsFFT.Charting`, and `OcsFFT.App/Controls/Native*`), which eliminates unmanaged resampling writes to the managed heap. This dossier is retained strictly as historical root-cause evidence for why the migration away from SciChart was completed (including the `OCSFFT_CHART_SINK` ablation harness behavior preserved in `OscilloscopeWindow.xaml.cs`).

**Product:** SciChart WPF SDK, v8.0.0.27737 (both the net462 and net6.0 builds of the same version)
**Environments reproduced:**
- Windows 10 19045 x64, .NET Framework 4.8.9310 (CLR), workstation GC, x64 process
- Windows 10 19045 x64, .NET 10.0.12 (CoreCLR 10.0.1226.42308), workstation GC, x64 process

## Summary

Our WPF oscilloscope application streams two channels of ADC data (~2M samples/s
aggregate) into `XyDataSeries<double,double>` via `series.Clear()` +
`series.Append(double[], double[])` inside a `SuspendUpdates()` scope, at
2-20 rewrites/second with payloads of 8k-16k points per line. Under sustained
rolling acquisition the process dies with `ExecutionEngineException`
(0x80131506). Full-memory dumps analyzed with WinDbg + SOS (Microsoft symbol
server) show the crash inside the GC's planning phase, walking an object whose
MethodTable pointer is garbage — i.e., the managed heap has been corrupted by
a third party. The crash reproduces on BOTH runtimes listed above; two
independent GC implementations do not share a deterministic bug, which is why
we are reporting this to the native/unsafe side of the data path rather than
to the runtime.

## Crash signatures (3 autopsies, all full-memory dumps)

1. **CLR 4.8.9310, .NET Framework build of our app** — faulting frame
   `clr!WKS::gc_heap::find_first_object` (inside `mark_phase`); the victim
   object at the stop had a smashed header; the neighborhood carried
   int16-range values resembling our ADC samples.
2. **CLR 4.8.9310 (second dump)** — faulting frame
   `clr!WKS::gc_heap::plan_phase+0xf9e`, `mov eax, dword ptr [rdx]` reading a
   garbage pointer; the GC was triggered from `System.Net.IPEndPoint.Snapshot`
   inside `UdpClient.Receive` (our UDP receive thread's allocation); victim
   MethodTable read `FFFFFFFFFFFFFFA0` (pure garbage).
3. **CoreCLR 10.0.1226.42308 (.NET 10 build)** — faulting frame
   `coreclr!WKS::gc_heap::plan_phase+0x164b` (identical instruction offset in
   two separate crashes), `MethodTable::GetFlag` inlined; the GC was triggered
   from a variable-size array allocation (`RhpNewVariableSizeObject`) in our
   `EnfDevice.EmitFrame` on the same UDP receive thread.

In every case the corrupted object sits in the young-generation neighborhood
of our UDP receive thread's allocations (~5,500 small arrays/second), and the
crash lands seconds after a viewport/window transition at maximum stream rate.
`!verifyheap` could not run (heap not traversable mid-GC).

## Controlled experiments (all same machine, same config, same SciChart bits)

We built an environment-variable harness that severs or throttles exactly one
variable at a time while the rest of the pipeline (UDP receive, staging,
drain, fold, render tick, instrumentation) keeps running at full rate:

| Arm | Chart data path | Ingest rate | Payload per Append | Result |
|---|---|---|---|---|
| Baseline (no env var) | full | 16-20/s per line | 8k-16k points | **CRASH** (~2.5 min fuse; on .NET Framework fuses 0:18-7:00) |
| `OCSFFT_CHART_SINK=off` | severed at the drain boundary | 0 | none | **SURVIVED** (the chart surface/axes kept rendering throughout) |
| `OCSFFT_CHART_SINK=slow` | full | 2/s | 8k-16k points | **CRASH** (same instruction, 0.4 s after a window settle) |
| `OCSFFT_CHART_SINK=drop` | full (Clear+Append+SuspendUpdates at full rate, same transitions) | 16-20/s | **2 points** | **SURVIVED** (multiple death-config runs, clean exit) |

## What the experiments exclude

- **Our managed code:** the severed-path remainder (snapshot + min/max fold)
  is bounds-checked C#; it cannot smash a MethodTable, and it survived the
  full-rate bench alone.
- **Rate / call churn:** the `slow` arm crashed at 2 ingests/second; the
  `drop` arm survived 16-20/second — the call sequence alone is innocent.
- **SciChart's render/draw machinery:** with the data path severed, the
  surface, axes and graticule kept rendering every frame for the whole bench.
- **SharpDX/VisualXccelerator:** disabled by config in every crash and every
  control (software rasterizer on both legs).
- **The runtimes:** the same crash class on CLR 4.8 and CoreCLR 10.

What remains is the payload: large `double[]` arrays handed to
`XyDataSeries.Append` (and the native resampling path in SciChart.Data that
consumes them). The `drop` arm — same calls, same rate, same transitions, but
a 2-point payload — survives. We believe a native write in the
ingestion/resampler path overruns into the managed heap under specific
payload sizes and update patterns, most likely around series
rebuilds (`Clear`+`Append`) that coincide with viewport changes.

## Reproduction

1. Two-channel rolling acquisition at 1 MS/s/channel (2M samples/s aggregate),
   50 ms viewport, min/max decimation to 8k-16k points per line per rewrite.
2. Rewrite the series (Clear + Append inside SuspendUpdates) at the render
   tick; change the viewport window (timebase) during the run.
3. Expected: crash within 0.5-3 minutes (ExecutionEngineException 0x80131506,
  GC planning phase reading a garbage MethodTable).

We can provide the full autopsy transcripts (three dumps, WinDbg !analyze
outputs), the bench logs, and a minimal harness on request.

## Ask

1. Has a heap-corruption defect in the `Append`/native-resampler path been
   reported or fixed in a build after 8.0.0.27737? If so, which version?
2. If not: we would appreciate guidance on the safest supported update
   pattern for high-rate full-series rewrites (we currently do
   Clear+Append inside SuspendUpdates per your documented batch law), and
   whether a payload-size threshold is known.
3. We are ready to test a fixed build the day it is available — the harness
   reproduces the crash in under 3 minutes and proves absence in one bench
   session.

---
*Prepared with a full experiment log; autopsies archived. Happy to share the
dump-analysis transcripts and the instrumentation harness source.*
