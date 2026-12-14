# Peripheral IC finite-pin physics checkpoint

Round baseline: `68828b2`. Current branch: `arena/53376ff1-projech-ocsfft`.

## Validation boundary

**No build, executable tests, numerical examples, CI or `tools/static_checks.py` were executed.** The standing owner instruction remains source-only. New tests are authored and registered for owner execution. Source grammar/member/XML inspection is not compilation, WPF binding, numerical convergence or hardware validation.

This checkpoint does not complete all requested families or manufacturer-numbered parts. It extends actual educational common-network models. There are still zero manufacturer-verified executable profiles established by this work; original datasheet/revision/page/conditions/lifecycle evidence was not fetched or guessed.

## Added actual functions

### Parallel ADC8

- Independently wired VDD/VSS, AIN, VREF, START, OEN, RESETN, Q0..Q7 and BUSY.
- Accepted rising START captures actual signal and actual reference; code is `clamp(floor(256*AIN/VREF),0,255)`. Reference must exceed its independent minimum. Above-reference input saturates but must still remain inside actual operating rails.
- Explicit acquisition-spacing support and conversion latency, with completion deadline included in the existing shared hybrid event clock.
- Reset aborts conversion; START while busy is explicitly refused. A held numeric sample is not secretly resampled as analog inputs change.
- BUSY, parallel outputs and output enable are finite delayed electrical branches, not hidden ideal voltages. Conversion completion and actual electrical output settling are different events.
- Actual pin capacitance, input leakage, idle supply current, resistor heat and junction/ambient state remain in the shared solve.
- The decision aperture is idealized numerical sampling, **not** a charge-calibrated sample-and-hold or transistor-level SAR. No internal sampling capacitor or conversion energy is fabricated. There is no commercial accuracy/noise/INL/DNL/acquisition-settling claim.

### Latched passive DAC8

- Independently wired parallel D0..D7, falling LOADN, RESETN, EN, VREF and OUT.
- Actual sampled bus capture has represented setup/hold requirements. Data changes alone do not update the latch; reset clears it.
- Eight real branches connect OUT to actual VREF/VSS. Bit k uses `Rbase/2^k`; the enabled network has equivalent resistance `Rbase/255` and unloaded ratio `code/255`.
- Actual reference supplies output current and droops according to its external source impedance. External output load/filter determines real voltage/settling. No hidden ideal DAC source or buffer is inserted.
- EN low leaves explicitly finite code-dependent off leakage. Reference bias, analog/input leakage and pin capacitance remain separately present.
- Every resistor's terminal work and heat enters the existing all-pin/thermal receipt. Local frozen-code AC automatically includes these real resistor branches.
- This is an explanatory passive divider DAC, not a commercial buffered or current-steering part or a guarantee of differential/integral linearity.

### SPI SRAM256

- Actual finite-source CSN/SCLK/MOSI, powered RESETN and finite tri-state MISO. Mode zero only; rising edges receive, falling edges request transmit changes, MSB first.
- 256 independent eight-bit volatile cells, explicit initialization byte, separate receive/transmit framing, address, write-enable and staged payload state.
- Exact educational opcodes: `0x06` WREN, `0x04` WRDI, `0x05` status, `0x03` sequential read, `0x02` sequential write. Read/write includes one actual address byte; sequential address wraps modulo 256.
- Complete WREN/WRDI transactions publish on CS release. Writes require prior completed WREN and stage one through 256 complete bytes. Cell changes publish atomically at accepted CS release, then WEL and staging count clear.
- RESETN aborts framing/staged data and clears WEL but preserves powered cell contents. Actual power/thermal disable restores explicit volatile initialization fill; no nonvolatile retention/endurance is invented.
- Unsupported opcodes, partial bytes/frames, command-only payloads, CS changes while clock high, represented setup/hold/edge-spacing/recovery violations and oversized writes are refused explicitly.
- All updates occur inside the existing clock's copied candidate dictionary. A refusal does not publish candidate memory to the authoritative accepted run.
- Memory bits are logical state, not declared electrical field energy. Explicit idle/branch power remains an educational approximation, not SRAM transistor-array power calibration.
- This is not a 25xx EEPROM, flash, manufacturer SPI profile or support for modes 1/2/3.

### External-ramp PWM controller

- Actual externally wired RAMP, DEMAND, CS, EN, RESETN, GATE and FAULT.
- Independent offset/hysteresis comparator forms gate requests from actual demand-minus-ramp. No hidden oscillator/ramp, automatic frequency or fixed duty is generated.
- Actual CS voltage latches a fault. RESETN clears it; fault dominates gate requests. A real external shunt/measurement network is required to make CS represent current.
- GATE and FAULT are actual finite outputs. The controller alone does not create a buck/boost/flyback converter or drive an unconnected switch magically.

### Finite H bridge

- Actual EN, IN1, IN2, CS, OUT1, OUT2 and FAULT.
- Active two-leg direction/brake states use existing independently retained finite source/sink rail resistances. Coast preserves only finite leakage and explicit pin C.
- Changed commands immediately commit coast for the next interval, cancel prior pending drive and start an explicit accepted break-before-make deadline. Further changes restart it. Final drive still has the declared output delay.
- Actual CS voltage latches a fault and coasts. EN low clears it. This is fault detection/disable, **not** an automatic ideal current clamp.
- Independent actual leg resistance/coast witnesses avoid inferring switch selection from accidentally equal resistance values.
- No hidden motor, mechanical inertia/back-EMF, body diodes, flyback clamps or damage model. An inductive circuit without actual external recirculation can exceed the supported rail envelope and be refused. Resistive starting graph deliberately makes no motor claim.

## Persistence, selection and compatibility

- Five explicit function IDs join the existing selectable common-network GeneralPurposeIc construction and workbench recipes. Their descriptions expose actual scope rather than assigning commercial PNs.
- Function-specific coefficient inventories extend the independent attributed model only for new functions. Existing twelve functions retain their old inventory and strict JSON output contract. No old coefficient receives a new inferred meaning.
- JSON requires the complete exact function-specific inventory, original attribution, known law/version/function and exact scalar validity. Existing nested analog format 4 remains; ordinary old constructions are not rewritten as new functions.
- Existing single/atomic coefficient editors use actual effective input rules and preserve evidence. New assumptions remain UserDefined, not manufacturer specifications.
- Physical envelope/pin inventory stays independent from electrical law. Geometry is explicitly explanatory, not manufacturer CAD or numbered package pinout.

## Physical graphics and operational inspection

- Actual-state cutaway graphics add conversion/result bank, weighted resistor bank, 16x16 SRAM cell map, PWM control/output blocks and bridge legs.
- ADC progress represents accepted aperture-to-scheduled-completion time, not analog comparator internals. SRAM colors represent retained byte values and selection address, not microscopic cell imaging. Bridge colors follow actual committed drive/coast/fault words, not mechanical motion.
- New inspector tab shows actual retained words and a hoverable 256-byte map. Pin colors and temperature remain actual accepted voltage/junction evidence from existing snapshots. DAC OUT is explicitly marked as a physical output despite belonging to the analog summing network.
- Existing right-side controls add actual conversion, DAC loading, SPI bytes/cell changes, peripheral timing/state, PWM/bridge exposure, code occupancy and exact memory refinement reports/CSV. No transport-dock expansion or automatic wire-selection dock change was introduced.
- Separate LOCAL response freezes conversion/code/protocol/controller/bridge state and deadlines. It is not ADC sampled-data transfer, PWM loop stability, bus timing, motor response or manufacturer bandwidth/PSRR qualification.

## Independent diagnostics

- ADC review reconstructs quantization and scheduled latency from actual aperture pins, checks held-sample immutability and completed latch transfer. Code occupancy counts apertures, not solver endpoints; empty/unvisited bins are not fabricated missing-code/DNL evidence.
- DAC review independently sums bit conductances to reconstruct actual OUT/VREF branch currents and Joule heat. Unloaded diagnostics use the actual instantaneous reference and do not replace the loaded trajectory.
- SPI review independently thresholds actual accepted bus potentials, decodes MOSI/MISO bytes, reconstructs WEL/write framing and checks every retained cell against expected transaction publication/reset behavior. Actual MISO settling/gray mismatches remain visible even when logical memory is correct.
- Timing review derives represented DAC setup/hold, SPI setup/hold/alternating-edge/recovery, ADC spacing/completion and bridge dead interval witnesses. Hidden analog crossings, glitches and metastability remain unresolved.
- State audit checks integer/mask bounds, finite deadlines/reference support, SRAM cell bytes, DAC branch count and actual bridge coast/selected resistances with explicit units/tolerances.
- Power review integrates actual driven intervals and signed output/supply work. It does not fabricate efficiency from an incomplete subset of ports or reinterpret commanded bridge direction as shaft motion.
- Memory refinement compares only matching actual endpoints from exactly identical documents with a smaller requested solver step. Cell/word differences are exact integers, held voltages and active deadlines carry their own units. No interpolation, arbitrary normalized digital error or fabricated time-grid reduction is used.
- Existing full all-pin receipts retain pin-C stored energy/BE defect, actual resistor/idle heat, junction storage and ambient work. New DAC branches have both stamp and independent reconstruction adapters.

## Remaining requested scope

Commercial qualification remains incomplete for all newly requested ICs. New boost/buck-boost/inverting/charge-pump/offline controllers/converters, their independent power stages and HV/isolation/fault qualification were not completed. Reference/shunt/audio families and actual communications transceiver electrical protocols remain unimplemented here. The bridge is not a full motor/mechanical system; this SRAM is not nonvolatile memory. Multi-channel commercial packages and manufacturer CAD/pin numbering were not synthesized from macros.

The owner must still run compilation, WPF inspection, registered state/serialization/network-energy tests, real refinement and pre-existing regressions. No validated model was replaced or declared regressed successfully without execution.

## Final source-only checkpoint

- 33 changed/new C# files parsed with tree-sitter: zero grammar errors.
- 59 App XAML files parsed as XML.
- Selected source-only member heuristic: 52 files, two pre-existing namespace-resolution findings (`Semiconductors`, `Solver` imports in `AssemblyAnalogVariantLibrary`); not a compiler or binding proof.
- `git diff --check`: clean.
- Against `68828b2`: **2025** new noncomment identifier-bearing production lines, or 2563 nonblank/noncomment production additions including brace-only lines. SelfTest, docs, comments, blanks and all earlier rounds are excluded. This is a conservative source-size measure, not execution or fidelity evidence.
- `PeripheralIcTests` is registered, including state-machine, strict persistence, real network receipts, independent timing/state/conversion/DAC/SPI checks and actual loaded DAC droop. These tests and all pre-existing regressions remain **unexecuted** under the owner instruction.


## Subsequent external power-stage source checkpoint

See [SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md](SWITCHED_POWER_STAGE_SOURCE_HANDOFF.md) for the additive round based on `591dacd`: independently wired switched reservoirs/transfer laws, editable feedback experiment, physical terminal/node overlay and source/field/thermal reports. All executable tests remain NotRun; no commercial candidate evidence was promoted and this does not complete the phase.


## Subsequent external functional circuit checkpoint

See [FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md](FUNCTIONAL_CIRCUITS_SOURCE_HANDOFF.md) for the additive round based on `98014e0`: ten actual externally wired educational timer/comparator/logic/mux/conversion/audio/reference constructions, independent lead/source/graph editing and retained-run signal/thermal/bus receipts. Executable tests remain NotRun; no commercial PN evidence was promoted and the phase remains incomplete.
