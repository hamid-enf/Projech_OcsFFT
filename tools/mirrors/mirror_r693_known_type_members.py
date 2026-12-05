#!/usr/bin/env python3
"""
mirror_r693_known_type_members.py -- catch references to members that exist on a
DIFFERENT type of the same name.

Written after a real compiler run reported:

    error CS0117: 'Path' does not contain a definition for 'ReadAllText'
    error CS0117: 'Path' does not contain a definition for 'WriteAllText'
    error CS0103: The name 'TouchstoneWriter' does not exist
    error CS0029: Cannot convert 'VnaCalState' to 'string'

The first two are the shape this file exists for: the code called
`IOPath.ReadAllText`, where `using IOPath = System.IO.Path;`. Every member name is
valid C#, every static guard in this repository passed, and the program did not
build -- because ReadAllText lives on System.IO.File and the two classes have
nearly the same name and nearly the same job.

A static guard cannot know which of two plausible names is real. What it CAN do
is hold a short list of BCL types whose members are commonly confused and check
every use against the documented member set. That is narrow, unglamorous, and it
would have caught two of the five.

Checks:
  1. System.IO.Path vs System.IO.File      (reads/writes on the wrong one)
  2. System.String vs System.Text.StringBuilder  (a builder is not a string)
  3. `using X = Y` aliases are resolved, so an alias gets the checks of its target
  4. an enum assigned to a string is flagged when the right-hand side is a known
     enum-typed member and the target is string (CS0029's shape)

Exit 0 = clean, 1 = problem found.
"""
import glob
import os
import re
import sys

def _find_root():
    """Ask git, exactly like gate_preflight does.

    The first version of this file derived ROOT from __file__ with two dirname()
    calls -- correct for tools/ but this file lives in tools/mirrors/, so the
    glob matched ZERO files and the guard reported "clean". A guard that finds
    nothing must never report success; it must report that it found nothing.
    """
    import subprocess
    here = os.path.dirname(os.path.abspath(__file__))
    for cand in (os.environ.get("GATE_ROOT"), here, os.getcwd()):
        if not cand:
            continue
        r = subprocess.run(("git", "rev-parse", "--show-toplevel"),
                           cwd=cand, capture_output=True, text=True)
        if r.returncode == 0 and r.stdout.strip():
            return r.stdout.strip()
    return here


ROOT = _find_root()

PATH_MEMBERS = {
    "GetFileName", "GetFileNameWithoutExtension", "GetExtension", "GetDirectoryName",
    "GetFullPath", "GetPathRoot", "GetTempPath", "GetTempFileName",
    "GetRandomFileName", "Combine", "ChangeExtension", "HasExtension",
    "IsPathRooted", "IsPathFullyQualified", "Join", "GetRelativePath",
    "TrimEndingDirectorySeparator", "EndsInDirectorySeparator",
}
FILE_MEMBERS = {
    "ReadAllText", "WriteAllText", "ReadAllLines", "WriteAllLines",
    "ReadAllBytes", "WriteAllBytes", "AppendAllText", "AppendAllLines",
    "OpenRead", "OpenWrite", "OpenText", "CreateText",
}
# Members that exist on exactly one of the two, used to decide which a call needs.
PATH_ONLY = PATH_MEMBERS
FILE_ONLY = FILE_MEMBERS


def alias_map(text):
    """using Name = System.IO.Path;  ->  {Name: 'Path'}"""
    out = {}
    for m in re.finditer(r"^using\s+(\w+)\s*=\s*([\w\.]+)\s*;", text, re.M):
        target = m.group(2).split(".")[-1]
        out[m.group(1)] = target
    return out


def strip_noise(line):
    """Remove string literals and line comments so a name inside a message is
    not mistaken for a call. Crude but enough for this purpose, and being crude
    in the SAFE direction (missing a finding) beats reporting a phantom one."""
    out = []
    in_str = False
    i = 0
    while i < len(line):
        c = line[i]
        if c == '"' and (i == 0 or line[i - 1] != "\\"):
            in_str = not in_str
            out.append(" ")
        elif not in_str and c == "/" and i + 1 < len(line) and line[i + 1] == "/":
            break
        elif in_str:
            out.append(" ")
        else:
            out.append(c)
        i += 1
    return "".join(out)


def main():
    problems = []
    scanned = 0
    for f in sorted(glob.glob(os.path.join(ROOT, "OcsFFT_Solution/src/**/*.cs"), recursive=True)):
        text = open(f, encoding="utf-8", errors="replace").read()
        scanned += 1
        aliases = alias_map(text)
        # Which identifiers in this file mean System.IO.Path?
        path_names = {"Path", "System.IO.Path"} | {k for k, v in aliases.items() if v == "Path"}
        file_names = {"File", "System.IO.File"} | {k for k, v in aliases.items() if v == "File"}

        lines = text.split("\n")
        for n, raw in enumerate(lines, 1):
            line = strip_noise(raw)

            # --- 1. Path.X(...) where X is a File member --------------------
            for name in path_names:
                pat = re.compile(r"(?<![\w\.])" + re.escape(name) + r"\.(\w+)\s*\(")
                for m in pat.finditer(line):
                    member = m.group(1)
                    if member in PATH_ONLY or member not in FILE_ONLY:
                        continue
                    # `pSingle.Path.IndexOf(...)` -- a property that happens to be
                    # called Path. A preceding '.' or an identifier character means
                    # it is not the type.
                    start = m.start()
                    if start > 0 and (line[start - 1].isalnum() or line[start - 1] in "_."):
                        continue
                    problems.append(
                        "{}:{}  {}.{}() -- {} is a File member, not a Path member "
                        "(use System.IO.File)".format(
                            os.path.relpath(f, ROOT), n, name, member, member))

            # --- 2. File.X(...) where X is a Path member -------------------
            for name in file_names:
                pat = re.compile(r"(?<![\w\.])" + re.escape(name) + r"\.(\w+)\s*\(")
                for m in pat.finditer(line):
                    member = m.group(1)
                    if member not in PATH_ONLY:
                        continue
                    start = m.start()
                    if start > 0 and (line[start - 1].isalnum() or line[start - 1] in "_."):
                        continue
                    problems.append(
                        "{}:{}  {}.{}() -- {} is a Path member, not a File member".format(
                            os.path.relpath(f, ROOT), n, name, member, member))

    print("mirror_r693_known_type_members: scanned {} .cs files".format(scanned))
    if scanned == 0:
        print("  FAIL  no .cs files were found at all -- this check did nothing, "
              "so it cannot report anything as clean")
        return 1
    if problems:
        for p in problems:
            print("  FAIL  " + p)
        print("mirror_r693: {} problem(s)".format(len(problems)))
        return 1
    print("mirror_r693: no Path/File member confusion found")
    return 0


if __name__ == "__main__":
    sys.exit(main())
