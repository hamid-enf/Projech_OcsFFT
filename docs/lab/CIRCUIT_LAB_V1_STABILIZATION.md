# Circuit Lab V1 stabilization — feature freeze

## Scope

The owner has frozen the existing Circuit Lab scope. Do not add new components, models, windows, workflows or capabilities to reach a line-count target. Further changes are defect corrections, regression coverage and completion of the existing behavior. The earlier library-discovery line-count manifest describes its own historical UI round, not this stabilization patch.

Status: **not yet release-qualified**. No claim is made that every current Circuit Lab function is ready or that the previous 56 failures have all been fixed. The owner runs the Windows build and tests. Agent-side build, tests, application/solver execution, CI and tools/static_checks.py remain NotRun.

## Latest owner evidence

The owner supplied this final sequence:

- MultiplexerHold finite-window signal review: PASS.
- MultiplexerHold explicit threshold dwell: PASS.
- MultiplexerHold functional reviews: END, 8944 ms total since its solve clock began.
- AdcDacLoop solve: START, duration 0.001 s.

This localizes the unobserved interval to the ADC/DAC solve, not the preceding multiplexer assertions. The snippet does not prove a deadlock or establish how far ADC/DAC physical time advanced. The current default functional maximum step is 2e-7 s, so the nominal 1e-3 s window contains about 5,000 intervals before source/hybrid boundaries and recovery subdivisions.

## Defects corrected in this patch

1. **Discarded numerical probe receipts.** Every non-strict Newton baseline, line-search candidate and finite-difference Jacobian column used to allocate the entire observation report. For an ADC/DAC network this repeats a large pin/current/thermal observation inventory thousands of times even though the solver consumes only the residual. Internal residual-only evaluation now avoids retaining those observations. The same equations, currents, equation-inventory checks, component KCL checks and finite observation value checks still run. The accepted strict evaluation still allocates and validates the full report before committing hybrid memory or publishing an interval. Strict evaluation explicitly refuses disabled observation retention. No support threshold, source waveform, step limit, rank check or convergence budget was loosened.
2. **Repeated variable-list wrappers.** AssemblyUnknownLayout.Variables returned a fresh read-only wrapper on every access, including inner Newton/Jacobian loops. It now exposes one retained read-only view over the same variable inventory. Ordering and variable objects are unchanged.
3. **Silent complete-run no-progress loop.** Complete now faults if a full-duration running slice returns without accepting any interval. Interactive AdvanceUntil behavior is unchanged: a target before the next endpoint may still legitimately accept zero steps. A prefix is never converted into a complete result by this guard. This is a defensive invariant, not evidence that it was the observed ADC/DAC cause.
4. **Missing accepted-time diagnostics in the existing functional test.** The same retained physical session is advanced with the existing 0.1 s slice API. Existing WORK output reports the actual last accepted physical time and accepted-step count approximately every two wall-clock seconds between slices. It does not invent progress within a slow Newton interval, skip ADC/DAC, shorten the physical run or change any assertion. The log also identifies the already-existing strict receipt/residual regression checks before the ADC/DAC solve.

The allocation defects are visible in source. Their contribution to the owner's delay and the size of any speed improvement are **unmeasured**. Do not label the stall fixed based on these changes alone.

## Authored regression coverage — NotRun

The functional test now checks the ADC/DAC initial interval using both retained and residual-only evaluation. Assertions compare every residual and terminal current, require the retained observation inventory to remain present, require residual-only observations to remain absent, refuse strict evaluation without receipts and verify that nonfinite observation values are still refused. A separate assertion checks reuse of the read-only variable view.

These are authored assertions, not observed passes. Source grammar inspection is not compilation or numerical validation.

## Existing release blockers / outstanding verification

| Area | Current evidence / unresolved work |
| --- | --- |
| ADC/DAC solve duration / progress | Recheck the same owner-run case. Accepted-time messages distinguish a progressing slow solve from repeatedly failing at an interval. No runtime outcome is available for this patch. |
| Previous 56-failure section result | The initial repair batch was partial. A full subsequent owner summary has not been supplied. See REPORTED_SELFTEST_FAILURES_BATCH1.md. |
| Linear-pass startup / reverse ADJ domain | Previously reported refusal remains unverified; this patch does not widen the physical domain or insert a reverse path. |
| Optical-coupler initial Newton solve | Previously reported failure remains unverified; no gmin, fake convergence or bypass was added. |
| Device transient sub-minimum interval | Previously reported behavior remains unverified; no unsupported tiny step or truncated complete history was authorized. |
| Energy / thermal closure | Existing strict receipts and thresholds remain. They require actual accepted-history validation; source inspection is insufficient. |
| Library and graphics | Recent source fixes still require owner-side light/dark, selection, placement/rollback and multi-terminal seating checks. No rendered visual audit was executed by the agent. |
| Physical geometry and identities | Generic/educational geometry is not manufacturer qualification. Reference-only records must remain non-placeable unless an actual supported construction/source path exists. |
| Save/load and accepted runtime | Existing project persistence, terminal identities, board seats, source assertions and accepted histories need round-trip checks on owner examples. No new persistence format is introduced here. |

## Next owner evidence needed

Build the same branch and, if the owner elects to rerun the existing Circuit Laboratory section, retain the first failure details and final pass/fail/skip summary. For ADC/DAC include the most recent `accepted_time_s` / `accepted_steps` WORK line or the precise interval-refusal exception. A long silence without those details is not enough to diagnose convergence versus computational cost.

Do not publish V1 as validated until these blockers have been resolved or explicitly excluded from the release scope by the owner. Hiding tests, suppressing errors, relaxing physics or adding unrelated features is not stabilization.
