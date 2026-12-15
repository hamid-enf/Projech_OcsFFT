# Follow-up: owner's four-failure Circuit Laboratory report

The owner reported 30,655 passed assertions and four failed cases after commit 56bd9c1. These are results of that earlier revision, not execution evidence for this patch.

## Corrections

1. **Varactor biased AC:** a ceiling-only frequency restriction started at zero, contradicting ParameterSpec.ValidWithinFrequency's strictly positive lower-bound contract. Use double.Epsilon (the smallest representable positive double) when no positive lower restriction exists. Preserve intersections and the original upper ceiling; reject empty intersections. No fabricated finite low-frequency cutoff and no relaxation of ParameterSpec validation.
2. **PIN biased AC:** the frozen-charge tangent resistance had the same explicit zero lower-bound bug. Its AC band now starts at double.Epsilon with its original maximum frequency. Added assertions for both derived bands. DC remains handled separately by the existing operating-point path.
3. **Optical support report:** source inspection found a mismatch: AssemblyOpticalCouplerStamp accepts a step up to maximumStep * (1 + 1e-10) for floating-point time subtraction, while the support report required an exactly nonnegative raw margin. The report now discloses that numerical allowance only for the step's upper limit, preserving raw margins and exact physical voltage/current/energy bounds. Describe/CSV expose the allowance. The failing assertion now includes the full support report so any other violation is actionable. The supplied stack trace does not identify the limiting row, so the actual cause still requires owner confirmation; it must not be declared proven from source alone.
4. **New boundary-roundoff fixture:** my previous regression fixture had only driven nodes and no carrier unknowns, so it correctly failed the DeviceCircuit constructor before checking timing. It now has an explicit unknown output node and a finite load resistor. The production requirement for at least one unknown is unchanged.

## Verification

Seven changed C# source files parsed without grammar errors; git diff --check clean. Referenced constructors and properties inspected in source. All authored assertions **NotRun**. No build, tests, CI dispatch, runtime substitute, or tools/static_checks.py executed. No cases removed or deferred in this patch. Rerun the full Circuit Laboratory section to establish results, including the semiconductor history that the invalid fixture previously prevented from executing.
