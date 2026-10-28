#!/usr/bin/env python3
"""Run the actual file-open handlers extracted into small WPF-free stubs.

This is a wiring/regression probe, NOT a WPF, Windows, or hardware test.
It creates only GUID-named private fixtures. --emit-cs writes a NEW source
file for a separately supplied compiler; the default uses a .NET 10 SDK.
"""

import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def _load_extractor():
    path = ROOT / "tools/CaptureGapProbe/check_scope_stub.py"
    spec = importlib.util.spec_from_file_location("scope_stub_extractor", str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module.extract_method


def generated_source():
    extract = _load_extractor()
    views = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views"
    eye = (views / "EyeJitterWindow.xaml.cs").read_text(encoding="utf-8-sig")
    measurement = (views / "MeasurementSuiteWindow.xaml.cs").read_text(encoding="utf-8-sig")
    methods = {
        "%EYE_OPEN%": extract(eye, "private void OnOpenCapture(object sender, RoutedEventArgs e)"),
        "%EYE_ACQUIRE%": extract(eye, "private bool AcquireSelectedSource(out string failReason)"),
        "%EYE_FORMAT%": extract(eye, "private static string FormatHz(double hz)"),
        "%EYE_PARSE%": extract(eye, "private static double Parse(string text, double fallback, ref string error, string name)"),
        "%MEASUREMENT_OPEN%": extract(measurement, "private void OnOpenEnfcap(object sender, RoutedEventArgs e)"),
        "%MEASUREMENT_CHANNEL_CHANGED%": extract(measurement, "private void OnEnfcapChannelChanged(object sender, SelectionChangedEventArgs e)"),
        "%MEASUREMENT_CHANNEL_LOAD%": extract(measurement, "private void LoadChannelFromUnified(int chIdx)"),
    }
    template = (HERE / "WindowStubs.template").read_text(encoding="utf-8")
    for placeholder, method in methods.items():
        if template.count(placeholder) != 1:
            raise ValueError("expected exactly one placeholder: " + placeholder)
        template = template.replace(placeholder, method)
    return template


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--emit-cs", type=Path, help="write generated source to this NEW file instead of running")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable (default: dotnet)")
    args = parser.parse_args()
    generated = generated_source()
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(generated)
        print("Wrote extracted window stubs to", args.emit_cs)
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
    with tempfile.TemporaryDirectory(prefix="enf-analysis-window-stubs-") as temp:
        directory = Path(temp)
        (directory / "WindowStubs.cs").write_text(generated, encoding="utf-8")
        (directory / "WindowStubs.csproj").write_text(project, encoding="utf-8")
        result = subprocess.run([args.dotnet, "run", "--project", str(directory / "WindowStubs.csproj"),
                                 "-p:EnableNet10=true"], cwd=ROOT)
        return result.returncode


if __name__ == "__main__":
    raise SystemExit(main())
