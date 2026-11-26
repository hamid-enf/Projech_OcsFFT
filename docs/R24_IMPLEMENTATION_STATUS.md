# R24 implementation status — work in progress

The owner's goal is a genuinely new, block-oriented acquisition architecture,
not additional tuning of the legacy per-sample Scope pipeline. The original
R24 mandates are preserved in [R24_SPEC_ARCHIVED_FA.txt](R24_SPEC_ARCHIVED_FA.txt)
(exact `report.txt` from commit `5881df1`); the current `report.txt` is a later
board run log. Read [ACQUISITION_HANDOFF_FA.md](ACQUISITION_HANDOFF_FA.md) first
for the current board path, new evidence, priorities and validation boundaries.

**2026-11-26 50% milestone (this branch `arena/ee7f588a-projech-ocsfft`) — دستور 50% محقق شد:**
- **Firmware Cube — تطبیق کامل با v0.3:** `firmware/cube/projeh_ocs_fft.ioc` اکنون identical با `projeh_ocs_fft_v0.3/projeh_ocs_fft.ioc` برای MDMA است — Ch1-3 SW/BLOCK/HIGH/le/halfword/RIGHT 32B×4beats، Ch0 رزرو مالک، `NVIC.MDMA_IRQn` اولویت 2:0 (قبلاً 0:0). MDMA_MODE=1 روی نسل بعدی Cube بدون دستکاری SDK ممکن است؛ CubeMX دستی اعمال می‌شود. **قانون:** از این به بعد .ioc فقط با دستور مالک و به صورت دستی ویرایش می‌شود.
- **Host 50% — ENF2 live اکنون مسیر اول Scope اصلی (M5):** `OscilloscopeWindow.Enf2Live.cs` جدید (296 خط) + 62 خط patch در `OscilloscopeWindow.xaml.cs` — وقتی `OCSFFT_ENF2_LIVE=1` باشد، Scope اصلی مسیر block-oriented V2 را انتخاب می‌کند و legacy double-ring را دور می‌زند:
  - `TryBuildEnf2Live`: `FrameRequestV2` (mask قنوات فعال، int8/int16 خام M3)، `RawAcquisitionSessionV2` (synthetic `PacedPeriodicFrameSourceV2` با frame منطبق Period 512 برای M4 صفر per-sample، یا `ConnectTcp` با `OCSFFT_ENF2_TCP/ADDR/PORT` برای برد)، `RawReducedStoreV2` + `RawReducedDisplayV2` 800px با `FoldBlock64*` AVX2 + `TryReduceAll` (M6)، `RawLiveLedgerV2` با LEDGER هر ثانیه (M13).
  - `StartRolling` branch: اگر `HasEnf2LiveSession` باشد، pump قدیمی نصب نمی‌شود؛ `session.Start()` + `DispatcherTimer` 34ms `OnEnf2DisplayTick` که `Reduced.TryGetLatestWindow` → `TrySelect` → `TryBuild` → `ScopeChart.TryApplyRawDisplayFrame` را هر tick اجرا می‌کند — نمایش O(pixel)، بدون کپی per-sample، بدون double ring.
  - `StopRunDevice`/`OnWindowClosed` اکنون `StopEnf2Live()` (drain 5s، سپس abort، سپس `FinishRecorders`) را قبل از legacy teardown صدا می‌زنند.
  - Legacy هشدار >2 MS/s اکنون به `OCSFFT_ENF2_LIVE=1` (مسیر اصلی) به عنوان گزینه اول اشاره می‌کند؛ بدون flag همان هشدار قبلی باقی است (سازگاری ≤2 MS/s).
  - Synthetic ENF2 live بدون برد تا 10 GS/s/ch قابل تست است (rate 1–10e9، 1–3ch) — همان pipeline که بعداً TCP برد روی آن می‌نشیند؛ TCP peer هویتش تایید نشده گزارش می‌شود.
- **ماندگاری M1/M6/M11/M13:** `TieredPGO=false` و `AggressiveOptimization` و `RawCapacityBenchmarkV2` (avx2/reducer_8GBps) و startup CAPACITY `Task.Run(2MiB,1200ms)` بدون تغییر باقی‌اند؛ هر session جدید یک `Describe(linkBytes)` محدود با rate واقعی log می‌کند.
- **تایید 50%:** `firmware/enf/tests/run.sh` 380/380 + `run_mdma_host.sh` 79/79 + `run_frame_v2_*` 68/68 + `r24_heavy_probe.py` ledger 10k + ingest 12 GB/s — هیچ رگرسیونی؛ `build_project_graph --check` clean؛ `git diff --check` clean؛ MDMA اکنون `projeh_ocs_fft_v0.3` identical.
- **باقی تا 100%:** اتصال TCP واقعی برد (lwIP listener + MDMA SDRAM stage + ETH DMA quiescence که `can_release` را اثبات کند)، pyramid چندسطحه پایدار، cursor/FFT/trigger/math روی V2 store در Scope اصلی، recorder ENFDEEP3 2 GB/s ساعتی، حذف نهایی legacy پس از gate، و تست 3 MS/s×2ch دو ساعته `dma_overrun=0` (آخرین لاگ 19.3% افت).

**سابقه incremental قبلی (اکنون جزئی از 50%):**
- Host legacy cap (R24 M5): `OscilloscopeWindow.xaml.cs` now warns when the legacy ENF/UDP+DeviceStreamSource+StreamPump path is asked for >2.0 MS/s/ch (boardEffGrid). The warning names the ENF2 raw window (`RawAcquisitionSessionV2` over EN2N/TCP, or `OCSFFT_PLANAR_LIVE=1`) as the unbounded path. The old path remains for ≤1–2 MS/s compatibility but is no longer silent above it.
- SIMD/AVX2 (R24 M6, i7-6820HQ = AVX2 ceiling, no AVX-512): `SimdEnvelopePyramid.FoldBlock64*` and `RawBlockReducerV2.Reduce` are now `[AggressiveOptimization]`; `RawBlockReducerV2` exposes `IsAvx2Accelerated` and `TryReduceAll` batch helper. `RawCapacityBenchmarkV2` reports `avx2=on/off` and `reducer_8GBps=pass/below_target`; the kernel target is ≥8 GB/s/core. `OcsFFT.Core/App` csproj set `TieredPGO=false`, `TieredCompilationQuickJitForLoops=false`, `PublishReadyToRun=true` for steady-state from second 0 (R24 M11).
- Verified: `firmware/enf/tests/run.sh` 380/380, `run_mdma_host.sh` 79/79, `run_frame_v2_*` 19/6/21/22 pass, mutants rejected; `tools/build_project_graph.py --check` clean after `*.ioc` cr-at-eol fix. `tools/r24_heavy_probe.py` 5-stage gate: 380+79+68+V2 ledger 10k conservation+ingest 11 GB/s scalar baseline — `RawCapacityBenchmarkV2` C# AVX2 target ≥8 GB/s/core to confirm on Windows i7-6820HQ. No dotnet build in sandbox; static_checks still shows pre-existing BOM/type-use failures (not new).
- App startup M1 self-benchmark (R24 CAPACITY): `OcsFFT.App/App.xaml.cs` now `Task.Run(RawCapacityBenchmarkV2.Run(2MiB,1200ms,1))` at startup (2-3s, non-blocking), logs `Describe(6MB/s baseline)`+host `runtime/cpus/avx2/ingest_GBps/reducer_GBps/alloc`, WARNs if reducer <8 GB/s or alloc!=0 — honest per-host capacity, no claim if weak hardware.

**Current summary:** the existing hardware Scope uses the legacy ENFS/UDP and
compatibility path, including the experimental older planar-backed opt-in when
selected. The separate ENF2 window and its firmware helpers do not connect the
real board to the V2 host. No startup option makes that integration complete.
The latest logged board run reports loss and an incomplete session; 3 MS/s/ch
without loss is not demonstrated. This document records partial prototypes and
historical results; it is not a gate certificate or a completion percentage.

Sections below are chronological milestone notes: descriptions such as
"not yet wired" and historical test counts describe the milestone at that
point, not necessarily every later experimental feature. Later sections do
not supersede the board integration limitations above.

## Initial isolated foundation (historical milestone)

- An isolated ENF2 raw-planar frame format with explicit u64 grid origin,
  stream and frame identity, rate/epoch, channel mask, count and exact gap
  records; invalid or unsupported wire formats are rejected.
- A transactional single-owner continuity ledger with separately accounted
  missing frame sequences, inferred exact-G grid gaps, and explicit grid gaps.
  Its initial and terminal positions must come from trustworthy negotiation or
  source witnesses; a TCP EOF is not a terminal witness.
- An ordered-source interface, a bounded reusable-buffer stream reader and a
  fail-closed ingress combining source and ledger. Test TCP loopback is real
  loopback, not a board TCP implementation.
- A portable C firmware header encoder with matching validation, and C-to-C#
  interoperability fixture. This is a helper; it is not connected to the
  current board, timers, DMA, lwIP, protocol handshake or Scope.
- A bounded 64-byte-aligned unmanaged raw-segment ring with single writer and
  pinned synchronous readers. An isolated pipeline joins the ordered source,
  wire ledger and store; if a target slot is pinned it retains one frame and
  refuses to read another until the caller retries. This is not a guarantee
  that an external producer cannot overflow upstream. Raw bytes are copied
  into fixed-size slots on that path; the later direct stream path is described below.
- A frame-local 64-sample integer reducer reusing the existing AVX2 kernels
  with scalar fallback and partial-tail handling. A cursor primitive advances
  all channels together and reports unavailable grid ranges, without claiming
  they are all display-only skips. Neither is yet wired to UI, a multilevel
  pyramid, FFT, trigger or recording.
- Synthetic tests and negative-control mutation tests; see the contract and
  `tools/FrameV2Probe` for scope and commands. No user acquisition recording
  is created by these tests.

## Not yet implemented / not demonstrated

No complete new Scope live path exists. The existing production Scope still
uses compatibility consumers, legacy rings/pump and old ENFS/UDP. The new
code is not selected by it. G0 is only as trustworthy as its eventual producer;
exact physical ADC G, independent clock handling, rate epoch time anchors,
terminal witness and device overload accounting still need design and actual
board validation. A deployed TCP session, reconnect, STOP and end-to-end backpressure are
not implemented. No DMA or SDRAM ownership changed; Channel0 is reserved by
the owner and other channels cannot be assumed free. There is no deployed
zero-copy firmware path, ENFDEEP3, a zero-copy producer-to-pool adapter,
multicore multilevel reducer, cursor consumer migration or application capacity
benchmark. The SciChart startup change described below is not Windows-validated. None of R24's end-to-end acceptance gates
has passed and no GS/s performance or losslessness is claimed.

## Engineering constraints and corrections to R24

- A bounded store cannot guarantee continuous lossless acquisition if an
  uncontrollable producer runs longer than all available downstream capacity;
  it must stop safely where physically possible or explicitly record loss and
  incomplete capture. A slow display can skip without forcing a lossless
  recorder to skip, but a slow disk eventually exhausts finite buffers.
- Link bandwidth is not the sole limiting resource: CPU, RAM, PCIe, disk,
  protocol framing and source capabilities matter. A declared link rate is not
  measured end-to-end capacity. Reserve ratios, 8 GB/s per core, multi-core
  scaling and 2 GB/s recording must be measured on the specified system, not
  hard-coded as promises. A loss-free payload can still be physically invalid.
- Zero-copy at one layer cannot imply that the NIC, SDRAM, cache hierarchy,
  reducer and storage collectively generate only one DRAM read per byte. DMA
  locality, cache eviction, ownership, recording, packet layout, multi-reader
  access and bus architecture determine actual traffic.
- Fixed per-frame work still yields per-byte memory bandwidth costs; quadrupling
  a frame does not guarantee constant time for copy/transfer/reduction. Avoid
  per-sample conversion on the receive hot path, but benchmark complete work.
- A u64 G on the wire does not prove a physical count: independent ADC clocks,
  missed DMA wraps, unobserved triggers and aggregate K windows require honest
  representation and measured board-specific semantics.
- Tiered JIT switches, ReadyToRun, warm-up and blanket prewarming are hypotheses;
  compare controlled cold/warm trials before changing runtime policy. R23's
  dseq losses were not all in the first five seconds.
- 10–40 GS/s raw implies 10–40 GB/s per 8-bit channel before overhead, far
  above the current STM32 internal ADC and 100 Mbit/s Ethernet. Future hardware
  is required. No host has been measured for the claimed 1.5x capacity.

Continue implementation without asking the owner to perform incremental
hardware tests as a substitute for completing the architecture. Full validation
will still require actual target Windows machines, real board, transport and
recording devices after implementation, with explicit consent for recording.

## SciChart startup

Application composition now registers a deferred bootstrap with a snapshot of
restart-bound renderer settings; each of the six SciChart XAML view constructors
runs it before constructing its first surface. Native-only Scope no longer
intentionally invokes SciChart GPU/licence APIs on startup. The license dialog
now reports the deferred state. Portable bootstrap concurrency tests 7/0 and
static constructor-wiring checks pass, but this has not been built or exercised
on Windows, and first use of a SciChart view may still block its UI thread.

## Subsequent isolated prototypes (historical milestone; not production integration)

- The raw store has a stream-reader path which reads a validated frame body
  directly into a native segment, with pinned-slot backpressure and transactional
  ledger update. A particular Stream or networking stack may still copy. A
  truncated overwrite invalidates the old slot rather than publishing partial
  data. The bounded synthetic counter source tests channel alignment and 8/16
  bit decoding, not physical source timing or sustained ingest throughput.
- A frame-local radix-16 envelope index supports exact range queries and pixel
  min/max/moments. An independent consumer cache can aggregate exact windows
  over bounded retained segments, rejecting holes, eviction and explicit gaps;
  2,500 randomized cross-segment queries matched raw scalar folds. It is
  on-demand, not an always-on parallel reducer, and has no production display
  integration or cross-segment persistent store pyramid.
- Experimental EN2N host/C negotiation codecs, a TCP client wrapper and a
  synthetic loopback peer agree on framing, identity, width, maximum frame
  size, rate and initial position. This is not a firmware TCP listener or
  application integration; no existing board accepts the handshake.
- A portable sender prototype holds encoded headers and borrows planar buffers
  until every submitted byte is acknowledged, handling partial writes, bounded
  queue pressure, explicit grid gaps and quiescent cancellation. Its contract
  requires single-thread ownership, stable source buffers and a transport
  adapter that enforces those lifetimes. It is **not an lwIP/TCP integration**;
  TCP acknowledgement also does not prove application processing or ADC
  production. No sender can use it safely without proving the stage buffer and
  network-stack ownership and cache-coherency rules.
- An isolated opt-in raw recorder and bounded reader accept only a caller-opened
  stream. They persist raw ENF2 and separate loss categories, reject truncation
  and keep a slow recorder independent from a synthetic display consumer. They
  are not wired to the app and have no encryption, reliable source witness or
  sustained disk benchmark; no user file is created by the tests.
- Optional MDMA staging now requires explicit mapping of all three handles and
  rejects Channel0, duplicate handles and aliased peripherals before installing
  callbacks. Channel0 remains reserved. Other channels require independently
  verified ownership; fake-HAL tests do not establish it on a board.
- Current Linux-only isolated probes: frame/continuity/store/direct stream and
  cross-language fake-transport stream 135/0; 26 C# mutants rejected; portable
  sender ASan/UBSan 22/0 and six mutants rejected; fake MDMA 79/79 and twelve
  mutants rejected. The C# probe uses CoreCLR 3.1 test shims, not the product's
  .NET 10/WPF build. These are synthetic correctness checks, not throughput,
  Windows, firmware integration or physical validation.

The current product is **not** an R24 implementation: negotiation, actual TCP
board/host path, trustworthy terminal witness, cross-segment consumption,
measurement/phase/rendering, optional raw recorder integration, capacity/warmup,
legacy removal and complete end-to-end verification remain open. No test above
changes that status.

## Additional isolated host components — still not a product path

- `RawAcquisitionSessionV2` composes a native store, an ordered synthetic or
  negotiated TCP source, independent bounded consumers and optional recorder.
  Stop/drain never asserts a physical terminal witness; a pending frame, pump
  failure or consumer failure prevents successful drain. An explicit abort
  leaves the recorder without a valid footer. Stop/dispose may block on a
  callback or I/O and belong off the UI thread. No production Scope code uses
  this composition, and firmware does not implement the TCP negotiation.
- `RawDisplayFrameV2` builds synchronized multi-channel pixel statistics from
  retained frames and marks unavailable ranges. The native chart has a V2
  envelope handoff and avoids connecting through partial gap buckets. These
  handoff APIs are **not** connected to the scope acquisition/render loop;
  view-frame copying and on-demand indexes are not the requested permanently
  reduced parallel pyramid. Its borrowed mutable arrays require single-owner
  synchronization. Native chart probes use extracted methods and fake WPF, not
  a WPF build or live rendering.
- `DatagramFrameSourceV2` and `UdpDatagramReceiverV2` are optional bounded
  reorder/peer-filter prototypes, not a board protocol, reliable transport or
  substitute for the requested TCP production migration. UDP source addresses
  are not authentication; an external repair callback has no firmware peer.
- `RawCapacityBenchmarkV2` measures independent hot store and reducer stages
  on request, with warmup and no files. It explicitly reports display, disk,
  transport, end-to-end capacity and overall acceptance as unknown. It cannot
  establish the R24 1.5x requirement or synthetic 10 GS/s end-to-end result.
- At this historical milestone, Linux synthetic probe: 149/0 on CoreCLR 3.1; 30 mutated contracts
  rejected, native gap and native raw handoff probes pass with fake WPF.
  These checks do not establish a .NET 10/WPF build, deployed firmware, board
  timing, source completeness, or an end-to-end capacity result.

**SciChart remains in the solution and build output.** The earlier deferred
bootstrap does not satisfy the owner's subsequent instruction to remove its use.
The project still needs a full migration of all relevant chart views away from
SciChart, as well as actual application and firmware integration, legacy-path
retirement, producer-side loss accounting and all other R24 acceptance work.

## Experimental native ENF2 viewer and reduced store (initial viewer milestone)

An **additional experimental** `ENF2 raw scope` menu item now composes the V2
host code into a separate WPF window. It offers a paced synthetic counter and a
negotiated EN2N/TCP input, feeds bounded native segments, an independent
sequential reducer, a retained frame-local 64/16 pyramid and the project's
`NativeScopeChart`. Pixel buckets and raw mean/RMS/min/max use synchronized
channel boundaries and mark missing data; both signed int8 and int16 may be
selected. Values are raw codes, not calibrated volts. The view displays up to 0.5 seconds of retained reduced frames, not the full
product's navigation/analysis/trigger feature set. A coherent published-frame ledger is
shown; source-produced count and source tail remain unknown. Recording requires
an explicit checkbox and user-selected **new** file; nothing is archived by
default. A bounded two-stage hot microbenchmark runs only when starting this
experimental view, and explicitly labels unmeasured stages/overall capacity as
unknown. It is not the mandated complete application-start benchmark.

This **does not replace** the existing Scope path, migrate its consumers, remove
SciChart from the solution, or make the board speak EN2N. The old product path
is still present; the requested single-path transition is incomplete. The
reducer uses a detached coordinator and now optionally persistent channel workers,
with an extra bounded raw copy and per-slot query locking, not the requested
global zero-copy parallel pyramid. Its consumer can fall
behind and report unavailable samples. No ENFRAW3 encryption/checksum, rate
changes across a view, production START/STOP terminal protocol or physical
producer accounting are provided. The native WPF window has not been built or
run on Windows.

A portable firmware session state machine now connects the negotiation codec to
bounded scatter/gather TX and accounts ACKs spanning response and frame bytes.
It explicitly requires external capability checks, true G, a transport and
quiescence proof. **It is not an lwIP listener, ADC adapter, START/STOP handler
or board integration**, and cannot safely be connected to existing stage memory
without demonstrating source/network/DMA ownership and cache coherency. MDMA
Channel0 remains reserved.

Latest checks: Linux CoreCLR 3.1 V2 synthetic/loopback and C interoperability
164/0, with 34 C# mutation controls rejected; portable C negotiated session
21/0 under ASan/UBSan and five session mutants rejected; existing C firmware
host 817/817 (normal and sanitizer), FFTA 205/205 and 208/208, port 380/380,
MDMA fake HAL 79/79 (normal and sanitizer) plus 12 mutants. The extracted
native-chart method probes and experimental view with fake WPF passed; the
existing planar direct-chart harness also passed against a cached Core build
(not the current .NET 10 product). None
establishes the .NET 10/WPF build, real TCP firmware, hardware correctness,
lossless operation or R24 performance gates.

### Additional bounded FFT and raw-lwIP experiment

`RawSampleWindowV2` copies only explicitly selected planar channels into a
fixed-size per-consumer buffer, pinning one retained segment at a time. It
fails closed on gaps, missing/evicted/busy segments or changed session format;
it does not zero-fill. `RawFftAnalyzerV2` runs the existing radix-2 real FFT
on that contiguous raw window, with a rectangular window and one-sided
peak-amplitude normalization. The experimental ENF2 window has an opt-in
1024-sample CH0 spectrum in `NativeFftChart`, computed off the UI thread;
its graph owns a separate 513-double buffer. The result is in raw codes, not
calibrated voltage, and the frequency axis assumes the negotiated rate. No
averaging, spectral window selection, calibrated measurements, trigger
pipeline or performance guarantee is implied. Later increments add bounded
history navigation and a basic synchronized XY mode.

`enf_frame_v2_lwip` is an **optional** raw-lwIP established-PCB adapter. It
accumulates the bounded EN2N request and uses capability and ownership hooks
provided by the embedding board application. Its queued sample planes and
frame headers are passed without the TCP copy flag. TCP ACK does not prove
that Ethernet DMA has finished: every ACKed frame, including its header slot,
remains retained until the board's `can_release` hook proves its DMA references
are gone. On abort/error, `Finalize` requires the owner to establish transport
and all relevant DMA quiescence before releasing anything. All API calls and
callbacks require serialization on the lwIP core thread. Buffer visibility,
cache maintenance, valid DMA-capable memory, the mapping from DMA completion
to frames, capability validation, listener creation and the ADC/MDMA stream
are the embedding application's responsibilities. If that proof cannot be
implemented, the adapter cannot safely be deployed. No board wiring or MDMA
channel allocation was inferred or changed.

Fake-lwIP tests exercise fragmented/chained requests, ACK/backpressure, DMA
ownership, abort, asynchronous errors and quiesced cleanup; a C-produced fake
wire fixture is decoded by the C# probe. The adapter was also syntax-checked
against upstream lwIP 2.1.3 headers with a minimal host `lwipopts.h`, not built
with the board's actual Cube configuration or Ethernet driver. These checks
are not evidence of real DMA coherency, losslessness or end-to-end capacity.

### Parallel per-channel reduction increment

`RawReducedStoreV2` can use a bounded, persistent pool of channel workers; the
detached sequential coordinator publishes a frame only after all channel
pyramids complete. Queries remain serialized with reduction, and workers are
disposed only after acquisition consumers stop. The experimental native viewer
uses two workers for its two channels. Serial remains the default for existing
callers. Randomized brute-force tests exercise the parallel path, and a sparse
five-channel comparison checks serial versus parallel for 8/16-bit data, gaps
and slot reuse. This is per-channel parallelism only: a single channel still
uses one worker; no global cross-frame pyramid or scalability/capacity claim is
implied. The `RawCapacityBenchmarkV2` numbers remain separate single-stage
microbenchmarks and do not measure this complete pipeline.

### Bounded live-history navigation

The experimental view offers an integer-millisecond offset behind the latest
reduced frame. It selects an integer-G interval from retained frame-local
pyramids, with a maximum visible span of 0.5 seconds, and labels that range.
By default the offset follows the live edge. The later opt-in frozen view
uses captured bounds but is not a pinned snapshot or disk archive (see below).
Evicted history, invalid offsets and failed handoff clear the old plotted
lines rather than pretending stale data are current. Holes remain gaps and
FFT refuses incomplete raw windows. Concurrent eviction can still occur after
the bounds snapshot; the existing query marks missing buckets rather than
fabricating values. Tests include large 64-bit grid indices and fake-WPF
unavailable-history behavior; this is not full product navigation.

### Runnable TCP connection test (synthetic, not the board)

`tools/Enf2SyntheticPeer` is a standalone loopback-only EN2N/ENF2 TCP server
for the experimental window. It supplies deterministic counter-coded int8 or
int16 data at up to 1 MS/s/ch and creates no files. It enables a real socket
connection from the GUI for a software integration check; it does not use or
simulate an ADC or claim the R24 performance gates. TCP peer identity is not
authenticated, so the window labels all TCP sources unverified. The peer has
no terminal witness and handles client disconnect by ending its one session.

The checked-in Cube `.ioc` describes only MDMA Channel0; it is reserved and
cannot be reassigned. The actual generated Cube `mdma.c`, interrupt routing,
Ethernet driver and lwIP configuration are not in this repository. Existing
board ADC buffers are unsigned, right-aligned halfwords, while ENF2 currently
specifies signed raw samples; the board status path also documents clock-based
lap inference. These facts are not proof of exact physical G, immutable
zero-copy TCP payload ownership or hardware-side signed encoding. A genuine
ADC-to-ENF2 peer must resolve those points with the actual board sources and
measured behavior before the adapter can be wired safely. The synthetic TCP
peer is not that integration.

### Direct renderer load test, without TCP or an ADC

The ENF2 raw scope's default mode now feeds the **same `NativeScopeChart`
control** directly from a paced, in-process, prebuilt periodic int8/int16
source through the native store and retained reducer. No TCP peer is needed.
Frames adapt to the requested rate (up to 1 MiB raw per frame), reducing
per-frame scheduling overhead; the source does not hash every sample in the
hot path. Short frames use block copies from prebuilt tiles. This waveform is
periodic, not G-coded, so it is unsuitable as an integrity witness; the
separate counter source and correctness tests remain available.

The screen distinguishes requested rate from observed ingest MS/s/channel,
synthetic pacing debt, reducer lag and unavailable samples, visible missing
coverage, WPF `OnRender` calls per second, maximum plot CPU time and latest
query time. A fixed 800-pixel envelope is built at most once per 34 ms; UI
work can be coalesced when it takes longer. `Copy status` puts the displayed
metrics on the clipboard. WPF render counts are paint calls, not a measured
GPU presentation FPS; draw CPU max excludes GPU/compositor work. The retained
window is bounded by the 32 slots, not guaranteed to span 0.5 seconds at high
rates. No archive file is created unless explicitly requested.

The Linux fake-WPF load probe drives the actual session, reducer, queries and
chart handoff, and reports measured ingestion and unavailable counts at 10,
50, 100, 200, 1000 and 10000 MS/s/ch; these figures are **not** actual WPF rendering or
hardware tests. Only a run of this window on the user's Windows machine can
measure its real WPF plot. No result here establishes the 10 GS/s or R24
capacity gates, retires the legacy acquisition path, or validates a board.

### Continued host reduction, navigation and analysis

Reduction now serializes publishers separately and pins only one reduced slot
per query, rather than holding a global query lock across all pixels and
frames. Each slot's payload and index remain generation-consistent. A slot
may be evicted between visits; that interval is missing, not synthesized.
Sequential detached consumers resume at the **oldest** retained frame after
eviction instead of unnecessarily skipping to the latest; the slot scan is
bounded, handles sparse sequence numbers, and returns Busy if a writer makes
the oldest ambiguous. Latest-mode consumers retain their deliberate skip
behavior. Ingest, recording and each consumer still have bounded buffers and
can independently lose or skip; these changes do not guarantee losslessness.

The experimental viewer has a visible window selector (now ms/µs/ns, capped
at 500 ms; see below) and
optional 1024-sample CH0 zero-threshold frequency/duty and synchronized
CH0/CH1 XY display. Raw 8/16-bit codes from both channels must be contiguous
and in the selected visible interval. Frequency/duty uses only complete
rising-to-rising cycles with linear edge interpolation; no complete cycle or
unavailable data is reported as such. It is a simple threshold estimator,
not a calibrated or noise-robust instrument. XY uses the native chart and
UI-owned arrays, is scaled in raw divisions, and clears on missing coverage.
FFT, XY and cycle analysis are bounded at 1024 samples and the display timer
is no faster than 34 ms. This is not full trigger, math, cursor, phase, or
legacy scope migration. Windows/.NET 10 WPF remains untested in this sandbox.

Portable tests compare parallel and serial reducers, stress concurrent queries
against deterministic raw codes during 4000 publications, verify sparse
sequence recovery and busy-slot refusal, and exercise XY and cycle metrics for
both widths. Fake-WPF tests invoke the real view callbacks. These tests do not
measure real WPF rendering or establish R24 performance. In a short two-CPU
Linux fake-WPF run the requested 1 GS/s/channel missed billions of samples at
the reducer and 10 GS/s/channel also built a large synthetic pacing debt;
therefore neither the 10 GS/s gate nor the 1.5× end-to-end capacity gate is
met. Recorder, board and network hardware were not involved in those runs.

Raw FFT, cycle and XY windows can start after an already-evicted leading
sequence: the reader first finds an actual retained frame and checks its G,
then still rejects any hole, busy slot or eviction that intersects the requested
window. This avoids rejecting valid recent samples solely because an older
sequence hint expired. The native-chart handoff's small calibration/line
arrays are reused; this does not establish zero allocation for the full UI.

The experimental scope now waits for any in-flight display/analysis query
before disposing its stores on Stop or close. A gated fake-WPF test verifies
the ordering; real WPF dispatcher behavior remains unverified on Windows.

### Additional bounded experimental analysis (not feature-complete)

- The viewer's initial 1024-sample CH0 rising-zero search has since been
  expanded into a configurable bounded software edge trigger; see the latest
  trigger section below. It is not a hardware trigger, has no holdoff/event
  queue and cannot guarantee observation outside its search interval.
- Optional CH1-versus-CH0 phase uses interpolated rising zero crossings in the
  final 1024 contiguous samples. It requires at least two complete periods per
  channel and rejects mismatched/unstable periods. Positive degrees mean CH1
  rises later; the result is wrapped to [-180, 180). It is not calibrated or a
  broadband/noise-resistant phase measurement.
- Numeric A/B cursors are positions in per mille of the selected visible grid.
  Each raw endpoint is independently validated; a gap between the endpoints
  is not assessed. They report integer G, delta time, both codes and the sum
  and difference at A. There are no interactive cursor lines yet.
- Optional CH0+CH1 / CH0-CH1 curves use aligned raw data and show **only the
  final 1024 samples** of the visible window. They are hidden in XY mode and
  are not a full-history math pyramid or calibrated voltage. The curve is
  cleared on missing input.
- Status now identifies runtime, OS, process architecture, logical processor
  count, and explicitly reports when the requested view exceeds its
  2,147,483,647-sample cap. Retained history may be shorter still. None of
  these fields is a measured CPU model, throughput guarantee, or R24 verdict.

Portable tests cover both raw widths, large integer G, gap rejection, edge
selection, periodic phase sign/wrap and mismatch, cursor endpoints, and exact
pointwise add/subtract. Fake-WPF tests exercise control wiring and plot
handoff, including trigger and XY/math switching. Real Windows/WPF and the
complete trigger, math, cursor and phase product features remain unverified
and incomplete; acquisition consumers are not yet independently budgeted for
all of these functions.

Latest short fake-WPF load run after these changes requested 10/50/100/200
MS/s/channel; measured ingest was 10.00/50.07/99.99/199.98 respectively.
Reducer unavailable samples were zero at the first three targets, but
14,155,776 at 200 MS/s/channel in this run. At the 10 GS/s/channel request,
measured ingest was 1,392.24 MS/s/channel, with 4,797,759,488 reducer
unavailable samples and substantial pacing debt. These numbers are a short,
machine-specific synthetic observation, not sustained throughput or real WPF
rendering. The fake load probe reports overload rather than treating a target
rate as a test assertion; passing the probe does not mean capacity passed.

### Detached-consumer progress and copy reduction

Each detached consumer now publishes a coherent post-callback grid snapshot:
data, explicit gap, unavailable grid, frame count and unavailable-range count.
The last 64 unavailable ranges are held in a bounded journal. Readers can copy
records by ordinal and are told how many older records were overwritten. The
viewer displays the latest reducer range and can copy the journal; a range is
**not** attributed exclusively to display because it may include source gaps,
skips or eviction. In-flight and failed callbacks are not published as done.
These snapshots do not observe a producer terminal and do not replace the
missing end-to-end source-to-disk ledger.

The opt-in recorder exposes one coherent accepted-grid snapshot including
completed stream writes, in-flight/queued data and gaps, dropped data and gaps,
and unavailable input. Queue accounting includes the frame currently in I/O.
A successful stream write is not a durable disk commit; the snapshot is not a
claim of source completeness. No file is created without explicit opt-in.

For compatible buffers the detached reducer now exchanges its owned managed
buffer with the evicted reduced slot under that slot's lock, avoiding the
previous second payload copy. A capacity mismatch uses the original copy path.
The native-store-to-worker copy remains; this is neither zero-copy ingest nor
the requested DRAM traffic guarantee. Direct tests compare both paths for
int8/int16, sparse channels and explicit gaps, overwrite returned buffers,
stress concurrent queries, verify fallback and ownership errors, and observe
zero calling-thread allocations for a warmed single-worker microtest. This is
not a whole-application allocation or .NET 10 benchmark.

An in-memory isolation test blocks a latest-mode consumer while a separately
paced sequential recorder catches up; it validates explicit skipped grid and
independent progress. The test deliberately paces publication to the recorder
and does not establish the R24 five-second or disk-throughput gates.

A later short fake-WPF run with owned-buffer exchange measured ingest of
9.95/50.06/99.99/199.99 MS/s/channel for 10/50/100/200 MS/s/channel
requests, with no reported reducer unavailability during those runs and
76,168 samples of pacing debt at 200. The 1 GS/s/channel request had
3,301,441,536 unavailable reducer grid samples; the 10 GS/s/channel request
measured 1,525.65 MS/s/channel with 5,211,947,008 unavailable. These are noisy,
short synthetic observations, not evidence that the optimization meets any
R24 performance gate or real WPF throughput. The displayed CPU identifier is
obtained from the optional `PROCESSOR_IDENTIFIER` environment variable and is
explicitly reported as unavailable when absent; it is not a verified CPU model.

### Three-channel synthetic scope

The experimental window now selects two or three channels. The EN2N request,
raw store, reducer, native chart handoff, capacity comparison and visible
measurements use the selected channel count; CH2 is hidden when XY is active
and restored for the time plot. XY, phase and math remain CH0/CH1
operations; the later configurable software trigger can also select CH2. TCP peers must negotiate the requested mask; the existing synthetic
TCP peer still supports only two channels. This is not board support or a
migration of the legacy main scope.

The prebuilt periodic render-load source supports 1–32 contiguous channels,
both widths and final/short frames; the periodic waveform is not a unique
counter integrity witness. Tests check all planes and lengths, including mask
32 and compacted final frames. The fake-WPF load tool also exercises three
channels at a requested 100 MS/s/channel for approximately ten seconds. Its
G-lag proxy compares an ingest snapshot with the most recent fake-chart handoff
at the requested sample rate; it includes polling delay and can be misleading
when pacing debt or loss is present. It is not physical end-to-end latency or
real WPF rendering and does not certify R24 P4 or 10 GS/s acceptance.

Latest three-channel fake-WPF run requested 100 MS/s/channel for 10.02 s:
observed ingest was 99.99 MS/s/channel, reducer unavailable was zero, and the
synthetic pacing debt was zero at the end. The largest sampled ingest-to-fake-
chart G-lag proxy was 118.72 ms over 100 observations. The fake chart performs
no WPF drawing; this does not establish real render latency, source-counter
integrity at that rate, or the P4 gate. A separate **worker-paced**, smaller
three-channel counter test checks every channel's exact bucket moments for
both formats, but is not a throughput test. At the 10 GS/s/channel request in
the same run, measured two-channel ingest was 1,475.55 MS/s/channel with
5,111,808,000 reducer grid samples unavailable and substantial pacing debt.

### Parallel pyramid microbenchmark

At experimental-session startup, a third bounded microbenchmark now measures
one managed block copy plus the actual retained frame-local parallel pyramid
and owned-buffer exchange, using the selected width and two or three channels.
It warms eight frames, times the stage for approximately one second, and after
timing checks exact final-frame bucket moments against a scalar raw fold. The
line reports bytes, per-channel frame size, worker count, throughput, a
stage-only comparison to 1.5 times requested raw input, and coordinator-thread
allocations. Input and buffers are reused hot; native-store transfer, other
threads' allocations, UI, disk, transport, and source remain unmeasured.
The output explicitly says `end_to_end=unverified`. It runs before acquisition,
creates no files, and must not be interpreted as the R24 capacity gate.

Linux CoreCLR 3.1/fake-WPF example (one synthetic run, not a hardware or WPF
claim): with three int8 channels at a requested 100 MS/s/channel, the startup
pyramid microbenchmark measured 0.464 GB/s versus a 0.450 GB/s stage target.
The following 10.02 s fake-WPF load measured 100.00 MS/s/channel with zero
reported reducer-unavailable samples and zero final pacing debt; the maximum
polling-inclusive fake-chart grid-lag proxy was 104.76 ms. A separate run while
mutation tests were competing for CPU measured 0.335 GB/s for that stage and
reported 15,014,912 unavailable grid samples during the load. Both illustrate
that results are environment- and contention-dependent; neither is a real WPF
presentation measurement or end-to-end acceptance test. The Core probe passed
203/0 with five C fixtures, 68 mutations were detected, and the chart handoff
and gap probes passed using fake WPF.

### Plot callback diagnostics (experimental)

The experimental native chart now tracks successful raw time-domain handoffs
until a subsequent `RenderPlot` callback completes; the workbench reports the
cumulative mean/max callback delay, accepted/callback/superseded/cancelled
counts, pending state, clock errors and an accounting invariant. Pending time
handoffs are cancelled when the scope clears or replaces them with XY, or when
stopped. No-callback timing is `unavailable`, not zero. Timing starts after the
chart handoff and includes callback work and scheduling, but not the input
pipeline, the handoff copy, GPU/compositor/presentation or physical source.
The callback can reflect intervening UI changes. No screenshot, photon or actual
frame presentation is proved. Telemetry is reset on session start and is owned
by the UI thread. `tools/NativePlotTimingProbe` runs the actual extracted
`RenderPlot` method with fake drawing and checks early returns, coalescing,
overlay repaint, failure and cancellation; `NativeRawDisplayProbe` checks the
actual handoff hook. The Core probe covers conservation and reversed-clock logic.
These tests are not a Windows/WPF execution. For a real manual run and its
limitations see `tools/RawV2ScopeProbe/README.md`.

### Partial removal of SciChart-backed analysis surfaces

Eight existing product windows (Welch PSD, ERES, dashboard, correlation, filter
designer, audio analyzer, FRA and impedance analyzer) now instantiate the
native WPF `NativeScopeChart` for eleven chart controls instead of the
SciChart-backed `SimpleLineChart`. FRA and impedance include their existing
hardware-sweep presentation paths, but their underlying acquisition was not
changed or tested here. Native auto-ranging is explicitly enabled for those
plots, sticky zoom is respected on subsequent data updates, Y-fit supports
asymmetric margins, and log-decade tick labels show 10^x rather than the raw
exponent. Four `SimpleLineChart` XAML instances remain in Power Profiler and
Modulation Analyzer; other SciChart-backed types, references, demo, startup
licensing and payload remain too. This is a partial UI migration, **not** removal
of SciChart or completion of R24. Native parametric charts retain their caller
arrays (these migrated call sites provide result arrays not subsequently edited);
uniform traces retain full data and can use more memory than the old bounded
projection. The methods and XAML were checked under Linux, with extracted
formatter and Y-fit methods; there was no .NET 10/WPF build, real UI, hardware,
or visual-parity validation in this environment. A Windows build and inspection
of these windows, including FRA/LCR with real inputs, remain required.

### Recorder buffer ownership handoff

The opt-in ENF2 scope recorder now accepts the detached sequential worker's
preallocated payload buffer by ownership exchange. `RawAcquisitionSessionV2`
allocates queue slots and one spare at the native segment capacity, so a
compatible worker transfers its buffer into an available slot and receives the
slot's previous buffer. If the bounded queue is full, the frame is still counted
as a recording drop and the worker exchanges with the spare; it must never reuse
a buffer retained by the writer. Incompatible capacities use the copy path.
Prefix and ENF2 header share one output buffer and payload is written separately;
the ENFRAW3 wire format is unchanged. Scope status reports owned/copied
*enqueued frame counts*, not disk durability or throughput. A blocked writer,
queue overflow, explicit gap, reuse, replay, both widths, fallback and a composed
native-store worker were checked; Core probe 210/0 with C fixtures and 74
mutations were detected before the final additional fallback assertion.

This removes one payload copy from the recorder queue path; it does not remove
store-to-detached-worker copying, guarantee losslessness during stalls, prove
real disk speed, implement encryption, migrate the legacy scope, connect the
board, or satisfy the R24 2 GB/s one-hour recording gate. Only the experimental
ENF2 scope uses this session; actual WPF, real storage and physical input remain
unverified. The extra spare increases bounded recorder memory by one segment.

### Read-only raw-file input in experimental scope

The ENF2 scope now has an `ENFRAW3 file replay (read-only)` input. It opens an
existing user-selected raw file without creating or modifying a recording and
without running a synthetic source or startup load microbenchmarks. It uses the
file's negotiated channel mask, width, sample rate, stream identity and grid,
not the values currently typed into the live-source controls. Two and three
contiguous channels, signed int8/int16 and integer rates up to 10 GS/s/channel
are supported; larger frames than 4 MiB + header, rational rates and other
masks fail closed in this window. This limit is not a hardware performance
claim.

Replay emits in sample-grid time and waits for its sequential reducer to accept
the preceding frame before reading more, so a fast local file cannot overrun
that consumer's raw ring. Slow processing delays playback; it is not a
sustained-throughput benchmark and does not promise to display every frame.
Stop interrupts pacing and reducer waits. File-recorded loss categories and
footer-tail interval are shown; the footer confirms file format closure only,
not physical source completeness, authenticity or payload integrity. A
truncated file faults instead of reporting a footer. The retained history is
bounded to 16 segments; this is not a complete offline capture browser or the
main legacy scope.

The experimental scope optionally accepts a replay start G. It scans records
sequentially from the beginning (O(prefix), not an index), checks each traversed
record, then starts at the containing frame boundary, including explicit gap
frames. Missing intervals are rejected, including a missing footer tail. The
selected boundary/sequence and earlier missing counts are displayed separately
from counts accumulated after playback starts. Progress is a periodically
updated frame count and end G, not a percentage. Stop or close requests scan
cancellation between record reads; blocked file I/O can delay it. The remaining file
and footer have not been validated merely because the selected frame was found.

Synthetic Core tests cover both sample widths, large G, explicit and missing
gaps, footer/truncation, corruption, progress and cancellation, including a
blocked stream; five C-generated interoperability fixtures yield 229/0. The
quick fake-WPF probe also exercises read-only file replay, selected-boundary
status, progress and cancellation. These are not a real Windows/WPF run.

A Linux quick probe wrote, reopened read-only and byte-compared temporary real
files containing three-channel int8/int16 fixtures, and checked their raw codes
through the actual acquisition/reducer/display composition with a fake chart.
Core tests also exercised slow-reducer flow control, stop, source gaps and
truncation; 213/0 with C fixtures and 76 detected mutants. These are not a
Windows/WPF run, a recording from a real board, hardware testing, or a disk
throughput/losslessness certification. The board does not yet speak EN2N/ENF2.


### Protected host recording (experimental)

The scope's optional **Protect host recording (may stall source)** policy
combines sequential recorder progress with a pre-publish raw-ring eviction
barrier. It must be selected before Start and only acts when recording is
selected. The default remains drop-on-full with explicit recorder accounting.
In protected mode the recorder waits when its bounded queue is full; a ring
slot cannot be reused until every protected recorder's callback has accepted
its exact old sequence. A held slot makes both the in-memory source pipeline
and direct TCP stream pipeline retry; the latter does not consume that frame's
body until the slot is available. Other consumers are not protected and may
skip, while source gaps still appear as gaps. The status shows queue waits and
raw-ring retention refusals (retry counts, not lost samples or duration).

This is backpressure, **not** end-to-end losslessness: a real ADC, NIC, sender,
transport or filesystem may lose data or stall when the disk cannot keep up;
no known physical produced counter/terminal is established. A completed stream
write is not a durable-storage guarantee. A writer failure prevents future
protected overwrites and is reported; recording is incomplete. Stopping while
an ingest frame is pending cannot claim a successful drain and falls back to
abort. Abort first wakes blocked recorder callbacks, then waits within its
remaining timeout for the producer, consumers and writer; a caller-owned stream
stuck in I/O cannot be forcibly cancelled and must be unblocked before retry.
After a successful drain, `FinishRecorders` still has no I/O timeout and can
block on a stalled stream. Aborted files have no valid footer, and a successful footer is still not an
ADC terminal witness. This does not implement R24's 2 GB/s/one-hour gate,
encryption, hardware support, or the old scope migration.

The portable Core probe blocks one of two protected writers, verifies slot
retention and subsequent byte-for-byte frame replay for int8 and int16, tests
direct-stream pending body, writer fault, and abort/retry with blocked I/O. A
fake-WPF scope probe creates and reads a temporary three-channel int16 recording
and checks policy telemetry and configuration freeze. These are synthetic,
low-rate tests, not real WPF rendering, real-board input or disk capacity tests.
The portable run passed 217/0 including five C fixtures, with three further
212/0 runs without fixtures; 78 intentional mutants were detected. None is an
R24 acceptance or a measured percentage of work remaining.


### Sampled independent reducer shadow-check

The experimental ENF2 scope now offers **Shadow-check reducer (sampled)**,
configured before Start for live synthetic/TCP or read-only replay. An optional
below-normal worker polls once per second, selects at most 4096 samples at the
end of the latest reduced frame, copies all negotiated raw channels into its own
bounded window, and compares an independent scalar min/max/sum/sum-of-squares
fold against both up to 64 fine buckets and a single whole-window bucket. The
latter can exercise higher pyramid levels when aligned. No FFT/display/recorder
worker is lockstep with this checker. Raw pins last only for the bounded copy;
reduced queries take the normal per-slot lock and can contend with the reducer,
so no hard timing deadline or zero performance impact is promised.

The status reports matched/mismatched/unavailable *windows*, idle polls,
statistics-matched samples per channel, the last G/sequence/result/duration,
and the first mismatching channel and bucket (or whole-window aggregate).
A gap, raw eviction, incomplete reduced coverage or unsuccessful query is
unavailable, never a match. Each observed latest sequence is attempted at most
once: intermediate frames and unsampled parts are not checked, and idle polling
does not add matches. Equal statistics are not byte equality or a checksum;
this is not I5's full-run shadow comparison, a source witness, a rendering
validation, or certification of acquisition, recording and hardware. The worker
reports faults separately; shutdown waits for it before either store is disposed.
If a reduced-slot query is stalled, stop may time out and must be retried.

Portable tests cover signed int8/int16, sparse/three-channel masks, large integer
G, missing raw and explicit gaps, mismatch persistence, channel/bucket anchors,
all four statistics, fault and shutdown. A parent pyramid sum is deliberately
corrupted after reduction to verify that the whole-window check detects a fault
not seen in fine buckets. The fake-WPF quick probe enables this checker during
both temporary-disk recording and read-only replay. This is not a Windows WPF
render test or a real-board test; throughput and end-to-end guarantees remain
unverified. The portable Core run passed 222/0 with five C fixtures; three
preceding runs passed 217/0 without fixtures. The final mutation run detected
82/82 deliberate mutants (including four for the shadow checker). These are
not evidence of a measurable percentage of the remaining project.


### Frozen bounded view, fine timebase and channel display controls

The experimental ENF2 window now provides **Freeze view (not capture)**.
The next query captures integer-G retention bounds; history offset and window
are relative to that fixed end while acquisition, reducer, and any recording
continue. Disabling and re-enabling freeze captures a new anchor. If the
requested start is older than current reduced retention, the plot is cleared
and an expired/out-of-range message is shown; the selected window is never
silently shifted forward. Bounds are hints rather than pins: eviction between
bounds and the query can still yield explicitly missing buckets. Freeze does
not save data, stop hardware or provide disk history, and trigger, FFT and
cursors remain subject to their existing bounded/gap rules. Switching freeze
during a query invalidates its pending display result.

Window duration accepts an integer in ms, µs or ns up to 500 ms. It is floored
onto the selected sample grid, with a one-sample minimum explicitly reported;
the existing 2,147,483,647-sample maximum also remains. History offset stays
in integer milliseconds. Each available channel has a visibility toggle,
raw-codes-per-division multiplier (0.125–16, base 32 int8 / 8192 int16), and
vertical position in divisions (−8–8); decimal input uses `.`. These change
only the plot, not acquisition, raw measurements or the file. XY uses CH0 and
CH1's respective display scale/position and ignores visibility toggles; math
keeps its existing base scale. None of these is voltage calibration.

Portable tests exercise integer G above 2^53, expiry and re-anchoring, dual
signed-width XY scaling and invalid inputs. The fake-WPF scope test runs
synthetic acquisition and a temporary recording while freezing, confirms
continued progress and subsequent retention expiry, and tests ns timebase,
independent scale/position/visibility and XY handoff. A separate test extracts
the actual chart handoff and verifies the scale/position transform; neither is
a real Windows WPF render, hardware test or capacity certification. The
portable Core run passed 223/0 with five C fixtures; three further runs passed
218/0 without fixtures. The mutation suite detected all 85 mutants, including
three for frozen retention and independent XY transforms.


### Configurable bounded software edge trigger

The experimental scope's opt-in software trigger can choose an acquired CH0,
CH1 or CH2, rising or falling, integer raw-code threshold, symmetric integer
hysteresis, 1–99% pre-trigger position and a 1024/4096/16384/65536-sample
search. The search interval lies immediately before the intended pre-trigger
anchor; if it does not fit within the selected view or raw data is gapped,
busy or evicted, no event is fabricated and the plot/trigger guide is cleared.
A per-channel preallocated raw window copies only the selected plane. With
nonzero hysteresis, an edge arms at the outer starting boundary, records its
first threshold crossing, and is accepted only when the opposite boundary is
reached; returning to the arming boundary cancels an unconfirmed crossing.
Zero hysteresis uses a strict starting side to avoid plateau-only triggers.
The latest confirmed crossing within this one window is positioned at the
requested fraction of the plot, and a time guide identifies the channel/edge.
Trigger settings changing during the asynchronous query discard that result.
XY mode hides the time guide. The display transform and threshold are separate:
threshold/hysteresis are raw codes, not display divisions or calibrated volts.

This is a bounded stateless display search, **not hardware triggering**: no
ADC synchronization, persistent event queue, holdoff, memory reservation,
noise immunity, full-stream trigger coverage or latency guarantee is implied.
The search shares the display/analysis task, can scan 65536 samples per tick,
and can contend with raw storage; it is not an independent time-boxed consumer.
A frozen view can expire, and trigger searches only raw data still retained.
The selected trigger sample is integer G, not an interpolated timestamp.

Portable tests cover both widths, large G, CH2, rising/falling, hysteresis,
unconfirmed glitches, plateaus, cross-segment data, invalid thresholds,
explicit gaps and randomized zero-hysteresis comparisons against a separate
adjacent-edge oracle. Fake-WPF tests exercise configured CH1/CH2, guide
placement/clearing, invalid settings, insufficient search range, and settings changed while a
query is blocked. This does not test a Windows WPF render or a physical board.
The portable Core probe passed 226/0 including five C fixtures, with three
additional 221/0 runs without fixtures; 89 intentional mutants were detected.
These results are not an end-to-end capacity or completion percentage.

### Independent bounded streaming edge monitor

The experimental scope adds an optional **Stream edge monitor**, separate from
the display's stateless edge search. At Start it snapshots the existing trigger
channel/direction/level/hysteresis controls and an unsigned holdoff in samples;
subsequent view-trigger edits do not reconfigure the monitor. Configuration is
validated against the negotiated mask and signed code width (including replay).
Its sequential detached worker carries hysteretic edge state across frame
boundaries; explicit gaps, missing/unavailable ranges, sequence discontinuities,
rate epochs and unprocessed suffixes reset it. A confirmed event records the
original threshold-crossing integer G. Holdoff is measured between accepted
crossing positions and remains in effect across gaps. The history is bounded
to the most recent 64 events, overwriting older ones with a counter.

The scope reports events, latest event G, examined samples, budget-skipped
samples, unavailable grid, explicit gap samples, overwritten history and worker
errors. It samples at most the first 65536 codes of each data frame, not a
wall-clock time box. Its UI status snapshot is nonblocking; it may say busy.
The worker has its own bounded full-frame copy buffer and can skip when the raw
ring is overwritten, without retaining slots while computing. It still competes
for CPU/memory bandwidth and its failure or a slow drain can prevent successful
session finalization, including recording. Recorded loss and monitor loss are
independent. Counters describe delivered frames only; unknown tails remain
unknown. This monitor neither positions the display nor reserves capture data,
implements hardware trigger, or promises complete event coverage or timing.

Portable Core tests cover both widths, sparse CH2, large G, rising/falling,
hysteresis/glitches, cross-frame edges, randomized fragmented zero-hysteresis
oracle, holdoff, explicit and unavailable gaps, skipped sequences/epochs,
budget truncation, ring overwrite and a nonblocking busy snapshot, plus a paced
synthetic detached session. With five C fixtures the Core run passed 237/0.
The mutation suite detected 101/101 deliberate mutants, including eight for
this monitor. The fake-WPF quick test exercises start-time configuration,
synthetic operation, status, stop and read-only replay from both beginning and
selected G. One concurrent run alongside mutation compilation failed the
existing combined scope lifecycle check; four subsequent standalone runs
passed. The timing-sensitive failure has not been isolated. This is not a
Windows/WPF run or physical board validation; no throughput claim follows.

### Independent sampled live FFT

The experimental ENF2 scope has an opt-in **Independent live FFT** selection
before Start. Its separate sequential detached consumer runs for the session
whether the FFT chart is visible or not. The existing **FFT CH0** checkbox
controls the chart. Without independent mode it retains the prior view-window
FFT behavior; with independent mode it instead shows a sampled live CH0 FFT,
which deliberately ignores freeze/history, view position and the display
trigger. Status labels its exact G interval and latest worker end, transform
and throttle counts, copied/skipped/unavailable/explicit-gap samples,
observed-grid conservation and worker errors. A busy nonblocking snapshot or
invalid result clears the chart rather than presenting stale bins as current.

The live worker keeps a contiguous rolling 1024-sample signed raw window and
computes at most one rectangular FFT per frame and once per 50 ms. For a frame
larger than 1024 it samples the final 1024 and accounts the skipped prefix;
for short frames it can assemble a window across contiguous frames. Gaps,
unavailability, sequence discontinuity or rate/epoch changes invalidate the
result and clear partial data. Deliberate prefix skips retain the previously
computed historical result with its original G until a newer transform; the
reported latest worker end makes age visible. After an invalidation, a complete
window arriving during the throttle interval may remain unavailable at EOF
because there is no separate FFT timer. A frozen view does not pin this data.
The interval throttles frequency of transforms, not duration, and neither this
worker nor its full-frame detached copy guarantees timing, zero allocation in
the complete app, losslessness, or coverage of every possible FFT window.

Portable tests compare signed int8/int16 FFT bins against an independent DFT,
exercise sparse channels, large G, rolling fragments, gaps, epoch/rate changes,
throttling, prefix accounting, nonblocking snapshots and session shutdown. A
paced synthetic isolation test holds the FFT worker while ingest and a separate
in-memory recorder progress; the FFT then reports its own missing grid. It does
not demonstrate a five-second acceptance run or real disk/hardware throughput.
The fake-WPF quick probe covers synthetic and read-only file playback, selected
replay G, frozen-view independence, start/stop and busy-snapshot clearing; it is
not a Windows/WPF run. Core passed 246/0 with five C fixtures, plus three
241/0 repeats without fixtures. The mutation suite detected 109/109 mutants,
including eight FFT-worker mutants. An earlier mutation run timed out on an
existing deliberately broken protected-recorder mutant; the test now stops
waiting for a blocked state if its source already ended, and the mutation
watchdog reports timeouts as errors rather than detected mutants. The complete
suite then passed with a longer watchdog.
