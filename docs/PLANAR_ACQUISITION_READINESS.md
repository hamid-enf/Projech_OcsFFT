# Planar acquisition: verification and integration status

This is a work-in-progress engineering record, not a release certification.

**Do not confuse this older compatibility opt-in with the ENF2 raw engine:**
these flags do not connect the actual board to ENF2, remove the legacy live
pipeline, or establish 3 MS/s losslessness. For the latest board log and
integration status, see [the acquisition handoff](ACQUISITION_HANDOFF_FA.md).

## Experimental planar-backed live path (not release-ready)

Set `OCSFFT_PLANAR_LIVE=1` before launching Scope to opt in. In PowerShell:

```powershell
$env:OCSFFT_PLANAR_LIVE = '1'
# Launch the application from this environment.
# To disable for subsequent launches:
Remove-Item Env:OCSFFT_PLANAR_LIVE
```

The flag subscribes a planar session and channel taps before START, keeps them
through STOP/EOS, and supplies the **existing** stream pump, processing and
Scope chart with synchronized calibrated arrays copied back from the planar
store. With this flag alone, chart, cursors, XY, measurements, analysis and
tap-backed recording continue to use their existing downstream code, now fed
by this copy. RAW archive subscribes independently to transport and is not a
planar recording. This flag alone does not enable a direct renderer or remove
the legacy rings, copies, or per-sample processing. A second opt-in enables
the limited direct rolling and XY experiments described below. Live mode takes precedence over
shadow if both flags are set. Unset the flag to use the established path.

Rolling and triggered runs, host processing/decimation and aggregate transfer
modes are wired, but full end-to-end feature compatibility is **not verified**.
Multiple channels with independent ADC timers are refused in live mode. RAW
mixed-width 8/16-bit codes are normalized to Int16; SUM uses Float64. Frames
with estimated indices remain available to the time-domain display, with the
uncertainty flag carried through to taps and UI. Rolling ENF-device deep
recording (both legacy and planar-live paths) now uses **ENFDEEP2**, whose
entire index grid is explicitly marked estimated or unknown, even if a run's
indices were in fact exact. ENF can begin estimating at a later packet, so the
format is chosen conservatively before any data is recorded. This changes the
format even for runs without observed estimated indices; old exact-only readers
cannot open new ENF rolling recordings. Estimated frames and the
buffered prefix can therefore be written rather than discarded; the file is
never presented as exact. Exact-index `ReadAllChunks` refuses ENFDEEP2, and the
explicit `ReadApproximateChunks` API refuses ENFDEEP1. The file header says
capture completeness is unverified. Gaps and their sizes remain estimates;
rejected frames, sink faults, STOP/EOS and physical source losses still require
separate accounting. The close log must be retained; successful file close does
not prove completeness. Old builds do not support ENFDEEP2. This is a
conservative archive path, not an offline analysis or XY integration.

To count samples (without exporting), or explicitly export the uncertain data
to a **new** CSV, from the repository root:

```powershell
dotnet run --project tools/ApproximateRecordExport -c Release -- "C:\path\to\record.enfdeep"
dotnet run --project tools/ApproximateRecordExport -c Release -- "C:\path\to\record.enfdeep" "C:\path\to\new.csv"
```

Every CSV row uses an `estimated_index`; the first line warns that indices,
gaps and completeness are unverified. CSV may be very large. Read success is
not a completeness check, including for a file missing its closing tail. The
output is created only if it does not already exist; on errors it may be
partial. Frames over 65,536 samples or unsuccessful synchronized copies are
still withheld from compatibility taps. The planar warning and stop verdict
remain conservative. Other capture/export paths require independent review.

In the user's Windows board report (`report.txt`, 2026-11-25), live mode was
confirmed active. At 2 MS/s the session ingested 76,622 frames, but the earlier
bridge withheld 76,621 after index estimation and the chart received almost no
samples. The 1 MHz timestamp resolution can admit multiple possible sample
gaps above 1 MS/s; uncertainty must be retained, not used to suppress the whole
live display. The fix was tested with synthetic and fake-ENF 2 MS/s packets,
including a late record attachment. X/Y and quick phase refuse an uncertain
planar run rather than claim verified alignment. This fix is not yet tested in
Windows WPF or on the board. The report also recorded 13,761,473 board-side DMA
overrun samples during one 3 MS/s attempt and wire gaps at 1 MS/s; this display
fix does not fix or explain those independent physical/transport losses.

### Follow-up Windows report and optional drain profiling

The subsequent `report.txt` confirms the estimated-index display change was
running, but **does not demonstrate an acceptable live display**. At 2 MS/s,
167,567 planar frames were ingested with zero compatibility rejections, while
the per-channel drain was around 1.4–1.5 MS/s in several census rows, the
backlog grew, and stop accounting reported 4,476,120 display-path
overflow-dropped samples across the taps. That earlier DeepRecord file
contained zero samples because all delivered frames were flagged estimated; the
new ENFDEEP2 path above was added afterward and is not covered by that report.
At 3 MS/s the report shows 15,711,067 display-path overflow-dropped samples
and 1,100 wire sequence gaps, with no device-reported drops in that run.
These are separate counters and must not be combined into a unique loss total.
The counters do not prove what appeared on the screen or why a particular
stage was slow. Prior Linux store/pump benchmarks did not include this WPF
drain and cannot refute the user's observation.

For a targeted follow-up, optionally set `OCSFFT_DRAIN_PROFILE=1` alongside
`OCSFFT_PLANAR_LIVE=1` before starting the app. A rolling planar-backed run
samples one in 16 processing chunks per channel and writes a `Planar drain
sampled wall-time` line when the drain worker exits at Stop. The seven stage
figures are sums for sampled chunks only, not the entire run; they include
lock waits and OS scheduling and are **not CPU time**. The profiler adds
measurement overhead. It does not fix the drain, eliminate backlog, or measure WPF presentation itself.
Collect a baseline without this extra flag when comparing performance. Disable
it using `Remove-Item Env:OCSFFT_DRAIN_PROFILE` in PowerShell.

The bridge currently allocates and converts every sample synchronously on the
receive callback; it adds memory pressure and may reduce sustainable source
throughput. It is a testing path, not a high-rate performance claim or physical
losslessness guarantee. Do not use it for production acquisition.

Local CoreCLR 3.1 filtered tests passed **744/0** for the planar/transport and
selected Scope sections, and **2384/0** for Signal Lab. Tests include fake ENF
aggregate/mixed-width transfer, triggered and front-end processing parity,
START/STOP/EOS prefix/tail, and real DeepRecord file replay through the planar
taps, including an indexed gap and an estimated tail that is displayed but
withheld from the exact-index file. A 30-second
synthetic two-channel 2 MS/s/channel bridge/StreamPump probe observed no
mismatches, jumps, drops, rejections or faults; its record sink only counted
samples. None executes the WPF chart, full Scope controller, actual storage
under sustained acquisition, Windows/.NET 10, or physical hardware. The WPF
source was syntax-parsed only; a semantic WPF build was not available. The
configured GitHub Windows jobs could not start due to the account billing
limit. The synthetic tests do not establish maximum rate or feature parity.

Remaining work includes complete direct planar rendering and matching cursor,
XY and measurement contracts; full mode/filter/decimation and gap behavior
across the running UI; persisted recording completeness provenance; bounded
receive/backpressure behavior; Windows/.NET 10 builds and real board validation.

## What is implemented

- The new hardware-independent frame contract, synchronous live session,
  bounded planar store, shared time axis, gap ledger, summary pyramid,
  experimental measurements/conditioning, and synthetic counter source.
- The ENF transport can publish planar frames. Raw integer deep-record codecs
  are available and tested in isolation. Existing hardware capability and link
  limits remain specific to the present ENF device, not universal limits.
- An **off-by-default diagnostic shadow** is now wired into the WPF Scope
  run lifecycle. It subscribes before the board START and stays attached until
  the existing STOP/EOS barrier has returned, then detaches and drains on the
  background teardown. Its own bounded wait parks the run gate if the callback
  has not exited; a detach failure holds the gate until restart rather than
  pretending cleanup succeeded. It does not supply the chart, cursor, measurements,
  analyzers or recording when used alone; the separate live flag above feeds
  calibrated copies to those existing consumers. See below for the strict
  scope and untested status of the diagnostic.
- Store snapshots freeze a published boundary, clock and gaps, **not the
  underlying pages**. The synchronized sample-read API rejects stale/reset or
  evicted data. A reused page retires the entire corresponding old page. A
  calibration change retires the common readable prefix rather than applying
  the newest calibration retroactively.
- The synthetic source reports nominal paced debt and refuses a restart while
  a stopped worker is still inside a callback. A configured sample rate is not
  a measurement of throughput.
- Planar publication boundaries are immutable. The core now offers a
  bounded synchronized X/Y pair and a cursor-time read; they reject stale or
  estimated-index views, do not bridge gaps, and the X/Y pair clips to the
  latest clock segment. A phase fit must additionally reject NaN points.
- A bounded synchronized point-mode copy now prepares exact per-sample times
  and calibrated values across all planes under one writer lock. It emits NaNs
  for gaps and refuses stale/reset/evicted or collapsed-time boundaries. Its
  callers must provide maps consistent with their captured boundary. The
  limited experimental chart integration described below does not implement
  filtering, acquisition-mode conversion or analyzer/recording integration.
  The writer lock and 65,536-point cap require further benchmarking.
- If a source reports an estimated index, that provenance stays sticky for
  the session even if the reporting frame is rejected or the store is reset.
  Since ENFDEEP1 cannot encode this uncertainty, planar-session recording
  withholds subsequent chunks and counts them (`RecorderUnindexedChunks` and
  `RecorderRejectedChunks`). This deliberately sacrifices data instead of
  claiming exact indices; a new acquisition/session is required to clear it.
  Raw store callers that bypass the session must account for rejected frames.
- A multi-channel session whose device exposes clock-domain identities
  rejects frames with unknown or distinct identities, counts the refusal, and
  records an index gap if a later compatible frame arrives. For devices without
  that optional interface, the planar-device contract asserts lockstep; this
  is not independent physical proof. Clock configuration must remain stable
  through a run.

## Blocking work before calling the live scope ready

1. The app's rolling chart and readouts still use the legacy per-channel
   pipeline, including when the diagnostic shadow is enabled. Connect the
   planar session and the chart, while preserving the
   triggered/non-planar paths, decimation, acquisition modes, cursor/XY,
   analyzer feeds, and the established asynchronous stop/drain ownership.
   Subscribe before the physical device starts so the initial frames are not
   lost. Do not enable a partial path that silently omits those features.
2. A render pass must use one common publication boundary for all channels,
   handle page eviction and never connect across gaps. The experimental
   synchronized fold holds the store lock across all channels and rejects a
   previously evicted boundary. Pixel buckets own half-open time intervals;
   short-window point-mode integration and parity remain to be tested. The fold blocks ingestion, so its
   contention and latency must be measured; a general snapshot does not pin
   pages across separate calls. Connect and validate this in the real chart.
3. The AC block-baseline is approximate; filtered long-window measurements
   return unavailable instead of pretending raw moments are filtered. Filter
   warm-up is bounded and insufficient history is reported. Validate against
   sample-by-sample references across frequencies, rate changes, retention,
   gaps and front-end transitions before enabling these features in the UI.
4. Session recording copies payloads and queues disk writes synchronously at
   the ingestion callback. Measure contention, queue refusals and disk faults;
   ensure diagnostics expose them. Verify complete stop/drain and replay with
   real storage, including stalls, full disk and multichannel alignment.
5. Build and run the real Windows x64 .NET 10 solution, WPF charts and full
   self-test suite. The local Linux/CoreCLR 3.1 cross-compile and fake Ports/WMI
   references are only preliminary checks and do not validate that build.
6. Test actual device firmware/transport and an independent physical signal;
   synthetic or fake-board tests cannot establish physical continuity, clock
   accuracy, latency, throughput, source drops, or channel skew.

## Reproducible probes

`tools/PlanarAcquisitionProbe` measures warmed store-only throughput using
repeated prebuilt buffers. `tools/PlanarAcquisitionSoak` drives a paced
synthetic source through the session and store while a display-like reader
checks sampled counter values and folds envelopes. Their READMEs specify scope,
metrics and commands. Neither is the actual WPF application or hardware.
The synthetic integer counter uses exactly periodic precomputed cycles; its
results must not be described as real ADC/transport generation throughput.

A rate is verified only for the exact recorded environment, workload and
observation duration. Report samples/s **per channel**, aggregate raw input
bytes/s, duration, formats, number of channels, retention, source and reader
load, generator debt, drops/gaps/rejections/faults, reader delay, runtime,
hardware, and recording status. A mean alone is insufficient: a growing
backlog, missed reader deadlines, evicted snapshots, or a single counter
mismatch can invalidate an otherwise impressive mean.

## Proposed physical acceptance matrix

- Begin at 1 sample/s, then use a range of rates supported by the device; run
  one, two and all supported synchronized channels. Use each raw format and
  any transfer/decimation modes. Repeat with display, metrology, and recording
  independently enabled and together. Report *requested*, *negotiated* and
  measured rates separately.
- Use a known signal/counter and independently measured shared reference or
  timestamp, enough to detect missing/repeated/reordered samples and skew.
  Monitor source/firmware counters, transport sequence/CRC, host drops, session
  faults, recorder drops, UI age, GC and disk pressure. A zero in one layer
  does not prove absence of loss in another.
- Exercise start/stop/restart, timeouts, cable loss, receiver stalls, UI stalls,
  disk stalls/full, gaps, calibration/rate changes, ring wraps, 1 Hz startup,
  zoom, cursor/XY, and forced resource contention. Compare recovered records
  with the independent source and reject any unexplained mismatch.
- Run sustained trials long enough to detect cumulative drift and long-tail
  pauses on the actual host, including hours where appropriate. Record the
  evidence and acceptance thresholds before declaring a configuration stable.
  A higher nominal rate is not proof of a higher stable rate, and a test on one
  host/link does not establish a universal software or hardware ceiling.

## Example sandbox observation (2026-11-25)

Linux x86-64 sandbox, Intel Xeon 2.60 GHz, 2 available CPUs, CoreCLR 3.1.2
and AVX2; paced Int16 counter, two channels, requested retention 1,048,576
samples/channel, newest 65,536 samples folded into 256 buckets/channel;
15 seconds per rate. The counter uses precomputed cycles and there is no real
transport, WPF drawing, recording or metrology. These short runs are not a
stability certification and do not establish the limits of another system.

| Requested MS/s/channel | Observed MS/s/channel | Raw GB/s aggregate | Strict probe result | Notable observations |
|---:|---:|---:|---|---|
| 100 | 99.992 | 0.400 | PASS | longest reader pass 17.75 ms |
| 200 | 199.984 | 0.800 | PASS | longest reader pass 21.04 ms |
| 300 | 299.974 | 1.200 | NOT VERIFIED | one sampled snapshot was evicted |
| 400 | 399.968 | 1.600 | NOT VERIFIED | 23 sampled snapshot evictions, two fold retries, longest reader pass 127.56 ms |
| 1,000 | 425.665 | 1.703 | NOT VERIFIED | nominal deficit about 8.62 billion samples/channel after 15 s |

No sampled counter mismatch, session fault, rejected frame, recorded wire gap,
abandoned synchronized fold, or incomplete fold was reported in these runs.
That is not proof of every sample or of upstream losslessness: the source is
synthetic and only up to 32 samples per reader pass are compared. The
snapshot-eviction count is a reader losing its frozen view, not a claim that
those source samples were lost on a real wire. A different earlier run saw an
eviction at 100 MS/s, showing that the outcome can vary with scheduling.
An earlier non-atomic per-channel fold also produced incomplete display
buckets at high rates despite a near-target average; the synchronized fold
now refuses stale snapshots and holds the writer lock for one multichannel
fold. Lock contention and the reader's long-tail delay still need work.

A later 60-second run in the same sandbox, with synchronized folds and bounded
stale-boundary retries, observed 99.998 MS/s/channel at a 100 MS/s request and
199.995 MS/s/channel at a 200 MS/s request. Both satisfied the probe's stated
thresholds, with 0 sampled mismatches, 0 sampled snapshot evictions, 0 fold
retries, and longest reader passes of 20.11 ms and 31.22 ms, respectively.
These are additional short synthetic observations, not a guarantee for real
hardware or for hours of continuous operation. This run preceded the addition
of GC-count reporting to the probe.

## Fault containment and recovery considerations

- A genuine sample-rate change that the bounded shared time axis cannot accept
  is rejected and counted (`RateTransitionsRejected`); no frame is published
  under the old clock. A later accepted frame at a higher wire index records a
  gap rather than inventing the refused samples. The axis must be mutated only
  by its owning store during acquisition. The existing 1e-9 relative jitter
  tolerance remains in effect. A clock reset loses clock history and is an
  explicit new acquisition, not a transparent repair.
- An exception during a store write marks the store faulted, invalidates old
  generations and makes the retained span unavailable. Further appends fail
  until an explicit `Reset(true)` resets the store and time axis. The session
  exposes its fault and rejected-frame counters. This does not recover lost
  measurements, and a full session restart/recorder coordination is still
  needed before exposing recovery in the application. The synthetic generator
  reports a fault and stops if its floating-point paced debt overflows.
- Concurrent deep-recorder `Close` callers now wait for the writer to drain
  and for tail finalization, and receive the final fault outcome; calls from
  the writer or reentrant closer do not self-join. Close can still block on
  stalled storage; this is not a bounded shutdown guarantee. Test coverage
  injects a tail error; it is not a substitute for real full-disk, power-loss
  or stalled-I/O testing. A successful close means no write fault, not that
  no chunks were dropped; callers must also inspect drop/queue counters.
  These APIs expose status but the UI does not yet surface it.
- Treat queue pressure explicitly. A bounded queue must document whether it
  waits or drops and count every refusal; retries should be bounded and only
  used when the operation can safely be retried. A dropped data frame cannot
  be recreated from interpolation. Transport retransmission would require
  actual source/firmware support and integrity/sequence checks.
- Do not enable a process-wide low-latency GC mode as a substitute for
  measurement. Minimize hot-path allocations and use target-runtime
  diagnostics to measure GC pauses, heap growth, contention and thread-pool
  starvation; collection counts alone do not measure pause durations.

References: [.NET channels and bounded full modes](https://learn.microsoft.com/en-us/dotnet/core/extensions/channels),
[GC latency modes and tradeoffs](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/latency),
[.NET counters](https://learn.microsoft.com/en-us/dotnet/core/diagnostics/dotnet-counters),
[managed threading guidance](https://learn.microsoft.com/en-us/dotnet/standard/threading/managed-threading-best-practices),
and [RFC 8085 UDP usage guidelines](https://www.rfc-editor.org/rfc/rfc8085.html).

### Interrupted long synthetic trial

A requested 360-second, 100 MS/s/channel, two-channel trial on the sandbox
terminated with exit 139 (segmentation fault) after the last progress report at
330.3 seconds, before its final summary. At that point there had been one
sampled snapshot eviction, no sampled mismatch or abandoned fold, and a sampled
peak nominal deficit of 4,990,361 samples/channel; the last reported GC counts
were 696/33/5. Assemblies were rebuilt in the same directory during this run;
the cause of the crash is unconfirmed, and the run is **not a pass**. It does
not establish a hardware failure or a .NET 10 failure. A separate repeat with
isolated, unchanged executable files is required to reduce that confounder.

### Isolated six-minute repeat

On the same Linux sandbox and synthetic two-channel Int16 workload described
above, an isolated copy of the executable and its dependencies was not
rebuilt during the run. The 360.001-second repeat at a requested
100 MS/s/channel reported 100.000 MS/s/channel (0.400 GB/s aggregate raw
input), 35,999,914,523 samples/channel, final nominal deficit 136,847,
and peak sampled nominal deficit 2,376,939 samples/channel after startup.
The largest sampled paced debt was 1,953,541 samples/channel. It reported
338,176 synchronized sample checks, zero mismatches, zero sampled snapshot
evictions, zero gaps, rejected frames or session faults, and 10,568 envelope
passes with no stale retries, abandoned/incomplete folds or gap buckets.
The longest reader pass was 16.00 ms. GC collection counts (gen0/1/2) were
760/36/5. The stated strict probe thresholds passed in this trial; the
interrupted earlier run shows that outcomes can differ and does not identify
its crash cause. The probe samples at most 32 values per pass, and does not
exercise physical hardware, transport, WPF, metrology or recording. This repeat
used the build before the subsequent synthetic debt-overflow guard and extra
regression tests; a 5-second smoke test on the later build also passed, but is
not a second six-minute validation of it.

### Integration-preparation six-minute trial

An additional isolated 360.001-second trial ran after the immutable snapshot,
half-open display bucket, estimated-index propagation and shared-clock refusal
changes. On the same two-channel 100 MS/s/channel synthetic Int16 workload it
reported 100.000 MS/s/channel and 0.400 GB/s aggregate input. It observed
338,528 synchronized sample checks with zero mismatches or snapshot evictions,
10,579 envelope passes with no stale retries, abandoned/incomplete folds or gap
buckets, no recorded gaps or rejected frames, and no session faults. Final
nominal deficit was 146,122 samples/channel, peak sampled deficit 613,255,
peak sampled paced debt 1 sample/channel, longest reader pass 19.55 ms, and
GC collections gen0/1/2 were 727/36/5. The probe thresholds passed; its sampling
and scope limitations above still apply. The subsequent cursor primitive,
additional provenance latch and lifecycle tests were not in that long-run
binary; they were checked in the later local self-tests, not by this soak.

The fake ENF lifecycle test now also subscribes the planar session before
START, injects data before the START acknowledgement, keeps it attached until
a post-ACK data packet and same-session EOS are observed, and checks both
ends of the captured sample range. This tests the transport/session seam, not
the actual WPF teardown chain, a physical board, or a claim of losslessness.

After the subsequent cursor and provenance additions, a 5.001-second smoke
run at the same request reported 99.969 MS/s/channel, zero sampled mismatches
and no gaps, rejections, faults or abandoned/incomplete folds, but **two
sampled snapshot evictions**, so its strict result was NOT VERIFIED. The
longest reader pass was 31.52 ms and peak sampled nominal deficit was 197,534
samples/channel. A frozen snapshot still does not pin pages, and the renderer
must handle eviction; the six-minute pass does not overrule this later result.

## Opt-in Scope shadow diagnostic (experimental)

Set `OCSFFT_PLANAR_SHADOW=1` in the app process environment **before** launch
to request a parallel, in-memory capture; unset it to disable. For example,
in a PowerShell session, `$env:OCSFFT_PLANAR_SHADOW = '1'` affects subsequently
launched processes; `Remove-Item Env:OCSFFT_PLANAR_SHADOW` disables it for
subsequent launches. It is never enabled by default.

The shadow only attaches for an ENF rolling run with the board's echoed RAW
transfer mode, no host decimation, and shared ADC timing. Triggered runs,
non-RAW transfer and independent ADC timer runs use the legacy path only. It
expects an Int8 stream at 8-bit and an Int16 stream at higher resolution; if
the actual packet format differs it rejects those frames instead of silently
reinterpreting codes. It retains at most 1,048,576 samples/channel, is not an
archive and receives raw engineering calibration before Scope's additional
conditioning/acquisition processing. It is not intended for waveform parity
with AC coupling, bandwidth limit, average, high-resolution, peak-detect or
other downstream modes. The UI and log identify the active shadow and warn on
observed faults, rejected frames or estimated indices. The teardown log records
its counters and whether STOP/EOS were confirmed. A zero counter is not proof
of a complete source or lossless wire, especially with an estimated axis.

The two acquisition paths run simultaneously and the planar callback is
synchronous: **the diagnostic adds CPU/memory pressure and may affect the
legacy run**. Compare with it disabled, monitor device/transport drop counters,
and do not use it as an end-to-end high-rate benchmark. It has not been built
or exercised in actual WPF, Windows/.NET 10, or on physical hardware in this
sandbox. Do not treat it as a replacement for the existing instrument path.
A source-order guard is `python3 tools/PlanarAcquisitionProbe/check_app_shadow.py`;
it only checks wiring text/order, not runtime behavior. The extracted-stage
harness `python3 tools/PlanarAcquisitionProbe/check_shadow_drain.py` uses the
actual planar teardown stage with a fake device to check timeout, real callback
drain, resumption and detach failure. After an unsuccessful start, the planar
subscriber is transferred to an asynchronous retirement gate; a stalled
callback or event removal keeps the gate pending, while an exception during
removal, prior retirement or scheduling keeps it pending until restart. The
extracted helper probe `python3 tools/PlanarAcquisitionProbe/check_failed_start_retirement.py`
tests a previous owner, a blocked callback, a blocked unsubscribe, and injected
failures with fake devices. Earlier legacy failed-start work (including the
existing board STOP and tap cleanup) can still block the UI before the planar
retirement is queued; this change does not fix that older path. The
fake-transport and session tests separately exercise start-prefix, stop-tail,
in-flight callback retirement and a write fault. None executes the entire WPF
run controller. A separate CI job is configured to run the three extracted or
source-level guards on .NET 10; it has not been run in this sandbox.

A 360.000-second isolated **core-only** synthetic regression after the new
session lifecycle guards used the same two-channel Int16, 100 MS/s/channel
workload. It observed 99.999 MS/s/channel (0.400 GB/s aggregate), 339,008
sample checks, zero mismatches, zero sampled snapshot evictions, 10,594 fold
passes, one stale-fold retry, zero abandoned/incomplete folds and gap buckets,
zero gaps, frame rejections or session faults. Peak sampled nominal deficit was
3,078,773 samples/channel, peak sampled paced debt was 2,592,069, final
nominal deficit was 199,285, and longest reader pass was 18.97 ms. GC
collections gen0/1/2 were 699/36/5. The probe's thresholds passed (they permit
successful bounded fold retries). This did not run the WPF shadow, hardware,
transport, actual chart, metrology or disk recording; it is not end-to-end
verification, and prior evictions and the interrupted run remain relevant.

On this host, Roslyn parsed the modified WPF source without syntax errors, and
the extracted teardown and failed-start tests passed under the local CoreCLR 3.1 harness. This
is not a semantic WPF build. Four older targeted static checks still fail or
error exactly as with the unchanged `HEAD` Scope source (with the other current
workspace files held constant); the full static suite was not rerun.

### Measurement extrema and follow-up profiling

The later user report for the Debug build identified sampled drain wall time in
`RunningMeasurements.Add`, but did not distinguish work inside the lock from
waiting or descheduling. An earlier 2 MS/s report showed a 2 ms rolling window
(4,000 samples/channel); the newer run's actual window still needs confirmation.
Exact windows previously rescanned all slots for each extrema query. Their
physical-slot blocks now cache minima/maxima and only touched blocks are
rescanned, preserving the original slot-order tie behavior. For longer segmented
windows, closed-segment extrema now use monotone queues instead of scanning the
entire segment ring twice at each 1,024-sample adaptation cadence. Finite counts,
moments, eviction/resize law and edge cadence are unchanged. Independent
sample-level oracles test wrap, signed zero, non-finite samples, resize and
reset for both shapes. These remove measurable work; they do not prove the
cause of the reported end-to-end bottleneck.

In one controlled before/after CoreCLR 3.1/Linux microbenchmark, the unoptimized
compiler build at a 4,000-sample window went from 11.77 to 13.74 MS/s; at
5,000,000 samples it went from 13.12 to 19.17 MS/s. The optimized build went
from 54.22 to 68.91 MS/s and 35.74 to 88.33 MS/s respectively. These are
single runs, with a steady synthetic sine and no concurrent readers; they are
not Windows/.NET 10, WPF, device, or end-to-end results. Compiler optimization
is not equivalent to testing an actual Windows Debug/Release application.
`tools/MeasurementBenchmark` is a reproducible standalone microbenchmark,
runnable from the repo root with `dotnet run --project tools/MeasurementBenchmark
-c Release` (or Debug). Its results do not validate acquisition.

When `OCSFFT_DRAIN_PROFILE=1`, the log now includes requested/effective
measurement window sizes, plus sampled `measurement_lock_wait_ms` and
`measurement_lock_held_ms`. Both are elapsed wall times, not CPU times; held
time includes descheduling, and totals are only for sampled chunks. They help
distinguish contention from time spent while holding the lock; neither proves
what runs on the CPU or captures bridge, scheduler, rendering or network cost.
Compare equivalent Release runs with profiling disabled and enabled. The planar
compatibility bridge and estimated-index recording limitations remain in force.

### Subsequent Windows Release observations

In the user's two 2 MS/s/channel Release runs with a 4,000-sample window,
both showed several seconds of drain backlog before recovering to around
2 MS/s/channel. The profiled run peaked at about 1.3 million buffered samples
and recovered by the fifth census; the unprofiled run peaked at about 3.45
million and recovered by the ninth. Both stopped with zero reported display
ring overflow; their stop snapshots still reported 40,985 and 25,144 staged
samples undrained, respectively. These are two short, variable runs, not an
A/B proof of profiler overhead or a sustained-throughput guarantee.

For 545 sampled chunks/channel, the profiled run reported measurement lock
wait of 0.08 and 0.07 ms, versus lock-held elapsed time of 230.26 and
225.34 ms. Lock contention is not a significant contributor in those sampled
chunks; the held time includes scheduling and is not CPU time. The reason for
the initial slowdown and later recovery remains unproven. The runs reported
50 and 28 wire sequence gaps, respectively, while board drop and host UDP queue
drop counters were zero; those counters do not identify where packets went
missing. Both runs had estimated indices and produced zero recorded samples,
with an INCOMPLETE verdict. They do not validate exact time alignment or the
recording path. The direct pyramid/chart integration is still outstanding.

The first run initially failed to open the board; a later attempt in the same
session succeeded. The failed attempt also exposed a separate firewall helper
bug: .NET's entry assembly location is a DLL, which cannot be relaunched with
UAC as an executable. The helper now uses the current application executable
for both elevation and application-scoped firewall rules, and refuses to scope
the rule to a shared `dotnet.exe` host. `tools/FirewallGateProbe` checks the
identity policy only; actual Windows UAC and firewall COM behavior remain
untested here. Existing rules referencing the DLL may need review by the user;
none are silently deleted. Skew witness output now labels insufficient visible
data and makes clear when planar grid alignment is uncertain.

### Approximate-index recording validation

A CoreCLR 3.1/Linux end-to-end **synthetic** test ran the store, compatibility
taps, pump, asynchronous disk writer and ENFDEEP2 reader for five seconds at
2 MS/s/channel, two channels. It wrote and read 19,988,638 samples with zero
reported writer drops, faults, holes or sample mismatches in the pump. The
source in this soak supplies exact synthetic indices; separate deterministic
tests exercise estimated frames, a gap, late attachment, refusal by exact
readers and replay. A fake ENF wire test sends two-channel 2 MS/s packets
whose timestamps cause estimated indices and verifies the real ENFDEEP2 disk
writer and explicit reader. The probe is `tools/PlanarApproximateRecordProbe` and
requires a fresh output filename. It is not WPF, ENF transport, Windows,
physical hardware, or sustained disk validation, and the whole file is still
marked uncertain. Offline UI playback, direct pyramid rendering, persistent
full ingress/STOP/EOS provenance, and physical verification remain open.

### Approximate recording preview

The Scope's Open Capture dialog now accepts `.enfdeep` and opens an isolated,
display-only ENFDEEP2 tail preview. It scans on a worker and keeps only the
last 65,536 received samples per recorded channel. Channels are dense file
ordinals, not guaranteed physical channel IDs. It draws disconnected
per-segment min/max strokes; gaps smaller than a pixel may be invisible. It
does not install the file as the Scope's capture, and exposes no cursor,
trigger, X/Y or analysis. Its index/time alignment and capture completeness
remain unverified. An ENFDEEP1 file is refused by this particular preview.
The scanner refuses overlaps, unsupported channel counts and malformed
indices and can cancel when closed; it does not certify a closing trailer.
File-size/timestamp checks detect some concurrent modifications, not all.
On Linux/CoreCLR 3.1 a 19,988,638-sample synthetic file scanned in 1.12 s
with both retained tails correct. The WPF window was syntax-parsed only: no
Windows WPF build, UI interaction or real-board file preview was available.

In the user's 27-second Windows report, ENFDEEP2 wrote 108,017,012 channel
samples, matching the reported offered and planar-ingested counts; writer
drops/faults and reported wire sequence gaps were zero. STOP and EOS were
observed. The file remains uncertain and the host counters do not prove
physical completeness. The display initially lagged and then recovered;
96,138 samples remained in the display staging snapshot at Stop. This is one
short run, not a throughput or losslessness guarantee.

### Byte-width ingress and synchronized-fold work

Mixed-width planar live expands Int8 frames directly into Int16 store pages,
rather than allocating a normalized short array for every incoming plane. The
preflight still rejects out-of-range or non-aligned short representations
before publication. Raw session recording keeps the source encoding and
calibration; the existing tap-backed Scope recorder remains unchanged.
Byte-plane precedence, both short representations, malformed input, tap values,
raw approximate recording, fake ENF legacy-voltage parity and estimated index
provenance have dedicated tests. No new completeness or physical alignment
claim is implied.

The synchronized envelope fold reuses the locked publication boundary and gap
ledger across buckets instead of repeatedly reacquiring the same writer lock
and re-reading the ledger. A scalar oracle covers gaps, a clock-rate seam,
deskew and negative calibration slope. The lock still blocks ingress, and the
Scope can use this fold in the limited direct-chart experiment described below. The fault/seed check is additional
defense: the existing generation invalidation already refused old snapshots.

One short Linux/CoreCLR 3.1 comparison (not Windows or hardware) of the
synthetic two-channel 2 MS/s compatibility pipeline over 10 s saw 98 versus
77 generation-zero collections before/after the byte-ingress change. Both
delivered and checked about 20 million samples/channel with zero mismatches or
reported drops; this is not an end-to-end performance claim. A subsequent
30-second Int8 run checked 59,962,904 samples/channel without reported drops
or mismatches. A separate 15-second direct-fold-only concurrent synthetic run
at 2 MS/s/channel, 0.25 s window and 2,048 buckets/channel reported 443 folds,
1.890 ms mean and 5.073 ms maximum wall time, no rejected folds and no session
rejection or fault. These are single runs under Linux, some overlapped with
other tests; they do not certify tail latency, WPF or physical acquisition.
See `tools/PlanarRenderContentionProbe` for scope and invocation.

Complete direct chart integration, conditioned AC/BW parity, full retained-history
navigation, cursor, X/Y, analysis, recording ownership, lifecycle and Windows
validation remain open. The live bridge still copies to the compatibility path.

### Direct display-frame preparation

`PlanarDisplayFrameBuilder` prepares bounded synchronized frames for the limited
chart experiment described below. It freezes hardware maps and a publication boundary under
one lock, rejects stale/evicted/faulted ranges, and preserves index uncertainty
on the returned snapshot. Small windows copy individual timestamped samples;
large windows use the synchronized pyramid fold, suppressing a bucket with an
unknown gap. It marks requests before retained history or ahead of the frozen
publication boundary. The arrays are reusable and borrowed, and only hardware
calibration is applied: no deskew, acquisition mode, AC, BW limit, cursors or
other Scope front-end processing is provided. Floating-point time/index
resolution and representable bucket steps are guarded; it is not a physical
timing certification. The writer lock remains held during copy/fold.

Core tests exercise sample/gap behavior, calibration, negative slopes, rate
seams, time precision, retention, reconfiguration and concurrent ingestion.
`tools/PlanarDisplayFrameProbe` measures and checks sampled synthetic frames
under concurrent ingest. The frame builder can be opted into for the rolling chart under strict guards;
limited XY and cursor integrations are described below, while most consumers
continue to use the compatibility bridge. Its performance and
feature completeness have not been established by this work.

Linux/CoreCLR 3.1 synthetic checks at 2 MS/s/channel produced 885 envelope
frames in a 30-second run (0 rejected, 112,852 sampled bucket values checked,
0 mismatches, 1.657 ms average and 5.706 ms maximum build wall time). A
separate 15-second 0.5 ms window run produced 441 point frames (881,954 values
checked, 0 mismatches, 0 rejected). These runs do not measure chart painting,
the compatibility bridge, a physical board, Windows or disk.


### Experimental direct rolling chart (opt-in, incomplete)

Set **both** `OCSFFT_PLANAR_LIVE=1` and `OCSFFT_PLANAR_DIRECT=1` before
launching the application. With neither or only the direct flag, the ordinary
path is unchanged. The direct chart can only activate for a live shared-clock
ENF rolling run in RAW/Sample mode, with host decimation disabled, no sinc,
math trace, per-channel X offset or deskew, and unchanged numeric passthrough
front-end settings (DC, full bandwidth, no inversion, 1x probe, unit scale and
zero offset). At the chart handoff calibrated values and extrema are converted
to divisions using the frozen per-channel V/div and position. Ineligible
startup settings or a later front-end/mode/vertical knob edit can keep direct
display disabled for the rest of that run, because mirror history may contain
a mixture of vertical transforms. Other guards check the source and
plane mapping, frozen mirror/planar axis, rate, retained window and reported
rejections, drops and faults. A mirror with more than one epoch is conservatively
sent to fallback: locally introduced mirror gaps need not exist in the planar
wire ledger. No data is drawn beyond a channel's frozen mirror
head; boundary-straddling envelope buckets are suppressed. If a guard or build
fails the regular mirror renderer is used for that refresh. An estimated axis
is allowed but remains estimated, not a physical synchronization guarantee.
At startup or with a window outside the bounded planar retention (1,048,576
samples/channel), fallback is normal. The status line reports direct chart or
mirror fallback; a log entry records the first transition to each state.

The chart copies the frame into chart-owned buffers. The compatibility bridge,
taps, pump, ScopeChannel conditioning, measurements, analysis and recording
remain in place; those are **not direct planar consumers**. Limited XY and
cursor direct reads are described below and still depend on the mirror's
consumed boundaries. This is not
a full migration, and direct chart and mirror can differ in bucket boundaries
and rendering. In particular, stateful AC/BW filters and non-passthrough
transformations are not implemented on the direct path. It does not remove the
bridge/drain bottleneck. Copy/fold still holds the store writer lock and may
interfere with real network ingest. Neither speedup, lack of loss, physical
alignment, nor Windows correctness is established.

`tools/PlanarDirectChartProbe` compiles extracted production handoff/gating
methods against fake chart/UI state and runs a synthetic counter with the
compatibility pump. It does not compile or paint WPF. One sequential Linux
CoreCLR 3.1 run before the vertical correction at 2 MS/s/channel for 8 s each
measured 2.000 MS/s/channel with the pump alone and with the direct gate (the baseline has **no mirror
renderer**). Direct mode produced 234/236 frames, checked 31,993,894 drained
values and 18,578 sampled chart values with zero mismatches and no reported
pipeline drops/faults; gate/frame/copy averaged 1.038 ms and peaked at 3.943 ms.
These are mixed point/envelope wall times, not a lock-wait distribution or a
realistic comparison to the old chart. Two startup refusals are included.
The paced synthetic source, fake anchors, lack of painting, network and disk,
short run and scheduling preclude an end-to-end or tail-latency conclusion. A
separate run after the correction obtained 235/237 direct frames, 31,998,425
drained values and 18,725 sampled chart values without mismatches, and 1.029 ms
mean / 4.344 ms maximum gate/frame/copy wall time under the same limitations.

The previous Linux substitute-build run had one intermittent frame/eviction
self-test failure. Under CPU load it was reproduced with `frames=0`, no data
mismatch and a completed writer: the test allowed the writer to finish before
the reader examined a frame. It now uses two bounded writer/reader rendezvous
after actual page eviction, while retaining concurrent execution between them.
One hundred loaded targeted runs and a subsequent filtered core test (757/0)
passed. This addresses the reproduced scheduling failure, not a proof that no
other concurrency bug exists. Actual .NET 10 Windows/WPF semantic build, app
interaction, and board validation were not available here.

Correction to commit `d0cd77b1`: its experimental direct chart copied calibrated
volts into a division-space chart without the V/div and position transform.
Do not use that revision for direct chart evaluation. The follow-up fixes the
transform and tests non-default, different per-channel scales/positions in
both points and envelopes, including rejected overflow before any line is
mutated. This did not extend direct support to the compatibility consumers.

### Experimental direct X-Y pair (same two opt-in flags)

With both opt-ins, rolling RAW/Sample X-Y can read its pair from planar pages
when the shared clock and both source mappings are verified, passthrough and
vertical settings have not changed, neither mirror has multiple epochs, and
both consumers have reached the entire requested common retained window. The
end is the **slower mirror's frozen exclusive head**, not the newer planar
publication head. The planar snapshot checks retention, frozen calibration,
clock, rate, index provenance and channel mappings; both values are converted
to their respective display divisions. Nonfinite results, possible gaps,
local discontinuities, drops and incompatible settings fall back to the
existing mirror pair. X-Y and phase remain unavailable for estimated/incomplete
planar indices; the integrity check now also considers the planar session, not
just successfully forwarded taps. On the reported LEGACY board run the axis
was estimated, so this new X-Y route **would not activate**. A direct X-Y
status is shown only when that frame used the planar pair; `xyg=512` marks the
experimental source in the existing census. Quick-phase analysis is not
migrated. This does not eliminate the mirror, bridge or acquisition drain.

The synchronized-pair API can also bound reads at an earlier published head;
it still refuses stale, foreign, faulted or estimated snapshots and clips to
the clock segment containing that head. Core tests cover older heads, channel
order, gaps, rate seams and eviction. `tools/PlanarDirectChartProbe` exercises
the extracted chart-window and Scope gate methods with fake mirror state and a
paced compatibility pump. One Linux/CoreCLR 3.1 synthetic run at 2 MS/s per
channel, 0.1 s window, 4,096-point budget, about 30 requests/s for 8 s produced
237/237 X-Y frames; 31,993,459 drained values and 60,648 sampled pair values
had zero mismatches, with no reported pipeline drops/faults. Direct gate/pair
copy mean was 2.063 ms and maximum 2.576 ms (wall times include scheduling).
This is one short run; fake mirror anchors, no actual WPF rendering, disk,
network or board, and writer-lock contention limit the result. It is not a
comparison to mirror rendering or an end-to-end throughput claim.

The separate `tools/StreamRateIntegrityProbe/check_index_wiring.py` lexical
probe previously reported incomplete wiring because its teardown call anchor
predated the recorder and planar arguments. Some negative-control anchors also
became ambiguous when record accounting added other uses of the same counters.
The updated probe checks the current call and targets those mutations inside the
stop summary: it passes with 22/22 negative controls detected. This is a
lexical check, not a Windows runtime or device test.

### Experimental direct time cursor (same two opt-in flags)

When the direct rolling chart is active and the axis has exact indices, the
A/B voltage readout may read calibrated planar values and interpolate between
adjacent samples. The chart first freezes the mirror's actual endpoints,
validates finite samples and a single continuous clock epoch, and refuses
unseen indices. The planar reader requires the same retained endpoints,
matching clock/rate/calibration, unchanged passthrough and vertical settings,
and a healthy, exact-index session. Values are converted to chart divisions;
the existing readout converts them back to engineering units. On any refusal,
including rounded edge-time ambiguity, the original mirror cursor is used. The
board report's estimated index therefore means mirror cursor fallback, not a
verified physical time or a direct-cursor speedup. The mirror and compatibility
drain remain necessary; this is not a direct-only cursor or complete migration.

A deterministic extracted-method fixture checked 1,000 interpolation times:
970 direct results agreed with the oracle; 30 conservative refusals used the
fake mirror fallback. A separate 8-second synthetic 2 MS/s/channel pump and
rolling direct-chart run made 470/470 direct cursor reads (sampled values
matched); cursor gate/read elapsed mean 0.015 ms and maximum 1.299 ms. These
include scheduling and writer-lock contention but use fake mirror/UI state and
no WPF, network, disk or board. Core cursor/pair tests also refuse a faulted
store. This does not establish latency bounds or end-to-end correctness.

### Compatibility-copy microbenchmark

The compatibility bridge remains in use. Its synchronized hardware-frame copy
now initializes output buffers to NaN only when the snapshot is refused; the
successful copy already writes every position, including gap/invalid NaNs. A
core test exercises calibrated samples, a gap, nonfinite input, an invalid
channel map, untouched buffer tails and clearing on stale snapshots.

On Linux/CoreCLR 3.1, an isolated, uncontended Int16 two-channel copy of 356
samples per channel, eight alternating runs per revision, had median combined
throughput of 155.39 MS/s before and 171.20 MS/s after. See
`tools/PlanarHardwareCopyBenchmark`. This does not include ingestion, allocation,
other consumers, WPF, network, recording or hardware, and does not demonstrate
an end-to-end improvement. A separate experiment replacing the measurement
window's modulo operations did not improve the 4,000-sample median (68.98
versus 67.13 MS/s, six alternating runs); that experiment was discarded.

### Experimental measurement boundary and timing guards

`PlanarWindowMeasurements` is not wired into the live Scope readouts. It uses a
separately defined edge/conditioning law, and must not replace the legacy meter
until parity and lifecycle/mode coverage are established. Its new
`TryMeasureWindow` API accepts an explicit frozen store boundary and an exact
retained range. It checks the range before and after the multi-step read and
refuses a foreign, reset, evicted, calibration-retired or faulted view. The
caller must still supply a stable, correct display map, and success does not pin
pages for future reads or certify estimated wire indices. A deterministic test
forces a reset on a second thread after calculation but before the final check.

The experimental timing extractor now scans the complete bounded tail and keeps
recent crossings instead of stopping at the first 256. It refuses an old
oscillation when the last detected rising edge is more than three mean periods
behind the end. The bounded long-window pyramid descent also refuses stale
edges, but can still conservatively return unavailable after its 32-crossing
limit. This is not legacy-meter timing parity. In focused synthetic fixtures,
the old code reported 10 Hz and 50% duty for both a 1,000-sample and a
70,000-sample window whose early pulse had stopped; the new code returns
unavailable. A waveform changing from period 4 to period 20 samples formerly
returned 250 Hz from the early section and now returns 50 Hz at 1 kS/s.

Scanning the full tail costs more in some cases. One uncontended Linux/CoreCLR
3.1 microbenchmark over a 65,536-sample square wave measured mean wall time per
measurement of 0.590 ms before and 1.025 ms after at four samples per period;
these are single runs, not latency bounds, a WPF test or evidence of a live
throughput gain. The compatibility drain and existing readouts are unchanged.

### Legacy ENF index provenance correction

The old legacy tap path could write `SampleIndexEstimated` positions into an
ENFDEEP1 exact-index record, including a late-attached buffered prefix, and its
close log could call that content complete. The live display path did preserve
the uncertainty flag, but ENFDEEP1 cannot represent it. Existing ENFDEEP1 files
from older builds cannot be automatically certified as exact: check the run's
logs and provenance independently.

Exact-only tap sinks now withhold a legacy or planar frame after any estimated
index is observed, including subsequent frames even if their flag clears. A
late exact attachment conservatively withholds its entire uncertain buffered
prefix, and counts the withheld samples. Display continues. An explicitly
ENFDEEP2 sink accepts those values and marks the whole file uncertain. The Scope
selects that format at startup for all rolling ENF-device records, whether or
not planar live is enabled; this deliberately trades exact-only reader
compatibility for retaining uncertain samples without mislabeling them. This is
still the tap-backed recording path, not direct planar recording.

Synthetic Core tests cover early/late attachment, sticky uncertainty, display
parity and file reading for both formats. A fake ENF two-channel 2 MS/s test
covers actual legacy transport conversion and records the 12 delivered values
on one channel to ENFDEEP2 while the exact sink withholds the eight estimated
values. Both new tests fail against the previous tap implementation. Static
wiring checks are not a semantic Windows/WPF build or a real board/STOP test.

The ingress and pump-retirement structural probes also had stale anchors from
before the recorder/planar teardown arguments, and one compared offsets from
two different extracted stage strings. Their anchors and stage-order check
now match the actual code; they detect 11 and 17 deliberately broken controls,
respectively. These remain lexical checks, not proof of runtime teardown.

### Compatibility allocation experiment (not shipped)

The hardware report at census R282.682 is not a complete capture: at two
channels and 3 MS/s/channel it recorded 929 missing dseq positions at accepted
forward jumps, estimated indices, and an `INCOMPLETE` ENFDEEP2 verdict. This is
not the number of gap events or a count of lost physical samples; rejected or
late datagrams can also contribute. Board drop counters and the host queue's
zero drops do not prove packets reached the host receive boundary; this report
alone does not locate the missing traffic. Neither a successful file read nor
STOP/EOS confirms the missing physical samples or an intact tail.

An unshipped experiment cached exact-length calibrated arrays for private tap
callbacks while keeping separate owned arrays for public subscribers and
arbitrary exact sinks. This reduced producer-thread allocations in the new
`tools/PlanarBridgeAllocationProbe`: three interleaved fixed-burst runs measured
6,841–6,844 bytes/frame before and 515–519 bytes/frame in the experiment, with
all tap and ENFDEEP2 values verified. The frames contained 390 Int16 samples
per channel; timing and worker-thread allocation are not represented by those
numbers. This is Linux/CoreCLR 3.1, not a Windows build, network, WPF or board
measurement. Separate public subscriptions and external sinks require copies.

The experiment is **not in the production path**. It changes the ordering of
private and public callbacks, making compatibility and reentrant sinks harder
to guarantee. Also, the paced synthetic disk probe at 3 MS/s/channel gave three
passes in three six-second baseline runs but only one pass in three experiment
runs; each failing experiment run recorded one compatibility rejection and two
wire jumps. One earlier eight-second baseline bridge-only run also failed with
one rejection and two jumps, and a second passed. These short, noisy runs do not
establish a causal regression or a sustained rate improvement. Investigate the
rejection sizes, frame timing and callback/ownership contract before considering
such a change; do not reuse public event arrays without an explicit contract.

#### Oversized synthetic frames and network diagnosis

The paced synthetic generator can combine the accumulated sample debt after a
stall into one frame of up to 262,144 samples. The compatibility bridge accepts
at most 65,536 samples per frame, even when the larger raw frame fits in the
planar store. A new core test verifies that an oversized Int16 frame is
retained in the store but refused by the compatibility bridge; the later tap
and exact sink see the corresponding gap and `PlanarIngressIncomplete` remains
true. This is existing behavior, not a fix for large frames.

The synthetic disk probe now reports the maximum incoming frame size and the
first eight compatibility rejection sizes and positions. On Linux/CoreCLR 3.1,
three sequential six-second runs at 3 MS/s/channel without an injected stall
had one clean pass and two failures: each failing run had one oversized frame
(127,539 and 65,662 samples respectively) and one bridge rejection. The tap
and recorder omitted precisely that frame in each of these runs. An explicit
60 ms synthetic producer stall generated a 245,594-sample frame and one
rejection. Another concurrent build/probe run exited 139; the cause is not
known and it is not counted as a pass or a rate measurement. Observing frame
sizes and running this probe also adds work; these results do not establish
why earlier uninstrumented runs rejected frames, nor do they diagnose the real
board's much smaller datagrams. A zero sampled paced-debt reading after a burst
does not show that an oversized catch-up burst did not occur.

For the real board, host queue drops and socket errors cover only selected
boundaries; the socket receive buffer read-back is a capacity, not an OS drop
counter. The per-run high-water mark and maximum dispatch callback are
run-wide, not necessarily simultaneous with a particular dseq jump. See
`tools/PlanarApproximateRecordProbe/README.md` for the synthetic repro and
`docs/UDP_RECEIVE_DIAGNOSTICS.md` for optional Windows counter snapshots.

### Subsequent 3 MS/s/channel hardware report

The later R282.682 run (62.03 s) reported 3,433 dseq positions skipped at
accepted forward jumps; all were reported in the first five census intervals.
The user changed the timebase during that period, so the initial display load,
startup, and the timebase changes are confounded. They do not prove causation.
The previous 53.37 s run reported 929 skipped positions; different durations
and settings make these two runs insufficient for a controlled comparison.

The later run reported board produced=sent=187,433,485, dropped=0, and host
UDP rx=queued=dispatched=477,245, qdrop=0, rxerr=0; parser garbage=0. The
host receive-buffer capacity was 16,777,216 bytes. Those counters do not show
whether every sent packet was delivered to the socket. The planar session
reported rejected=0, compatibility-rejected=0 and faults=0, so the oversized
synthetic compatibility failure above was not observed in this report. Axis
positions were estimated; the ENFDEEP2 file contained 372,187,126 channel
samples and was explicitly INCOMPLETE, even with recorder drops/faults and
accounting delta at zero, and STOP/EOS observed. The 66 tap/record holes and
2,679,712 tap gap samples are derived on the uncertain grid, not an
independent physical-loss measurement. Neither the recorder nor UI confirms
the missing physical tail.

The Scope's per-census wire warning previously called its count "gap(s) this
second" and listed a host stall or link as the cause. The parser actually
sums skipped dseq positions on accepted forward jumps, not gap events; census
intervals can also exceed one second. The warning now states these limits and
keeps the origin and physical sample loss unknown. Its wording does not alter
sequence accounting. The test in `tools/WireGapWarningProbe` is a structural
check, not a WPF or network runtime test.
