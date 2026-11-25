#!/usr/bin/env python3
"""Compare guarded and direct alignment on deterministic synthetic data.

Also prints a sequential timing sample. This does not measure WPF, Windows,
a real board, continuity or generation; a .NET 10 SDK is needed by default.
"""

import argparse
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable (default: dotnet)")
    parser.add_argument("--emit-cs", type=Path, help="write the probe source to this NEW file")
    args = parser.parse_args()
    source = (HERE / "ParityBenchmark.template").read_text(encoding="utf-8")
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote Live MSO parity probe to", args.emit_cs)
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
    with tempfile.TemporaryDirectory(prefix="enf-mso-parity-") as temp:
        directory = Path(temp)
        (directory / "Parity.cs").write_text(source, encoding="utf-8")
        (directory / "Parity.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "Parity.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
