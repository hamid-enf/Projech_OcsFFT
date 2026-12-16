# Circuit Laboratory self-test failure repair

Input evidence: user-provided Windows run, 343464 assertions passed / 62 failed, 519 of 811 core cases executed in the Circuit Laboratory section. The original run is not a validation result for this repair.

## Root causes addressed

1. **Native/retained fixture overload resolution.** Tests imported the parameterless `CarrierBoundaryFixture.Seated()` alongside native helpers whose definition argument was optional. Zero-argument calls selected the retained fixture, producing retained-owner refusals, missing library footprints and misleading diagnostic assertions. Native/drop test callers now explicitly qualify the intended fixture. Explicit retained tests remain retained. A regression assertion distinguishes the two constructions.
2. **Missing retained-part validation context during board motion.** `BreadboardAssembly.Move` previously called seat validation without the retained physical part map. It now accepts an optional map and `BoardMotionDraft` supplies it, so retained original leads/carrier headers are checked through `ProjectPhysicalSeating.Failure` rather than an unavailable native library footprint. Seat validation is not bypassed.
3. **Saved-state compatibility metadata.** Native insertion already clears obsolete saved state. Its serialized `modelVersions` consequently changes too. The route-independent insertion section contract and runtime-history assertion now explicitly allow this associated field. The saved-state test now checks cleared compatibility tags and unchanged authoritative source, rather than requiring stale tags to survive without their snapshot.
4. **Deterministic attempt-limit fixture.** An empty board can legitimately accept its very first candidate. The attempt-budget test now places a native obstacle at an actual seed destination before restricting the search to one attempt. It continues to require an exhausted-budget outcome, not physical no-fit.
5. **Rotated-keyboard fixture.** The interior search now excludes the trench-adjacent rows, keeping a genuine neighboring row available when a world-space key resolves to board-local row movement. Exact destination refusal remains enforced; diagnostic exceptions additionally include requested/accepted coordinates and heading for any residual failure.
6. **Other fixture inconsistencies.** Internal and crossing jumpers no longer reuse one physical endpoint aperture. Legacy-net diagnostic setup explicitly disconnects the existing terminal net before reconnecting. The short-consent drag fixture aligns initial heading/height with its intended shunt target because translation-only drag does not rotate the body.
7. **Existing versus first-insertion topology.** Drop movement fixtures now explicitly own separate logical terminal nodes before testing preservation of named nets. The preservation assertion itself is unchanged. Separate insertion regression checks cover initially unconnected pins receiving distinct nodes, and existing named nodes surviving insertion unchanged.

## Validation

- All 27 modified C# files parsed with tree-sitter without grammar errors.
- Source scan found no remaining unqualified zero-argument `Seated()` calls in tests importing both retained and native/drop fixtures.
- `git diff --check` passed.
- No self-test case was removed, skipped or disabled. Simulation implementation unchanged.
- This environment has no dotnet SDK/compiler. No C# build or self-test execution was performed for this repair. Syntax parsing is not compilation. **The 62 failures are not yet confirmed cleared.**

## Required follow-up

On Windows, rebuild Release and rerun the same Circuit Laboratory section. If failures remain, return the new compact failure block. The exact-motion diagnostic now includes coordinates to distinguish an actual unavailable neighboring aperture from planner snap drift.
