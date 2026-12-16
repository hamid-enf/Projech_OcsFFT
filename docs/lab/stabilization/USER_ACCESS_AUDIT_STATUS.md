# User-facing access audit — intermediate source repair, not acceptance

## Scope and honest outcome

This checkpoint covers Circuit Laboratory's primary window, partial event handlers,
dock routes and authored-wire editing. It does not certify the other laboratories,
child dialogs, the simulation engine, or every user-facing feature of the application.
**The requested comprehensive functional confirmation remains open.**

The environment is Linux without a .NET SDK or WPF execution. No Windows build,
rendered layout, mouse interaction, or functional self-test was executed here.
Python source checks and C# parsing are useful evidence, not substitutes.
The previous Windows result was 344909 passes / 2 failures before the latest
shunt-fixture repair; there is no subsequent runtime result proving zero failures.

## Findings and changes

1. Common project/file and history actions were buried in library controls.
   Added direct Open, Save, Library, Properties, Undo and Redo toolbar buttons.
   The toolbar now wraps instead of fixing all commands to a 48-pixel row.
2. Added F1 feature search from the actual initial WPF logical controls. It
   records controls before dock reparenting, navigates to their real section,
   expands expanders and tabs, scrolls and focuses the target, and does NOT
   execute the command. Hidden/disabled contextual controls are not force-enabled.
   Conditional evidence controls still need the corresponding selected component
   and accepted data; the finder explains that rather than fabricating availability.
3. Ctrl+Z, Ctrl+Y and Ctrl+Shift+Z reach document history outside text editors.
   TextBox undo/redo remains local; document replay retains existing idle checks.
4. Confirmed reparenting defect: the jumper inspector was permanently removed
   from InspectorCards on the first inline edit. Later Properties filtering no
   longer traversed that card. It now returns before opening the inspector and
   on inline dismissal; repeat inline opening explicitly detaches and adopts it.
   Inline activation also explicitly restores the card's visibility.
5. Exact authored-wire operations existed in Core but had no editor using the
   private WirePathSession. Added a modal editor for append/insert/replace/remove,
   translation, control-order reversal, clear, appearance and routing mode, with
   private Undo/Redo, refusal review, scene preview and explicit Apply/Cancel.
   Coordinates are labelled world metres; insulation radius is labelled mm.
   Applying verifies the current document against the prepared source and uses
   atomic adoption as a single document-history operation. A finally block
   restores the authoritative scene after every exit. Electrical endpoints are
   never editable in this dialog. Runtime must be paused before it opens.
6. Lowered the minimum window size and constrained initial dimensions to the
   available work area. Laptop/high-DPI layout still requires rendered checks;
   this is not a guarantee that all nested instrument layouts fit.
7. Added a current-state TSV export to the finder. Visible/enabled and actual
   dimensions are measurements of *that moment*, not functional certification.

## Evidence and reproducibility

Run from repository root:

```sh
python tools/audit_lab_user_access.py --write
python tools/test_lab_user_access.py
```

The inventory contains 547 declared interactive controls, 352 event bindings and
313 distinct handlers. Eight portable regression checks pass; all primary XAML
handlers resolve to declarations, including partial declarations stored in
ExpandedComponentLibraryWindow.cs. This does not compile or invoke them.
`USER_ACCESS_INVENTORY.json` is machine-readable; the Markdown companion is the
human-readable control inventory. They must not be counted as new code.

## Deliberate limits / remaining work

- Group route selection (`WirePathSelectionDraft`) and authored-control dragging
  (`WireControlDragSession` / `WirePathPicking`) still have no delivered UI.
  Numeric editing is not a claim that those gestures were implemented.
- Dynamic child-dialog controls and commands constructed later are outside the
  initial finder inventory. Audit them separately; do not call this a universal
  application command palette.
- A source handler can still reject correctly, throw incorrectly, be clipped,
  use the wrong selected object, or export the wrong data. Each needs runtime
  scenarios, including empty-workspace and unavailable-context cases.
- Remaining mandatory acceptance: Windows Release build; App external tests;
  100/150/200% DPI layout; panel float/dock/pin/reopen; repeated wire-inline to
  Properties transitions; exact-wire preview/cancel/apply/refusal/history;
  file round trips; placement and short-consent flows; every instrument and
  analysis/export path with realistic and invalid inputs.
- This is an intermediate repair, **not** a completed 3000-useful-new-code-line
  increment. Generated JSON/Markdown must not inflate that requirement. Do not
  mark the requested increment complete until independently counted useful code
  and runtime acceptance are both satisfied.

The simulation engine and its validation thresholds were not changed.
