# The DigitalLaneChart replacement contract

**R676.** Every number below is measured from the call sites, not estimated
from reading the vendor control.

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
