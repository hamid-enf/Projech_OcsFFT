# The DigitalLaneChart replacement contract

**R676.** Every number below is measured from the call sites, not estimated
from reading the vendor control.

> ## R677 — THE DIGITAL OUTPUT WINDOW IS DONE
>
> The survey below is unchanged and still describes the vendor control.
> What changed is that **the first window named by it has been taken.**
>
> `DigitalScopeWindow` — the rack, servo, DC and stepper previews, plus
> the encoder — now instantiates **`NativeDigitalLaneChart`**, an adapter
> over `NativeChartSurface` that declares the exact **24 members** this
> document measured. The window's code-behind was not touched: only the
> type in the XAML changed.
>
> The two options the owner named by hand are engine geometry now, in
> `NativeLaneMarks.cs`, and they keep the vendor's own numbers so a view
> saved against the old chart restores to the same picture:
>
> | option | vendor | ours |
> |---|---|---|
> | centre dashed lines (loop marks) | `VerticalLineAnnotation` each, dash `{2,4}`, `#66C8C8C8`, 1.0 | same dash/colour/width, **plus thinning**: marks closer than 6 px decimate by a whole stride, capped at 256 per frame, and the stride is published |
> | end / stop marker | line dash `{4,3}` `#F04A4A` 1.5 + `BoxAnnotation` `#2AF04A4A` + `TextAnnotation` | identical, computed per frame; no retained annotation objects |
> | no-data pad | `NoDataPadFraction = 0.06` | `NativeLaneMarks.NoDataPadFraction = 0.06` |
> | view clamp | `ClampViewToData` | `NativeLaneMarks.ClampViewStart` |
>
> **Why thinning counts as "or better".** The vendor emits one annotation
> per loop boundary regardless of zoom, so a long design at a wide view
> stacks hundreds of lines in one pixel column and the plot goes grey.
> Ours draws a regular subset and **reports the stride** (`LoopMarkStride`,
> `LoopMarkCount`), so the chart can say *every 10th loop* rather than
> imply a density the screen cannot carry. An improvement that lied about
> what it drew would be worse than the vendor's honest wash.
>
> **Capabilities added to the engine to make the swap possible** — each
> was a real hole, found by writing the adapter against the engine rather
> than by reading it:
>
> * `NativeChartSurface.ZoomToTimeRange(start, end)` — the engine could
>   zoom by a factor and pan by a shift but could not be **told** a
>   window, so no saved view could be restored.
> * `NativeChartSurface.ClearProtocolGuides()` — `SetProtocolGuides`
>   throws on null, so "show the signal with no overlay" was reachable
>   only by rebuilding the document.
> * `FakeWpf.Color` gained an alpha channel and `FromArgb`, without which
>   a translucent fill could not even be expressed in the test harness.
>
> **What is NOT done, stated plainly.** `SetProtocolGuide` accepts a
> `CompiledProtocolPlan` and currently shows **no guides**: translating a
> plan into `NativeProtocolGuides` tuples is decode semantics, not chart
> geometry, and inventing that mapping would put confident wrong edges on
> screen. The adapter exposes `PendingGuidePlan` so the gap is observable
> instead of silent. `LogicAnalyzerWindow` (34 members) and
> `PatternOutWindow` (2) still use the vendor control — they are separate
> windows and separate rounds.

## 1. There is one chart class, and FOUR instances of it

The brief named two things to port: "the Encoder chart" and "the rack /
servo / DC / stepper chart". They are two instances of one control,
`DigitalLaneChart`:

```xml
<!-- DigitalScopeWindow.xaml -->
<charting:DigitalLaneChart x:Name="LaneChart" />                           <!-- 191, rack/motor preview -->
<charting:DigitalLaneChart x:Name="EncoderChart" Visibility="Collapsed" /> <!-- 199, encoder -->
```

But the same control is instantiated in **two more windows**, and one of
them is the heaviest user in the codebase:

| instance | window | members used |
|---|---|---|
| `LaneChart` | **DigitalScopeWindow** (rack / servo / DC / stepper) | 18 |
| `EncoderChart` | **DigitalScopeWindow** (encoder) | 16 |
| `LaneChart` | **LogicAnalyzerWindow** | **34** |
| `LaneChart` | **PatternOutWindow** | 2 |

> **Careful with greps here.** Three different windows each name their
> instance `LaneChart`. A tree-wide grep for `LaneChart\.` conflates all
> three and reports the Digital Output rack chart as using 42 members when
> it uses 18 — *a name-based census is satisfied by a stranger in another
> class*. The counts above are per-window.

## 2. The suspicion about the rack chart was roughly right

The brief expected the rack chart to be the thin one: 18 against the
encoder's 16, so they are close, with the rack slightly ahead. What the rack
chart uniquely brings is time markers (`AddTimeMarker`,
`TimeMarkerPosition`, `TimeMarkerMoved`, `RemoveTimeMarkers`), loop marks,
rail levels and `LatestSeconds`. The encoder uniquely brings the protocol
guide and the two zoom entry points.

## 3. The Digital Output contract — 24 members

Union of the two Digital Output instances. **This is what has to exist
before the vendor control can be dropped from that window:**

`AddTimeMarker` · `ClearAll` · `ClearLaneBadges` · `ClearProtocolGuide` ·
`CompactHiddenLanes` · `LatestSeconds` · `MaxViewSeconds` ·
`RemoveTimeMarkers` · `SetDataEnd` · `SetLaneBadge` · `SetLaneName` ·
`SetLaneRailLevels` · `SetLoopMarks` · `SetProtocolGuide` ·
`SetTimeAxisTitle` · `SetViewWindow` · `SetVisibleLanes` · `ShowCapture` ·
`TimeMarkerMoved` · `TimeMarkerPosition` · `TryGetViewWindow` ·
`Visibility` · `ZoomExtents` · `ZoomToTimeRange`

Of these, **12 are shared** by both Digital Output instances and are the
true day-one set: `ClearAll`, `ClearLaneBadges`, `CompactHiddenLanes`,
`MaxViewSeconds`, `SetDataEnd`, `SetLaneBadge`, `SetLaneName`,
`SetTimeAxisTitle`, `SetViewWindow`, `SetVisibleLanes`, `ShowCapture`,
`Visibility`.

## 4. Deleting the control costs 46 members, not 24

Replacing the chart **in the Digital Output window** needs 24. **Deleting
the class from the tree** needs the union over all four instances: **46**.
The extra 22 are owed to the Logic Analyzer and Pattern Out:

`AddMeasureRegion` · `AppendStream` · `BeginStream` · `ClearDecoderBands` ·
`ClearMeasureRegions` · `ClearTriggerMarker` · `DecoderBandClicked` ·
`LaneDisplayName` · `LaneNameOf` · `LastUserViewChangeWasPan` ·
`MeasureRegionChanged` · `PrepareLiveViewport` · `RemoveMeasureRegion` ·
`SetCaptureSegments` · `SetDecoderBands` · `SetDecoderGuideOptions` ·
`SetDecoderInstanceGuideOptions` · `SetLanePortGroup` · `SetLaneRailWidth` ·
`SetTriggerMarker` · `TryGetMeasureRegion` · `UserViewChanged`

That cluster is the live-streaming and measurement surface — `BeginStream` /
`AppendStream` / `PrepareLiveViewport`, measure regions, trigger markers,
decoder bands. It is the hardest third of the work and none of it is
visible from the Digital Output window.

**So "swap the chart in Digital Output" and "delete the vendor chart" are
different projects, 24 members apart.**

## 5. What the native engine has, and what the gap really is

The native engine is **603 public members over 37 files** and shares **zero
member names** with the 46. That number reads like "0 % done" and it is
misleading: the engine is not a half-finished copy of the control, it is a
*rendering engine* — projections, viewports, tick generators, hit-testing,
stroke batching. `DigitalLaneChart` is a *façade* over a chart library.

The missing piece is therefore **one adapter class** presenting those
members and driving the engine beneath, not 46 features. Most of the
behaviour exists already under a different name. Starting from the "zero of
46" reading would mean reimplementing lane rails and tick formatting that
are written and tested.

## 6. The decode ribbon — closed this round

The screenshot's headline feature: per decoded frame, a green-bordered
header naming the frame, a row of blue-bordered cells naming each byte,
green verticals at frame boundaries, blue ones between bytes.

The geometry already existed in `NativeDecodeRibbon.cs` (246 lines):
`Compute`, `TrySpan`, `TryCell`, `TryFrameEdge`, `TryByteEdge`,
`LabelWidth`, `BandFitsText`, `SnapHairline`. Fully documented, fully
mirrored — 16/16 laws green — and **the surface called two of its eight
entry points**. The ribbon had never been drawn.

Every law about it passed, because *a law evaluated on the model cannot fail
when the implementation is absent*. The purity law made it worse: it proved
the geometry runs without a screen, which is exactly the property a dead
file has in abundance.

Closed in R676 with:

* `NativeChartSurface.DrawDecodeRibbon` — the caller, wired into the
  foreground pass. Bytes are the `Bit`-shaped guides sharing the frame's
  `GroupId`; membership comes from the metadata, never inferred from
  overlapping time, because two decoders on one lane may legitimately
  overlap and guessing would attach a byte to the wrong frame.
* `ToggleDecodeRibbon` / `DecodeRibbonVisible`, shipping **OFF** — 207
  existing assertions pin the current plot contents, and switching a new
  annotation on by default would move them all at once.
* A `Ribbon: ON/OFF` button in the chart lab.
* `RibbonUiTests.cs` — renders the scene with the ribbon off and on and
  compares, because "the ribbon works" is also satisfied by one that
  computes beautifully and emits nothing.
* `check_r676_ribbon_has_a_caller` — enumerates the geometry's public entry
  points and requires a call site for **each**. Against the pre-R676 tree it
  reports 7 problems; against the current tree, none.

## 7. Suggested order for the rest

1. **The adapter** with the 12 shared members. Both Digital Output
   instances render.
2. **The remaining 12 Digital Output members.** `SetProtocolGuide` maps onto
   `SetProtocolGuides` plus the ribbon that now draws; `ZoomExtents` /
   `ZoomToTimeRange` onto `NativeViewport`.
3. **The 22 owed to Logic Analyzer and Pattern Out**, in three clusters:
   streaming, annotation, lane identity.
4. Only then delete the vendor control — and *delete* it rather than leave
   it in the tree, because a retired feature left in the tree gets wired
   back by accident.

## 8. What is NOT measured here

The **visual** surface. `DigitalLaneChart.xaml` is 109 lines and its
code-behind 4344, so a member census says nothing about brushes, hit-test
tolerances, gesture feel or animation. Those need a side-by-side render,
which needs a compiler this sandbox does not have.

## 9. R740 — the heatmap leg, and three holes it found

The Eye & Jitter lab held the last SciChart surface in a user-facing
analysis window. It was taken the same way the digital lane was: a façade
named `NativeHeatmapChart` in `Enf.OcsFFT.Charting.Views`, so
`EyeJitterWindow.xaml:77` and `ScalogramWindow.xaml:49` each changed **one
type name** and no code-behind moved. Thirteen call sites across the two
windows, all satisfied.

Writing the adapter found three holes in `NativeHeatmapSurface` that
reading it had not:

1. **No wheel zoom.** Left-drag pan, right-drag zoom and double-click fit
   were there; the wheel was not. Added pointer-anchored with 0.8 in /
   1.25 out, exact inverses, Shift = X only, Ctrl = Y only, suppressed
   mid-drag.
2. **No way to be told a window.** Pan and zoom by gesture existed, and
   `FitView` reached the data's own bounds, but a host could not SET a
   viewport — so a saved view could not be restored and headroom padding
   could not be applied. `SetViewport` validates through the same
   `NativeViewport.TryCreate` law as every other path.
3. **No gesture gate.** Handlers were wired unconditionally, so a
   display-only heatmap could not opt out. `InteractiveNavigation` is now
   a property, honoured by both the drag entry point and the wheel.

A fourth, caught only because the adapter was written rather than reasoned
about, is the one that mattered most:

4. **`NativeHeatmap`'s constructor refuses negative Y edges** unless
   `allowSignedY` is true. That default is correct for its original user,
   the spectrogram, where a frequency cannot be negative. The eye diagram's
   rows are **voltage**, centred on zero. A façade passing `false` throws
   on every eye update — and because the throw happened inside
   `SetData`, the lab would have shown a stale or blank plot with no error
   a user could see. The façade now passes `true` and the self-test proves
   both directions of the law.

### The pooling reduction

The engine validates at most **128 columns × 129 rows**. The eye is
**200 × 160**. Rather than raise a cap that exists for a reason, the
façade max-pools — **max, never mean**, because an eye diagram is a density
and the crossings are the signal; averaging turns a 99-hit crossing into a
25.5-hit smear. 200×160 halves exactly to **100×80**, which is reported in
`Pooling` rather than hidden.

The factor is one integer per axis, so the reduction is uniform and the
geometry it reports is truthful. The cost is a cliff — 129 rows pool by 2
even though 128 would have done — and that is the honest trade, since a
non-uniform factor would claim rows covering unequal spans of voltage. The
eye never meets the cliff.

### Two labels that were wrong on purpose in one case

The surface's tick labels were hardwired to seconds and hertz, which is
right for a spectrogram and wrong for a voltage axis: it would have
printed `-0.4 Hz` down the eye's Y axis. Labels now follow the unit in the
axis TITLE (`unitOf` reads the trailing parentheses), with the old
defaults kept when there is no title so existing users are untouched.
`SetAxisTicks(Plain)` is forwarded and honoured — the scalogram's Y axis is
a scale **index** and must not carry a physical suffix.

## 10. R741 — the lab behind the chart, and a lie it was telling

R740 swapped the eye lab's renderer. That answered "no SciChart in this
window" and nothing else. Auditing the window against the app's current
standard found three things wrong that had nothing to do with graphics.

### The buttons reported on a signal nobody had captured

`OnRunEyeAuditZ3` called
`RunBenchStandardAudit("EyeJitter", twin, fault, 2.0, 1.9)`.
`OnRunEyeAc2DualDirac` called
`RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0)` — a synthetic 2.8 ps RJ on
a 10 Gb/s link.

Neither read the waveform. A user who captured a 1 Mb/s PRBS eye and
pressed "IEEE 802.3 Audit" received a report naming two constants, and
`RunBenchStandardAudit` **files that report in the offline notebook under
the user's own run id**. The window then said "recorded to Offline Lab
Notebook", which was true and worthless: something was recorded, and it was
not about their signal.

Both buttons now read the stored `EyeResult` / `TieReport` /
`DualDiracReport` from the last successful build. `RequireMeasured` refuses
to run against nothing and says which button to press first;
`AuditProvenanceText` stays visible under the rail stating exactly what the
last audit ran on. The bathtub is built from the measured RJ and DJ rather
than from the synthetic pair.

The two arguments the audit wants are eye **height in volts** and eye
**width as a fraction of the unit interval**. Passing seconds instead would
still produce a plausible report, so the self-test pins the conversion —
including that the two numbers differ enough that a swap cannot pass.

### The chart could not be detached

Six windows use `DetachableHost` and this was not one of them. The chart is
now hosted there, following the R78 lesson recorded in `FftAnalyzerWindow`:
the element is declared **outside** the host and moved in from the
constructor, because one written inside the host in XAML belongs to the
control template and can neither be named nor handed back on redock.

### No way to take the numbers out

There was no export, no clipboard, no notebook view. All three now exist:
CSV (report rows, the per-edge TIE series, and the bathtub grid), a
clipboard copy, and a notebook reader over
`PhaseX1OfflineVaultAndNotebookEngine.GetRecordedRuns()` — the same store
the audit writes to, so it shows real history or says it is empty.

### Two bugs the work surfaced

* `OnBuild` never restored `AxisTickStyle.Si`. After viewing the AC2 bathtub
  (which sets both axes to Plain, because a normalised amplitude is not a
  quantity) a rebuilt eye kept the index formatter and drew an axis with no
  unit at all.
* The bathtub's self-test initially asserted the wrong direction: `log10 BER`
  is negative and *deeper is better*, so "less jitter opens the eye" means the
  number becomes **more** negative. The first version of the check passed only
  because both operands had saturated at the −16 floor. The helper now
  applies the same clamp the window does, and the pair used is chosen to stay
  off that floor so the assertion is not vacuous.

Eight new self-test assertions cover the audit inputs and the bathtub shape.
