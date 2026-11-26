# ENF2 experimental window fake-WPF probe

`run_linux.py` compiles the real experimental ENF2 window and V2 core with
minimal WPF stubs and .NET Core 3.1 test shims, then creates the actual synthetic
composition for 8- and 16-bit codes, including two and three channels. It waits for the detached reducer, invokes
the window's actual tick method and checks that pixel data reaches the stub
native chart. It also checks menu wiring and explicit new-file opt-in guards.
It is not a WPF or Windows build, render fidelity test, hardware session, or
capacity benchmark. The quick probe creates temporary recording files and deletes them afterward; it does not use the user's recordings.

Run using `--dotnet`, `--csc` and `--runtime-dir` paths to a .NET Core 3.1 SDK
and runtime. `tools/NativeRawDisplayProbe` and `tools/NativeEnvelopeGapProbe`
separately compile extracted methods from the actual native chart with fake
geometry/state; together these probes still cannot establish real WPF behavior.

The fake-WPF check also enables the native 1024-point raw CH0 FFT and verifies
that a spectrum is handed to the chart stub. It does not render or test the
real WPF chart or validate throughput.

The probe also selects unavailable history and invalid input and checks that
the native chart stubs are cleared rather than displaying stale samples.

The probe exercises the standalone synthetic TCP peer via real loopback
sockets into the actual window session for both sample widths, checking raw
counter codes and display. Its WPF side is still stubbed. Separately,
`tools/Enf2SyntheticPeer/run_linux.py` executes the actual peer as a subprocess
and checks handshake, frame bytes and rejection of an excessive rate.

The load runs request 10, 50, 100, 200, 1000 and 10000 MS/s/channel from the prebuilt
periodic source and report observed ingest and reducer unavailability while
invoking real window ticks. The fake chart performs no WPF drawing, so these
runs do not measure rendering FPS or GPU performance. Requested rates are not
asserted as guarantees; examine the observed rate and missing counts.

## Run the actual renderer on Windows

From the `OcsFFT_Solution` directory (not this Linux probe):

```powershell
dotnet run --project .\src\OcsFFT.App\OcsFFT.App.csproj -c Release
```

Open **ENF2 raw scope — experimental**, leave the default **Renderer load:
synthetic (no TCP)** selected, set **Samples/s/ch** to e.g. `10000000` and
press **Start**. After warmup, observe the measured ingest, WPF plot renders/s,
plot CPU max, query time, synthetic pace debt, reducer lag/unavailability and
visible missing samples. `Copy status` copies the displayed values. Try
`50000000` or `100000000` if the earlier run keeps up. Actual performance is
machine-specific; requested numbers are not proof of achieved throughput.
This directly exercises the application's `NativeScopeChart` control, but
the ENF2 workbench and synthetic pipeline are not the legacy main scope's
entire acquisition path. No TCP, ADC or recording is involved by default.

The fake-WPF probe also toggles synchronized raw XY and verifies a 10 ms
visible window. Frequency and duty are optional zero-crossing estimates based
on complete cycles; the 1024 raw samples must lie inside the visible window.

A gated stop test holds a display query open and verifies that Stop waits for
it before disposing the acquisition and reducer. This tests lifecycle ordering
with stubs, not a Windows dispatcher or real rendering.

The experimental view also provides a configurable bounded software edge trigger,
zero-edge phase estimate, numeric raw-code A/B cursor readouts, and CH0±CH1
curve over the final 1024 samples. These are deliberately limited: the display
trigger searches 1024–65536 contiguous samples at the chosen position; numeric cursors
have no draggable lines and do not check intervening gaps; math does not cover
the entire visible history; phase requires stable complete cycles. The tests
exercise fake-WPF wiring, not real render fidelity or real hardware.

`Copy reducer ranges` copies the bounded reducer-unavailable journal and the
number of overwritten journal records to the clipboard. A range may represent
an upstream gap, an eviction, or consumer skipping; it is not a display-only
loss classification. The status also reports coherent reducer and, when
explicitly enabled, recorder grid accounting. Stream writes are not disk
persistence. A compatible reducer uses managed buffer exchange to avoid one
copy after the native-store handoff; the native-store copy remains.

The experimental workbench has a **Channels** selector for two or three
channels, including local renderer load and a matching EN2N channel-mask
request. CH2 is rendered only in time mode; the configurable edge trigger can
select CH0, CH1 or CH2, whereas XY, phase and math use CH0/CH1. The bundled synthetic TCP peer accepts only two channels. The load
probe includes a roughly 10-second, three-channel 100 MS/s/channel synthetic
run and an ingest-to-fake-chart grid-lag proxy. The proxy divides sampled G
lag by the requested rate; polling delay, pacing debt and skipped data limit
its interpretation. No actual WPF latency, GPU presentation, ADC or
lossless sustained operation is proven by the probe.

The startup status contains `PYRAMID_MICRO`: an isolated hot-reuse measurement
of a managed copy followed by the real multi-channel frame-local pyramid. It
reports the selected channel count, worker count and payload size. Its 1.5×
comparison is only for that stage; native ingest, actual UI, storage and
end-to-end capacity are explicitly unverified. Startup now runs three bounded
one-second microbenchmarks before the session, with no files or TCP in those
measurements.

### Windows plot-callback timing

While the experimental window is running in time mode, **Copy status** also
reports `raw handoff→plot callback end`. These are cumulative per session:
accepted successful raw envelope handoffs, completed later plot callbacks,
superseded pending handoffs, explicitly cancelled pending handoffs, and a
pending flag. `accepted = callbacks + superseded + cancelled + pending` should
hold. Mean/max use valid monotonic-clock samples only and read `unavailable`
until one completes. Returning to XY, an unavailable window, invalid input or
stopping cancels an outstanding time-mode handoff. A minimized/occluded window
may not receive callbacks and can show pending/superseded updates. Wait at least
10 seconds before copying status, and report window size, channel count, format,
rate and enabled analysis options with the result.

The interval starts *after* raw buckets have been copied into the chart and
ends at the end of its next successful `RenderPlot` callback. It includes UI
scheduling and that callback's CPU work, but excludes acquisition, reducer and
chart handoff copy. Other UI changes may occur before the callback. It is NOT
an individual-frame display guarantee, composition/GPU present time or
ADC-to-screen latency. Fake-WPF tests must show zero callbacks and unavailable
timing; `tools/NativePlotTimingProbe` executes the actual callback method against
fake drawing to test instrumentation control flow, not real WPF rendering.

For a low-rate wiring check without the high-rate load runs or TCP peer, pass
`--quick` to `run_linux.py`. This still uses fake WPF and synthetic data, not a
Windows render or hardware test. The experimental status reports recorder
`owned/copied frames` actually enqueued; queue-full dropped frames do not count
as enqueued, and a successful stream write is not proof of disk durability.

The `--quick` probe now also creates small temporary ENFRAW3 files, reads them
through the scope's **read-only replay** input and checks three-channel raw
codes and unchanged file bytes. These files are generated fixtures; this is
real filesystem I/O but neither a hardware acquisition nor a real WPF render.
The files are deleted after the test. In the Windows window choose **ENFRAW3
file replay (read-only)** and an existing compatible file; the session uses its
metadata rather than the format/rate selectors, skips synthetic startup
benchmarks, and does not enable recording. File contents are not authenticated.
