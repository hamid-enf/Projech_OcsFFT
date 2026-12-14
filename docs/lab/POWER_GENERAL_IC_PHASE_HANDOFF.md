# Power management and general IC phase — initial implementation checkpoint

Baseline: `4456c8c`. This checkpoint starts the newly requested phase. It does **not** declare the phase, its commercial part models, all physical packages, switching converters or general IC behaviors complete.

## Execution restriction reaffirmed

The owner explicitly selected **source-only inspection** after being asked about the conflict between prior no-build/no-test instructions and the new validation requirements. No build, executable test, CI, numerical transient, manufacturer model, or `tools/static_checks.py` was run. Registered tests remain **NotRun**. No existing component has been replaced on the strength of unexecuted regression cases.

## Independent library and evidence

Namespace: `Enf.OcsFFT.Core.Lab.IntegratedCircuits`.

- Separate LinearRegulator, SwitchingRegulator and GeneralPurpose categories, IC/module type, model levels, lifecycle, original documents and exact citations.
- Original scalar min/typ/max values remain independently nullable; typical is never substituted for an unavailable limit. Unknown and not-applicable values cannot carry numeric guesses. Not-applicable claims need original evidence too.
- Independent sampled curves retain original axes, units, source figure and conditions. Curve comparisons use exact retained samples only; no implicit log/linear interpolation, extrapolation or invented graph uncertainty.
- Document metadata includes number, revision, publication/retrieval dates and original manufacturer domain. No candidate document is marked retrieved or verified.
- Package geometry retains separate min/nominal/max dimensions, local lead/pad coordinates/cross sections, pin-one/orientation, material and optional original CAD URL. It is not an electrical profile.
- Package-specific pin functions map numbered physical pins to explicitly named simulation terminals, with separate no-connects and exposed pads. Sharing geometry never shares electrical behavior.
- Functional/behavioral/manufacturer model references retain formats, ordered pins, limitations, original sources and content hashes when manufacturer-device-level. A model URL or imported adapter name does not register an executable solver engine.
- Exact cross-inventory references, duplicate IDs/fields, mismatched manufacturer source claims, malformed bounds and unknown enum/version tokens are refused by the domain/strict interchange paths.
- Candidate and full-library interchange are separate. Data-driven new candidate PNs or complete evidence libraries need no Core branch logic change. A full library import preserves evidence, packages, pinouts, models and validation separately.
- Additive merge refuses any overlapping identity, including documents/models, rather than replacing validated entries without regression. Inspector snapshot adoption changes only that inspector's local evidence snapshot, not MAIN circuit models. Undo/redo is bounded and explicit.

## Commercial candidate inventory — not operating component support

`IcCandidates.json` contains **124** distinct manufacturer-bound proposed identities from the requested scope, including audio as the eleventh general-IC subfamily. They are research candidates only, searchable in the new right-side-opened library inspector.

All source targets are explicitly **Unknown/unretrieved**. All quoted scalar fields and lifecycle remain **Unknown**. Commercial physical packages, pinouts, model bindings and execution validation inventories are empty, not guessed.

The sandbox's network host restriction does not include TI, ST, ADI, Microchip, onsemi or other manufacturer hosts. Original manufacturer PDFs/product lifecycle/CAD/model archives were **not retrieved or verified**. Candidate URLs are user-supplied or manufacturer-domain research entry points; broad entry points and constructed product URLs are labelled unverified, not asserted applicable datasheets. No retailer image, similar-part PDF or model coefficient was used as manufacturer evidence.

- MT3608 remains explicitly blocked until exact manufacturer/original source is established. No manufacturer is guessed.
- LM2662 and LTC3260 are under charge-pump, separate from inductive boost.
- Inverting LM2596 and flyback LM2577 are connection-dependent uses to qualify, not duplicate PN profiles or built-in assembled modules.
- HC, LS and CD4000 use separate exact profile IDs; similar names do not share thresholds, speed, supply or drive parameters.
- Legacy educational value is not an active lifecycle claim or new-design recommendation.
- Offline controller candidate inclusion confers no mains safety, isolation, creepage/clearance, voltage or fault qualification.

## Actual new common-network behavior: educational signed linear pass IC macro

A new independent `AssemblyAnalogFamily.LinearPassRegulator` was added rather than replacing the earlier positive regulator model.

The model supports positive/negative polarity and fixed/adjustable reference construction. Four separately selectable variants are exposed in the retained analog variant library. Positive and negative editable wired starting documents use actual external input ballast, output capacitor, ESR, feedback divider and load.

Behavior in the actual shared-node assembly stamp:

- Signed IN/OUT/ADJ/RETURN terminal currents, finite transconductance and pass headroom/resistance.
- First-order command state with explicit current slew, soft reference startup, UVLO and accepted-state hysteresis.
- Explicit finite current limit and output-dependent foldback.
- Independent junction state with actual terminal dissipation, thermal storage, prescribed midpoint ambient path and accepted thermal shutdown/restart.
- Initialization retains explicit command/startup/junction values and initial voltage-based UVLO/thermal flags. Initial current/work is unavailable, never invented.
- Common-network current/work audit, analog receipt reconstruction, physical operating review, strict nested analog format 3, full main-record editing and attributed coefficient edits retain the new model.
- The new interval inspector reconstructs signed actual port work versus thermal storage/export; exports real accepted history. Old analog energy reconstruction does not fall through to an unrelated opamp law.
- Visual body and lead geometry are retained independently. The cutaway uses actual accepted junction temperature; internal die/bonds/layout are explanatory macro geometry, not manufacturer CAD or measured thermography.

**Important pinout limitation:** adjustable macros have an explicit fourth RETURN/control/thermal-current terminal. They are **not** LM317/LM337 three-pin models. No commercial candidate identity is bound to this educational macro. Its fixed 5 V example is not a 7805 datasheet profile.

External back-power/reverse input/reverse ADJ drive is refused; reverse current protection is not invented. The wired example keeps its input source on through the represented end time rather than silently back-powering the unsupported IC from its charged output capacitor.

Manufacturer output-capacitor/ESR stability, measured PSRR/noise, internal compensation topology, calibrated startup/load transient, actual package pinouts and commercial limits are not established. Finite control/thermal dynamics alone do not establish any of those properties. Shutdown edges are accepted endpoint hysteresis, not continuous-time localized thermal events.

## UI and requested tables

From the main physical workbench/right-side actions:

- Power/general IC evidence inspector: search/filter all three categories, exact part/source/Unknown fields, readiness gates, full strict import/export, local evidence undo/redo and non-replacing additive merge.
- Real numbered package viewer is available only when actual retained package-specific pinout/geometry exists. Candidates with no geometry refuse rather than display an assumed commercial package. The viewer shows retained nominal envelopes and straight lead segments, not a fabricated imported STEP model.
- Actual signed linear regulator inspector: selected accepted endpoint, region, signed ports, thermal/control states, interval versus next committed memory, whole-history work and CSV.

The evidence inspector can export the requested nine CSV deliverables plus an explicit scope file:

1. `Linear_Regulator_Catalog.csv`
2. `Switching_Regulator_Catalog.csv`
3. `General_IC_Catalog.csv`
4. `Manufacturer_Datasheet_References.csv`
5. `Package_Geometry_Library.csv`
6. `Pinout_Database.csv`
7. `Simulation_Model_Library.csv`
8. `Electrical_Parameter_Database.csv`
9. `Component_Validation_Report.csv`

An empty exported package/model/validation table means missing records, not completed implementation or validation. Export code was not executed. The inspector never changes MAIN wiring or launches network fetch/build/test/model execution.

## Validation machinery, not validation results

`IntegratedCircuitLibraryTests` is registered in the existing self-test host but was **not executed**. It describes intended strict roundtrip, unknown-value preservation, no guessed PN binding, signed dropout/foldback, actual thermal port work and backwards-format coexistence cases.

Scalar and sampled-curve comparison APIs distinguish Unknown, Unsupported, TypicalOnly and exact available-limit comparisons. Executed measurement identity, exact model/pinout/PN, dimensions and conditions must be explicit. A typical graph or typical scalar is descriptive only, never a pass limit. Source-only records cannot create a validation pass.

Readiness inspection lists individual missing gates without arbitrary completion percentages. Current execution validation remains unqualified. Switching external-power-stage and offline safety requirements remain independently unimplemented/unqualified gates.

## Remaining phase work

- Retrieve original official datasheets/model archives/CAD and current lifecycle evidence when network access/original source documents are available.
- Exact manufacturer-numbered ordering codes/package pinouts/geometry and min/typ/max/conditions/revision/page extraction for each intended PN.
- Manufacturer SPICE/PSpice/IBIS adapter compatibility and license/content identities, not just URLs.
- Commercial positive/negative/fixed/adjustable/LDO/low-IQ/low-noise regulator profiles and calibrated stability/PSRR/noise/thermal behavior.
- Actual shared-network averaged/switching boost, buck-boost, inverting, charge-pump, external PWM and offline controller models; existing educational buck is unchanged and is not any of these new PN models.
- Actual timer/comparator/logic/mux/switch/ADC/DAC/motor/interface/memory/reference/audio runtime adapters, protocol/timing/electrical behavior, packages and UI. Candidate registration is explicitly not implementation of these behaviors.
- Owner-run builds, regression and original-reference startup/load/fault/thermal/limit validation. No existing validated model replacement until real regression acceptance.

## Source-only checkpoint results

- 40 changed/new C# source files parsed without grammar errors; 59 XAML files and the modified Core project parsed as XML. These are not compiler/binding or WPF execution results.
- `git diff --check` clean.
- Narrowed member heuristic over 48 files produced 10 findings in existing namespace imports and a `params` signature; source inspection identified them as heuristic false positives. This is not proof of complete binding.
- New production additions against `4456c8c`: **2007 conservative identifier-bearing / 2504 nonblank noncomment lines**. Tests, documentation, JSON candidate data, project-resource registration, blanks and brace-only lines are excluded from the conservative count. No generated code, moves or previous-round work counts toward this round.
- Builds, executable tests, numerical examples, source-model fetches and manufacturer validation: **not performed**.

## Subsequent finite-pin general-IC checkpoint

See `GENERAL_IC_HYBRID_PHYSICS_HANDOFF.md` for the next round: twelve independent educational general IC functions integrated with actual shared wiring, sampled events, finite output/input/analog branches, pin-C/thermal energy, physical state graphics, retained history/threshold/timing/support/refinement audits and explicit local frozen-logic electrothermal response. This does **not** complete commercial PN qualification, switching converter breadth or ADC/DAC/motor/interface/memory/reference/audio behavior. Owner-run validation remains pending; no build/tests/CI were executed. New production count for this round is separately measured against `59046b2`, not added to the prior round's requirement.

## Subsequent peripheral checkpoint (baseline `68828b2`)

See `PERIPHERAL_IC_PHYSICS_HANDOFF.md`: five new educational actual-network functions (parallel ADC8, passive latched DAC8, volatile SPI SRAM256, external-ramp PWM controller, finite H bridge), independent conversion/bus/loading/state/timing/power/refinement diagnostics and state-linked physical graphics. New effective parameter inventories preserve the earlier twelve functions' strict records. At source checkpoint this round adds 2025 conservative useful production lines, separately from previous rounds. No build/test/CI was executed. Commercial qualification, broader converters/offline/charge pumps, references/audio and complete motor/transceiver behavior remain incomplete; do not relabel this checkpoint as all-family completion.


## Subsequent external power-stage source checkpoint

See [SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md](SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md) for the additive round based on `591dacd`: independently wired switched reservoirs/transfer laws, editable feedback experiment, physical terminal/node overlay and source/field/thermal reports. All executable tests remain NotRun; no commercial candidate evidence was promoted and this does not complete the phase.


## Subsequent external functional circuit checkpoint

See [FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md](FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md) for the additive round based on `98014e0`: ten actual externally wired educational timer/comparator/logic/mux/conversion/audio/reference constructions, independent lead/source/graph editing and retained-run signal/thermal/bus receipts. Executable tests remain NotRun; no commercial PN evidence was promoted and the phase remains incomplete.
