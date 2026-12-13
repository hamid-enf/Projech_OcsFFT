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
