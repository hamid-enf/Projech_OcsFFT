# Explicit V/I checks on pinned original observations

## Scope

The selected electrical-history area now opens **Check selected V/I limits · pinned DC point or transient dots**. This is a read-only numeric companion to the existing signed voltage bars/current directions and accepted-time symbolic motion. It neither enables the persistent global graphics switch nor starts an operating point, transient trajectory or scope acquisition. Missing graphics/history is not fabricated into a waveform.

The supported two-terminal solver library and source-qualified exact-number CAD references remain separate. A check does not associate a generic solver resistor/diode with a manufacturer ordering code, extract a datasheet limit or authenticate a claimed part. No new manufacturer-qualified part was added by this feature.

## Transient original-publication workflow

1. Select a component, jumper, or explicit attached instrument lead. Wire selection still does not open the right dock.
2. Open the checker. It pins the currently retained immutable target history, at most 128 original display publications. A continuing live run cannot rewrite this detached snapshot.
3. Enter the check name and an explicit user basis. Choose voltage in V or current in A and choose one original terminal orientation. There is no implicit sign reversal or absolute-value comparison.
4. Enter inclusive start/end accepted times. **Use first / last retained times** copies exact original endpoint times only; it does not set limits or approve the run.
5. Enter finite inclusive signed lower/upper limits, minimum comparable known publications (2–128), and maximum allowed adjacent display-publication separation in seconds. Numeric input uses decimal point and optional exponent, not locale/unit guessing. There are no default manufacturer tolerances.
6. Evaluate explicitly. Any field change invalidates the current result and disables result export until evaluation succeeds again.

### Outcomes

- **ObservedViolation**: one or more original comparable values lie outside the supplied signed interval. Coverage issues remain visible. This does not locate a continuous crossing or measure dwell time, nor does it necessarily mean numerical solver failure.
- **RetainedPointsWithinLimits**: retained original comparable points satisfy the supplied limits and coverage policy. This is not whole-run, all-solver-step, continuous-time, scope-acquisition, hardware or manufacturer acceptance.
- **Inconclusive**: no comparable observed violation, but evidence/coverage is insufficient. This is not pass and not zero.

Coverage issues include absent target, unknown requested quantity, terminal-orientation mismatch, fewer than required points, missing exact requested endpoints, excessive adjacent publication gap, interrupted display segments, last-accepted-before-fault marker, pending publication after interruption, or any older-history eviction. Eviction is intentionally conservative even when the requested interval fits inside retained points: this checker cannot establish complete run coverage.

No start/end interpolation, hold-last-value, nearest-time substitute, implicit rounding tolerance, fitted RC time constant, peak/RMS reconstruction, energy integration or bandwidth claim is made. A publication-gap policy is user evidence policy, not a Nyquist criterion or integration-timestep control.

## Graphics and navigation

The original-dot plot shows cyan within-limit values, red violating endpoints and gray crosses for absent/unknown/orientation-mismatched observations. Gold dashed horizontal lines are the explicit user limits, not data between points. Vertical scale uses a symmetric finite magnitude bound with overflow-safe normalization. A zero-only plot uses a finite display scale, not a fabricated nonzero measurement.

Clicking a dot/cross selects the exact original publication row, not a value at arbitrary mouse coordinates. First violation, next issue and retained minimum/maximum navigation preserve original publication identities. Tied extrema choose the earliest original comparable publication. None is a continuous-signal extremum.

**Inspect selected original publication** uses the existing history-cursor path only if target and local trajectory still match and the publication has not been evicted. It does not rewind physics, change circuit/wire selection, open the right dock or substitute a nearby point. The detached checker remains readable when a live-history cursor is refused.

## Static DC

When the current original frame is a static DC point, the same entry opens a single-point checker instead. Confirm the displayed original orientation, choose V or A, and explicitly enter name, basis and signed limits. Unknown current cannot satisfy zero-current limits. A static check has no physical timestamp, phase, repeated samples, transient interval, publication cadence, settling or dynamic-stability claim.

**StaticPointWithinLimits** applies only to that selected original value. Frame omissions/unavailable other targets are disclosed as scope qualifications, not silently extended to full-circuit coverage. A transient endpoint cannot be relabeled DC by the static-check core.

## Exports and explicit owner-bundle pins

The transient ZIP includes normalized strict-schema rule JSON and SHA-256, result JSON/text, original-point CSV, dot-only SVG, pinned original-history exports and SHA-256 digests of UTF-8 text entries (excluding the digest inventory itself). Observation CSV textual cells have a leading apostrophe to inhibit spreadsheet formula interpretation; JSON retains literal text. Unknown numbers remain null/empty, never zero. The rule JSON is declarative, not executable, fetched or automatically evaluated on load. Exact target identity and one retained orientation must match before fields are loaded.

The static ZIP includes the explicit single-point result and complete pinned original presentation frame for context; it has no artificial accepted timestamp/phase. Neither ZIP includes logs, original manufacturer documents, a reproducible full source/probe/project fingerprint, calibrated uncertainty or hardware approval.

Each dialog offers **Pin this check to owner bundle** explicitly. There is room for one immutable transient check and one immutable static check. A new explicit pin replaces only the previous same-kind pin. Editing a dialog after pinning does not rewrite the historical pin. Pins are session-local, not autosaved into a circuit project. The combined owner bundle labels pins as historical and separately shows whether their local trajectory labels match the current one. Equal labels do not prove identical circuit/source/probe configuration. **Clear owner-bundle observation pins** clears only these two optional references; it never deletes a file or resets simulation/history/cursors.

## Verification status

Authored `BenchObservationTests` are registered for the owner's combined execution, covering inclusive signed limits, insufficient exact endpoint coverage, publication gaps, unknown versus zero, absent targets, orientation mismatch, fault/interruptions, eviction, strict rule refusal, original-point exports, and static/transient separation. They have not been executed by the agent. Source syntax/XML/member/definite-assignment inspections are not compilation or runtime proof. Windows layout, real use, failure handling and owner integrated acceptance remain unverified. No build, CI, executable tests or `tools/static_checks.py` were run, and no balanced-laboratory readiness is claimed.
