# Persistent runtime and right-side workspace

## Status — 2026-12-06

This is a substantial architectural implementation, **not completion of the
owner's full RLC/material/equipment/graphics work order**. No build, CI, Windows
runtime, or self-test executable was run by the agent. Owner previously reported
2210/0 for the older packaged Circuit Laboratory section; that result does not
validate these changes.

## Implemented contracts

- Core `TransientSession` owns a trajectory: independent simulation time,
  accepted step counter, capacitor voltage/current companions and inductor
  current history. DC initialization happens once, never once per UI refresh.
- Explicit Ready/Running/Paused/Completed/Stopped/Faulted states. Pause freezes
  numerical history; Stop is terminal. The window starts a new trajectory for a
  reset or topology/settings change. Runtime state is not yet project-persisted.
- Cancellation is checked before solve and before accepting a solved step.
  Failure/nonfinite drives do not advance simulation time. A fixed-step final
  partial step lands at the requested end time. Unrepresentable time increments
  fault rather than advancing a display clock without a solve.
- Rolling history (2..20001 samples and at most two million element samples),
  capped batches (1..1024 accepted steps), separate wall-time requested pacing.
  Falling behind slows simulated time; no dropped numerical steps.
- `TransientSolver.RunDriven/RunStep` now use this same implementation rather
  than maintaining a second integration loop.
- Supply CV/CC/reverse-block active sets solve against the *same* transient
  matrix/history as the circuit at every accepted step. Candidate solves do not
  change C/L histories. Protection is latched in the worker-owned supply copy;
  readback snapshots are isolated from both the configuration and solver state.
- Energy storage now includes L as well as C, and imbalance accounts for initial
  stored energy. Ledger is still the existing sampled external-source/resistor
  ledger: diode losses and complete equipment internal loss accounting remain
  unsupported. It is not a universal thermodynamic certification.
- View only schedules Core work and presents snapshots. Dense MNA work runs on
  a worker task, guarded by topology epoch/cancellation, with a bounded workload.
  It is not a hard-real-time engine; very small time units are representations,
  not guaranteed useful physics bandwidth or computation speed.
- Top transport: Play/Pause/Stop-reset, step/duration in s through fs, requested
  simulated-seconds/wall-second pacing and ambient control. Ambient rebuilds
  existing temperature-aware models; it is **not yet per-part self-heating**.
- Generator Run, scope Acquire and transient action use the shared runtime.
  Scope Hold holds the captured display, not the circuit clock. Scope acquisition
  uses the latest complete time window/qualifying trigger from rolling history.
  Static DC/AC are explicitly separate analysis tools and invalidate a live run.
- No persistent left column or bottom analysis dock. Right activity rail opens
  library/properties, charts/reports, instruments and studio. Pane can auto-hide,
  widen or float as an owner-centered resizable OS window (native min/max support).
  Floating position is not persisted; opening it centered avoids stale off-screen
  saved coordinates. A full docking-framework layout persistence is not provided.
- Instrument cables have distinct pick identities from sockets, so clicking a
  cable opens the editor without accidentally arming tip attachment. Instruments
  and rail use the same right pane. Existing body move/rotate behavior retained.
- Supply and scope screen materials update in place during the runtime; a
  complete scene/cable reroute is no longer needed for each acquisition update.

## Automated source tests added (not executed)

`TransientSessionTests` is registered under Circuit Laboratory. Assertions cover
initialization, Ready/Pause/Stop/Completed gating, exact chunk/resume trajectory
identity, analytical RC response, bounded rolling acquisition, snapshot isolation,
cancellation, nonfinite-drive refusal without clock advance, inductor stored
energy, dispatch-budget rejection, and shared supply/source solving/readbacks.
No test added here silently skips a failed precondition.

Agent source checks: changed C# tree-sitter parsing; member-model and definite
assignment checks; XAML XML/name uniqueness and handler presence; `git diff
--check`. These do **not** prove semantic compilation or WPF layout correctness.

## Still required for the owner's complete acceptance

1. Provenance-backed nonideal R/C/L technology profiles with explicit ideal mode,
   persistent parameter bundles, name-only family picker and configuration/preview
   before placement. Existing library remains unchanged in this commit.
2. Supported electrothermal/aging states, dielectric absorption and charge-based
   bias behavior, magnetic saturation/hysteresis/core loss, package-specific
   frequency validity. Do not add parameter controls with no solver behavior.
3. Actual regulator control-loop bandwidth/output capacitance and generator
   reactive impedance/noise. Current supply is an **instantaneous/quasi-static
   regulator embedded in a transient circuit**, not a dynamic regulator model.
   The old standalone batch GeneratorNetwork entry point still truthfully refuses
   attached PSU tips; the shared runtime is the new integrated route.
4. Breadboard reactive parasitics and validated validity bounds. Existing network
   remains resistive contact/copper/lead model, not a wideband model.
5. Passive graphics/package dimensions/insertion failures and clean routing/PCB
   bend UX requested by owner. No claims these have been repaired by this commit.
6. Runtime/restart persistence, adaptive error control, performance measurements,
   real WPF interaction verification and the owner's packaged self-test run.

## Manufacturer evidence to develop next (research leads, not fitted models)

Prior searches identified Vishay resistor basics/film drift notes, Murata MLCC
measurement and DC-bias guidance, and Coilcraft simulation/current-rating notes.
Their excerpts establish important *limits*, not numerical models for every part:

- https://www.vishay.com/docs/28771/basics.pdf — technology, TCR, parasitic effects.
- https://www.vishay.com/docs/28809/driftcalculation.pdf — part-specific film
  temperature/time dependence; not a universal resistor aging coefficient.
- https://ds.murata.com/simsurfing_data/pdf/en-us/mlcc/sim_mlcc_measuringcond_e.pdf
  — C depends on test conditions; measured differential C(V) must not be treated
  as Q/V without charge integration and the applicable test assumptions.
- https://www.coilcraft.com/en-us/models/howto/simulation-model-considerations-part-i/
  — small-signal impedance models do not establish large-signal core losses.
- https://www.coilcraft.com/en-us/resources/application-notes/current-and-temperature-ratings/
  — Isat and Irms use specified different criteria; neither is a universal hard
  physical current ceiling.

Full datasheet evidence/curves and model validation are still needed before
claiming manufacturer-calibrated default passive models. No claim of reviewing
100 examples or implementing complete material reality is made.


## Larger integration follow-up

Transient launch validation is now centralized in BenchTransientPlan; source and receiver sampling plus history budgets apply to all launch paths. Live generator ALL OFF retains output/circuit storage, analogous to PSU OFF. See `LARGE_INTEGRATION_BATCH.md`.


## Nonlinear material integration follow-up

Optional nonlinear storage bindings now participate in the same session. Accepted charge/flux and field energy survive pause/resume; model/range failure or cancellation must precede time/history commit. Unsupported nonlinear trapezoidal integration is refused. See `NONLINEAR_STORAGE_MATERIALS.md` for exact semantics and unexecuted-test status.
