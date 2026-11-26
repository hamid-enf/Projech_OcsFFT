# The ENF OcsFFT project graph

One map of the whole system — hardware, firmware, wire, desktop
application and verification. Most of it is generated from the tree and
`--check` detects drift when run. Generation inventories source; it does not
prove runtime behavior, board integration, or the currency of curated notes.
Read [the acquisition handoff](../ACQUISITION_HANDOFF_FA.md) for current status.

## Start here

| If you are… | Read |
|---|---|
| a new agent about to change code | [`MEMORY.md`](MEMORY.md) — **first, always** |
| looking for where something lives | [`01_SYSTEM_MAP.md`](01_SYSTEM_MAP.md) |
| working on the C# side | [`02_SOFTWARE_GRAPH.md`](02_SOFTWARE_GRAPH.md) |
| working on the board or firmware | [`03_HARDWARE_GRAPH.md`](03_HARDWARE_GRAPH.md) |
| crossing a boundary (wire, file, ABI) | [`04_INTERFACES_AND_FORMATS.md`](04_INTERFACES_AND_FORMATS.md) |
| about to claim something works | [`05_VERIFICATION_MAP.md`](05_VERIFICATION_MAP.md) |
| hunting for a specific file | [`06_INVENTORY.md`](06_INVENTORY.md) |
| wondering what is missing | [`GAPS_AND_DEBT.md`](GAPS_AND_DEBT.md) |
| writing a tool against the graph | [`project_graph.json`](project_graph.json) |

## The two halves, and why the split matters

**Generated — never edit by hand.** Every number in these is read out of
the tree at generation time.

```
project_graph.json            nodes + edges + every extracted fact
01_SYSTEM_MAP.md              the spine, scale, the assembly DAG
02_SOFTWARE_GRAPH.md          assemblies, dependencies, subsystems, types
03_HARDWARE_GRAPH.md          MCU, clocks, memory map, peripherals, pins
04_INTERFACES_AND_FORMATS.md  the ENF-CTL ABI, limits, cross-checks, file formats
05_VERIFICATION_MAP.md        every gate and how to run it
06_INVENTORY.md               every first-party file
```

**Curated — hand-owned, judgement lives here.**

```
README.md            this file
MEMORY.md            historical notes; consult the current handoff and source first
GAPS_AND_DEBT.md     historical gaps; confirm in current source
```

A generator cannot know that fusing thirteen loops is 2.7× slower, or
that a particular optimisation was tried and rejected. A human cannot
keep 3,436 file paths current. So each side does only what it is good
at, and the generated side is *gated* so nobody has to remember it.

## Regenerating

```sh
python3 tools/build_project_graph.py            # rewrite the generated files
python3 tools/build_project_graph.py --check    # exit 1 if they are stale
python3 tools/build_project_graph.py --json-only > /tmp/graph.json
```

It takes under a second, needs only the Python standard library, and is
**deterministic**: no timestamps, no commit ids, no dict ordering. Two
runs on the same tree produce byte-identical files. That is a hard
requirement — a generator that produces a different file every run makes
`--check` noise, `--check` gets switched off, and the map drifts again.

## The freshness contract

Three things keep this honest:

1. **`check_r708_project_graph_fresh`** in `tools/static_checks.py` runs
   `--check` on every battery run. Add a source file, change a constant,
   add a mirror, and the battery goes red until the graph is regenerated.
2. **`mirror_r708_project_graph.py`** is the executable spec for the
   generator itself: it proves the extracted constants match the source
   files, that the output is deterministic, and that the staleness check
   actually fails on a mutated tree.
3. Nothing in the generated half is written by hand, so there is no
   second copy of a fact to disagree with the first.

## Why this exists

`docs/REPO_MAP.md` was accurate when it was written and is quoted as if
it still is. It says 269 `.cs` files and 185,779 lines; the tree holds
546 and 308,687. It says 260 mirrors; there are 431. Nobody did anything
wrong — a hand-written map of a repository this size has a half-life of
about a month.

**A map that drifts is worse than no map**, because it is quoted with
confidence. So the parts that can be derived are derived, and the parts
that cannot are kept short enough to stay true.

> `REPO_MAP.md` and `ARCHITECTURE.md` are **not** deleted — they carry
> narrative and history this graph does not. But where they disagree
> with these files on a *number*, these files are right.
