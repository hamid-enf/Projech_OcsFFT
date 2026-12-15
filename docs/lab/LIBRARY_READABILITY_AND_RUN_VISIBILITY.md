# Component library readability and self-test visibility — partial source patch

## Status and limits

This is a focused, partial patch, not completion of the requested 3,000-useful-new-production-line round. Do not count this document, whitespace, or moved XAML as production additions. No build, test execution, CI, static_checks.py, application run, or solver run was performed. C# grammar parsing and XML well-formedness inspection are source inspections only, not compiler or runtime evidence.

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

## Remaining work

- The requested minimum 3,000 useful new production lines is not met by this partial patch.
- Full visual/accessibility review of all specialized workbench palettes remains outstanding.
- Reference-only manufacturer records remain reference-only unless an actual supported model and reviewed source definition exist.
- Numerical failures documented in REPORTED_SELFTEST_FAILURES_BATCH1.md remain unverified. No pass claims are added here.
