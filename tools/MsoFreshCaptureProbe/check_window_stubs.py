#!/usr/bin/env python3
"""Run production MSO methods against deterministic fake controls and board.

The test extends CAP-M8 with fresh request, feed-position and burst cases. It
is not WPF, a physical board, a source-generation proof or a synchronization
test. --emit-cs creates a NEW file for a compatible standalone compiler.
"""
import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("expected exactly one harness marker: " + old[:120])
    return source.replace(old, new, 1)


def generated_source(window_source=None):
    path = ROOT / "tools/MsoOutputSpanProbe/check_window_stubs.py"
    spec = importlib.util.spec_from_file_location("mso_m8_window", str(path))
    prior = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(prior)
    source = prior.generated_source(window_source)
    # Test-only hooks force header changes after the initial header read and
    # after the snapshot. They do not exist in the production window.
    source = once(source, "    public readonly Control SourceCombo = new Control();",
        "    public Action BeforeScopeDepth, BeforeScopeAlignment;\n"
        "    public readonly Control SourceCombo = new Control();")
    source = once(source, "                if (!TryParseDepth(refTapFs, out tapDepth)) return;",
        "                if (BeforeScopeDepth != null) BeforeScopeDepth();\n"
        "                if (!TryParseDepth(refTapFs, out tapDepth)) return;")
    source = once(source, "                string note, numericRefusal;\n                MixedCapture candidate;",
        "                if (BeforeScopeAlignment != null) BeforeScopeAlignment();\n"
        "                string note, numericRefusal;\n                MixedCapture candidate;")
    source = once(source, "        public double? ReturnRate;",
        "        public double? ReturnRate;\n        public int[] ReturnWordsByCall;\n        public double[] ReturnRatesByCall;")
    source = once(source, "            var words = new ushort[ReturnWords >= 0 ? ReturnWords : depth];",
        "            int returned = ReturnWordsByCall != null && Captures <= ReturnWordsByCall.Length\n"
        "                ? ReturnWordsByCall[Captures - 1] : (ReturnWords >= 0 ? ReturnWords : depth);\n"
        "            var words = new ushort[returned];")
    source = once(source,
        "return new EnfLogicCapture { Words = words, ActualRateHz = ReturnRate.HasValue ? ReturnRate.Value : rateHz };",
        "return new EnfLogicCapture { Words = words, ActualRateHz = ReturnRatesByCall != null && Captures <= ReturnRatesByCall.Length\n"
        "                ? ReturnRatesByCall[Captures - 1] : (ReturnRate.HasValue ? ReturnRate.Value : rateHz) };")
    marker = '        Console.WriteLine("CAP-M5..M8 extracted window methods:'
    source = once(source, marker, (HERE / "WindowCases.template").read_text(encoding="utf-8") + marker)
    return source.replace("CAP-M5..M8 extracted window methods:", "CAP-M5..M13 extracted window methods:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path)
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote fresh MSO extracted window probe to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-fresh-window-") as temp:
        directory = Path(temp)
        (directory / "Window.cs").write_text(source, encoding="utf-8")
        (directory / "Window.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "Window.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
