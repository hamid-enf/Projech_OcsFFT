#!/usr/bin/env python3
"""Run the extracted Scope failed-start planar retirement with fake devices.

Not a WPF, Windows, transport, or hardware test. --emit-cs writes the
extracted harness for a compatible external compiler instead of running it.
"""
import argparse
from pathlib import Path
import subprocess
import sys
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT / "tools" / "CaptureGapProbe"))
from check_scope_stub import extract_method


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    method = extract_method(source, "private void QueueFailedStartPlanarRetirement(")
    template = (HERE / "FailedStartRetirementStub.cs.txt").read_text(encoding="utf-8")
    assert template.count("%ROLLBACK_METHOD%") == 1
    generated = template.replace("%ROLLBACK_METHOD%", method)
    if args.emit_cs:
        with args.emit_cs.open("x", encoding="utf-8") as f:
            f.write(generated)
        print("Wrote extracted failed-start test:", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = '''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
<ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup>
<ItemGroup><ProjectReference Include={core} /></ItemGroup></Project>'''.format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-planar-rollback-") as temp:
        folder = Path(temp)
        (folder / "Program.cs").write_text(generated, encoding="utf-8")
        (folder / "Probe.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "-c", "Release", "--project", str(folder / "Probe.csproj")], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
