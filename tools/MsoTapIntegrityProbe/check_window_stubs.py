#!/usr/bin/env python3
"""Exercise actual MSO acquisition methods with synthetic controls and board.

The UI methods are extracted from the working tree; the controls, ring buffers,
board and dispatcher are test doubles, not WPF or hardware. Use --emit-cs to
compile the generated source with another compatible compiler. --window-source
is useful for auditing an older checkout without switching branches.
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
    helper_path = ROOT / "tools/CaptureGapProbe/check_scope_stub.py"
    spec = importlib.util.spec_from_file_location("capture_gap_extract", str(helper_path))
    helper = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(helper)
    path = window_source or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"
    source = path.read_text(encoding="utf-8-sig")
    template = (HERE / "WindowStubs.template").read_text(encoding="utf-8")
    for placeholder, signature in (
        ("%SNAPSHOT%", "private static bool TrySnapshotScopeTap("),
        ("%RETRY%", "private static bool TryRetryLiveScopeTap("),
        ("%CAPTURE%", "private void RunCapturePass("),
        ("%UNPACK%", "private static uint[] UnpackGroupWords("),
    ):
        if template.count(placeholder) != 1:
            raise ValueError("stub placeholder must occur once: " + placeholder)
        # An explicitly requested historical source may predate live retry;
        # leave that optional helper absent rather than fabricating its logic.
        if placeholder == "%RETRY%" and window_source is not None and signature not in source:
            method = ""
        else:
            method = helper.extract_method(source, signature)
        template = template.replace(placeholder, method)
    return template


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
        print("Wrote extracted MSO tap stub to", args.emit_cs)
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
    with tempfile.TemporaryDirectory(prefix="enf-mso-tap-stub-") as temp:
        directory = Path(temp)
        (directory / "WindowStubs.cs").write_text(generated, encoding="utf-8")
        (directory / "WindowStubs.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "WindowStubs.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
