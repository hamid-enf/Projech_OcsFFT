# R165 — the split view's third shape (and why the log is older than the tree)

**Version:** 0.1.267
**From:** his `error.txt` (commit `028a11bb`) + the memory card it carried
**Verdict: the error in that log is already gone. The tree he built is older than the tree that fixed it.**

---

## 1. The log first, honestly

The card in `error.txt` was the interesting part, not the error line:

```
FLASH     9.38 %
RAM_D1  478.33 KB / 93.42 %      33.67 KB free
RAM_D2   18.59 KB
SDRAM    32 MB
```

That is a **successful link**. R163's byte-accounting predicted it: the record
stopped being two 128 KB arrays (262,144 B) and became one 96 KB pool
(98,304 B), freeing **163,840 B** against an overflow of **129,376 B** — a
margin of about 34 KB, and the linker says exactly that: 33.67 KB free. The
`.bss will not fit in RAM_D1` error of R163 is closed on his own machine.

The CS0111 line in the same log —

```
EnfDevice.Logic.cs(215,22): error CS0111: Type 'EnfDevice' already defines
  a member called 'ReadU32' with the same parameter types
```

— names a **line 215 that no longer holds that declaration**. In R163
(`46bbfdb2`) the helper sat on line 215 of that file. In R164 (`9e9968ff`) it
does not exist there at all: the helper was deleted and the main file's
single bounded reader is used instead. So the log was produced from a tree
built **before** R164 landed. The fix is not to fix it again; the fix is to
build the current commit.

Verified on the current tree, not asserted:

* the type `EnfDevice` (main file + `EnfDevice.Logic.cs`) declares `ReadU32`
  **once** (`uint ReadU32(byte[] d, int o)`) and `SendCommand` once;
* every unqualified call in `EnfDevice.Logic.cs` — `ArmLogic, CaptureRecord,
  ParseLogicEcho, PullRecord, QueryLogicDepthMax, ReadLogicBlock, ReadU32,
  RequireOk, SendCommand, SetLogic, StopLogic` — resolves to a member of that
  type.

## 2. The pattern behind three rounds

| round | error | shape |
|---|---|---|
| R162 | CS0136 | one *local name* declared twice in nested scopes |
| R164 | CS0111 | one *member* declared twice across partial files |
| R165 | CS7036 / CS1501 | a *call* no declaration can accept |

All three are the same hazard: **one type living in several files**, where
each file compiles alone but the type does not. The first two now have
guards. The third did not, so this round adds it rather than waiting for the
compiler to find the next one.

## 3. The guard

`cs_partial_arity_conflicts(files)` in `tools/static_checks.py`:

1. finds the types that actually span more than one file (24 of them today:
   `EnfDevice`, `CaptureFile`, `DigitalScopeWindow`, …);
2. collects **every** declaration of **every** member of those types across
   all their files, as an accepted arity range;
3. walks every unqualified call in those files and fails when no declaration
   accepts that many arguments.

An arity *range*, not a number, because C# makes several arities legal:

* `int b = 2` → an optional parameter lowers the minimum;
* `params object[] xs` → any number;
* the declaration itself looks exactly like a call → declaration sites are
  skipped by offset.

Three traps were met on the real tree before they were solved, and each is a
fixture in the mirror:

| trap | what happened | fix |
|---|---|---|
| a masked string | `Corrupt("why")` read as **0** arguments | content is decided from the original text too |
| `Dictionary<string, object>` | its comma counted as an argument separator | `<…>` is tracked as its own depth |
| nested `throw Corrupt(...)` in an `if`/`else` | the else-branch call is still a call | no special case needed once the depth is right |

## 4. Batteries

| battery | result |
|---|---|
| `tools/static_checks.py` | **431 / 431** |
| `firmware/enf` host tests | **232 / 232** |
| `firmware/enf` port stub tests | **138 / 138** |
| FFTA parity | **27 / 27** |
| `mirror_r165_call_arity.py` | **10 / 10** |

The mirror does not only prove silence on today's tree (a guard that never
fires is worthless); it proves the guard **fires** on a legal-looking
cross-file call with the wrong arity and stays quiet on every legal shape:
optional parameters, `params`, generics with commas, string arguments, a
declaration site, and two same-named members in types that do *not* span
files.

## 5. What he should do

Rebuild the current commit; the CS0111 line cannot come back from it. If a
new log ever carries a CS0111 with a line number, the line number is the
evidence — that is how this one was dated.
