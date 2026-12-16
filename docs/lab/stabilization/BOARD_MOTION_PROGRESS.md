# S26 — board assembly motion (source increment)

Baseline: 82c925586f8ffdb75c89b309e3fdb1aa8da932b8.

## Implemented

- Frozen board transform draft, private board pointer session and App preview/release/cancel integration.
- Whole-board outline and known mounted-body workspace/clearance checks; exact support elevation retained.
- Inventory of mounted/seated owners, routes, jumpers and attached instrument terminals. Unknown body coverage remains explicitly incomplete; cable tension and routing feasibility are not certified.
- Preserved actual aperture identities, compatible native package variants, retained carrier construction, instrument settings and electrical document sections.
- Publication through document history with final-release stale-source checks. Mouse capture loss, camera changes, conflicting actions and cancellation discard previews.
- 25 regression suites registered; case inventory grows from 468 to 493 registrations. These are authored tests, not passed tests.

## Independent accounting

`python tools/count_board_motion.py` compares only changed/new C# source to the baseline above, excluding blank/comment/brace-only additions. Result: **3009 useful additions**, including **381 production** and **2628 regression**, with **44 useful removals**, across **37 C# files**. Raw additions: 3882. Full per-file evidence is in BOARD_MOTION_LOC.json. Previous increments are not counted.

## Validation and limits

- All 37 changed/new C# syntax trees parsed without grammar errors using tree-sitter.
- `git diff --check` passed.
- Registered 25 new suites and refreshed registration line references in CIRCUIT_LAB_CASE_INVENTORY.csv.
- No dotnet SDK is available here. No C# compilation, self-test execution, WPF interaction, graphical acceptance or runtime clearance acceptance was performed. Syntax parsing is not type checking. New tests and fixtures require compiler/runtime validation.
- Simulation engine implementation unchanged. No release-candidate or defect-closure claim is made by this increment.
