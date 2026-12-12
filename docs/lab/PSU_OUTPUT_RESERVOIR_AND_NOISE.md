# PSU reservoir energy and time-indexed regulation noise

## Implemented 2026-12-06

DcSupplySettings now has optional Cout, setpoint-noise RMS/knot-rate/seed. Cout is
stamped between each connected channel's actual positive/negative terminals in
**every** regulator active state: CV, CC, reverse-block, OFF and tripped. Each
active-set candidate sees the same accepted capacitor companion history.
Protection re-solves change only the regulator branch; they cannot erase the
reservoir's stored energy. Transient energy storage includes this capacitor.

The existing CV/CC complementarity solve now uses the setpoint sampled at the
accepted physical step time, including reproducible noise, consistently for
stamps, active-state validation, OVP checks and current readback. Noise uses the
same stateless interpolated uniform knots as the generator model. There is no
post-solve voltage overlay, post-solve clipping or noise bypass of CC/protection.
The configured bounded noisy setpoint must remain in the single-quadrant voltage
range; sampling must resolve the noise knot rate by at least 20 steps/knot.
At DC the model uses the explicit t=0 noise sample, not an invented AC noise solve.

### Live ALL OFF

The front-panel ALL OFF action during a Running/Paused trajectory queues a
thread-safe Core command for the next **accepted** step. It does not rebuild the
circuit or restart capacitor states. While paused, time and stored energy remain
frozen until Play; next solve removes regulator drive and computes actual load
and leakage discharge. A failed/cancelled solve neither accepts the switch nor
changes histories. No source can secretly drain its capacitor while the shared
clock is paused. No-view-owned physics was added.

This special live command is deliberately distinct from general settings/topology
edits: those still invalidate/reinitialize the trajectory. Live ON, live arbitrary
setpoint edits and warm restart of a Completed/Stopped session are not yet
implemented. Outside an active trajectory, ALL OFF configures the next run.
A trip occurring within the simulation likewise retains output-capacitor history.

### Meter semantics

Current readback remains the **regulator branch current** (with the existing output
leakage subtraction), including reservoir charging when regulated. It is not a
new independent sensor of external load current. In OFF/tripped/reverse-block,
the reservoir can supply real load current while the regulator-current readback
is approximately zero. The UI explicitly notes this distinction. Voltage is
actual terminal voltage and need not fall to zero immediately on a trip/OFF.

## Persistence and evidence limits

Schema **18** saves all new coefficients; older files retain Cout/noise=0. The
PSU editor exposes them; OFF settings cloning preserves them. User-selected Cout
and noise values are not manufacturer-calibrated defaults. Malformed optional
numeric types are reported as project-content errors rather than raw JSON type
exceptions.

The regulator is still an instantaneous single-quadrant CV/CC model with external
output energy storage, not a switching/control-loop model. No internal loop
bandwidth, output capacitor ESR/ESL, switching ripple spectrum, damage, reverse
clamp or realistic turn-on soft start is claimed. Initial DC solve precharges
Cout to the circuit's equilibrium voltage, not to a simulated startup ramp.

## Regression source additions, not executed

Registered DcSupplyTransientOutputTests covers actual DC reservoir energy,
load-step OCP followed by closed-form BE discharge, retained energy and pause
state, live ALL OFF at an accepted step, noise inside CV and CC solves,
noise undersampling refusal, OFF-setting preservation, JSON persistence and
single-quadrant noisy-setpoint bounds. Tests assert fixtures rather than silently
skip unavailable results.

Agent checks were targeted source parsing/member/definite-assignment, XAML
XML/names/handlers and git diff checks. No build, CI, static_checks.py, executable
suite or WPF runtime was run. Owner is not asked for an intermediate build/test.
The full expanded work order (nonlinear materials/aging, reactive breadboards,
full equipment dynamics/acquisition and PCB routing UX) is still unfinished.
