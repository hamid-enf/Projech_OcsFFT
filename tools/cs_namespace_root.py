#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Every C# file must declare a namespace under its project's RootNamespace.

R622 caught this the hard way: LogicSpikeCensus.cs was written as
`namespace OcsFFT.Core.Signals` when every other file in the assembly is
`Enf.OcsFFT.Core.Signals`. Nothing in the tree objected -- cs_type_exists
resolved the type fine, because the type DID exist, just not where its
callers were looking. It would have been a CS0246 on his machine and
nowhere else, which is the exact failure mode this toolchain exists to
prevent.
"""
import io, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC  = os.path.join(ROOT, "OcsFFT_Solution", "src")

def main():
    problems, checked = [], 0
    for project in sorted(os.listdir(SRC)):
        pdir = os.path.join(SRC, project)
        if not os.path.isdir(pdir): continue
        csproj = os.path.join(pdir, project + ".csproj")
        if not os.path.isfile(csproj): continue
        m = re.search(r"<RootNamespace>([^<]+)</RootNamespace>",
                      io.open(csproj, encoding="utf-8-sig").read())
        if not m: continue
        root = m.group(1).strip()
        for dirpath, dirnames, filenames in os.walk(pdir):
            dirnames[:] = [d for d in dirnames if d not in ("obj", "bin")]
            for name in filenames:
                if not name.endswith(".cs") or name.endswith(".g.cs"): continue
                path = os.path.join(dirpath, name)
                text = io.open(path, encoding="utf-8-sig", errors="replace").read()
                for ns in re.findall(r"^namespace\s+([A-Za-z0-9_.]+)", text, re.M):
                    checked += 1
                    if ns != root and not ns.startswith(root + "."):
                        problems.append(
                            os.path.relpath(path, ROOT) + ": namespace " + ns
                            + " is outside this assembly's RootNamespace " + root
                            + " -- its callers' `using " + root
                            + ".*` will not see it (CS0246 at build time only)")
    for p in problems: print("  [FAIL] " + p)
    print("cs_namespace_root: %d namespace declarations checked, %d outside their root"
          % (checked, len(problems)))
    return 1 if problems else 0

if __name__ == "__main__":
    sys.exit(main())
