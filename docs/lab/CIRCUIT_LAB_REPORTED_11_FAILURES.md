# Source corrections for the owner's 11-failure report

Owner execution reported 30,230 passed assertions and 11 failures in the Circuit Laboratory section. That result predates these corrections; it is not a validation result for this patch.

| Reported failures | Source correction | Verification still needed |
| --- | --- | --- |
| Depletion, PIN carrier, PN diffusion: component has no pins (3) | Initialize fixture pin inventories with the selected template before connecting. CircuitGraph intentionally does not invent pins in AddComponent. | Run the existing three complete cases. |
| RGB and magnetic fixtures: Estimated without uncertainty (2) | Synthetic exact fixture assumptions now use UserDefined provenance. No uncertainty percentage fabricated; production provenance validation unchanged. | Run both existing cases. |
| Main-project physical import rejects '+' (1) | Reversible terminal-name encoding inside PinId.Of, including reserved-prefix escaping. Simple pin IDs unchanged; IN+ and IN- stay distinct. | Existing main-project import/persistence case plus new identity roundtrip assertions. |
| Linear-pass and functional-circuit ADJ reverse-drive refusals (2) | The old ideal OUT-to-ADJ current could pump feedback above OUT with near-zero startup headroom. Declare finite compliance: adjustAmps times clamp((OUT-ADJ)/reference,0,1), capped by actual pass current. Update independent interval heat/current reconstruction consistently. Existing reverse-drive and power checks retained. | Both polarity/startup trajectories, functional circuits, electrical and thermal receipts. This is a constitutive correction, not merely relaxed domain validation. |
| Optical trajectory has no residual-decreasing Newton candidate (1) | Replace global feasible-fraction blocking with a projected Newton search direction. At a lower-bound reservoir state, an outward component no longer makes the step fraction zero for every unknown. Every candidate still must reduce the original residual (or meet its unchanged tolerance); final rank and strict physical checks remain. Include iteration and scaled residual in refusal diagnostics. | Owner must rerun optical trajectory and broader analog cases. Log alone cannot prove which active bound caused this failure; this is a targeted numerical correction, not a proven fix. |
| Photodiode frequency response endpoint outside support (1) | Solve the DC root directly in junction-voltage coordinates; avoid cancellation in (bias + support endpoint) - bias. No widened model voltage limits. | Existing instrumented-family characterization case. |
| Device transient step below 1e-12 s (1) | Land on waveform knots within a scale-dependent floating-point roundoff window of the computed endpoint; snap near-final arithmetic endpoint to duration before solving. Do not floor dt or change timestamps after solving. | Existing full device histories and authored exact-knot regression assertions. A genuinely distinct unsupported short interval still refuses. |

## Authored regression assertions

- Physical terminal label encoding, persistence-text reconstruction, reserved-prefix escaping, signed-pin distinction.
- Regulator reference branch zero-headroom, reverse-headroom, and half-reference compliance.
- Device boundary one-ulp knot landing, preservation of distinct physical intervals, and no revisiting accepted knots.

All assertions are **NotRun**. No analog case was skipped or removed by this patch.

## Source-only inspection

16 changed C# files parsed without source grammar errors. `git diff --check` clean. Referenced members/constructors inspected in source. No compilation, test execution, CI dispatch, runtime substitutes, or tools/static_checks.py execution performed. Owner execution is required before claiming any of the 11 failures resolved in practice.
