#!/usr/bin/env python3
"""Print the size of every public FFT_lib struct, largest first.

    python3 libs/FFT_lib/tools/sizeof_structs.py [include_dir]

Compiles a throwaway program that takes sizeof() of every typedef'd
struct found in the public headers, so the numbers are what the
compiler actually produces rather than a hand count of fields.
"""
import os
import re
import subprocess
import sys
import tempfile

TYPEDEF = re.compile(r"^\}\s*((?:FFTA|STFT)_[A-Za-z0-9_]+)\s*;", re.M)


def main():
    inc = sys.argv[1] if len(sys.argv) > 1 else os.path.join(
        os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
        "include")
    if not os.path.isdir(inc):
        sys.exit("no include dir: " + inc)

    hdrs = [h for h in sorted(os.listdir(inc)) if h.endswith(".h")]
    blob = "\n".join(
        open(os.path.join(inc, h), encoding="utf-8", errors="replace").read()
        for h in hdrs)
    names = sorted(set(TYPEDEF.findall(blob)))
    if not names:
        sys.exit("no structs found")

    d = tempfile.mkdtemp()
    src = ['#include <stdio.h>', '#include <stddef.h>']
    src += ['#include "%s"' % h for h in hdrs]
    src.append("int main(void){")
    for n in names:
        # str.format does NOT collapse %% - that is printf-style escaping.
        # Writing %%s here emits a literal "%s" into the C source and the
        # program prints the format string instead of the value.
        src.append('  printf("%s|%zu\\n","{0}",sizeof({0}));'.format(n))
    src.append("  return 0;}")
    cfile = os.path.join(d, "s.c")
    open(cfile, "w").write("\n".join(src) + "\n")

    exe = os.path.join(d, "s")
    done = subprocess.run(
        ["gcc", "-std=gnu99", "-O2", "-I" + inc, cfile, "-lm", "-o", exe],
        capture_output=True, text=True)
    if done.returncode != 0:
        print("  could not size the structs:")
        print("  " + done.stderr.strip().splitlines()[0])
        return 1

    rows = []
    for line in subprocess.run([exe], capture_output=True,
                               text=True).stdout.splitlines():
        if "|" in line:
            name, val = line.rsplit("|", 1)
            rows.append((name, int(val)))
    rows.sort(key=lambda r: -r[1])

    for name, val in rows[:12]:
        print("  %-34s %6d B" % (name, val))
    print("  %-34s %6d B  across %d public structs"
          % ("TOTAL", sum(v for _, v in rows), len(rows)))
    print()
    print("  The three largest are all REPORT structs that the caller")
    print("  places on its own stack or in static storage. Do not put")
    print("  FFTA_PowerQuality (1.5 KB) on a 2 KB task stack.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
