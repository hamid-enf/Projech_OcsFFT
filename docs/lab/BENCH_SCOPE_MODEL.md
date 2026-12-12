# Circuit Laboratory — integrated four-channel bench scope

## User feedback and replacement

The user accepted the revised PSU/generator and identified the ugly dark block
in front of the generator as the unfinished old scope. The decorative scope call
AND its generic renderer (including its synthetic waveform) are removed from the
cached workbench. There is one replacement scope in the dynamic instrument layer,
not a second model on top of the old one. The DMM/parts tray remain unchanged.

The replacement has a procedural light shell, stepped dark bezel, graticule LCD,
ventilation/feet, control knobs, four colour-banded BNCs, four actual probe tips and
four short ground straps/clips. LCD traces come only from an accepted Core frame;
otherwise it shows no acquisition/no trace. Per-column min/max rendering preserves
peaks while limiting texture drawing allocations. No commercial artwork was copied.

Click body/screen/knobs to open a compact in-workbench panel using the EXISTING
NativeScopeChart, not a second scope window or a new chart/physics engine. Channel
labels select that channel. Tip/clip/cable selection supports the existing click-
click and drag-release gestures, enlarged selection helpers, green/red destination
ring and Esc cancellation. All endpoints use actual board-local holes and follow
board movement/rotation. The ordinary jumper tool ignores invisible instrument
helpers when targeting a board. All require Windows visual/input acceptance.

## Authoritative ownership

- `Domain/BenchOscilloscope.cs`: immutable channel/acquisition settings, four probe
  endpoint pairs, explicit common bonding, occupancy/return-join warnings, hold and
  capture ownership, and fitting captured voltage ranges.
- `Domain/BenchScopeJson.cs` and LabProject schema11: settings/eight endpoints only.
  Captures, measurements and hold are deliberately NOT persisted as fresh data.
  v10 and earlier projects obtain an unplugged scope, not invented contacts/data.
- `BreadboardPhysicalNetworkBuilder`: scope contacts use the SAME finite cable,
  contact, distributed copper and rail-split network as other instruments. Common
  and AC input nodes are generated/pruned with the same reserved-node safeguards.
- `Solver/BenchScopeAcquisition.cs`: passive front-end stamps, existing DC/source
  run delegation, trigger window selection, immutable frame copies and statistics.
  There is no alternate transient solver or view-owned circuit equation.
- Existing `ProbeModel.LoadElements` provides each input's parallel R/C load;
  existing `GeneratorNetwork`/`DcSupplyNetwork`/MNA/Newton provide circuit answers.
- `LabScene3D.Scope`: presentation/hit identities only. View Scope partial handles
  forms/gestures and plots Core samples scaled into display division units.

## Electrical semantics — especially grounds

All FOUR ground clips/BNC returns are genuinely COMMON, joined by estimated
1 milliohm return links. They are NOT four differential or isolated inputs.
Connecting clips to different copper sections creates a real finite-resistance
short in the solved circuit. UI warning defaults to No before such a connection.
Bonding common to the circuit reference also requires explicit confirmation when
contacts already exist. No polarity/ground meaning is inferred from colour.

There is no hidden earth bond. Scope common is floating until the user attaches
one or more clips, or explicitly bonds it through 1 milliohm to an EXISTING circuit
reference. Any attached clip references all channels; a separate clip for each
channel is not required. Acquisition without a return is refused. This is a virtual
shared-common scope, not a hardware isolation/safety specification.

Each attached lead retains the builder's estimated 0.02 ohm resistance PLUS the
board's configured contact and copper resistance. Input-referred nominal models:

| Probe setting | Parallel input R | Parallel input C |
|---|---:|---:|
| ×1 | 1 Mohm | 100 pF |
| ×10 | 10 Mohm | 15 pF |

These are estimated, not calibrated manufacturer data. ×10 changes input loading;
recorded/displayed voltages are ALREADY input-referred, so multiplying those samples
by ten again would be wrong. Hidden/Visible-OFF channels still load the circuit.

- DC coupling connects the passive input directly to the tip socket.
- AC coupling inserts a REAL estimated 10 nF series capacitor before the input.
  It changes circuit dynamics/loading; it is not subtraction of the displayed mean.
- GND coupling disconnects the tip from the vertical input and displays zero at
  common. It does NOT short the circuit tip to ground. Physical clip joins remain.
- Front-end parameter validity guard is 1 mHz..100 kHz for AC/source use (DC is
  handled as the DC limit). It is a conservative MODEL boundary, not a bandwidth
  or calibration guarantee. No RF compensation/lead inductance/protection model.

## Acquisition and triggering

This is an OFFLINE simulated instrument, not a pretend real-time ADC stream.
Acquire applies the selected channel and acquisition fields, then requests an
existing circuit solution. Default 0.5 ms/div, 10 microsecond step, ten horizontal
and eight vertical divisions. Each source-driven acquisition requests a bounded
record twice the display window to find a complete pre/post-trigger frame.

If an enabled, fully attached generator channel exists, acquisition delegates to
GeneratorNetwork and the existing driven transient solver, including diode stamps
and dynamic histories. It retains the generator's frequency/sampling/storage/dense
work guards. It does NOT silently omit an attached DC supply: mixed PSU/generator
transient acquisition is still refused while ANY static-only PSU tip is attached.
Shorter windows/simpler networks may be needed for many simultaneously connected
channels. No automatic undersampling or truncated successful frame is allowed.

Without active generator outputs, the actual DC operating point (including supply
CV/CC/protection and scope loading) becomes a clearly marked FLAT DC SNAPSHOT.
It is not noise, a synthetic sine or a claim about startup/transient behavior.
Normal/Single cannot manufacture an edge in this static snapshot.

Rising/falling trigger, selected channel, level, Auto/Normal/Single and 0..90%
pretrigger are implemented in Core. Crossing time is interpolated between samples;
a complete window must exist. Data samples remain at the solver's original times
(no invented higher sample rate). Auto may show an explicitly untriggered complete
frame. Normal waits with no trace when there is no qualifying edge. Single accepts
one qualifying frame and holds it. Hold prevents auto-publication from subsequent
generator/step runs, not a background hardware acquisition loop. Electrical/settings
edits invalidate captures/hold; reopening a project never implies a fresh capture.

The normal generator Run and existing RC step publish their recorded scope input
samples to this instrument when contacts exist and hold is released. A record too
short for time/div is reported as short, not stretched into a fake waveform.

## Measurements / display

Mini chart and physical LCD use the same accepted frame; colours match channels.
V/div and vertical position are presentation transforms on input-referred samples,
not circuit mutations. Mini chart vertical units are configured divisions; clipping
is labelled, not silently autoscaled. Fit captured voltages is explicit and changes
only display settings, not loading or captured data.

Statistics are sample-window min/max/Vpp, mean and RMS. Frequency is an ESTIMATE
from mean-level rising crossings (needs at least two crossings), not FFT, a stable
chirp/FM frequency, a counter accuracy claim or a noise-robust hardware trigger.
Held samples/time expose defensive copies. No actual ADC quantization, jitter,
noise floor, calibrated analog bandwidth, trigger hysteresis, logic decoding,
spectral analysis or acquisition uncertainty has been added or claimed.

## Verification and Windows acceptance

`BenchScopeInstrumentTests` is uniquely named and registered alongside both the
legacy signal tests and `LabSignalGeneratorTests`. New regressions are source-only,
NOT compiled or executed here. They cover actual ×1/×10 loading even when hidden,
real AC DC-blocking/GND semantics, AC validity refusal, common-return short current,
return-warning sections, four-channel trigger frames, Single hold, missing Normal
trigger, honest Auto fallback, falling edge, Vpp/RMS/frequency, defensive copies,
nonfinite time/no-return rejection, physical cable/contact/copper loading,
cross-instrument occupancy, schema11 round trip without stale frames, and v10
migration. The generator migration fixture now uses CurrentSchemaVersion rather
than a hardcoded current version. No build/CI/tools/static_checks.py execution.

Allowed targeted syntax/structure/member/value-null/literal/assignment/XML/event
checks are NOT a type checker, numerical execution, or WPF appearance evidence.

Windows acceptance (user builds):
1. Confirm the old dark decorative block/trace is gone; exactly one new scope is
   visible. Inspect camera angles, text/readability, light/dark desks and high DPI.
2. Open scope by body/screen/channel label/button. No second window should open.
   Check compact controls/scrolling at minimum window size.
3. Move all eight scope contacts by click-click and drag-release, cancel/reject
   occupied holes, switch tools and move/rotate boards. Verify exact attachment.
4. Put ground clips on separate sections; confirm warning defaults No; if accepted,
   verify actual source voltage/current/protection changes (not just a warning).
5. Read DC from PSU and the initial circuit: expect labelled flat DC snapshots,
   real loading, zero GND display and no imaginary edge in Normal/Single.
6. Unplug PSU, attach generator + scope on shared strips, acquire sine/RC response
   on all four channels; verify phase, R/C loading and common-reference behavior.
7. Try ×1/×10, DC/AC/GND, hidden input load, V/div/position, explicit fitting,
   rising/falling edge, unattainable levels, pretrigger, Auto/Normal/Single and Hold.
8. Verify source/step Run feeds the same mini/LCD frame; short records and resource/
   sampling/RF/mixed-supply limits explain refusal without fabricated data.
9. Save/reopen coupled/attached probes, verify measurements are NOT persisted as
   fresh acquisitions, and run all registered Circuit Laboratory regressions.

The requested 100-example online review remains incomplete. Only the documented
small reference set/excerpts was examined; this delivery is not evidence of a
100-product study or actual Windows visual/runtime acceptance.
