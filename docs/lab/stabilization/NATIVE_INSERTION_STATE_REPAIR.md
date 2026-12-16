# Native insertion saved-state repair — partial S25

Independent baseline: 451065974fe3dfc5011d6a026a392b8b850b58fc.

Native insertion changes copper connectivity but previously retained the saved
physics snapshot. Native bench removal already invalidated that snapshot. This
repair applies the same invalidation to the privately prepared insertion
candidate, before strict reopening and change-inventory construction. It does
not change the simulation engine, body geometry, camera or zoom.

The original document remains intact for publication preconditions and Undo.
Failed insertion never exposes a partly invalidated candidate. Scope and supply
runtime readbacks are invalidated alongside state; instrument configuration and
model-version metadata remain preserved.

Regression coverage in the existing registered NativeInsertionContractTests:
- accepted insertion drops the old snapshot without mutating its source;
- before/after publication evidence includes state invalidation;
- repeated independent preparations behave consistently;
- refused insertion keeps the full saved document;
- caller mutation of an exported candidate cannot reintroduce state privately.

Validation: both changed C# syntax trees parsed without errors using tree-sitter;
git diff --check passed. No local .NET SDK: compilation and test execution are
NOT verified. Historical ci/selftest report describes a different commit and is
not acceptance evidence for this repair.

This is a partial increment, not completion of the requested 3000 useful lines.
Do not count restored S24 files toward the new increment.
