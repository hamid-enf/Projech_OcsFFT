# Source-hygiene preflight — R539

A seconds-long fence for the UTF-8 BOM family, registered as the first stage of
the regression battery (including `--skip-static` runs).

**Why it exists.** `tools/static_checks.py` has owned `check_bom` for years, but
the battery's `--skip-static` mode never invoked it. R538 added
`OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLevelBound.cs` without the BOM
and reported static only for the older R535 snapshot, so the missing BOM
survived the round and surfaced as the first failure of R539's comprehensive
static run. The preflight re-runs the *same* `check_bom` implementation through
`tools/SourceHygieneProbe/run.py`, so the two can never disagree about what a
BOM defect is.

**Scope.** Exactly three defects, all line-1 compile killers: a missing BOM, a
double BOM, and the BOM characters pasted as text (CS1056). It says nothing
about brace balance, XAML, templates, compilation, product behaviour,
Windows/WPF or the board — the comprehensive static suite remains the owner of
every other check, and a green preflight is never a substitute for it.

```sh
python3 tools/SourceHygieneProbe/run.py            # this checkout: 516 sources, 0 problems
python3 tools/SourceHygieneProbe/test_guard.py     # 4/4 negative + clean controls, scratch only
```

`test_guard.py` builds a temporary `OcsFFT_Solution` tree, proves the clean
source passes and each of the three defect families fails, then deletes the
tree. It never reads or writes product sources.
