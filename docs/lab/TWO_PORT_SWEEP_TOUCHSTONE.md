# Two-port sweeps and bounded Touchstone 2 interchange

## Delivered source behavior

Extends the existing local two-port characterization across 3..513 log-spaced
frequencies using AC start/stop, the two existing port definitions, ambient and
configured probe loading. Original AC drives remain suppressed; configured DC
bias remains active for supported local tangents. No schema or authored circuit
change. Two full basis solves and supported bias preparation occur per frequency.

Each requested frequency is retained as an accepted network or explicit refusal.
Missing numerical S conversion is distinguished from an entirely failed Z solve.
No interpolation, replacement draws, zero filling or silent deletion of invalid
frequencies. Cancellation publishes no partial campaign. Whole-band dense/bias
work score is bounded at 200 million; it is not a measured timing guarantee.

Per-frequency and aggregate diagnostics include reciprocity mismatch, minimum
Hermitian(Z) eigenvalue and maximum S singular value. The last is calculated from
the largest eigenvalue of S^H S using scaled complex entries, rather than checking
only |S21|. With positive real wave references, ||S||2 <= 1 is a single-frequency
non-amplifying power-wave check, not a broadband passivity, causality or stability
certificate. No fixed physical pass/fail tolerance is invented. Grid peaks or
invalid intervals can be missed between evaluated frequencies.

## Export

Diagnostic CSV preserves every requested frequency, failure message, diagnostics
and complete accepted single-frequency Z/Y/S reports. It remains a multi-section
CSV, not one rectangular table.

Complete S sweeps can export Touchstone Version 2.0, extension .s2p:

- option line Hz S RI, all numbers invariant culture with 17-digit formatting;
- [Number of Ports] 2 and explicit frequency count;
- [Two-Port Data Order] 21_12, records ordered S11 S21 S12 S22;
- [Reference] with both real positive per-port resistances, including unequal ones;
- [Matrix Format] Full, [Network Data] and [End];
- bounded sanitized ASCII comments identifying captured port polarity and limits.

The entire standard export refuses if ANY frequency failed or any S entry is
undefined/nonfinite. The exporter also rechecks strictly increasing frequencies,
matching per-frequency port identities/references and network frequency fields.
No partial standard file is written. Reference resistances normalize waves; they
are not extra stamped test loads. A standard format does not extend physical
model validity or establish RF calibration. UI uses UTF-8 without BOM; emitted
content is ASCII-compatible.

## Strict subset inspection

`TouchstoneTwoPortReader` inspects only the explicit format above, not arbitrary
Touchstone files. It accepts comments/whitespace and case-insensitive keywords,
but requires Version 2, positive real same-line references, explicit Full matrix,
21_12 ordering, Hz S RI, one complete nine-token record per line, 2..513 strictly
increasing positive frequencies and complete frequency count/[End] state.

Other units, dB/magnitude-angle, wrapped records, noise sections, complex references,
legacy Touchstone 1 or unsupported keywords refuse; they are never guessed. Files
are limited to 2 MiB. The export UI runs this strict reader on generated content
before writing as a structural self-check, NOT independent standards certification.

A separate file picker allows inspection of supported external files, showing
references/frequencies and magnitudes without modifying the circuit. Comments do
not establish net identity, calibration or measurement provenance. No interpolation,
model import, de-embedding, circuit replacement or automatic comparison tolerance.

## Lifecycle and bounds

UI uses existing generator/PSU policies, captured physical probe load, graph,
primitives, values and diodes. It shares the analysis busy guard and checks runtime
epoch/token before publishing. Invalidation clears cached sweep/export state.
Current matrix solves are not individually interruptible. Domain validity metadata
uses the existing sharing convention; concurrent external mutations are unsupported.
Read/write errors and export refusals are shown instead of producing plausible
empty network data.

## Registered tests — NOT executed

`AcTwoPortSweepTests` is registered in SelfTestHost: frequency-flat resistor bridge,
unequal-reference exact RI round trip under non-English culture, data ordering,
model-validity refusals blocking standard export, unsupported format/missing end
refusals and a synthetic S matrix whose largest singular value differs from its
forward transmission. No external instrument/tool interoperability run was done.

Only source inspection, changed C# syntax parsing, member/definite-assignment scans,
XAML XML/name/handler checks and diff whitespace checks. No build, CI, executable
tests, Windows visual/input acceptance or numerical runtime proof.

## Remaining full scope

No complex-reference/mixed-mode waves, fixture de-embedding, cable propagation,
radiation/distributed EM, calibrated material losses, semiconductor charge/recovery,
electrothermal/noise-wave coupling or physical RF accuracy guarantee. General
uncertainty/equipment physics, persisted mechanical routing, exact PCB geometry,
full graphics/reference review and integrated Windows acceptance remain open.
