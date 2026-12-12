# AC band curves and sampled trace diagnostics

## Delivered source path

The band campaign now retains its captured report for an actual owned WPF curve
window, opened through **Show band curves / phase / delay diagnostics**. It does
not create new solves, change the circuit, or turn response interpolation into a
solver result. Schema remains 24. This is not full-project acceptance.

`AcTraceDiagnostics` in Core computes bounded diagnostics from an existing
`AcBandRun`. `AcBandPlotWindow` in App draws actual sampled curves and pointwise
envelopes, offers sample/quantity selection and exports trace diagnostics together
with the full original band report. No plotting dependency or browser service.

## What the window shows

- Typical baseline or any individually identified uncertainty sample, with
  complete/partial status and sampled mask status in the selector.
- Magnitude in volts, unwrapped phase in radians, or secant group delay in seconds.
- A logarithmic frequency axis with linear ordinate and actual units/tick labels.
- Cyan sampled points and visual connectors. Connectors break at refusals; phase
  and delay also break at configured near-zero magnitude gaps/unwrap segments.
- Optional shaded **pointwise** successful-sample min/max on magnitude only. It is
  not a realizable sample or a simultaneous confidence band. No envelope is drawn
  through frequencies where all samples refused.
- Amber user voltage mask on magnitude only. The mask is the declared linear-Hz
  model evaluated at grid points; displayed straight screen connectors are guides,
  not an extra response solve or a claim of continuous-band compliance.
- Hover snaps to the nearest actual log-frequency sample, showing exact solved
  complex output, magnitude, phase/delay or refusal and qualification. A vertical
  guide identifies the actual sample; no interpolated hover response is invented.
- Diagnostic text with observed peak, crossing brackets and interpretation limits.

Phase floor is editable in volts (default 1e-12) and must be finite/nonnegative.
Apply floor recomputes diagnostics only, not the circuit. Invalid input retains
and explicitly identifies the previous accepted trace/floor. Exports correspond
to that accepted diagnostic state. An extreme unrepresentable ordinate range is
refused for plotting while data remain available through the CSV report.

The owned window reuses the captured campaign, not mutable live simulation state.
Runtime invalidation closes it, clears the captured report and band CSV. Starting
another analysis or changing the circuit therefore cannot leave an old chart
silently presented as a fresh circuit result. Multiple open copies are prevented;
the existing window is activated instead. Export I/O failures are shown.

## Phase and group delay semantics

Accepted finite complex samples strictly above phase floor participate in unwrap.
The nearest-turn algorithm adjusts adjacent atan2 differences into [-pi,pi]. It
cannot detect an actual phase change exceeding pi between samples. A displayed
large-step warning is a heuristic only, not proof smaller steps are unaliased.
Refusal or a magnitude at/below floor starts a new segment: its absolute multiple
of 2 pi relative to previous segments is unknown. Magnitude zero remains a valid
magnitude, not a meaningful phase measurement.

Delay is -delta(unwrapped phase)/(2*pi*delta frequency in Hz). Interior points use
a two-neighbor secant on the actual possibly nonuniform Hz grid; endpoints use
one-sided secants. This is not a higher-order nonuniform-grid derivative formula,
not an exact group delay and not a causality/passivity test. Isolated phase points
have undefined delay. Negative secants are retained rather than clipped to an
invented nonnegative value. Undefined values export as `undefined`, not zero.

## Sampled peak and half-power semantics

The largest accepted magnitude is the **observed grid peak**. Ties retain the
first/lowest-frequency point. Partial curves are explicitly qualified. A band-edge
peak does not establish a resonance. No adaptive peak optimization is performed.

Half-power magnitude means this observed magnitude divided by sqrt(2). It is a
relative voltage threshold, not a claim about absolute dissipated power or
insertion loss into specified terminations. Adjacent accepted samples bracket
crossings. Their estimates linearly interpolate magnitude versus log frequency.
Exact endpoint hits retain exact frequency values and are not double-counted;
an isolated exact-threshold touch is not promoted to a rising/falling crossing.
A threshold plateau is inherently ambiguous and these finite samples do not
establish a unique physical crossing. All brackets remain exported for review.

The reported lower/upper pair uses the nearest rising/falling threshold witnesses
around the observed peak within its contiguous accepted-magnitude segment. Crossings
across refused gaps are not used. Both sides are required for width and observed
peak frequency / estimated width. That ratio is labelled a sampled estimate, not
a certified circuit Q; multimode/plateau responses need independent interpretation.
Zero response, absent crossing or missing side remains undefined.

## Resource and export limits

Diagnostics accept 2..641 finite strictly increasing frequencies; inconsistent
response frequency fields and nonfinite complex data are refused. No expensive
solver calls occur in hover, redraw or floor application. The chart renders one
selected curve, not every sample simultaneously; resize and quantity changes
rebuild bounded drawing primitives. The original campaign cell/work limits apply.

Selected-trace CSV includes the complete original report (assignments, source map,
mask, all responses and failures), then diagnostic metadata, phase floor, estimated
crossings/width/ratio, per-point segment, phase/delay and qualifications. Numbers
are invariant culture; text is quoted and spreadsheet formula prefixes escaped.
This remains a multi-section CSV, not one rectangular table.

## Registered tests, not executed

`AcTraceDiagnosticsTests` is registered in SelfTestHost:

- known pure-delay samples across an atan2 branch on a nonuniform frequency grid;
- gap and exact-null segmentation without invented phase/delay bridges;
- exact half-power hits without duplicate crossings, and declared log-frequency
  interpolation for between-grid crossings;
- band-edge maximum, refused-gap width refusal, and zero-response undefined values;
- non-increasing frequency/nonfinite floor refusal and qualified export.

Source checks only: changed C# syntax parsing, member/definite-assignment scans,
XAML XML/name/handler checks and diff whitespace checks. No build, CI, executable
test, Windows visual/input acceptance, runtime numerical proof or performance test.
The actual chart layout and interaction still require the user's integrated Windows
run. No standalone Linux/browser preview is substituted for the WPF application.

## Remaining original scope

Continuous/adaptive frequency guarantees, calibrated material losses/hysteresis,
semiconductor charge/recovery/avalanche, general uncertainty interactions, thermal/
equipment coupling, persisted mechanical route application, exact PCB geometry,
full graphics/reference review and integrated Windows acceptance remain open.
