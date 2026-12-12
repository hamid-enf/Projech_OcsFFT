# Common resistor/diode electrothermal DC equilibrium

## New capability and unchanged exclusions

Previous diode-only and resistor-only thermal paths intentionally did not update
both classes together. This separate mixed path applies ALL configured resistor
thermal/TCR states and ALL explicit diode thermal states before a common electrical
DC solve. A change in one part's temperature can change all electrical currents,
voltages and powers before the next thermal iteration. This is electrical coupling,
NOT direct mutual heat conduction between lumps. Old separate paths retain their
existing restrictions; this result is not automatically fed into other analyses.

At least one configured thermal resistor and one explicitly specified diode are
required, with at most 64 total thermal nodes. Each diode has exactly one matched
owner-bound theta/valid-temperature/basis specification; resistor thermal bindings
come from original material expansion. Diode/resistor and primitive identities
must be unique. Missing/null/unmatched models refuse rather than silently falling
back to another analysis mode.

## Common solve and acceptance

Initial temperatures are the explicit ambient for each lump. At every iteration,
replace bound resistor primitives using original nominal R and TCR reference
through `ResistorThermalBinding.AtTemperature`; never multiply already adjusted R
cumulatively. Clone all diode models at trial temperature, retaining original Is
reference temperature, ideality and Rs. Solve their common DC with the physical
network and existing nonlinear storage bindings. Diode Is scaling remains GENERIC
XTI=3 / Eg=1.11eV, not manufacturer calibrated. Diode vcrit continuation and invalid
reverse region refuse. External unbound resistor primitives stay at ambient.

Resistor power is actual V*I at its updated primary resistance. Diode power is full
terminal V*I including internal Rs in the same uniform junction/package lump. All
thermal targets use Tambient+theta*P. Acceptance requires EVERY unrelaxed target
minus ACTUALLY SOLVED temperature residual to meet the requested K tolerance at
one common accepted electrical bias. Small relaxed updates are not acceptance.
Final rows always belong to actual solved temperatures, not a next unsolved target.

Relaxation and bounded temperature steps are numerical devices only. Proposals
outside a node's explicit interval, nonfinite arithmetic, indistinct updates before
acceptance, missing primitives or model validity errors refuse without partial
publication. Maximum iterations exhausted yields explicitly NOT ACCEPTED mixed
equilibrium, preserving diagnostic rows only. Neither acceptance nor failure is a
dynamic stability/uniqueness/runaway certificate. Configured resistor heat capacity
is retained in the assumption ledger but unused in static equilibrium.

## Auditable output

Per-node assumptions include owner/primitive, kind, theta, ambient/limits, basis,
original resistor nominal/TCR/capacity. All common solves retain actual T/target/
residual, voltage/current, power, updated R (only for resistors) and electrical
residual. Summaries validate one history row per node per solve, exact identity and
thermal residual arithmetic; report resistor/diode/total bound-node power, maximum
residual/owner, observed temperature/step and sign changes.

Final heat-flow ledger derives Qambient=(Tsolved-Tambient)/theta, signed power
imbalance and normalized imbalance. A zero-theta diode is an explicit isothermal
sink with Qambient=P, not division by zero. This heat accounting derives from the
same residual, NOT independent physical validation. Nonaccepted results retain
their nonaccepted status in text/CSV. All history/assumptions and summaries are
exported; labels spreadsheet-safe and numbers invariant-culture.

## UI, limits and verification

A separate mixed run button reuses existing explicit diode thermal fields and
numerical controls. Configured resistor thermal models are required, not invented
from a UI default. The shared latest-thermal export button names diode-only/mixed
scope explicitly. Existing snapshot, probe/generator/PSU, busy, cancellation and
epoch policies are reused without duplicating their implementation. Invalidation
clears the shared export. No original part, temperature, graph, project or schema24
changes. Inner bounded DC solves are not interruptible; cancellation is checked
around them and during node processing.

2..64 maximum iterations and the existing relaxation/step/tolerance bounds apply.
Whole-schedule dense/bias estimate <=2e8; this is not a runtime performance claim.
No direct thermal coupling, radiation/convection geometry, transient heat capacity,
fluctuation noise, avalanche, charge/recovery, calibrated coefficients or automatic
AC/noise/transient feedback. Full original work order remains unfinished.

Registered MixedElectrothermalTests covers common series KCL/KVL/power, all-node
residual acceptance, original-nominal TCR update, separate theta balances, complete
summaries/heat ledger, zero-theta sink, iteration exhaustion, missing bindings,
cancellation, original model immutability and CSV. Tests written/registered NOT
executed. Source member/assignment, changed C# syntax trees, XAML XML/name/handler
and diff checks only; no build, CI, executable numerical or Windows acceptance.
