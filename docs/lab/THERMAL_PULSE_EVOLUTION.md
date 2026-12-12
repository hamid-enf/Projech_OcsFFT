# Thermal pulse evolution with repeated quasi-static electrical DC

## Physical scope

A separate opt-in action evolves lumped thermal temperatures in time using
backward Euler, while recomputing the common electrical DC operating point at
EVERY nonlinear thermal iterate. It includes resistor TCR, generic diode Is(T),
explicit constant-G links and user-attributed heat capacity. This is NOT a full
coupled electrical/thermal transient: electrical capacitor/inductor histories,
waveforms, charge and fast electrical modes do not evolve. Electrical settling
must be much faster than the thermal changes being interpreted.

The requested stimulus is external HEAT in watts applied to one explicit thermal
owner on [start,stop), with required source/assumption basis. It is NOT an
additional electrical source waveform or a scene heater. Initial temperatures
come from a fresh residual-accepted mixed equilibrium, never diagnostic iterates.
Original DC drives remain fixed for the campaign. No project/model/scene mutation.

## Equations and stepping

    C*(Tnew-Told) = dt*(Pelectrical(Tnew)+Pexternal-Qambient(Tnew)-Qout(Tnew))

Each trial temperature set gets a fresh common electrical bias with original-
nominal resistor TCR and diode temperature models. Qout uses the explicit pairwise
conductance network. Positive finite C is required per node; diode values/bases are
explicit, resistor capacities come from configured attributed models. Zero-theta
nodes stay fixed at ambient, store no energy and remove own/external/received heat.

Nonlinear thermal iteration uses diagonal C/dt+1/theta+Lii, configured relaxation
and bounded temperature updates. Acceptance checks the actual backward-Euler
energy residual divided by C in K, not update magnitude. Invalid proposed thermal
temperatures or thermal iteration exhaustion reject the attempt and halve dt;
accepted state/time/energy is never modified by a rejected attempt. Electrical/
physical-model refusals abort rather than silently extrapolate. Accepted steps
may double toward the configured maximum. Retry below minimum step refuses.

Pulse start/stop and final duration are exact time-grid boundaries, so a short
boundary step may be below the nominal minimum retry step. Applied heat is constant
over each accepted interval. Reported endpoint power belongs to that interval;
initial t=0 rows describe the pre-pulse equilibrium. No smeared pulse-edge energy.

IMPORTANT: halving is iteration acceptance control, NOT a local-truncation-error
estimator. Backward Euler has numerical damping and finite-step error. Small
implicit-equation residual and closed energy bookkeeping do not certify trajectory
accuracy. Refine maximum timestep independently; no exact exponential or global
stability claim is made.

## Bounds and failure policy

At most 16 configured mixed thermal nodes, 4096 accepted steps, 2..4096 evolution
DC solves (default numerical budget 512), bounded per-step nonlinear iterations
from existing settings. Duration positive <=1e9 s, finite ordered min/max step,
nominal schedule <=4096 steps. Pulse power positive <=1e6 W and stop within duration.
Whole initial-equilibrium plus evolution electrical-work estimate <=2e8. DC solver
internals remain bounded but not interruptible; cancellation occurs between solves
and nodes. Budget/range/physical failure/cancellation publishes no partial new
trajectory. Completed results contain counts of rejected attempts and all DC solves.

## Energy and report

Retain every accepted node temperature, electrical/external/ambient/conduction
power, per-step stored-energy change and heat-equation residual. Step summaries
retain dt/iteration counts, cumulative electrical/external/ambient heat, total
stored energy from initial and global energy imbalance. Analytic external pulse
energy is independently checked against integrated rectangular heat. Node stored
energy and residual are recomputed from actual accepted temperatures. Global
imbalance must agree with the sum of node step residuals, with internal exchange
canceling. These are bookkeeping identities, not independent physical validation.

Text limits timestep summaries to first 32 and last; CSV keeps every accepted
node/step, explicit diode capacities/bases and original equilibrium/attributed
thermal models and links. Values invariant-culture; labels spreadsheet-safe.
Report creation itself validates the full energy ledger before returning.

## UI and verification status

The new pulse action reuses the shared mixed snapshot/worker/equipment/probe/
busy/epoch/cancellation/export policies. It reads explicit capacities and links,
numerical duration/step/budget controls and empty-by-default physical pulse fields.
The latest thermal export handles equilibrium, local-dynamics or trajectory output.
Schema24 unchanged; no automatic feedback into other runtime analysis modes.

Registered ThermalPulseEvolutionTests covers a constant-power RC recurrence with
exact pulse boundary, analytic external pulse energy, global/node energy ledger,
fixed sink, DC-budget exhaustion, cancellation, qualified export and original
model immutability. The recurrence reference is backward Euler, not a false claim
of exact continuous exponential. Tests written/registered NOT executed. Source
member/assignment, changed C# syntax, XAML XML/names/handlers and whitespace checks
only; no build, CI, executable numerical or Windows acceptance.

No electrical transient histories, radiation, inferred thermal geometry,
temperature-dependent G, calibrated material response or thermal fluctuation noise.
Generic XTI3/Eg1.11eV and user/model parameter validity limits remain. Full original
laboratory work order remains open.
