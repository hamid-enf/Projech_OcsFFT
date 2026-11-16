#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""firmware_host_battery.py — COMPILE the firmware and RUN it.

R670. For 669 rounds this repository has treated `firmware/enf` exactly
the way it treats the C# tree: as TEXT. Checks read the sources, grep
for tokens, and assert that `run.sh` still mentions `enf_dac.c` four
times. Not one of them has ever invoked a compiler.

For the C# tree that is forced — the sandbox has no .NET, and every
check written against it has to be a reader. For the C it was never
forced. `cc` is installed, `firmware/enf/tests/run.sh` builds five
binaries out of the shipping sources, and it finishes in about half a
minute. The battery has had a real compiler available the whole time
and has been checking the *description* of a build instead of the
build.

`run.sh` says so in its own words:

    the firmware is the one part of this repo that really compiles,
    and it must not ship unsanitized. The audit's 8-byte stack
    overwrite lived here for months because -O2 alone never looked.
    If this toolchain lacks sanitizer support the step SKIPs LOUDLY
    (never silently) so a limited bench knows what it missed.

A script that states a law and is never executed states nothing. This
tool executes it, and the battery runs this tool.

What it proves that a reader cannot:
  * the sources COMPILE, under -std=c99 -Wall -Wextra -Werror;
  * every assertion inside them PASSES;
  * they pass again under AddressSanitizer and UBSan, which is the
    only step that can see a stack overwrite or a signed overflow;
  * the FFTA parity battery agrees on BOTH backends — the portable
    fallback and the real CMSIS-DSP fast path the board runs.

If the toolchain cannot do it, this fails LOUDLY rather than skipping,
because a skipped sanitizer that nobody notices is how the audit's
overwrite survived.
"""
import glob
import os
import re
import shutil
import tempfile
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TESTS = os.path.join(ROOT, "firmware", "enf", "tests")
RUN_SH = os.path.join(TESTS, "run.sh")

# Every battery run.sh builds, and the assertion total each must report.
# These are COUNTS, pinned: a battery that silently stops running half
# its cases still exits 0, and "it passed" would be true and useless.
# (label, how many times it must run, the FLOOR on its assertion count)
#
# The floor matters as much as the pass/fail. Without it this tool asserts
# only `passed == total`, which a suite that had silently shrunk from 651
# assertions to 10 would satisfy forever -- the same shape of blindness
# R670 exists to end (a battery that reads a build script instead of
# running it). The floors are the counts measured in R670; they are a
# RATCHET, so raise them when a round adds assertions and never lower them
# to make a red run green.
# R672 (X1): the glue suite's own ratchet.
# R690: 47 -> 56. The IIR designer's band types used to come back across
# this ABI as -(10 + FFTA_ERR_UNSUPPORTED); they work now, and the glue
# suite proves it along with the rippleDb/stopDb defaults that the ABI
# cannot carry.
GLUE_FLOOR = 56

# R704 (LA acquisition audit m-9): "Test ratchet floors sit below the
# actual counts." The numbers m-9 quoted (655 / 34 / 252 against 700 run)
# were already raised by R688..R694, but the SHAPE it criticised survived:
# one scalar floor for a suite whose builds legitimately run DIFFERENT
# counts. The FFTA parity suite runs 205, 205 and 208 -- the CMSIS build
# has three checks the reference builds cannot have -- so a floor of 205
# let those three be deleted in silence, which is precisely m-9's defect
# with a smaller number on it.
#
# Each suite now declares ONE FLOOR PER RUN. The observed totals are
# sorted and compared elementwise, so the CMSIS build's extra checks are
# ratcheted at 208 while the reference builds stay at 205. Floors, not
# exact counts: a round that ADDS checks must not have to edit this table
# to stay green, but a round that REMOVES any is caught.
EXPECTED = (
    # R694: 700 -> 709. The stop-path quiesce ordering (LA audit M-3).
    ("firmware/enf host tests", (718, 718)),    # plain -O2, then ASan/UBSan
    # R688: three runs now. The FFTA parity battery had NO sanitizer build
    # at all -- test_host had been sanitized since R282a and the library
    # never was -- and that gap is why the audit's FFT C-1 stack overflow
    # survived: at plain -O2 the old code passes the N=8192 regression
    # 44/44, because the out-of-frame write lands in stack padding. Only
    # ASan fails it. So the order is now portable fallback, ASan/UBSan,
    # then the CMSIS backend, and this gate counts all three.
    # R689 raised the floor from 44 to 89: the audit's M-4 (CISPR band
    # C/D constants), M-5 (a NaN envelope laundered into a passing
    # limit check), M-7 (a zeroed STFT engine stored through NULL) and
    # M-8 (NaN config, a memory plan wrapping uint32) all landed here,
    # and ffta_stft.c joined the three parity source lists so M-7 has
    # something to run against.
    # R690 raised it again, 89 -> 129: the IIR designer's M-1 (missing
    # Chebyshev-II zeros), M-2 (the high-pass kept the low-pass
    # denominator) and M-3 (band types were a low-pass cascaded with a
    # high-pass, and a repeated RBJ notch that never read `family`).
    # Those 40 checks were cross-checked against scipy.signal over
    # 4 families x 4 responses x orders 1..8 before being written down.
    # R691: 129 -> 169. The fixed-point helpers (M-6: four kinds of
    # undefined behaviour, three of which produced a plausible number
    # at -O2) and the one NULL crash in the public surface (m-5).
    # These need the sanitizer build to mean anything, which is why
    # they live here rather than in a plain unit test.
    # R692: 169 -> 191. Profiler tick width (m-3), the STFT sample-counter
    # wrap (m-4), and the CMSIS packed-buffer contract (N-1). The floor is
    # the MINIMUM across the three builds on purpose: the CMSIS build runs
    # 194 because three of the N-1 checks only exist there, and a floor
    # that demanded 194 everywhere would fail the reference builds.
    # R693: 191 -> 205. The IIR family/response enum guard (the audit's
    # last open FFT finding) adds 14 checks to every build.
    # R704: the third entry is the CMSIS backend's 208. It was the one
    # build whose extra checks no floor covered.
    ("firmware/enf FFTA parity tests", (205, 205, 208)),
    # R694: 258 -> 279. The FIFO hold-back release at stop (LA audit M-3).
    # R704: 279 -> 285. The poll-mode stop witness that disproves m-8.
    # R716: 285 -> 304. The read barrier, the no-lap rewind, the RLE
    # write-back and the word-at-a-time copy (audit V2-1 C-1 + m-1).
    # R717: 304 -> 305. The barrier must not fire on a healthy near-miss.
    ("firmware/enf port stub tests", (305, 305)),   # plain -O2, then ASan/UBSan
)


def main():
    problems = []
    cc = os.environ.get("CC", "cc")
    if shutil.which(cc) is None:
        # LOUD, never silent: see the module docstring.
        print("FAIL: no C compiler (%s). The firmware is the one part of "
              "this repo that really compiles; a battery that cannot "
              "compile it must say so, not pass." % cc)
        return 1
    if not os.path.exists(RUN_SH):
        print("FAIL: %s is missing" % RUN_SH)
        return 1

    print("== firmware host battery: compiling and running %s ==" % RUN_SH)
    try:
        run = subprocess.run(["sh", RUN_SH], capture_output=True, text=True,
                             cwd=TESTS, timeout=1800)
    except subprocess.TimeoutExpired:
        print("FAIL: the firmware battery did not finish in 30 minutes")
        return 1
    out = (run.stdout or "") + (run.stderr or "")

    if run.returncode != 0:
        problems.append("run.sh exited %d" % run.returncode)

    # A SKIP is a failure here. run.sh degrades to a skip so a limited
    # bench machine still gets the unsanitized battery; this sandbox is
    # not a limited bench machine, and letting the skip pass silently is
    # the exact failure mode the sanitizer step was added to prevent.
    if "== SKIP:" in out:
        for line in out.splitlines():
            if line.startswith("== SKIP:"):
                problems.append("a battery was SKIPPED: " + line.strip())

    for label, floors in EXPECTED:
        want_runs = len(floors)
        hits = re.findall(re.escape(label) + r": (\d+)/(\d+)", out)
        if len(hits) != want_runs:
            problems.append("%s ran %d time(s), expected %d (the second run "
                            "is the sanitized/alternate-backend one)"
                            % (label, len(hits), want_runs))
        for passed, total in hits:
            if passed != total or total == "0":
                problems.append("%s reported %s/%s" % (label, passed, total))
        # R704 (m-9): one floor per run, matched smallest-to-largest. A
        # single scalar floor could only ever hold the SMALLEST build, so
        # every check a richer build adds on top of it was unratcheted.
        if len(hits) == want_runs:
            seen = sorted(int(total) for _passed, total in hits)
            want = sorted(floors)
            for got, floor in zip(seen, want):
                if got < floor:
                    problems.append(
                        "%s ran a build with only %d assertions, below the "
                        "%d that build is known to contain (runs seen: %s; "
                        "floors: %s) -- tests were removed, not fixed"
                        % (label, got, floor,
                           ", ".join(str(x) for x in seen),
                           ", ".join(str(x) for x in want)))
        if hits:
            print("  OK  %-34s %s" % (label, " and ".join(
                "%s/%s" % h for h in hits)))

    # ---- R672 (X1/B6): the P/Invoke glue ------------------------------
    #
    # libs/FFT_lib/glue/ffta_csharp_glue.c is the C that runs INSIDE the
    # application's process. Until this round it was the only C in the
    # tree that nothing compiled: its only build is a Windows .bat run by
    # hand. It is also the only C that can kill the app outright, with no
    # managed frame to show for it -- which is what X1 records
    # (0xc0000005 in CoreCLR, cause unknown). The untested file and the
    # unexplained exception code were the same file.
    glue_dir = os.path.join(ROOT, "libs", "FFT_lib")
    glue_test = os.path.join(glue_dir, "tests", "test_glue_host.c")
    if not os.path.exists(glue_test):
        problems.append("the FFTA glue test is missing: " + glue_test)
    else:
        srcs = sorted(glob.glob(os.path.join(glue_dir, "src", "*.c")))
        base = [cc, "-std=gnu99", "-Wall", "-Wextra", "-Werror",
                "-I" + os.path.join(glue_dir, "include"),
                "-I" + os.path.join(glue_dir, "glue"),
                glue_test, os.path.join(glue_dir, "glue",
                                        "ffta_csharp_glue.c")] + srcs
        # plain, then ASan/UBSan -- the sanitized run is not decoration
        # here: the first form of this fix was a magic cookie read out of
        # the freed handle, which passed plain and which ASan correctly
        # called a heap-use-after-free. The guard would have become the
        # crash it was added to prevent.
        for tag, extra in (("plain", ["-O2"]),
                           ("sanitized", ["-O1", "-g",
                                          "-fsanitize=address,undefined"])):
            exe = os.path.join(tempfile.gettempdir(), "enf_glue_" + tag)
            cp = subprocess.run(base + extra + ["-o", exe, "-lm"],
                                capture_output=True, text=True)
            if cp.returncode != 0:
                problems.append("the FFTA glue (%s) does not compile: %s"
                                % (tag, (cp.stderr or "").strip()[:300]))
                continue
            rp = subprocess.run([exe], capture_output=True, text=True,
                                timeout=300)
            gout = (rp.stdout or "") + (rp.stderr or "")
            m = re.search(r"glue host tests: (\d+) passed, (\d+) failed",
                          gout)
            if rp.returncode != 0 or not m or m.group(2) != "0":
                problems.append("FFTA glue tests (%s) failed: %s"
                                % (tag, gout.strip()[-400:]))
            elif int(m.group(1)) < GLUE_FLOOR:
                problems.append("FFTA glue tests (%s) ran only %s assertions, "
                                "below the %d this suite is known to contain"
                                % (tag, m.group(1), GLUE_FLOOR))
            else:
                print("  OK  %-34s %s/%s (%s)"
                      % ("FFTA C# glue tests", m.group(1),
                         int(m.group(1)) + int(m.group(2)), tag))
            try:
                os.unlink(exe)
            except OSError:
                pass

    # ---- R671 (B29): can this CI actually FAIL? -----------------------
    #
    # B29's open half was "a real CI". The battery below is one -- it
    # compiles every firmware source under -Werror. But -Werror is only
    # a guarantee if the toolchain really rejects the defect class the
    # row names (two sign-compares in the archived ZIP). A CI that
    # cannot fail is not a CI, so the tool proves its own teeth on a
    # snippet that MUST be rejected before it trusts a green build.
    probe = os.path.join(tempfile.gettempdir(), "enf_ci_selftest.c")
    with open(probe, "w") as fh:
        fh.write("int f(int n, unsigned u) { return (n < u) ? 1 : 0; }\n")
    sc = subprocess.run([cc, "-std=c99", "-Wall", "-Wextra", "-Werror", "-O2",
                         "-c", probe, "-o", os.devnull],
                        capture_output=True, text=True)
    try:
        os.unlink(probe)
    except OSError:
        pass
    if sc.returncode == 0:
        problems.append("this toolchain ACCEPTS a sign-compare under "
                        "-Wall -Wextra -Werror: the battery's -Werror is "
                        "not enforcing anything, so a green build proves "
                        "nothing (B29)")
    elif "sign-compare" not in (sc.stderr or ""):
        problems.append("the -Werror self-test failed for the wrong reason: "
                        + (sc.stderr or "").strip()[:200])
    else:
        print("  OK  %-34s rejected (so -Werror has teeth)"
              % "-Werror sign-compare self-test")

    # the compiler's own opinion: -Werror means any warning is already a
    # build failure, but a warning printed by a SUCCESSFUL sub-build
    # (the sanitizer link, say) would otherwise go unread.
    for line in out.splitlines():
        if " warning:" in line or " error:" in line:
            problems.append("compiler diagnostic: " + line.strip())

    print()
    for p in problems:
        print("[FAIL] " + p)
    if problems:
        print("RESULT: %d problem(s)" % len(problems))
        print("---- build log ----")
        print(out[-4000:])
        return 1
    print("RESULT: the firmware compiles, runs, and passes — "
          "unsanitized and under ASan/UBSan, on both FFT backends")
    return 0


if __name__ == "__main__":
    sys.exit(main())
