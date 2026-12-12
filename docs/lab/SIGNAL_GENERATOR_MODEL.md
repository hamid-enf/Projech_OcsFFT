# Circuit Laboratory — four-channel generator and instrument UX

## User feedback addressed (2026-12-06)

The user found the PSU reasonably attractive, but could not find its per-channel
voltage/current controls and found moving probes difficult. Do not mistake this
for approval of the previous interaction design.

- The instrument list now has explicit DC Power and Generator settings buttons.
- Clicking a PSU channel's screen opens THAT channel in a 330px scrollable editor
  over the workbench, not a buried card or second window. CH1–4 buttons and the
  channel selector remain explicit. Voltage, current LIMIT, enable, Apply and DC
  measurement are primary controls; range/protection/impedance/bond are advanced.
- PSU screens include both SET voltage and LIM current, distinct from readback.
  Current is determined by the load, not forced to the current-limit value.
- Both instruments support click-tip/click-hole and press/drag/release. Larger
  invisible selection targets help pick tips without enlarging physical metal.
- While armed, a visible banner names channel/polarity and a green/red physical
  hole ring previews the destination/occupancy. Esc keeps the old endpoint.
- WPF hit testing enumerates mapped meshes rather than stopping at an unpickable
  feedback ring. Target picking resolves board surfaces beneath lead helpers;
  normal selection still chooses the nearest mapped object. This needs actual
  Windows verification, especially high DPI and oblique cameras.

## Generator ownership and integrated path

- `Core/Lab/Domain/SignalGenerator.cs`: immutable settings, deterministic source
  function, normalized arbitrary samples, channels and board-local attachments.
- `SignalGeneratorJson` / `LabProject`: schema10 serializes four settings records
  and eight endpoints. v9 and older default disabled/unplugged. Cross-instrument,
  jumper and component-hole occupancy is validated, including after resizing.
- `BreadboardPhysicalNetworkBuilder`: both instruments share the existing finite
  cable/contact/copper network and rail splits; no hidden ideal-net shortcuts.
- `GeneratorNetwork`: finite-impedance source elements at the real socket nets,
  source-drive dictionary and validity/resource guards. Each lead has the same
  estimated 0.02 ohm plus board-specific contact resistance as the PSU leads.
- `TransientSolver.RunDriven`: same MNA capacitor/inductor history mechanism as
  RunStep, evaluates all independent voltage drives at each common physical time.
  DC at t=0 initializes the circuit; nonzero phase/offset therefore does NOT imply
  an initially uncharged capacitor. Optional diode stamps use existing Newton.
  The old RunStep delegates to this path with its original initial/final values.
- `LabScene3D.Generator`: original procedural body, ventilation, trim, channel
  tiles, programmed source traces, eight sockets and flexible colour-banded leads.
  Source traces are previews, not measured output or fake scope acquisition.
- `CircuitLabWindow.Generator`: applied-setting form, source preview, attachment,
  timing suggestions and existing chart integration. Run plots a selected part's
  terminal voltage, or the four generator socket voltages including actual load.

## Implemented settings / source semantics

Four independently configured floating differential pairs, with an optional,
explicit 1 milliohm negative-to-existing-reference bond. No automatic common ground.

Waveforms: sine, finite-edge square/pulse, triangle, sawtooth ramp, DC offset and
periodic linearly interpolated arbitrary data (2..4096 samples in −1..+1).
Vpp, offset, frequency, phase, duty and finite-edge duration have explicit units.

Modes: continuous, counted burst starting at Run, one-shot linear/logarithmic
frequency sweep, AM and FM with a sine carrier and sine modulator. Sweep phase is
the integral of instantaneous frequency, not f(t)*t. After sweep duration, final
frequency is held continuously; after burst, output returns to its offset.
All enabled channels restart at a shared t=0 on Run; no independent free-running
hardware clock, external trigger or live continuous acquisition is claimed.

Amplitude conventions:
- High-Z means configured amplitude/offset at the ideal open-circuit source.
- Into matched 50 ohm doubles internal amplitude/offset; requires a 50 ohm source.
  It DOES NOT automatically add a 50 ohm load or switch the source to infinite
  output resistance. The actual circuit still determines delivered voltage.
- Source resistance is 1..1000 ohm (default 50). Disabled output resistance is an
  estimated 1 Mohm. Explicit ground bonds remain connected even when OFF.
- Open-circuit voltage, including AM envelope and display scaling, is limited to
  ±10 V by settings validation. There is no unimplemented current compliance flag.

## Honest validity limits

Nominal ideal source frequency: 1 mHz..10 MHz for mathematical preview. These are
virtual design limits, NOT a commercial instrument calibration/bandwidth claim.
Circuit runs are limited to 100 kHz maximum configured frequency (including the
modulation guard), with a conservative sampling bound of at least 100 steps/cycle,
eight steps per finite pulse edge and eight per arbitrary table interval.
These are sampling guards, NOT a proof of integration error or harmonic bandwidth.
Discontinuous ramps/arbitrary transitions are not claimed to be bandlimited.

The bench still has resistive low-frequency wiring, not transmission lines or an
RF-calibrated source/termination system. No RF parasitics, DAC quantization, jitter,
phase noise, output filtering, crosstalk, thermal behavior or hardware safety model.
No noise, external gating, FSK, PM or PWM controls pretending to be functional.
AM/FM currently require sine carriers; unsupported combinations fail explicitly.

Runs use backward Euler; there is no adaptive integration/error estimate. Maximum
20,000 time steps, two million stored element samples and an interactive dense-LU
work budget. Oversized/coarse/out-of-band runs are refused with an explanation,
not silently truncated or undersampled. Timing suggestion uses applied settings;
it covers five carrier cycles but does not guarantee a complete sweep/burst window.

**DC supply remains static-only.** Generator transient runs explicitly refuse while
ANY PSU tip is attached, including OFF outputs, rather than omitting its regulator,
loading or bond. Mixed PSU-plus-generator transient behavior is NOT implemented.
Existing AC phasor commands refuse attached generator tips: arbitrary/modulated/
burst sources cannot be silently interpreted as one phasor. The DC action labels
its generator contribution as a static t=0 snapshot, not a time waveform.
The inherited transient energy fields are diagnostic only; this UI does not use
or claim their closure as proof for arbitrary drives, series losses or diode runs.

## Verification / continuation

Registered, NOT executed, C# regressions cover Vpp/load-display scaling, finite
pulse edges, counted burst, integrated chirp phase, arbitrary interpolation and
sample isolation, unsupported/nonfinite settings, actual matched load, shared
four-channel phase, analytic zero-state RC response, recorded diode voltage/KCL, physical cables/contacts/
copper, sampling/RF refusal, schema10 round trip, occupancy and v9 migration.
Existing DC/RC tests remain registered; none were silently removed or skipped.

The user compiles. No build, CI or tools/static_checks.py execution. Targeted
syntax, XML/event-binding, member, definite-assignment, value/null, literal and
structural checks are not C# execution, a type checker or visual evidence.

Windows acceptance:
1. Find PSU voltage/current controls from body, individual screen and explicit
   button; ensure all primary controls are reachable at minimum window size/DPI.
2. Pick all 16 tips; click-connect and drag-connect onto two rotated/custom boards.
   Verify green/red ring, cancel, occupied holes, source switching, capture loss,
   wire-tool switching and original endpoint retention after a refused move.
3. Check supply screens now show SET and LIM, independent of actual readback.
4. For generator: enable CH1 sine 1 kHz, 2 Vpp, 50 ohm High-Z; into a 50 ohm load,
   expect about 1 Vpp, slightly less with physical leads/contacts. Into-50 display
   should double the internal source and give about 2 Vpp to that same load.
5. Exercise phase-related channels, burst termination, both chirps, AM/FM, custom
   periodic tables, timestep/resource failures and explicit floating references.
6. Select a resistor/capacitor then Run; verify chart plots that part's response,
   not the preview. With no selected part, verify four output voltage traces.
7. Save/reopen applied configurations and endpoints; load v9 and older projects.
8. Verify mixed PSU transient and generator AC/RF refusal messages are truthful.
9. Inspect real WPF screenshots from several camera angles; no concept render is
   evidence of actual appearance. User acceptance of new graphics is pending.

Task6 (integrated four-channel scope) is next. The requested 100-example review is
still incomplete; only a small documented source set/excerpts has been examined.


### Build-report correction

The user's Windows build reported CS0101/CS0111 because the new test suite used
`SignalGeneratorTests`, already declared in the existing `SelfTestCases.cs`. The
laboratory suite is now `LabSignalGeneratorTests` in its matching file and only
the four-channel laboratory registration is redirected. The original
`Signals/SignalGenerator` registration and original test body remain unchanged.
This correction is source-checked only; no compilation or C# tests were run here.


## Larger integration follow-up

The later shared transient launch supports mixed generator/PSU sessions and accepted-step live generator ALL OFF without discarding Cout. Old statements requiring PSU tips to be unplugged for transients are superseded; phasor AC restrictions still apply. See `LARGE_INTEGRATION_BATCH.md`.
