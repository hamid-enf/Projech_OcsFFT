# Analog-family expansion: physical tracks, digital-pot IC, incandescent filament and general op-amp

Implementation checkpoint, not whole-program completion or runtime acceptance. No build, executable test, CI or `tools/static_checks.py` was run. All coefficients and package dimensions added here are explicitly educational UserDefined assumptions. No actual manufacturer ordering code was qualified or silently assigned typical/limit specifications.

## Delivery boundaries

| Family | Physical graphics | Operating equations | General project integration |
|---|---|---|---|
| Rotary / slide / screw-trimmer potentiometers | Fixed housing and separate moving shaft/handle; shared placement/editor meshes; A/W/B pins | Independent resistance, taper, termination/contact R and imposed temperature; loaded currents, heat, RC transient, AC/noise characterization | Catalog, placement, three-terminal routing, compiler, save/load schema 44 and editor integrated |
| Digital potentiometer IC | Separate eight-pin molded IC with marked pin 1; no imaginary analog shaft | Supply/reset, volatile code, 16-bit edge-driven toy SPI, finite on/off switch R, quiescent supply current, loaded analog equilibrium | Standalone connected workbench, NOT general-project digital/mixed-signal stamping or catalog placement |
| Incandescent lamp | Bulb envelope, base contacts, supports and filament; accepted-temperature display | Temperature-dependent R coupled to electrical source R and implicit heat equation; thermal inertia, cooling and gray Planck radiation | Standalone source/lamp workbench, NOT a fixed-resistor substitution in the general project |
| General operational amplifier | Independent eight-pin package and named pin contract | Finite input/output R, open-loop gain, dominant pole, slew, actual rails, output-current compliance and resistive feedback/load solve | Standalone connected workbench, NOT general-project arbitrary op-amp netlist stamping |

The main right-side component-library card exposes the three standalone workbenches. Analog potentiometers are actual selectable built-in project parts, not catalog-only entries. Top transport height and wire-selection dock behavior were not changed.

## Analog potentiometers

Stable IDs:

- `potentiometer.rotary.educational`
- `potentiometer.slide.educational`
- `potentiometer.trimmer.educational`

`PotentiometerModel` retains bounded attributed electrical inputs independently of `PotentiometerPackage`. Linear/log/reverse-log shapes are explicit monotone mathematical taper laws. Mechanical fraction is not assumed equal to loaded output voltage fraction. Every terminal needs an explicit net; neither W/B rheostat strapping nor an electrical reference is invented.

The physical resistive star consists of A-to-tap upper track, tap-to-B lower track and tap-to-W sliding contact. End terminations and contact R stay positive even at travel endpoints. `PotentiometerNetwork` performs an exact positive star-to-delta reduction into three external resistor branches. It therefore adds no hidden graph net or mutates physical connectivity. Accepted evidence independently reconstructs the physical star currents/heat and checks delta/physical power equivalence. The reduced delta resistor heat must not be described as individual physical track-segment heat.

The project stores the entire attributed model in schema 44; schema 43 and earlier supported schemas migrate. A whole-track primary is retained only as an exact summary; the nominal two-terminal value editor refuses to discard the independent construction. Evidence action visibility includes these multipart constructions. Existing analysis value-map snapshots now retain both magnetic and potentiometer models instead of dropping them during copies.

The editor supports bounded attributed JSON import/export, fixed-position physical preview, source/load/output-C fixture settings, static position sweeps, analytic linear RC AC sweep, Johnson noise and actual existing BE/TR solver trajectories. Original project endpoint evidence is explicitly a frozen read-only snapshot captured on opening; it is not relabeled as the result of unapplied edits. Cursor selects actual accepted samples. Changing inputs clears prior electrical and physical review evidence. Worker cancellation never presents partial history as complete.

Noise assumes source R, all physical track/contact resistors and load are at the imposed temperature. The reported white Johnson density and integrated one-pole kT/C noise are analytic statistics, not generated stochastic contact-noise traces. Taper, contact excess noise, wear, bounce, mechanical dynamics and thermal feedback are omitted. Whole-track validity boundaries do not constitute a position-dependent partial-track hot-spot rating; the report states that limitation. Construction edits are static configurations, not live moving-contact transients.

## Digital potentiometer IC

This is an independent IC state machine, not an analog pot with a digital-looking slider. Its explicit educational protocol is intentionally NOT claimed compatible with any manufacturer:

- Mode: idle-low SCLK, rising-edge capture, MSB first, exactly sixteen bits under asserted CS.
- `0x11,data`: write volatile wiper code.
- `0x20,0`: shutdown W contact while retaining the end-to-end track and volatile code.
- `0x21,0`: wake using the retained code.
- A valid CS-high/clock-low power-on event sets the specified reset code. Exact zero supply loses volatile state. Unsupported brownout, rail reversal or overvoltage is refused.

Actual event timestamps must strictly increase; data/CS setup and clock half-period support are checked. CS release commits only a complete supported frame. The command helper first validates the entire edge sequence on a clone and only then changes the retained IC, so a rejected batch cannot half-write its code. Receipts include actual supply/CS/SCLK/SDI levels, frame word, captured-bit count and committed code. Complete-code sweep runs every actual protocol transaction before solving its loaded static analog equilibrium.

Analog A/W/B stay inside actual supply rails. No absent ESD/clamp, power-off signal-overdrive, logic-voltage threshold, EEPROM endurance, charge injection or settling-time model is guessed. Shutdown uses finite off R; it does not become mathematically infinite. Powered quiescent supply current contributes explicit supply power. Analog/track/contact/load/source powers are accounted separately. Logic switching energy remains Unknown and is not represented as verified zero loss.

Top-view educational pin order is 1 CS, 2 SCLK, 3 SDI, 4 VSS, 5 B, 6 W, 7 A, 8 VDD. This eight-pin package is independent of the three-terminal analog potentiometer packages.

## Incandescent filament

`IncandescentLampModel` retains positive linear R(T), constant heat capacity, support conduction, emitting area, gray emissivity, imposed ambient and explicit material/current boundaries. `LampPackage` independently stores representative bulb/base/filament-display dimensions. Display coil turns do not set R or thermal area.

The connected fixture solves `I=Vsource/(Rsource+Rfilament(T))`. Accepted temperatures solve the implicit BE heat balance:

`Cth*(Tnew−Told)/dt = I(Tnew)^2*R(Tnew) − epsilon*sigma*A*(Tnew^4−Tamb^4) − K*(Tnew−Tamb)`

A conservative heating-slope bound ensures the implicit residual remains monotone before bisection. Source switching edges split intervals exactly. Interval-start inrush and accepted-end currents are checked against the explicit support boundary. Unsupported maximum temperature is refused rather than showing an invented filament-burnout waveform.

The work/heat ledger reports endpoint-quadrature Joule input, ambient radiation/conduction, enthalpy and thermal equation/energy residuals. Electrical source input equals filament heat plus source-R heat at each algebraic endpoint. Energy closure of the discrete heat equation is NOT a temporal accuracy certificate. Half-step comparison retains the exact same fixture and reports differences without convergence claims.

Gray Planck exitance is integrated over 380–780 nm by Simpson quadrature and multiplied by explicit area/transmission. Spectral exports are radiant watts, not lumens. Visible output is absolute emitted radiation after the assumed envelope, while the thermal equation subtracts ambient blackbody exchange. Filament mesh color is explicitly an artistic temperature map, independent of the quantitative spectral calculation. No calibrated photometry, ambient light casting, gas convection, envelope heating, tungsten resistivity curve, evaporation, life or thermal-failure qualification is supplied.

At an exact pulse boundary, an accepted endpoint's electrical source column denotes its left-interval drive; no new right-limit algebraic state is fabricated. Initial filament temperature equals the prescribed ambient, not a steady powered thermal state. This permits actual thermal startup/inrush.

## General op-amp

`OperationalAmplifierModel` is a general single-pole educational operational amplifier, not an instrumentation amplifier, comparator or high-speed multipole part. Actual rails and headroom limit its internal output-drive target. Its state rate has a dominant pole and explicit slew bound. Output current is a smooth finite-compliance function of drive/output voltage difference and output R. Input differential R and offset participate in the actual nodal equations.

The source-R / IN+ / finite differential-R / IN− / Rf / Rg / OUT / load fixture solves both input-node equations and output nonlinear KCL at each accepted state. An implicit BE scalar signal-state equation is solved with bracketed bisection and the actual closed-loop negative feedback. Startup is its DC equilibrium. Unsupported common-mode voltage is refused, not extrapolated into unknown phase reversal or input clamp behavior.

Both supply rails have explicit class-B load-sourcing/sinking plus quiescent currents. Supply/input/external-resistor/output-stage macro dissipation bookkeeping is reported. The internal signal-state voltage is not claimed to be a physical stored-energy capacitor, and macro heat is not manufacturer-calibrated silicon dissipation. No noise, CMRR/PSRR, protection, thermal feedback, recovery or capacitive-load stability is supplied. Half-step results are differences only.

Representative single-amplifier package: 1 NC, 2 IN−, 3 IN+, 4 V−, 5 NC, 6 OUT, 7 V+, 8 NC. NC pins are not internally joined. Package geometry never implies an electrical specification shared with the separate digital-pot IC.

## Verification and remaining scope

`ExpandedAnalogFamilyTests` was authored and registered, NOT executed. It covers attributed track roundtrip and project retention, taper endpoints, star power/KCL and voltage-gauge invariance, loading/pole response, actual BE/TR RC initialization, atomic compiler expansion, digital reset/frame/shutdown/wake/code sweep, lamp heating/cooling/energy/edge splitting and op-amp feedback/current/power bookkeeping.

Only source syntax trees, member-name inspection, project/XAML XML and whitespace diffs were inspected. These checks do not prove compilation, numerical behavior, WPF layout, picking or general regression acceptance. Owner-run validation must include project schema 43/44 migration, placement/edit/apply/cancel and reload, analog three-pin routing and actual endpoint inspection, SPI timing/unsupported-frame edges, supply brownout/analog overdrive refusal, lamp inrush and hot-boundary cases, op-amp rail/current/slew behavior and temporal refinement.

All requested families remain in scope, but the full list is NOT complete. Relays, SCR/TRIAC/DIAC, optocouplers, protection, sensors, power-management devices and connectors still lack the requested complete physical-and-operational implementation. Instrumentation/high-speed amplifiers remain separate outstanding families. General-project integration remains outstanding for the three new standalone macros and earlier semiconductor workbench models. Manufacturer qualification for prior passive/diode families remains incomplete. This checkpoint must not be labeled overall readiness.
