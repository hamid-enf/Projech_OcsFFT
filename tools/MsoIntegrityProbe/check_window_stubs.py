#!/usr/bin/env python3
"""Exercise the extracted MSO file handlers with fake controls and real Core.

This is a wiring regression probe, NOT a WPF, Windows or hardware test.
--emit-cs creates a NEW source file for a separately supplied compiler;
the default requires a .NET 10 SDK. All capture fixtures are temporary.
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


def generated_source(source_path=None):
    extract = _load_extractor()
    path = source_path or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"
    source = path.read_text(encoding="utf-8-sig")
    methods = {
        "%IS_OPENED_PATH%": extract(source, "private static bool IsOpenedCapturePath(string candidate, string openedPath)"),
        "%OPEN_FILE%": extract(source, "private void OnOpenEnfcap(object sender, RoutedEventArgs e)"),
        "%CHECK_EXPORT%": extract(source, "private bool CanExportMsoView(MixedCapture expected)"),
        "%SAVE_FILE%": extract(source, "private void OnSaveEnfcap(object sender, RoutedEventArgs e)"),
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
        print("Wrote extracted MSO window stubs to", args.emit_cs)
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
    with tempfile.TemporaryDirectory(prefix="enf-mso-window-stubs-") as temp:
        directory = Path(temp)
        (directory / "WindowStubs.cs").write_text(generated, encoding="utf-8")
        (directory / "WindowStubs.csproj").write_text(project, encoding="utf-8")
        result = subprocess.run([args.dotnet, "run", "--project", str(directory / "WindowStubs.csproj"),
                                 "-p:EnableNet10=true"], cwd=ROOT)
        return result.returncode


if __name__ == "__main__":
    raise SystemExit(main())
