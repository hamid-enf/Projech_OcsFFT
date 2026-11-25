#!/usr/bin/env python3
"""Exercise the real MSO single-shot handler with synthetic controls/board.

CAP-M8 adds cases to the CAP-M7 extracted-method harness. This is not WPF,
Windows, real worker timing, physical synchronization or a hardware test.
--emit-cs creates a NEW file; --window-source audits another window revision.
"""
import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("expected one harness marker: " + old[:120])
    return source.replace(old, new, 1)


def generated_source(window_source=None):
    path = ROOT / "tools/MsoDepthIntegrityProbe/check_window_stubs.py"
    spec = importlib.util.spec_from_file_location("mso_m7_window", str(path))
    prior = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(prior)
    source = prior.generated_source(window_source)
    source = replace_once(source, "        public int MaxDepth = 16;",
        "        public int MaxDepth = 16;\n        public int ReturnWords = -1;\n        public double? ReturnRate;")
    source = replace_once(source, "            var words = new ushort[depth];",
        "            var words = new ushort[ReturnWords >= 0 ? ReturnWords : depth];")
    source = replace_once(source,
        "return new EnfLogicCapture { Words = words, ActualRateHz = rateHz };",
        "return new EnfLogicCapture { Words = words, ActualRateHz = ReturnRate.HasValue ? ReturnRate.Value : rateHz };")
    marker = '        Console.WriteLine("CAP-M5/M6/M7 extracted window methods:'
    source = replace_once(source, marker, (HERE / "WindowCases.template").read_text(encoding="utf-8") + marker)
    return source.replace("CAP-M5/M6/M7 extracted window methods:", "CAP-M5..M8 extracted window methods:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate window source to extract")
    parser.add_argument("--emit-cs", type=Path, help="write source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote single-shot MSO output-span probe to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-output-span-") as temp:
        directory = Path(temp)
        (directory / "Window.cs").write_text(source, encoding="utf-8")
        (directory / "Window.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "Window.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
