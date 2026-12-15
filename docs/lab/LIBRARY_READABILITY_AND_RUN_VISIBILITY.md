# Component library readability and self-test visibility — source implementation

## Status and limits

This source implementation continues the first partial patch on the same branch. The cumulative production-addition count is recorded in LIBRARY_DISCOVERY_ROUND_MANIFEST.json relative to commit 28794135517b37a49bb3e2ff675096fa3d257b4e (before the UI round). The count excludes docs, manifests, caches, Core self-test sources, comment-only lines, preprocessor-only lines and standalone braces; identical moved lines are removed by a global normalized occurrence-multiset comparison. It is a source-addition measure, not a claim of semantic uniqueness or runtime verification. No build, test execution, CI, static_checks.py, application run, or solver run was performed. C# grammar parsing and XML well-formedness inspection are source inspections only, not compiler or runtime evidence.

The reported final MultiplexerHold PASS establishes completion of that assertion only. It does not establish deadlock, convergence, or completion of the suite. This patch adds operation boundaries and time/activity visibility; it does not claim a numerical or deadlock fix.

## Source findings addressed

1. RefreshPalette suppressed all but the first passive of each solver element kind and the first diode/LED category. The suppression is removed. All existing supported templates can now survive the normal search filter.
2. The main dropdown displayed LibraryName, which deliberately reduces many models to a generic family name. It now displays TechnologyName, as the model picker does.
3. Both application themes lacked explicit DataGrid styling. A shared merged dictionary now pairs grid, row, cell, column-header and row-header surfaces with the application's matching text resources. Selected cells retain matching text and background even when focus moves to another control. The custom column-header template retains resize grippers and sort direction marks.
4. The main placement controls followed a long list of workbench and evidence buttons. Placement/search controls are now first. Existing advanced actions remain inside a collapsed Expander. The first heading remains COMPONENT LIBRARY, preserving the docking lookup contract.
5. The details view used fixed light text and dark cards but allowed the root surface to inherit a light theme. Its intentionally fixed dark illustration palette now has an explicit matching root background. It is not presented as a fully theme-adaptive chart redesign.
6. A unified supported-library browser lists every supported template and the session's imported exact source identities. Search covers names, category, definition and package; exact entries also expose manufacturer and ordering number. No reference-only catalog rows are converted into simulation models.
7. The browser returns to the existing configuration and placement transaction. Exact source choices still pass through the existing source-shelf acknowledgement dialog. Canceling discovery does not place a component. A canceled review may retain an explicitly imported session shelf entry, but does not adopt a graph component/value.
8. SelfTestHost operation messages do not increment pass/fail/skip counts. Functional circuits now report construction, solve and review boundaries with the kind name. Solve completion includes actual sample count, completion state and elapsed milliseconds.
9. The self-test dialog shows monotonic run elapsed time, silence since the most recent log, and the most recent RUN/WORK operation. It explicitly states elapsed time is not solver progress. The timer still retires only when the run is inactive and its queue is empty.

## Owner-side checks — not performed by the agent

- Build the Windows solution and report compiler errors verbatim, if any.
- In dark and light themes, inspect the expanded catalog, integrated-circuit catalog, physical-part catalog and the new supported browser. Check header text, ordinary and alternating rows, selected cells with and without keyboard focus, sorting and resizing.
- Change themes while library windows are open; shared DataGrid brushes use DynamicResource so they are intended to follow replacement theme dictionaries.
- Search a known supported technology and definition ID. Compare against PartLibrary.All rather than a count of manufacturer references.
- Confirm the main dropdown distinguishes technologies rather than repeating only Resistor/Capacitor/Inductor family names.
- Open the unified browser, filter generic and exact identities independently, clear search, and verify selection is not silently replaced by a different matching row.
- Cancel the browser and confirm no new graph component or board seat exists.
- Import an exact source identity through the source review dialog. Confirm the identity appears in the browser and cannot bypass the explicit acknowledgement. This is owner-asserted source information, not manufacturer authentication.
- Place a supported generic model and a reviewed exact identity. Confirm existing configuration editors, rejection/rollback, graph/value/seat publication and status reporting remain intact.
- Open the advanced Expander and verify all retained workbench/reference actions remain available.
- Run the previously reported self-test section only if the owner elects to. Capture the last WORK boundary and its elapsed/silence indication if it appears to stop. A long silence by itself is not a deadlock diagnosis.

## Continued implementation

- The supported browser now uses a shared Core discovery snapshot rather than a private UI-only row model. Supported definitions and imported exact identities remain independent.
- Plain literal search is the default. Optional bounded field search supports AND terms, exclusions and quoted values, with explicit syntax errors and no regular-expression execution. Invalid field syntax clears the current results rather than presenting the previous search as current.
- Stable sorting, scope filters, per-entry match explanations and reproducible search receipts are available under a collapsed options section. Default selection/configuration stays uncluttered.
- Quantities retain SI bounds, individual provenance, value validity and frequency validity. Missing validity is not unlimited validity. Named terminals and display ordering do not establish a manufacturer pin map.
- The body diagram displays a declared plan/side bounding box, not a replacement package renderer, seating prediction or invented terminal layout. Equal-axis scale is the default; independently fitted axes are explicitly labeled as distorted.
- Overview, geometry, evidence, consistency findings, retained model narrative and placement-path explanation stay within the same selected-model browser. Specialized potentiometer, magnetic and junction descriptions are not flattened into generic two-terminal R/C/L labels.
- Comparison preserves each side's declarations and units. Missing values stay missing. Exports and comparisons never copy values into another model or claim interchangeability.
- The main Configure button now proceeds directly from the chosen template to its existing editor, without reopening a second family/technology selection step. The retained technology/curve explorer remains available explicitly under Advanced.
- Selection navigation is bounded to 32 visits within the open browser. Back/forward explicitly clear filters and refuse to silently replace a changed exact-source revision.
- Session source-check review shows electrical and mechanical document checks independently, including uninspected documents, LFS pointers, digest mismatches and matching supplied digests. It does not inspect new bytes or fetch URLs. Exact identity review still uses the existing explicit acknowledgement path.
- Theme-resource review measures resolved solid-brush sRGB contrast, with paired samples and unsupported-resource findings. A second optional review inspects already-realized text visuals, including local brush overrides. Group opacity/masks/effects are marked unmeasured; virtualized rows, popups, custom drawings, sibling overlays, clipping and rendered pixels are not certified.
- The activity observer retains at most 256 recent RUN/WORK/failure/crash boundaries, records omitted-boundary count and uses a per-run identity. It does not change assertion counts, impose a timeout, cancel tests, retry work or infer progress percentages.
- Activity details and a best-effort full-log snapshot can be exported by explicit owner action. Follow-log scrolling can be disabled without pausing the worker or discarding messages. The section selector is disabled during a run and an absent selection cannot accidentally start the master suite.
- Functional test diagnostics identify each solve/review phase and each sampled-decision unit. No solver acceptance threshold or numerical model was changed in this continuation.

## Additional owner-side checks — NotRun

- In plain mode, verify colons and minus signs are literal. In field mode, try `id:diode -name:led`, a quoted name, an unknown field and an unfinished quote. Confirm invalid syntax cannot export a stale search receipt.
- Compare a generic model with an exact source identity. Inspect SI units, missing fields, bounds, provenance and validity. Verify exports identify the complete versus filtered scope honestly.
- Inspect multi-terminal models in the body diagram. Confirm it draws no invented terminal positions and that side/equal-axis controls only change the diagram, not the model.
- Navigate back/forward after selecting several entries. Confirm no component is placed by navigation, Enter in search or opening a report.
- Review source document states before and after explicit local byte inspection in the existing source shelf. Reopen a project and confirm previous checks are not restored as authenticated.
- Open optional local-text review from the browser. Switch tabs and recapture separately; it intentionally does not realize unopened tabs or scroll virtualized rows. Treat reported ratios as conditional brush arithmetic, not a pixel audit.
- Start a chosen test section only if the owner elects to. Verify activity timestamps, disabled section selection, log-follow control, observer filtering and exported snapshot boundaries. The agent did not run this check.

## Remaining work

- Full visual/accessibility review of all specialized workbench palettes remains outstanding.
- Reference-only manufacturer records remain reference-only unless an actual supported model and reviewed source definition exist.
- Numerical failures documented in REPORTED_SELFTEST_FAILURES_BATCH1.md remain unverified. No pass claims are added here.
