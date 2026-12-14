# Main physical bench/contact checkpoint

This checkpoint adds operational contact/equipment integration to the existing shared physical engine. It is **not completion of every requested family, physical package, part number or electrical domain**. No new manufacturer-qualified part number or datasheet claim is introduced.

## Authoritative document and derived equations

The main graph, actual retained component records, placement map, boards, seating, jumper constructions and equipment settings remain authoritative. `ProjectPhysicalInfrastructure` compiles their existing finite contact, lead, strip, jumper, coupling and front-end equivalents into one separately attributed multiport in the *same* nodal/state solve. It does not ideal-merge holes or turn the derived multiport into a user-placed catalog component. Actual component/interface/node origins remain exportable. The explicit datum is retained; the derived graph may mark that already selected datum for existing equipment builders, never invent another reference.

Infrastructure retains up to 160 node definitions, 512 branches and 32 interfaces, subject also to the shared engine's stricter total 160-unknown and 40-component limits. Unused internal unknowns, unsupported branches, invalid holes and conflicting aperture occupants are refused. Initial internal copper/capacitor potentials and ideal series-inductor currents are explicitly zero; external initials must match authoritative main-node initials. This is not an operating-point initialization.

Schema **46** retains the explicit nominal-infrastructure permission. Default exact mode refuses uncertain infrastructure intervals. Nominal mode selects the retained typical infrastructure coefficient while preserving original bounds and evidence; it does not perform uncertainty propagation or authorize using typical actual-component parameters as limits. Older schemas cannot claim this new explicit permission. Assembly format v3 retains complete infrastructure laws and refuses old-version spoofing. Importing a compiled multiport as an authoritative main-project replacement is refused: retain/reopen the original main project instead.

## Operational UI paths

Inside **MAIN project shared physical analysis**, use **Edit actual rigid board seating**:

- Select an actual retained package and actual board.
- Inspect/export exact package pin endpoints, board-hole coordinates and occupied-aperture inventory.
- Enter exact `pin,strip,zero-based-position` rows, or request bounded candidate discovery using actual fixed-lead geometry.
- Candidate discovery does not edit anything. Review/copy assignments, review the rigid fit, then explicitly seat the complete pattern.
- Every actual lead needs one distinct available aperture. Lead radius, insertion depth, one-board rigid alignment and body/actuator envelope are checked. Board top is local **Z=0**, matching the existing board scene; board height is not the top coordinate.
- Unsupported flexible/bent leads, moving connector contacts, stretching packages and bridging multiple boards are refused rather than replaced by a generic footprint.
- Detach removes persisted contacts/mounting, not authored logical wiring. Seating preserves authored electrical net assignments; obsolete route controls on the moved package are discarded for endpoint rerouting, not interpreted as electrical disconnection.
- Staged operations use complete-document undo/redo and only affect MAIN after explicit adoption. Closing cancels the staged document.

The preview reuses actual board apertures/legends, retained placed package/actuator geometry and actual jumper paths. Instrument electrode markers reflect persisted actual tip locations; markers never create contacts. Generic legacy linear-passive bodies remain representative declared footprint bodies, not manufacturer CAD or material-qualified cutaways.

Use ordinary main equipment panels for retained supply/generator/scope settings and actual electrodes. The main physical runtime now publishes accepted supply readbacks and complete-history scope receiver replay through the existing receiver/filter/noise/ADC/trigger/display path. Receiver replay does not inject receiver noise back into the electrical circuit. HOLD is respected. A short record, missing return or unsupported sampling legitimately refuses acquisition; it does not fabricate traces. Supply displayed trips are accepted-memory receipts and do not overwrite authoritative initial trip state or invalidate the trajectory fingerprint.

The derived bench sampling campaign combines retained waveform/noise/receiver ceilings with the requested main step. The compiled interval ceiling can be smaller than requested, without changing the authoritative request. Campaigns exceeding the nominal 32000-interval budget are refused before running. Hybrid/recovery subdivision can still exhaust the actual record budget. This is sampling support, not LTE control or convergence proof.

## Finite source and storage semantics

R/C/L branches use the shared accepted backward-Euler interval equations. Private copper voltages and series-inductor currents are real unknowns. Bench generators use retained finite output impedance, waveform and seeded mathematical source noise. Supply branches use finite-output single-quadrant CV/CC, explicit leakage/output capacitance and protection memory.

**Protection decisions apply to the next interval.** The decision endpoint's current describes the preceding interval; no post-trip re-solve or asynchronous threshold localization is claimed. Reverse-polarity supply drive is refused. No arc, destructive-fault, transmission-line or manufacturer protection-delay behavior is invented.

Exact attributed nonideal legacy linear passives can reuse their existing full linear equivalent compiler: ESR/ESL, terminal shunts, primary-side leakage and absorption branches stay separate. Extra thermal, nonlinear-storage, material/construction, winding, tuning, frequency-qualified, double-layer, oxide, layered and film-roll laws are refused rather than silently reduced to a scalar. This does not complete original capacitor/inductor/diode qualification.

## Read-only infrastructure receipts

**Explore actual finite network receipts** provides:

- Accepted interval navigation with original branch identity, current sign, voltage, power, work and exact observations.
- Independently reconstructed private-node and interface KCL from attributed branch currents.
- Per-branch storage change, backward-Euler method defect, resistor loss, generator/supply work and regulator export identities.
- Duration-weighted extrema/RMS/charge/work summaries without invented initial currents.
- Declared branch-class graph islands and one explicit shortest-edge-count path, without treating a capacitor as a resistive DC path or claiming path sums are terminal impedance.
- Explicit accepted-window current/voltage/work/threshold measurements. Partial intervals use held endpoint overlap weighting, never interpolated current or prorated stored-energy change.
- Streaming CSV exports of branch intervals, copper KCL, branch summaries, incidence and actual occupied apertures; partial output is staged before replacing the chosen receipt file.
- A read-only scope replay and accepted supply endpoint review.

Small represented-law residuals are not numerical convergence, continuous energy, thermal rating, safe operating area, calibration or manufacturer qualification certificates. Topology review excludes paths through other main components outside the selected multiport.

## Source-only review, not executable validation

Per owner instruction, **no build, executable tests, CI or `tools/static_checks.py` was run**.

At this checkpoint:

- Tree-sitter C# source parsing: 33 changed/new C# files, no syntax error nodes.
- XML source parsing: 59 app XAML files, no XML parse errors.
- Source member-access heuristic: 19 findings, all in pre-existing unrelated locations; none reported for this round's new files. This heuristic is not a compiler/type checker.
- `git diff --check`: clean.
- New self-tests are written and registered through the existing main-physical test case, **not executed**. They cover infrastructure roundtrip/contracts, graph-view separation, explicit policy/schema protection and an actual shared finite-driver/contact/capacitor solve contract.
- Source count against the preceding checkpoint: **2724** production additions after excluding identical removed lines, blanks and comments; **2047** after additionally excluding standalone braces, imports and namespaces. Tests/docs are excluded. This is a source-accounting result, not behavioral coverage or a completion percentage.

Still outstanding: full manufacturer datasheet/page/revision/min-typ-max qualification, faithful CAD/material/cutaway rendering across every requested package/family, complete operating-domain coverage, unsupported nonlinear/material legacy adapters, physical event localization, broader mechanical insertion support and owner-run combined build/runtime verification. Do not describe this checkpoint as all remaining work completed or verified working.
