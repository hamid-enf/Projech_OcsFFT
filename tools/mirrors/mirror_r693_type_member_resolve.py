#!/usr/bin/env python3
"""
mirror_r693_type_member_resolve.py -- resolve every `Type.Member` reference in a
list of files against the declared members of that project type.

Built after a real compile reported five errors that every existing guard missed,
two of them the same shape:

    error CS0103: The name 'TouchstoneWriter' does not exist in the current context
    error CS0029: Cannot implicitly convert 'VnaCalState' to 'string'

`TouchstoneWriter` was a class name I invented -- plausible, consistent with the
naming around it, and never declared. A guard that checks "is this type declared?"
does not help when the answer is "I assumed it was". What does help is resolving
every Type.Member pair in a file against the members actually declared on that
type in this tree, which is what this does.

SCOPE, STATED PLAINLY
  * It only sees PROJECT types (types declared in OcsFFT/src). A BCL member that
    does not exist is out of reach -- that is what mirror_r693_known_type_members
    is for, with its short list of commonly-confused BCL types.
  * It only sees `Type.Member` (static-style) references. Instance members reached
    through a variable are out of reach without a real semantic model.
  * It cannot know about generic constraints, extension methods, or overloads.

So a clean run means "no project-type member reference in these files is a
phantom". It does NOT mean the files compile. Say it that way.

Exit 0 = clean, 1 = unresolved reference found.
"""
import glob
import os
import re
import subprocess
import sys

DEFAULT_TARGETS = [
    "OcsFFT_Solution/src/OcsFFT.Core/Education/LabJourney.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/Education/LabEvidenceFile.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaTimeGating.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaTrlCalibration.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/Rf/RfVnaSweepAxis.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/LabJourneyTests.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaTimeGatingTests.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaTrlTests.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/RfVnaSweepAxisTests.cs",
    "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/VnaSweepTypeTests.cs",
]

# members every type has, or that come from BCL base types
ALWAYS_OK = {"ToString", "Equals", "GetHashCode", "GetType", "CompareTo"}


def find_root():
    here = os.path.dirname(os.path.abspath(__file__))
    for cand in (os.environ.get("GATE_ROOT"), here, os.getcwd()):
        if not cand:
            continue
        r = subprocess.run(("git", "rev-parse", "--show-toplevel"),
                           cwd=cand, capture_output=True, text=True)
        if r.returncode == 0 and r.stdout.strip():
            return r.stdout.strip()
    return here


def body_of(text, open_brace):
    depth = 0
    j = open_brace
    while j < len(text):
        if text[j] == "{":
            depth += 1
        elif text[j] == "}":
            depth -= 1
            if depth == 0:
                return text[open_brace:j]
        j += 1
    return text[open_brace:]


def build_model(root):
    """type name -> set of declared member names."""
    types = {}
    for f in glob.glob(os.path.join(root, "OcsFFT_Solution/src/**/*.cs"), recursive=True):
        text = open(f, encoding="utf-8", errors="replace").read()
        for m in re.finditer(r"public\s+(?:sealed\s+|static\s+|abstract\s+|partial\s+)?"
                             r"(?:class|struct|enum)\s+(\w+)", text):
            name = m.group(1)
            b = body_of(text, text.find("{", m.end()))
            mem = set()
            mem |= set(re.findall(
                r"public\s+(?:static\s+|readonly\s+|const\s+|override\s+)?"
                r"[\w<>\[\],\.\?]+\s+(\w+)\s*[;={]", b))
            mem |= set(re.findall(
                r"public\s+(?:static\s+|override\s+)?[\w<>\[\],\.\?]+\s+(\w+)\s*\(", b))
            # enum members: strip comments, split on commas, keep bare identifiers
            clean = re.sub(r"///.*", "", b)
            clean = re.sub(r"/\*.*?\*/", "", clean, flags=re.S)
            for tok in re.split(r"[,\n]", clean):
                tok = tok.strip()
                mm = re.match(r"^(\w+)\s*(?:=\s*-?\d+)?$", tok)
                if mm and mm.group(1) not in ("public", "enum"):
                    mem.add(mm.group(1))
            types.setdefault(name, set()).update(mem)
    return types


def main():
    root = find_root()
    types = build_model(root)
    if not types:
        print("mirror_r693_type_member_resolve: FAIL -- no project types found; "
              "the model is empty so this check did nothing")
        return 1

    targets = [os.path.join(root, p) for p in DEFAULT_TARGETS]
    present = [p for p in targets if os.path.exists(p)]
    if not present:
        print("mirror_r693_type_member_resolve: FAIL -- none of the target files exist")
        return 1

    problems = []
    for f in present:
        text = open(f, encoding="utf-8").read()
        for n, line in enumerate(text.split("\n"), 1):
            if n <= 2:            # file header comment, not code
                continue
            code = re.sub(r"//.*", "", line)
            for m in re.finditer(r"\b([A-Z]\w+)\.(\w+)\s*[\(;,\)]", code):
                t, member = m.group(1), m.group(2)
                if t not in types:
                    continue
                if member in types[t] or member in ALWAYS_OK:
                    continue
                problems.append("{}:{}  {}.{} -- {} has no member {}"
                                .format(os.path.relpath(f, root), n, t, member, t, member))

    print("mirror_r693_type_member_resolve: {} project types, {} target file(s)"
          .format(len(types), len(present)))
    if problems:
        for p in problems:
            print("  FAIL  " + p)
        print("mirror_r693_type_member_resolve: {} unresolved reference(s)".format(len(problems)))
        return 1
    print("mirror_r693_type_member_resolve: every Type.Member reference resolves")
    print("  (scope: project types only, static-style references only -- "
          "this is NOT a compile)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
