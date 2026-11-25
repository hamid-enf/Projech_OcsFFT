# Native Chart Lab probes

The optional LA filtered-record visible-slice adapter is described in
[`docs/NATIVE_LOGIC_SPI_R485_2026-11-02.md`](../../docs/NATIVE_LOGIC_SPI_R485_2026-11-02.md).
Its actual per-sample/edge/seam logic, fake UI and targeted compilable mutants
are included here; they are not real WPF or physical timing validation.

These probes do not connect to the board and do not alter SciChart. The current
2D gesture tests exercise left-drag X/Y pan, anchored right-drag independent
X/Y zoom, bounded blank space, double-click fit and cancellation. Multi-lane
tests distinguish row-window navigation from 0/1 levels, including one or
zero visible lanes, and test hit edges. X-only and 2D navigation share axis
math and fit-relative bounds rather than retaining an unused legacy path.
Dashed A/B time and C/D value cursors are position-only; digital edge snap
accepts only actual adjacent finite transitions within 12 WPF DIPs and never
bridges a gap or break. Random oracles cover anchors, lane windows and edges.
No cursor result is a sample-exact signal measurement. Fake WPF has no real
layout, DPI, mouse routing, clipping or rendering implementation.

The pure
probe executes the actual immutable trace, clipping, navigation, synthetic
fixtures and workbench registry. The fake-WPF probe executes the actual lab
window and event/render handlers with *fake* WPF types; it is not real WPF.
It covers clean/test fixtures, explicit navigation buttons, click versus drag,
wheel, pointer-only coordinates, lost capture, resize and visible build ID.
The multi-series tests also cover immutable bounded documents, time-domain
union, selected/empty masks, independent gap-aware projections, late-layer
failure, two-color analog overlays, 16 synthetic digital lanes, bank selection
without refitting, matching draw-command rows/colors and pointer provenance.
The real `BuildInfo.cs` is linked into the stub and WPF metadata probes.
The dense-analog cases cover immutable input (up to 262144 samples), exact
min/max of finite in-view samples, conservative masking of all buckets that
touch a gap, and an independent brute-force interval oracle. The renderer
switches to clipped original adjacent segments below the detail limit; a
precision refusal is labelled instead of creating a line. Axis tests include
tiny spans, large offsets, overlap-aware labels and hit-test gutters. Range
buckets can hide finite samples and peaks near a gap; detail can show original
points in point mode, whereas line-only mode cannot show an isolated point.
Neither view is a measurement, and this synthetic lab is not acquisition or a benchmark.

Persistence tests cover 16 retained immutable sweeps, host-time decay, gaps,
weighted cells, cell selection and original points from the latest sweep. The
300-grid oracle checks weights, masks and overlay points independently; the
fake timer tests delayed ticks and queued callbacks after stop or fixture exit,
hold, clear, navigation and draw order; it does not model a real dispatcher.
The overlay does not fade, gap masks may hide valid samples, and all data is
synthetic. See [`docs/CHART_LAB_PERSISTENCE_2026-10-31.md`](../../docs/CHART_LAB_PERSISTENCE_2026-10-31.md).

Editor tests cover the synthetic 257-sample fixture, nearest-sample selection,
transactional pencil previews, a 16-stroke undo/redo history, display-only
affine/invert transform with inverse pencil, and a dashed original-baseline
comparison of committed raw sample bits. The history baseline remains separate
when old undo states are evicted. Gaps/seams are preserved; the baseline is a
line overlay, so isolated baseline samples are not drawn as points. These are
not the production editor, DAC output, hardware data or real WPF rendering.
The independent randomized oracles cover selection, paint, history, transforms,
and baseline counts; fake-WPF tests exercise actual control handlers only.
The chart now also processes a distinct button-up coordinate if the final move
was coalesced: two-axis pan/zoom, digital row zoom, cursor snap, and synthetic
editor strokes share the same press-time gesture calculation. A release outside
the editor still cancels, and a final segment across a gap is refused rather
than joining it. Before the change the fake suite was **1125/5**; afterward it
was **1134/0** with **4/4** targeted compilable mutants caught. This does not
prove actual WPF event delivery, rendering, or acquisition integrity. Run those
mutants with `mutation_probe.py ... --contains 'release 489'` using the tooling
below.

A subsequent fake-WPF check reproduces three reentrant callback failures and
verifies that cancelling/restarting capture during pointer, viewport, release,
DRAW, or simulated lost-capture notifications cannot consume a newer gesture
or apply an old draft to a new editor document. The extended suite is **1141/0**;
five targeted, compilable mutants are caught **5/5** with
`mutation_probe.py ... --contains 'reentrant 490'`. The lost-capture callback is
simulated by the stub; actual routed-event behavior and rendering on Windows
remain untested.
See [`docs/CHART_LAB_EDITOR_2026-10-31.md`](../../docs/CHART_LAB_EDITOR_2026-10-31.md).

R282.521 strengthens release ownership during synchronous lost-capture
callbacks. A cancellation advances the gesture token even after the old press
is cleared; the finishing release accepts only its own token and unchanged
X/Y view/document/editor. The fake callback reproduces mode toggle, gutter,
fit, wheel and click relayout; Y-only and document republication use private
methods through reflection as synthetic future-callback models. A border-only
change still permits a legitimate stroke. The same extended stub fixture was
**1156/6** on R520 and **1162/0** after the fix; four new and five existing
compilable reentrancy mutants were rejected by their named assertions. Run
`mutation_probe.py ... --contains 'release context 521'` and `'reentrant 490'`.
This is not real WPF routed-event delivery, DPI, Windows, or board evidence.

R282.493 adds viewport-aware digital cursor edge snapping. A fake-WPF zoom
exposed two edges just outside the visible interval attracting the cursor
(baseline **1151/2**, fixed **1153/0**); exact boundary edges remain eligible.
The independent full-scan oracle checks 20,000 random windows; three compilable
mutants are caught by `mutation_probe.py ... --contains 'digital viewport 493'`.
`tools/NativeEdgeSearchProbe/run_linux.py` runs the numerical oracle. These do
not exercise actual WPF rendering or physical acquisition. SciChart is retained.

On a machine with the .NET 10 SDK:

```powershell
dotnet run --project tools\NativeChartProbe -c Release
dotnet run --project tools\NativeChartWpfStubProbe -c Release
python tools\NativeChartProbe\check_integration.py
python tools\NativeChartProbe\test_integration_guards.py
```

The WPF reference type-check and optional Linux/.NET Core 3.1 runner need
explicit local tooling and a scratch directory outside the checkout. See
[`docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md).
`mutation_probe.py` generates temporary mutant source files and requires each
mutant to compile and then fail a named probe assertion; it never edits product
files. The static guard and probes do **not** replace a Windows solution build,
interactive WPF verification, or a comparison with SciChart.
