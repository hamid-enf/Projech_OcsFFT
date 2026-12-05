#!/usr/bin/env python3
"""Type-check the complete PowerAnalyzer code-behind against fake WPF/chart types.

This is a compiler probe, NOT an MSBuild, XAML, Windows, SciChart or WPF build.
Use after tools/net472_compile_probe.py to obtain the net472 Core assembly.
"""
import argparse
from pathlib import Path
import shutil
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
REFS = ("mscorlib", "System", "System.Core", "System.Data", "System.Drawing",
        "System.Net.Http", "System.Numerics", "System.Xml", "System.Xml.Linq",
        "System.Web.Extensions", "System.Management", "Microsoft.CSharp")


def quote(value):
    value = str(value)
    if '"' in value or "\n" in value or "\r" in value:
        raise ValueError("unsupported quote or newline in response-file path")
    return '"' + value + '"'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("dotnet", "csc", "refs", "core", "out"):
        parser.add_argument("--" + name, type=Path, required=True)
    args = parser.parse_args()
    dotnet, csc, refs, core, out = (getattr(args, key).resolve() for key in ("dotnet", "csc", "refs", "core", "out"))
    for path in (dotnet, csc, core):
        if not path.is_file():
            parser.error("missing file: " + str(path))
    for name in REFS:
        if not (refs / (name + ".dll")).is_file():
            parser.error("missing reference: " + name)
    out.mkdir(parents=True, exist_ok=True)
    fake = out / "CodeBehindStubs.cs"
    shutil.copyfile(HERE / "CodeBehindStubs.txt", fake)
    target = out / "PowerAnalyzerCodeBehind.dll"
    if target.exists():
        target.unlink()
    rsp = out / "PowerAnalyzerCodeBehind.rsp"
    lines = ["-nostdlib", "-target:library", "-langversion:7.1", "-out:" + quote(target)]
    lines += ["-r:" + quote(refs / (name + ".dll")) for name in REFS]
    lines += ["-r:" + quote(core), quote(fake), quote(ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/AcPowerAnalyzerView.xaml.cs")]
    rsp.write_text("\n".join(lines) + "\n", encoding="utf-8")
    result = subprocess.run([str(dotnet), str(csc), "-noconfig", "@" + str(rsp)])
    if result.returncode:
        return result.returncode
    if not target.is_file():
        print("Compiler reported success without producing an assembly.", file=sys.stderr)
        return 1
    print("PowerAnalyzer complete code-behind type-checked with synthetic framework/chart/XAML types only.")
    print("Not an MSBuild, XAML, Windows, WPF, SciChart or hardware test.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
