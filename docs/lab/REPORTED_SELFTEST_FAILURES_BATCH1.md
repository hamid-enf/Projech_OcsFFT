# Owner-reported Circuit Laboratory failures — first repair batch

## Evidence and scope

The owner supplied a self-test summary: 24731 passed assertions, 56 failures; 137 of 426 Core cases ran, with 289 Core and 7 external cases skipped in this section. Those numbers are owner-run evidence only. This patch is NOT a claim that 56 failures are resolved. No build, tests, simulator execution, CI dispatch or tools/static_checks.py run was performed by the agent.

## Source causes addressed

1. **Compound pin identity.** PinId.Of previously concatenated dotted owner text with dotted pin text while Owner split at the first dot. `pin.fixture.anode` consequently belonged to `pin`, not `pin.fixture`. Complex owner segments now have a reserved-prefix reversible escape; legacy simple-owner identities such as `r3.1` stay unchanged. A pin named `w1.dot` is not split at its own dot. Added source-only assertions cover dotted owner/pin partitions, reconstruction from serialized Value, reserved dollar/prefix text, non-aliasing and legacy spelling. Existing ambiguous legacy raw dotted text is not guessed or automatically migrated: old documents containing it need explicit owner/pin resolution before conversion.
2. **State owner identity.** StateVariableId forbids dots in variable names, so its owner/variable split can safely use the last separator, preserving dotted owner names without changing serialized state text.
3. **Potentiometer seating.** Three supported manual-pot definitions now use a declared educational 5.08 mm total inline lead span, independent of body dimensions, yielding 2.54 mm adjacent contacts. Planning, multi-lead matching, seating validation and placement assessment recognize the implemented three-terminal topology. Every inline contact remains checked; no endpoint-only seating substitution or automatic short confirmation is introduced. Catalog assertions recognize three-pin potentiometers rather than demanding two pins. This adapter lead pattern is an educational assumption, not a manufacturer footprint.
4. **PIN JSON inventory.** The loader checks outer PIN coefficient field names, duplicates and completeness before reading their embedded ParameterSpec names. Renaming tauPIN to an unknown field can no longer pass solely because the nested scalar still calls itself tauPIN.
5. **Analog recipe tests.** Recipes may contain multiple real analog components. The retained-record check selects a component of the requested family instead of asserting there is exactly one analog component in the complete circuit. Unknown/duplicate-version mutations use the actual serialized version rather than assuming version one; refusal assertions are retained.
6. **Junction test fixture.** A fixture declaring breakdown disabled now sets all three breakdown coefficients to zero, as required by the existing physical contract, instead of setting slope to one.
7. **Coupled JSON exception boundary.** JsonException for malformed/unmapped records is translated to ArgumentException with the cause retained, consistently with the public refusal contract expected by the fixture. Strict unknown-field refusal is not removed.
8. **Photodiode supported root bracket.** Floating-point addition/subtraction can place `bias + forwardLimit - bias` just outside the declared limit. The actual anode-coordinate bracket is moved inward by representable increments only when its reconstructed junction coordinate is outside support. Physical voltage limits and accepted-current checks are unchanged.
9. **Differential support report step comparison.** Its accepted-step upper bound now uses the same 1e-10 relative arithmetic allowance already used by the constitutive cap check. Electrical/current/temperature support is not widened. Failure diagnostics include component identity and the complete support report.
10. **Anchored scope fixture.** The constant raw receiver fixture now supplies an explicit absolute anchor, as required by ScopeExponentialCapture. Static/compressed refusal remains; no anchor is guessed in production.
11. **General IC thermal equation budget.** The registered row is an interval energy residual in joules, despite its Kelvin unknown. A 1e-8 J allowance each interval can accumulate beyond a 1e-7 J history assertion. Tightened the solver row scale to 1e-12 J. This is a stricter acceptance requirement, not a relaxed test threshold, and its runtime behavior needs owner confirmation.
12. **Functional thermal review.** Linear-pass junctions use their actual heatCapacity and reciprocal thermalResistance, not general-IC thermalCapacity/ambientConductance parameter names.
13. **Failure attribution.** General/peripheral IC energy assertions now include function and actual closure/current residual; functional thermal failures include circuit kind, component and interval/whole-window residuals. Existing numerical thresholds are unchanged.

## Still unresolved or unverified

- Linear-pass startup/functional recipe reverse-driven ADJ domain refusal: not bypassed and no invented reverse path or current clamp added.
- Optical-coupler first-interval nonlinear failure: not replaced by fake convergence or gmin.
- Device-workbench sub-minimum accepted step: not hidden by allowing zero/tiny unsupported steps or truncating the final history.
- Exact causes and outcomes of all repeated energy/thermal failures: the stricter row scale and clearer diagnostics need an owner rerun; no assertion of numerical convergence or correctness.
- Any remaining support, seating, identity/persistence or downstream failures exposed after these earlier aborts cease.

Source grammar and diff-whitespace inspections are recorded separately in the agent response. Added assertions are authored only, NotRun. The next owner-run build and the same self-test section are required to measure the actual remaining failure set. Do not compare raw failure totals as proof of physics correctness: fixing an early abort may expose more checks later in a case.
