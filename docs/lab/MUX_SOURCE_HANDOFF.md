# Four-channel finite-gate-charge analog multiplexer

Date: 2026-12-06. Baseline: `8d719fc`. Branch: `arena/53376ff1-projech-ocsfft`.

## Implemented source scope

Independent ten-pin construction (VDD, VSS, EN, S0, S1, X0–X3, COM), four internal gate-voltage states and one die temperature state. Each gate has two finite rail-driver resistance paths, base capacitance and physical feedthrough capacitances to COM and its own X terminal. Bilateral signal conductance follows actual gate voltage and die temperature. Real finite supply/control/signal sources, COM load/hold storage and supply reservoir share the assembly solve. Eight educational source programs include reverse flow, enable/hold, rapid selection, thermal initialization/chamber changes and supply dip. Supply-dip assumptions explicitly extend above-supply signal support; this is not a clamp/backpower model.

Nested analog format 9 retains the complete attributed independent law. Generic editing, geometry preservation, clock cap/commit, solver dispatch, ledger/audit/evidence and physical graph entry points are integrated. Separate ten-pin solid/cutaway visual shows explanatory gates/channel paths and actual retained gate/temperature coloring; geometry does not calibrate electrical coefficients.

Inspector offers retained traces/CSV, current/work closure, support, package/topology, source work, occupancy, tracking windows and cumulative balance. Independent direct-algebra reviews reconstruct gate scalar equations, capacitor finite increments, X/COM current partitions and resistor/bias thermal balance. Separate frozen-command/temperature ten-port gate-charge frequency response, sweep, law curves, derivative comparisons and conditional scalar time coefficients are explicitly not transient evidence or manufacturer specifications.

## Sign and evidence boundaries

External pin current points into the device. Previous endpoint NextMemory supplies the command for an interval; newly committed selection applies next interval. Selection never forces COM or gate voltage. Gate discharge can overlap charging of a different channel; no ideal break-before-make guarantee exists.

Gate residual is C-base + C-COM + C-X currents minus high-driver plus low-driver current. External VSS eliminates that internal KCL algebraically so external current sum closes even during numerical trials. Electrical work minus resistor/bias heat, field increment and BE defect equals negative gate residual work. Combined closure also includes thermal residual. These residuals are disclosed, not hidden heat sources. Numerical BE field defect is not die heat.

Interval reconstruction uses the same evaluator as stamping and is labelled consistency reconstruction. Independent capacitor/gate/current/thermal algebra checks are separate, not experimental validation. Disabled-command bias is zero by declared law; always-present resistor leakage remains. No transistor calibration, ESD/body diodes, rail clamps, backpower, breakdown, noise or manufacturer-qualified part profile is claimed. Not all component families are complete.

## Source-only inspection

No build, test execution, CI, static_checks.py or runtime substitute was run. Tests in `MuxTests` are authored/registered **NotRun**.

Before the final one-line supply-dip assumption correction: 61 changed/new C# files parsed without grammar errors; member heuristic inspected 2318 C# files and reported 58 findings overall, only the existing AssemblyAnalogJson `params` finding in changed files. 69 project/XAML XML documents parsed. `git diff --check` passed. These checks do not establish compilation, rendering, solver convergence, stability, calibration or runtime correctness.

Conservative whitespace-normalized production additions were 3005 before that correction (3006 after), excluding SelfTest, docs, blank lines, comments and brace-only lines. Existing matching lines within modified files were subtracted. No claim that all 124 commercial profiles are verified: manufacturer verification is not established by this implementation.
