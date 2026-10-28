#!/usr/bin/env python3
"""Test actual MSO acquisition with numeric fixtures and synthetic dependencies.

This extends the CAP-M5 extraction harness; neither harness runs WPF or a board.
--window-source audits an older window without switching branches; --emit-cs
writes source for a different compatible compiler/runtime.
"""

import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def generated_source(window_source=None):
    previous = ROOT / "tools/MsoTapIntegrityProbe/check_window_stubs.py"
    spec = importlib.util.spec_from_file_location("mso_tap_extract", str(previous))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    source = module.generated_source(window_source)
    marker = '        Console.WriteLine("CAP-M5 extracted acquisition stub:'
    if source.count(marker) != 1:
        raise ValueError("CAP-M5 stub summary marker must occur once")
    cases = (HERE / "WindowCases.template").read_text(encoding="utf-8")
    source = source.replace(marker, cases + marker)
    return source.replace("CAP-M5 extracted acquisition stub:", "CAP-M5/M6 extracted acquisition stub:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate window source to extract")
    parser.add_argument("--emit-cs", type=Path, help="write generated source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable (default: dotnet)")
    args = parser.parse_args()
    generated = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(generated)
        print("Wrote extracted MSO numeric stub to", args.emit_cs)
        return 0

    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-live-numeric-") as temp:
        directory = Path(temp)
        (directory / "WindowStubs.cs").write_text(generated, encoding="utf-8")
        (directory / "WindowStubs.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "WindowStubs.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
