# Bench interaction / instrument-only reference triage

Owner evidence before this change: scoped Circuit Laboratory self-test 5650
passed / 0 failed; 80/369 core cases executed, 289 core + 7 external skipped.
This is not a master run and does not validate the new changes below.

## Instrument-only breadboard experiment

A new bench can be used without placing a resistor or an explicit ground part:
connect PSU CH1 positive to one copper strip, negative to another; connect the
scope CH1 tip and return to those respective strips using distinct free holes.
Enable/configure the supply, then Play or acquire an Auto-mode static snapshot.
For DC, use DC coupling; Normal/Single trigger modes legitimately wait for an
edge and do not invent an edge from a steady DC level.

When no explicit circuit ground exists, BenchReference.Prepare chooses the first
fully connected supply negative whose terminal exists in the compiled graph.
If no such supply exists, it chooses a fully connected generator return. It
clones the graph's solver topology and changes a reference flag only: no added
net, resistor, conductive connection or earth bond, and no modification to the
saved/user graph. An existing explicit reference is preserved. Disconnected
instruments do not create an automatic reference. The chosen datum is logged
under compile.reference and appears on initial runtime start output.

Compilation applies this after physical contacts are built and before instrument
bond elements are expanded. Thus explicit bond settings can still use the datum.
BenchTransientPlan also prepares its own reference snapshot for shared-clock
launches. UI measurement reference resolution uses the compiled graph; private
physical nets are not auto-selected as a logical measurement target, avoiding
an invented passive probe load in the instrument-only empty-part experiment.

A voltage datum is not the same as connecting isolated output negatives together
or connecting them to protective earth. Separate floating islands still need a
real return path/bond or explicit supported reference arrangement. Scope returns
remain genuinely common under the existing front-end model. Missing scope return,
shorted outputs, current limit, polarity/protection and sampling checks remain.
Low-level general MNA assembly does not silently add a ground or artificial gmin.
Saved circuit contents and electrical coefficients remain unchanged.

## Interaction and visuals

- Right-button orbit reverses both yaw and pitch deltas. Pan, wheel zoom, camera
  presets, instrument rotation and component movement retain their controls.
- Shared vector readout artwork now matches the physical panel's aspect ratio,
  instead of stretching one 240x100 drawing over headers/readouts of all shapes.
  Dark gradient faceplates, fine borders/accent rails, fitted Segoe UI/Cascadia
  typography and distinct numeric/header/secondary ink improve readability.
  Supply initial/update and generator initial/update use the same renderer.
- Scope plot retains waveform coordinates and min/max envelope. Its text gets
  separate aspect correction, plus a recessed plot frame/gradient background.
  Readouts remain based on actual settings/results, not decorative fake values.
- Ground/positive/signal toolbar tools use explicit RET/DC/SIG labels, dark
  contrast surfaces and visible borders, rather than relying on tiny symbols
  and pale colours alone. Jumper-role colour does not assign a voltage or bond.

## Verification limits

Written and registered (not run): a physical PSU+scope no-part connection case,
approximate 5 V operating point and DC frame, shared Play, no user-graph mutation,
explicit-reference precedence, generator-only selection, absent-device behavior
and no merging of a second output. App mesh suite adds frozen vector drawing
aspect assertions. No build, CI, executable tests or profiling was run by the
agent. Source syntax/XML/member/definite-assignment/whitespace checks only; these
do not establish compilation, runtime correctness or subjective visual quality.
Owner Windows interaction/visual checks and instrument-only experiment remain.

## Follow-up: continuous Play and scope display

Play now selects continuous integration unless **Timed record** is checked. The
finite-session API remains the default for analysis callers. Continuous sessions
keep the existing bounded history and execute each integration step; they do not
advance a clock without solving physics. Pause/Stop remain explicit controls.
New assertions in BenchReferenceTests cover passing the record boundary and
pause/resume/stop. These assertions have not been executed by the agent.

Live scope publication optionally fits captured voltages using display settings
only. A 5 V DC line at 1 V/div can otherwise lie outside the +/-4 division viewport
while its mean/RMS are valid. This is one identified display risk, not proof of
the owner's entire blank-chart fault. Empty overlays now expose acquisition
status instead of always suggesting a missing cable. Native rendering still
needs owner-side runtime confirmation.

The separate **0 V** marker tool seats a one-pin reference component on a free
breadboard hole. **RET** remains a wire role. The marker is an explicit numerical
voltage datum, not a protective-earth connection. It uses existing graph/seat/
placement document persistence. A second explicit reference is refused rather
than silently shorting isolated circuits. Independent isolated-domain solving
is NOT implemented by this patch; the existing single-reference solver limit
remains. Do not interpret rejection as support for floating-domain analysis.

This follow-up is partial: it does not meet the requested 10,000 useful
production-line delivery floor or complete isolated-ground support. No build,
CI, executable test or static_checks.py was run by the agent.

## Follow-up: owner reports 5663/0, coarse-step pacing and voltage semantics

Owner evidence before these edits: 5663 passed, zero failed, Circuit Laboratory
80/369 core cases; 289 core and 7 external skipped. This is not master coverage
or evidence for the changes described below.

### Identified causes

* The default global pacing was 0.001 simulation seconds per wall second. A
  one-second integration step therefore waited 1000 wall seconds. This was not
  a prohibition on a one-second DC timestep. Default pace is now 1, and an idle
  running timer reports the wall-time countdown to the next accepted-step
  attempt. Existing explicitly entered slow pacing remains respected.
* Live fitting centred a 5 V constant trace using a -5 V position. The native
  chart plotted normalized divisions, so a centre-line zero tick could be
  mistaken for 0 V despite correct mean/RMS. The native chart now plots receiver
  volts directly against a shared voltage axis. Auto range includes electrical
  zero and all captured traces. Manual range uses the selected captured channel
  (first captured channel fallback); its V/div/position define the shared range.
* A fixed 5 ms window cannot contain two one-second samples. The optional live
  Auto window now expands for a coarse clock and uses the available warm-up
  span. Only existing accepted samples are selected: no synthetic endpoints,
  source resampling, fake solver advances or relaxed receiver guards.

Normal and Single retain exact trigger-window rules. Fixed-window API callers
retain prior defaults. Frame status records the effective live-window duration
and sample count; captured acquisition settings remain the requested settings.
Both renderers use the actual captured horizontal span. Native vertical ticks
are volts; the physical instrument retains per-channel graticule scaling and
now labels each channel's zero reference, mean voltage, and RMS. Core fitting
includes zero as well as the signal and preserves immutable captured samples.
A constant 5 V signal should have mean/RMS approximately 5 V and Vpp approximately
zero; a flat trace does not itself indicate 0 V.

### Controls and layout

The scope opens at a wider dock size and gets a larger floating-window default.
The chart is taller, with Run/Pause/Reset/Hold/Fit controls above it. Controls are
grouped into Channel, Time/trigger, Measure, and Receiver tabs. Channel/coupling/
probe and manual scaling use labelled grid cells. Long electrical cautions and
reference bonding are collapsed into a dedicated expander. Run uses existing
global integration settings; Apply+acquire explicitly applies editor fields and
starts a fresh trajectory. Live fitting no longer rewrites editor fields every
frame, so typing into channel settings is not repeatedly interrupted.

### Source-only review and registered cases

Added ScopeLiveDisplayTests through BenchScopeInstrumentTests, covering coarse
millisecond/second DC samples, immutable values, zero-inclusive positive/negative/
zero fitting, warm-up, fixed-window and trigger-mode preservation, and receiver
noise/bandwidth refusal. BenchReferenceTests also includes an actual continuous
PSU session with one-second steps and its scope frame. These are authored tests,
not agent-executed results. Source syntax, XML/unique names, member/assignment and
whitespace checks are not a Windows build or visual validation.

No build, CI, executable test or static_checks.py run was performed. Final
Windows interaction/appearance remains unverified. Multi-isolated-domain solving
and the requested 10,000 useful production-line delivery floor remain unmet;
these focused corrections must not be reported as completion of that scope.

## Follow-up: rolling instrument controls, source sampling and selection UX

Owner evidence before this follow-up: 5685 passed, zero failed; Circuit Laboratory
80/369 core cases, 289 core and 7 external skipped. The owner confirms a real
scope voltage is now visible and reports approximately 2 Vpp on the generator
channel. This evidence predates the edits below, not a new patch validation.

### Roll versus triggered acquisition

ScopeTriggerMode appends Roll as value 3; old Auto/Normal/Single values remain
0/1/2. New scopes default to Roll; saved explicit modes are preserved. A Roll
button changes acquisition mode without restarting the circuit clock. Roll
never seeks an edge, never claims Triggered and never latches Single hold. Its
newest accepted sample is at relative time zero, with history to the left.
Short warm-up or history-budget-limited spans remain labelled with actual window
and sample count. Strict triggered/fixed-window behavior remains available.
Roll can use a bounded shorter history rather than rejecting a launch solely
because a nominal display window exceeds history capacity. No decimation,
fabricated endpoint, skipped integration or weakened receiver guard is involved.
The native chart labels time before the newest sample in Roll.

### Generator timing

BenchClockSelection resolves a user maximum integration interval to an internal
step satisfying connected/enabled generator sampling, source noise, receiver
noise/bandwidth and thermal split limits. It reports the requested and resolved
step and limiting devices. The strict BenchTransientPlan guard still validates
that resolved step; batch APIs retain strict explicit-step behavior. Live Play
uses the resolver before launch/resume and computes scope capacity from the
resolved interval. Generator source functions continue to use physical simulation
time, not UI refresh count or the requested coarse step. Their frequency/phase
settings are not retuned. This is not an independent wall-clock/hardware thread:
circuit and source must share physical time for their interaction to be solved.
CPU limitations slow simulation; they never justify jumping unsolved intervals.
Existing RF/model, dense-solver and memory limits remain refusals. This policy is
a sampling guard, not adaptive local-error control or an accuracy certificate.

### Palette, sliders and commit semantics

BenchInstruments.xaml supplies an explicit dark palette and templates for
buttons, entries, combo popups/items, tabs, sliders, checkboxes and expanders.
Both instrument panels use it, including local high-contrast headings/hints so
global light-theme text does not leak onto dark cards. Generator controls are
split into Output, Modulation, Electrical and Clock tasks, with a common channel
selector, output-enable setting, preview and Apply+run action.

InstrumentValueEditor pairs exact invariant-culture text with a slider. Frequency,
time, resistance, capacitance and bandwidth use logarithmic travel; signed
position/offset use symmetric log travel with fine zero-adjacent resolution.
Zero-disable notches and integer parameters are explicit. Typed invalid or
out-of-slider-range text is not silently clamped; domain Apply validation is
still authoritative, including coupled limits such as amplitude plus offset.
Seeds are formatted as full integers. Programmatic readback does not emit the
user-edit event. Manual scope V/div and position edits update display only,
disable auto range and preserve the run/captured samples. Generator parameter
knobs update a labelled pending preview; Apply is required to change the source.
Physical loading/noise/ADC edits also require Apply, rather than covertly changing
the circuit while a slider is dragged.

### Returns, selection and movement

The conventional scope still has common returns. The revised confirmation
explicitly says Yes joins nodes and does not isolate CH2; No cancels attachment.
No hidden isolation, earth bond or multiple-independent-ground solver support is
claimed. Differential/isolated measurement would require a separate real model.

Jumper selection no longer calls BringIntoView on the large inspector. A small
bounded overlay shows identity/endpoints/resistance with Edit/Delete/Dismiss.
Only Edit opens the dedicated narrower wire inspector. Deselect/delete hide the
overlay; selecting a wire does not replace an already-open scope panel.

Keyboard camera navigation uses an input-priority 16 ms timer, normalized diagonal
input, elapsed-time scaling and short exponential velocity smoothing. OS key
repeat no longer gates motion. Focus loss/deactivation/close stop movement and
long UI stalls cannot accumulate a camera jump. Ctrl+arrow retains discrete part
nudges. The four existing board-position toolbar arrows remain discrete 10 mm
assembly edits, not camera controls; their full geometry-rebuild performance has
not been claimed fixed by the keyboard-camera change.

### Authored coverage and remaining limits

BenchRollingClockTests is registered through BenchScopeInstrumentTests. It covers
source clock selection/no retuning, Roll anchoring/no trigger hold/persistence,
and the real physical two-channel PSU+sine circuit after a coarse maximum-step
request. BenchInstrumentUiTests is a newly registered Windows external case for
slider text/events, log/signed/zero/integer travel, resource keys and template
instantiation. It runs on an STA thread when needed, without opening a workbench.
No authored case was executed by the agent. The extra external registration
changes the external case inventory; old owner skip counts remain old evidence.

No build, CI, executable test or static_checks.py was run. Source-only parsing,
XML/name/handler/resource inspection and member/assignment/whitespace scans are
not compilation or runtime/visual evidence. Windows interaction/appearance and
performance remain owner-side verification. Independent isolated-input scope
hardware/solver domains and the requested 10,000 useful production-line delivery
floor remain incomplete. No padding or generated production-line claim is made.
