# Explicit pairwise thermal conductance in common electrothermal DC

## What changed

Mixed resistor/diode equilibrium now optionally includes direct constant-G heat
exchange between configured thermal component owners. NO link is inferred from
scene distance, cable geometry, board contact, placement, package shape or shared
electrical net. Every link needs two distinct owner IDs, positive finite G<=1e6 W/K
and a required evidence/assumption label. Up to 256 undirected links among existing
<=64 mixed thermal nodes. Missing owners, duplicate undirected pairs (including
reversed orientation), self-links, nonfinite/negative/zero G and empty basis refuse.
Existing empty-link requests retain independent thermal sinks.

## Equations and numerical integration

    Qij = Gij*(Ti-Tj)
    Qout_i = sum_j Qij
    Ttarget_i = Tambient_i + theta_i*(P_i-Qout_i)

Each link adds equal/opposite heat at its endpoints; net internal exchange must
cancel to relative 1e-12. Electrical dissipations still come from the same common
DC bias at ALL actual resistor/diode trial temperatures. Residual acceptance is
unchanged: every UNscaled Ttarget-Tsolved must meet the requested K tolerance.
Step updates now divide by the numerical diagonal 1+theta_i*sum_j Gij before
relaxation and existing step limiting, avoiding a needlessly unstable naive
fixed-point treatment of passive conduction. This diagonal scaling does NOT
change equations, acceptance, or introduce a physical time constant. It does not
guarantee convergence in an electrically positive-feedback or ill-conditioned case.

Zero-theta nodes stay at their explicit ambient and remove their own power PLUS
received heat: Qambient=P-Qout. Other ambient flow is (Tsolved-Tambient)/theta.
The final node heat imbalance is P-Qambient-Qout, not the former independent-lump
P-Qambient. Signed incoming conduction may be negative outward flow. Existing
node temperature bounds remain; no hidden clipping or physical runaway claim.

## Audit

Retain every link's actual endpoint temperatures and signed heat at EVERY common
electrical solve, plus node outward totals in the common history. Audit reproduces
identity/order, endpoints, G*(Ti-Tj), complete observations and node aggregation.
Report generated power, ambient heat, global heat imbalance, net internal exchange,
maximum link flow and nonnegative passive-link entropy production
Qij*(Ti-Tj)/(Ti*Tj). These are model consistency identities, NOT calibration or
physical stability validation. Nonaccepted thermal histories remain nonaccepted.

Export the symmetric zero-row-sum conduction Laplacian (Qout=L*T) for every ordered
node pair, direct-link connected groups including isolated nodes, all assumptions,
flows and audits. Ambient sink conductances are not included in this Laplacian.
No claim of electrical independence between conduction-disconnected groups.

## Request UI and files

Mixed-mode panel accepts bounded multiline text:

    ownerA|ownerB|G_W_per_K|explicit basis

Use component OWNER IDs, not expanded solver primitive IDs. Blank lines and '#'
comments are allowed. Four strict fields, invariant SI numeric G, <=256 links,
<=1024 lines and <=256 Ki characters. Pipes/newlines inside fields are unsupported.
Save refuses comment-leading or whitespace-padded owner IDs that cannot roundtrip
losslessly through this strict format. Load/save uses separate request text files;
loading validates syntax and duplicates only. Actual configured thermal owner
membership is checked during mixed analysis. Load byte cap is 1 MiB, then parser
character cap applies. No circuit/topology/model mutation or project schema change.
These request files are not a calibrated thermal database.

Existing mixed worker/snapshot/busy/cancel/epoch/export policies remain. Both
thermal models and common-solve work cap apply; link observation count is bounded
by 256*64. Empty list preserves previous behavior. Diode-only thermal/noise paths
remain independent and do NOT automatically read these mixed-mode links.

## Exclusions and verification

No inferred package/contact G, temperature-dependent G, radiation/convection,
spatial heat equation, transient transport/capacity, dynamic stability certificate,
calibrated diode law or automatic AC/noise/transient feedback. Full original scope
remains open. Earlier MIXED_RESISTOR_DIODE_THERMAL_DC.md statements about independent
lumps are now specifically the empty-link case; explicit links supersede that limit.

Registered ThermalConductionTests covers paired heat signs, reversal, Laplacian,
request roundtrip/reversed duplicate, analytic resistor rise linked to isothermal
diode sink, received heat at sink, complete link history, entropy sign and full
export. Tests written/registered NOT executed. Source member/assignment, changed
C# syntax trees, XAML XML/unique names/handlers and whitespace checks only. No build,
CI, executable numerical or Windows acceptance was run.
