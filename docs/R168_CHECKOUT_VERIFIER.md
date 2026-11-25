# R168 — the same error, because the folder is old (not because the fix failed)

**Version:** 0.1.270
**From:** his fourth copy of the same log.

---

## 1. What the log says, and what it does not

```
EnfDevice.Logic.cs(164,27): error CS1061: 'LogicBlock' does not contain a
definition for 'Samples' ...
```

R167 fixed exactly this line. In the pushed tree, line 164 is a comment and
the code reads:

```csharp
if (block.Header.Samples == 0) break;
```

`git rev-parse origin/arena/01a0aa09-projech-ocsfft` is `867c7d0c`, and that
commit contains the fix. His build runs in `D:\Projech_OcsFFT\git4`, and that
folder still has the old line — a checkout that has not been updated since
before R167.

**A build log cannot name its own commit.** That is the whole problem: the
same message is produced by "the fix is missing" and by "the fix is
somewhere you are not building", and the two need opposite responses. Four
rounds in a row were the second case.

## 2. The fix for the confusion: the tree reports itself

```
PS D:\Projech_OcsFFT\git4> powershell -ExecutionPolicy Bypass -File tools\Verify-Checkout.ps1
```

```
checkout : D:\Projech_OcsFFT\git4
branch   : arena/01a0aa09-projech-ocsfft
HEAD     : 867c7d0c
version  : 0.1.270
------------------------------------------------------------------------
R167   OK           OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs
R167   OK           tools/cs_member_model.py
R166   OK           firmware/enf/enf.h
R166   OK           firmware/enf/enf_stm32_port.c
R164   OK           OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs
------------------------------------------------------------------------
VERDICT: CURRENT — every round's marker is here; a build of this folder is a
build of the fix.
```

On an old folder the same command says, by name:

```
R167   MISSING      OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs
       the record pull reads the count off the block's header
VERDICT: STALE CHECKOUT — this folder does not carry every round.
Update it, then run this again BEFORE building:
  git fetch origin
  git reset --hard origin/arena/01a0aa09-projech-ocsfft
```

and it exits **1**, so a build script can refuse to continue instead of
producing another misleading log.

Each marker is a line that cannot exist before its round landed:

| round | marker |
|---|---|
| R167 | `block.Header.Samples` present **and** the bare `block.Samples` gone |
| R167 | `tools/cs_member_model.py` with the sweep |
| R166 | `ENF_SECTION_SDRAM` in `enf.h` |
| R166 | `la_pool[LA_POOL_BYTES / 2u] ENF_SECTION_SDRAM` in the port |
| R164 | the duplicate `ReadU32` helper gone from the partial file |

The app version is printed too: every round bumps it, so `0.1.270` vs
`0.1.266` is a one-number answer to "which tree am I in".

## 3. What to do on the bench

```powershell
cd D:\Projech_OcsFFT\git4
git status                      # if it is dirty, commit or stash first
git fetch origin
git reset --hard origin/arena/01a0aa09-projech-ocsfft
powershell -ExecutionPolicy Bypass -File tools\Verify-Checkout.ps1
```

`CURRENT` before `dotnet build`. If `git status` shows local edits you want
to keep, `git stash` first, then `git stash pop` after the reset.

If the folder turns out not to be a git checkout at all (the verifier prints
`branch : (not a git checkout / git missing)`), then it is a copy, not a
clone — clone the branch fresh and build there.

## 4. The honest limit of this round

This round changes **nothing** in the compiler's view: the C# was already
correct at `867c7d0c`. What it adds is a way to tell *which* tree a build is
looking at, because four rounds of logs have now measured the wrong one.

## 5. Batteries

| battery | result |
|---|---|
| `tools/static_checks.py` | **434 / 434** |
| `firmware/enf` host tests | 232 / 232 |
| FFTA parity (both backends) | 27 / 27 |
| `firmware/enf` port stub tests | 144 / 144 |
| `verify_checkout.py` on this tree | **CURRENT** (exit 0) |
| `verify_checkout.py` on an old-line fixture | **STALE**, R167 named (exit 1) |
