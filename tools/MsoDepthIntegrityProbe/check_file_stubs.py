#!/usr/bin/env python3
"""Exercise actual MSO file and depth methods with synthetic files/controls.

This extends the CAP-M1..M4 extracted handler probe. Fixtures and dialogs are
synthetic; neither WPF, Windows nor hardware are tested. --emit-cs writes a
NEW source file for a separately supplied compiler.
"""

import argparse
import importlib.util
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def replace_once(source, old, new):
    if source.count(old) != 1:
        raise ValueError("expected one harness marker: " + old[:100])
    return source.replace(old, new, 1)


def generated_source(window_source=None):
    previous = load(ROOT / "tools/MsoIntegrityProbe/check_window_stubs.py", "mso_file_extract")
    extract = load(ROOT / "tools/CaptureGapProbe/check_scope_stub.py", "file_depth_extract").extract_method
    window = window_source or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"
    source = previous.generated_source()
    text = window.read_text(encoding="utf-8-sig")
    # Swap the file handler too when auditing an older window source.
    if window_source is not None:
        current = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs").read_text(encoding="utf-8-sig")
        source = replace_once(source, extract(current, "private void OnOpenEnfcap("),
                              extract(text, "private void OnOpenEnfcap("))
    method = extract(text, "private bool TryParseDepth(")
    method = replace_once(method, "int mode =", "LastDepthRate = sampleRateHz;\n            int mode =")
    source = replace_once(source,
        "    private bool TryParseDepth(double fs, out int depth) { LastDepthRate = fs; depth = Depth; return true; }",
        method)
    source = replace_once(source, "    public FakeText StatusText = new FakeText();",
        "    private const int MinCaptureSamples = 16, MaxCaptureSamples = 4000000;\n"
        "    public FakeText DepthBox = new FakeText { Text = \"16\" };\n"
        "    public FakeCombo DepthModeCombo = new FakeCombo();\n"
        "    public FakeText StatusText = new FakeText();")
    marker = '            Console.WriteLine("CAP-M1/M2/M3/M4 window stubs:'
    source = replace_once(source, marker, (HERE / "FileCases.template").read_text(encoding="utf-8") + marker)
    return source.replace("CAP-M1/M2/M3/M4 window stubs:", "CAP-M1..M4/M7 extracted file methods:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate window source")
    parser.add_argument("--emit-cs", type=Path, help="write source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote extracted MSO file/depth stub to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-depth-file-") as temp:
        directory = Path(temp)
        (directory / "File.cs").write_text(source, encoding="utf-8")
        (directory / "File.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "File.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
