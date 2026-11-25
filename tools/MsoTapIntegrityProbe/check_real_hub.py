#!/usr/bin/env python3
"""Exercise the extracted MSO snapshot method against the actual ScopeTapHub.

Only sample feeds and the transport type are synthetic. This uses the real
per-channel rings and gap trimming, but is not a WPF, board, generation-atomic
snapshot, or physical synchronization test. --emit-cs writes a NEW source for
a compatible compiler; compile it together with ScopeTapHub.cs and Core.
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
    spec = importlib.util.spec_from_file_location("capture_gap_extract", str(ROOT / "tools/CaptureGapProbe/check_scope_stub.py"))
    helper = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(helper)
    window = window_source or ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"
    method = helper.extract_method(window.read_text(encoding="utf-8-sig"),
                                   "private static bool TrySnapshotScopeTap(")
    template = (HERE / "RealHubStubs.template").read_text(encoding="utf-8")
    if template.count("%SNAPSHOT%") != 1:
        raise ValueError("snapshot placeholder must occur exactly once")
    return template.replace("%SNAPSHOT%", method)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate window source to extract")
    parser.add_argument("--emit-cs", type=Path, help="write generated source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable (default: dotnet)")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote extracted MSO real-ring probe to", args.emit_cs)
        return 0

    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    hub = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" />
             <Compile Include={hub} /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)), hub=quoteattr(str(hub)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-real-hub-") as temp:
        directory = Path(temp)
        (directory / "RealHubStubs.cs").write_text(source, encoding="utf-8")
        (directory / "RealHubStubs.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "RealHubStubs.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
