# Independent package dielectric physics checkpoint

Baseline for this round: `fc8fa6f`. This is an additive, explicitly retained physical model for relay, SCR, TRIAC, DIAC, phototransistor optocoupler and fuse constructions in the common editable node/state assembly. It is not a claim that every requested family, physical model or manufacturer part is complete.

## Constitutive model and independent geometry

Each explicitly added path names two actual package pins and retains:

- Fast terminal capacitance `Cf`, independently entered rather than inferred from dimensions.
- Series absorption resistance `Ra(T)` and capacitance `Ca`, with independent polarization voltage `u`.
- Optional exact conductive leakage `Rl(T)`. Omitted leakage remains **Unknown/unmodeled**, never a certified infinite resistance.
- Independent thermal capacity `Ct`, ambient conductance `h`, reference/support/initial temperatures, voltage support, initial polarization and local-frequency support.
- Independent electrode centres, widths, heights, material and original geometry evidence. Every oriented electrode corner must fit the separately retained package. Geometry does not generate electrical/thermal coefficients or a dielectric strength rating.

The model uses:

```
Ifast = Cf * (V - Vold) / dt
Ia = (V - u) / Ra(T)
Il = V / Rl(T)                    only if explicitly retained
Ca * (u - uold) / dt = Ia
Ct * (T - Told) / dt = Ia^2 Ra(T) + V Il - h (T - Tamb)
R(T) = Rref * exp(alpha * (T - Tref))
```

Temperature and polarization are solved simultaneously with actual circuit nodes. Resistance positivity/numerical support is checked across both ends of the full retained temperature domain. Ambient is the component's actual prescribed environment sampled at the accepted interval midpoint, consistent with source-event intervals: a right-sided ambient jump exactly at an endpoint must not heat the preceding interval. It is not a fabricated solved package temperature. Individual path temperatures do not replace or silently change original relay coil, semiconductor or fuse thermal models.

Field energy is `.5 Cf V^2 + .5 Ca u^2`; the BE field defect is `.5 Cf dV^2 + .5 Ca du^2`. Relaxation/leakage heat transfers internally into the thermal reservoir. Combined work closes against **field increment + thermal increment + ambient export + BE defect**, without subtracting the generated heat a second time. Ambient export is signed. Representative `V / electrode separation` is descriptive, not a spatial field solve or breakdown criterion.

## Common-network integration

- `CoupledFamilyExperiment.Dielectrics` retains an optional bounded network of 1–12 independently identified paths. Existing originals remain unchanged unless the user explicitly adds paths.
- Coupled nested format 2 retains complete dielectric records. Format 1 is preserved for originals, including omission of the new null extension field. Full original coefficient/geometry provenance, revision/page, optional uncertainty and scalar validity survive roundtrip; new records require all fields and reject duplicate/unknown fields.
- Main coefficient edits and the older family editor preserve attached networks instead of dropping them during reconstruction.
- `AssemblyDielectricStamp` registers both independent states per path and contributes actual equal/opposite currents to its real terminal nodes. No inferred ground or hidden resistor is inserted.
- Original standalone family-fixture solvers explicitly refuse an attached extension they cannot solve, directing the owner to the common assembly instead of silently ignoring the added physics.
- Existing topology review now recognizes retained dynamic reference paths and distinguishes them from DC grounding/isolation certification. General accepted-history reconstruction includes dielectric electrical/thermal/charge residuals.
- The editable common-mode optocoupler starting graph has separate finite actual LED differential/common-mode sources and collector supply/load. Its explicitly added A-to-C path produces real primary-to-secondary displacement/absorption loading. It is educational, not a calibrated CMTI fixture. Nothing was executed this round.

## Physical UI

- Main right-side controls open transactional path construction editing and an accepted-history inspector. Top transport and wire selection behavior were not enlarged or changed.
- The editor can explicitly add/remove a path, edit independent electrical/thermal coefficients, retain/omit leakage with human attribution, edit independent electrodes/material, and replace the complete strict network atomically. Undo/redo retains the full main document.
- Main/board/assembly cutaways render retained electrodes, separate bonds and translucent dielectric faces through the common physical body path. There is no metal rod bridging the plates. Explanatory dashed field arrows are shown only with accepted interval evidence. The dielectric color maps its actual retained temperature domain; it is not calibrated thermography, moving carriers, a damage indicator or manufacturer CAD.
- A separate electrode view and actual endpoint/interval plots preserve initial state values but never fabricate initial current/work. Unknown leakage plots/CSV cells remain unavailable, not zero.
- Whole-construction evidence and main export ledgers include independent electrical, thermal, geometry and terminal-binding records.

## Actual accepted evidence and local characterization

- Dedicated interval/history receipts independently reconstruct added-path currents, field storage, method defect, resistor heat, thermal storage, signed ambient work, and their closures. They compare reconstruction against accepted stamped evidence.
- Charge/support audit exports dimensioned bounds, margins, comparison tolerances and outside counts. Energy/heat upper bounds derive from retained voltage/resistance support, not the observed value itself. It reports actual sampled `dt / R(T)C` and ambient thermal time ratios without inventing an accuracy threshold.
- An explicitly selected pin partition decomposes complete accepted boundary current into the added path contribution and the original-core remainder. Internal paths wholly on one side cancel. Fast/relaxation/leakage charge are distinct, and actual nodes shared across the chosen partition are identified. This is current accounting, not automatic safety-barrier classification or a hypothetical rerun without parasitics.
- Local frequency response linearizes both polarization and thermal equations at one actual accepted endpoint; fixed-temperature and two-way electrothermal modes are separate. Frozen poles, temperature/ambient transfers and apparent admittance are labelled local and are not nonlinear stability or dielectric certification.
- Full **added-network-only** port matrices and explicit open/finite Thevenin loading retain every package port, refuse singular/ill-conditioned floating cases, and close local source/resistor/port power. Original core/optical/coil/fuse conduction is deliberately excluded from this local matrix, never misrepresented as the full device transfer.
- Local sweeps compare matched fixed-T/electrothermal derivatives at explicit log frequencies. Local exports recompute current settings rather than publishing cached mismatched results. Normalized phasors are infinitesimal derivatives, not allowed finite-amplitude operating stimuli.
- Actual same-document step-refinement comparison uses shared accepted endpoints only, reports unmatched endpoints, explicit time tolerance and dimensional normalization floors, and compares cumulative work separately. It starts no solve and invents no interpolation, convergence order, pass percentage or manufacturer truth. Existing parent half-step controls supply the retained run pair.

## Validation status

No build, executable tests, CI or `tools/static_checks.py` was run. `DielectricPackageTests` are registered but **unexecuted**. Source grammar and XML checks are source inspection, not compilation, WPF rendering, serializer execution, numerical convergence, transient validity or performance proof.

Source-only results at this checkpoint: 34 changed/new C# files parsed without grammar errors; 59 XAML files parsed as XML without errors; `git diff --check` clean. A narrowed 47-file member heuristic found only two omitted-namespace and one tuple-return false positive; this is not a C# binding proof.

Production additions against `fc8fa6f`: **2487 nonblank/noncomment lines; 2028 conservative identifier-bearing lines**, excluding tests/docs/blanks/comments and brace-only lines in the conservative measure. No generated/moved code counts toward the threshold.

## Remaining scope, without completion claims

- The new network is explicit opt-in; unretained real parasitics/leakage remain Unknown. It does not automatically qualify existing catalog items.
- This attachment currently belongs to the six coupled-family constructions above, not every instrumented/analog/legacy family. Other families retain their existing separately declared terminal C/leakage laws and remaining gaps.
- No original manufacturer datasheet/CAD verification, commercial ordering-code qualification or safety certification occurred this round. All new defaults are explicitly educational assumptions.
- No dielectric avalanche/breakdown, partial discharge, arc, surface tracking, aging, cross-path spatial heat flow, certified creepage/clearance, measured CMTI or calibrated multiscale absorption spectrum is fabricated.
- Original relay bounce/welding/core loss/thermal-feedback gaps, optocoupler reverse/avalanche/thermal qualification, thyristor switching qualification, fuse inductive clearing and other family-specific limitations remain. Original capacitor/inductor/diode manufacturer acceptance is still incomplete.
