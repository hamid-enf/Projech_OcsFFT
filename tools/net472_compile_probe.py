#!/usr/bin/env python3
"""Compile the non-WPF sources with supplied .NET Framework 4.7.2 refs.

This is a portable compiler probe, not an MSBuild/Windows build or execution.
See docs/NET472_COMPILE_PROBE.md for prerequisites and limitations.
"""

import argparse
import subprocess
import sys
from pathlib import Path

REFERENCES = (
    "mscorlib", "System", "System.Core", "System.Data", "System.Drawing",
    "System.Net.Http", "System.Numerics", "System.Xml", "System.Xml.Linq",
    "System.Web.Extensions", "System.Management", "Microsoft.CSharp",
    "System.IO.Compression", "System.IO.Compression.FileSystem",
)
PROJECTS = (
    ("OcsFFT.Core", "src/OcsFFT.Core", "library", ()),
    ("OcsFFT.Transport", "src/OcsFFT.Transport", "library", ("OcsFFT.Core",)),
    ("OcsFFT.Licensing", "src/OcsFFT.Licensing", "library", ("OcsFFT.Core",)),
    ("OcsFFT.Core.Tests", "tests/OcsFFT.Core.Tests", "exe",
     ("OcsFFT.Core", "OcsFFT.Transport", "OcsFFT.Licensing")),
)


def quote(path):
    # Response files split on whitespace; quotes are not valid in paths here.
    value = str(path)
    if '"' in value or "\n" in value or "\r" in value:
        raise ValueError("response-file paths cannot contain quotes or newlines")
    return '"' + value + '"'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument("--dotnet", type=Path, required=True, help="dotnet host")
    parser.add_argument("--csc", type=Path, required=True, help="Roslyn csc.dll or csc.exe compatible with the supplied dotnet host")
    parser.add_argument("--refs", type=Path, required=True, help="directory of net472 reference DLLs")
    parser.add_argument("--out", type=Path, required=True, help="scratch output directory")
    args = parser.parse_args()
    root, dotnet, csc, refs, out = (p.resolve() for p in
                                   (args.root, args.dotnet, args.csc, args.refs, args.out))
    for path in (dotnet, csc):
        if not path.is_file():
            parser.error("missing executable/compiler: " + str(path))
    for name in REFERENCES:
        if not (refs / (name + ".dll")).is_file():
            parser.error("missing reference DLL: " + str(refs / (name + ".dll")))
    solution = root / "OcsFFT_Solution"
    if not solution.is_dir():
        parser.error("missing solution directory: " + str(solution))
    out.mkdir(parents=True, exist_ok=True)

    for name, project_dir, target, dependencies in PROJECTS:
        directory = solution / project_dir
        if not directory.is_dir():
            parser.error("missing project directory: " + str(directory))
        sources = sorted(p for p in directory.rglob("*.cs")
                         if not {"bin", "obj"}.intersection(p.relative_to(directory).parts))
        if not sources:
            parser.error("no source files in " + str(directory))
        ext = ".exe" if target == "exe" else ".dll"
        assembly = out / ("Enf." + name + ext)
        rsp = out / (name + ".rsp")
        lines = ["-nostdlib", "-langversion:7.1", "-define:TRACE", "-optimize+",
                 "-target:" + target, "-out:" + quote(assembly)]
        lines.extend("-r:" + quote(refs / (reference + ".dll")) for reference in REFERENCES)
        lines.extend("-r:" + quote(out / ("Enf." + dep + ".dll")) for dep in dependencies)
        lines.extend(quote(source) for source in sources)
        rsp.write_text("\n".join(lines) + "\n", encoding="utf-8")
        print("Compiling {} ({} source files)".format(name, len(sources)), flush=True)
        # Do not mistake an old binary for a newly compiled one.
        if assembly.exists():
            assembly.unlink()
        result = subprocess.run([str(dotnet), str(csc), "-noconfig", "@" + str(rsp)])
        if result.returncode:
            print("Compiler failed for {} (exit {})".format(name, result.returncode), file=sys.stderr)
            return result.returncode
        if not assembly.is_file():
            print("Compiler reported success without producing " + str(assembly), file=sys.stderr)
            return 1
    print("Compiled all four non-WPF targets; no tests were executed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
