#!/usr/bin/env python3
"""Fail the build when an FFTA call path needs more stack than the law allows.

WHY THIS EXISTS
---------------
`libs/FFT_lib/docs/MEMORY.md` states a law: **budget 1 KB of stack for
any FFTA call**, and "nothing recurses". Until R691 nothing enforced
either half, and both had already been broken once:

  * the v3 IIR designer called ITSELF to build band types, so the real
    path was two `FFTA_IirDesign` frames deep -- the audit measured
    >=1328 B on ARM and >=1536 B on host against a 1 KB rule (M-9);
  * R690's first replacement sized its working set for 32 roots and
    took a single frame to 2352 B.

Both were caught by hand. A number that is only ever checked by hand
is a number that goes stale -- the same way `measure_memory.sh` sat
printing a hardcoded "768 B" long after the frame had grown. So this
gate measures instead of trusting:

  1. compile every `libs/FFT_lib/src/*.c` with `-fstack-usage`, which
     makes GCC write the exact frame size of every function;
  2. read the call graph back out of the objects with `objdump`, so
     the edges come from the generated code and not from grepping
     source text (a grep cannot see that a call was inlined away, and
     would invent paths that do not exist);
  3. walk the graph for the deepest path, treating any cycle as an
     outright failure because the law says nothing recurses;
  4. compare the worst path against the documented budget.

WHAT IT DELIBERATELY DOES NOT DO
--------------------------------
It measures the HOST compiler. ARM frames differ (the audit measured
664 B where the host had 768 B), so this gate is a regression fence,
not a target-stack guarantee -- `UNFINISHED.md` U-1 still owns the
cross-compiled numbers. It also cannot see into libc: a path that
ends in `snprintf` is charged only for the FFTA frames.

Exit code 0 when every path fits, 1 when any path is over budget,
when the graph contains a cycle, or when the toolchain is missing.
"""

import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "libs", "FFT_lib", "src")
INC = os.path.join(ROOT, "libs", "FFT_lib", "include")

# The documented law, in bytes. Raising this is a decision about the
# product, not a way to make a red run green: if a path legitimately
# needs more, MEMORY.md has to say so in the same commit.
BUDGET = 1024

# Paths are charged per frame. GCC reports "dynamic" frames for
# alloca/VLA, which the library bans outright, so any non-static entry
# is itself a finding.
SU_LINE = re.compile(r"^(?P<loc>[^\t]+)\t(?P<size>\d+)\t(?P<kind>[\w,]+)")
CALL = re.compile(r"\bcall\w*\s+[0-9a-f]+\s+<([^>+]+)")
# In an UNLINKED object the call target is still a relocation, so the
# disassembly prints `call <enclosing_symbol+0x..>` for every single
# call. Reading those names is how the first version of this gate
# "found" recursion in 170 functions that do not recurse. The real
# callee is in the relocation line that follows.
RELOC = re.compile(r"R_X86_64_(?:PLT32|PC32|32S|64)\s+([A-Za-z_][\w.]*)")


def fail(msg):
    print("[FAIL] " + msg)
    return 1


def main():
    if not os.path.isdir(SRC):
        return fail("library sources not found at " + SRC)

    cc = os.environ.get("CC", "gcc")
    sources = sorted(
        os.path.join(SRC, f) for f in os.listdir(SRC) if f.endswith(".c")
    )
    if not sources:
        return fail("no sources under " + SRC)

    work = tempfile.mkdtemp(prefix="ffta_stack_")
    # -O2 matches what MEMORY.md documents. -fno-inline would give a
    # pessimistic graph that does not match the shipped code, so we
    # measure what the optimiser actually produces.
    cmd = [cc, "-std=c99", "-O2", "-I", INC, "-fstack-usage", "-c"] + sources
    try:
        proc = subprocess.run(cmd, cwd=work, capture_output=True, text=True)
    except OSError as exc:
        return fail("could not run the compiler (%s): %s" % (cc, exc))
    if proc.returncode != 0:
        sys.stdout.write(proc.stderr[-4000:])
        return fail("the library did not compile with -fstack-usage")

    # ---- 1. frame sizes ------------------------------------------------
    frames = {}
    dynamic = []
    bounded = []
    for name in sorted(os.listdir(work)):
        if not name.endswith(".su"):
            continue
        with open(os.path.join(work, name), "r", encoding="utf-8") as fh:
            for line in fh:
                m = SU_LINE.match(line.rstrip("\n"))
                if not m:
                    continue
                func = m.group("loc").split(":")[-1]
                size = int(m.group("size"))
                kind = m.group("kind")
                # "dynamic,bounded" is GCC reporting stack realignment
                # for a big by-value struct, not alloca -- there is no
                # alloca or VLA anywhere in src/. Only an UNBOUNDED
                # dynamic frame is a finding.
                if "dynamic" in kind:
                    (bounded if "bounded" in kind else dynamic).append(func)
                # keep the largest if a name appears twice (static
                # helpers of the same name in different units)
                if size > frames.get(func, -1):
                    frames[func] = size
    if not frames:
        return fail("-fstack-usage produced no .su data")

    # ---- 2. call edges, read out of the generated code -----------------
    edges = {}
    for name in sorted(os.listdir(work)):
        if not name.endswith(".o"):
            continue
        dis = subprocess.run(
            ["objdump", "-dr", "--no-show-raw-insn", os.path.join(work, name)],
            capture_output=True, text=True)
        if dis.returncode != 0:
            return fail("objdump failed on " + name)
        current = None
        pending = None
        for line in dis.stdout.splitlines():
            head = re.match(r"^[0-9a-f]+ <([^>]+)>:", line)
            if head:
                pending = None
                current = head.group(1)
                edges.setdefault(current, set())
                continue
            if current is None:
                continue
            hit = CALL.search(line)
            if hit:
                # Remember the disassembled name but do not trust it
                # yet: a call to an EXTERNAL symbol is still a
                # relocation here and prints as the enclosing symbol.
                # A call to a file-local static is already resolved and
                # has no relocation line at all -- that one is real,
                # and dropping it would hide `split_roots` under
                # `FFTA_IirDesign` and under-report the path.
                pending = hit.group(1).strip()
                continue
            if pending is not None:
                rel = RELOC.search(line)
                if rel:
                    edges[current].add(rel.group(1))
                elif pending != current:
                    edges[current].add(pending)
                pending = None

    return analyse(frames, edges, dynamic, bounded,
                   "deepest paths measured at -O2 on the host compiler:")


def collect_arm(objdir):
    """Front-end for a pre-built ARM tree (.su + .s from cc1-arm).

    The host front-end has to recover call edges from objdump relocations
    because an unlinked x86 object prints a call to an external symbol as
    the ENCLOSING symbol. ARM assembly straight out of cc1 carries the
    real symbol on every `bl`, so this graph is read directly and needs
    none of that reconstruction.

    Produce the directory with tools/ffta_arm_build.mjs.
    """
    frames, dynamic, bounded = {}, [], []
    for name in sorted(os.listdir(objdir)):
        if not name.endswith(".su"):
            continue
        with open(os.path.join(objdir, name), "r", encoding="utf-8") as fh:
            for line in fh:
                m = SU_LINE.match(line.rstrip("\n"))
                if not m:
                    continue
                func = m.group("loc").split(":")[-1]
                size = int(m.group("size"))
                if "dynamic" in m.group("kind"):
                    (bounded if "bounded" in m.group("kind")
                     else dynamic).append(func)
                if size > frames.get(func, -1):
                    frames[func] = size

    edges = {}
    func_decl = re.compile(r"^\s*\.type\s+([A-Za-z_][\w.]*),\s*%function")
    label = re.compile(r"^([A-Za-z_][\w.]*):")
    bl = re.compile(r"^\s*bl(?:\.w|\.n)?\s+([A-Za-z_][\w.]*)")
    for name in sorted(os.listdir(objdir)):
        if not name.endswith(".s"):
            continue
        current = None
        declared = set()
        with open(os.path.join(objdir, name), "r", encoding="utf-8") as fh:
            for line in fh:
                m = func_decl.match(line)
                if m:
                    declared.add(m.group(1))
                    continue
                m = label.match(line)
                if m and m.group(1) in declared:
                    current = m.group(1)
                    edges.setdefault(current, set())
                    frames.setdefault(current, 0)
                    continue
                m = bl.match(line)
                if m and current:
                    edges[current].add(m.group(1))
    return frames, edges, dynamic, bounded


def analyse(frames, edges, dynamic, bounded, heading):
    best = {}
    trail = {}
    state = {}
    cycles = []

    def walk(fn, stack):
        if state.get(fn) == 1:          # grey: we are inside it already
            cycles.append(" -> ".join(stack + [fn]))
            return 0, [fn]
        if fn in best:
            return best[fn], trail[fn]
        state[fn] = 1
        own = frames.get(fn, 0)
        deepest, path = 0, []
        for callee in sorted(edges.get(fn, ())):
            if callee not in frames and callee not in edges:
                continue                # libc or a PLT thunk: not ours
            got, sub = walk(callee, stack + [fn])
            if got > deepest:
                deepest, path = got, sub
        state[fn] = 2
        best[fn] = own + deepest
        trail[fn] = [fn] + path
        return best[fn], trail[fn]

    ranked = []
    for fn in sorted(set(list(frames) + list(edges))):
        total, path = walk(fn, [])
        ranked.append((total, fn, path))
    ranked.sort(reverse=True)

    print("=" * 70)
    print("FFTA stack budget: %d B per call path (docs/MEMORY.md)" % BUDGET)
    print("=" * 70)
    print(heading + "\n")
    for total, fn, path in ranked[:8]:
        if total == 0:
            continue
        chain = " -> ".join("%s(%d)" % (p, frames.get(p, 0)) for p in path)
        print("  %5d B  %s" % (total, chain))

    problems = []
    if dynamic:
        problems.append(
            "these functions have an UNBOUNDED dynamic frame (alloca/VLA), "
            "which the no-heap law forbids: " + ", ".join(sorted(set(dynamic))))
    if bounded:
        # Not a failure. GCC says "dynamic,bounded" when it realigns the
        # stack for a by-value struct; there is no alloca or VLA in
        # src/. Printed so the distinction stays visible rather than
        # being silently dropped.
        print("note: bounded dynamic frames (stack realignment, not "
              "alloca): " + ", ".join(sorted(set(bounded))))
    if cycles:
        problems.append(
            "MEMORY.md says nothing recurses, but the generated code has a "
            "cycle: " + "; ".join(sorted(set(cycles))))
    over = [(t, f, p) for t, f, p in ranked if t > BUDGET]
    if over:
        for total, fn, path in over:
            problems.append(
                "%s needs %d B of stack, over the documented %d B budget "
                "(path: %s)" % (fn, total, BUDGET, " -> ".join(path)))

    print()
    if problems:
        for p in problems:
            print("[FAIL] " + p)
        print("\nRESULT: %d problem(s)" % len(problems))
        return 1

    worst = ranked[0] if ranked else (0, "-", [])
    print("OK: worst path is %s at %d B, inside the %d B budget. "
          "No recursion, no dynamic frames." % (worst[1], worst[0], BUDGET))
    return 0


def arm_main(objdir):
    if not os.path.isdir(objdir):
        return fail("no ARM object directory at " + objdir)
    have = [f for f in os.listdir(objdir) if f.endswith(".su")]
    if not have:
        return fail("no .su files in " + objdir +
                    " -- run tools/ffta_arm_build.mjs first")
    frames, edges, dynamic, bounded = collect_arm(objdir)
    print("ARM front-end: %d units, %d functions with a measured frame"
          % (len(have), len(frames)))
    rc = analyse(frames, edges, dynamic, bounded,
                 "deepest paths measured at -Os for Cortex-M4F:")
    print("\nNote: libc and __aeabi_* helper frames are NOT included -- "
          "GCC's .su covers this library only. The margin below the budget "
          "has to absorb them.")
    return rc


if __name__ == "__main__":
    if "--arm-dir" in sys.argv:
        i = sys.argv.index("--arm-dir")
        if i + 1 >= len(sys.argv):
            sys.exit(fail("--arm-dir needs a directory"))
        sys.exit(arm_main(sys.argv[i + 1]))
    sys.exit(main())
