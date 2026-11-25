#!/usr/bin/env python3
"""Exercise the extracted app planar-retirement stage with a fake device.

--emit-cs writes source for an external compatible compiler. Without it, a
.NET 10 SDK is required. This is not a WPF or physical-device test.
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
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    source = (ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs").read_text(encoding="utf-8-sig")
    start = source.index('                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("planar",')
    end = source.index('                new Enf.OcsFFT.Core.Streams.TeardownChain.Stage("resources",', start)
    stage = source[start:end]
    template = (HERE / "ShadowDrainStub.cs.txt").read_text(encoding="utf-8")
    if template.count("%PLANAR_STAGE%") != 1:
        raise ValueError("incorrect test template placeholder count")
    generated = template.replace("%PLANAR_STAGE%", stage)
    if args.emit_cs:
        with args.emit_cs.open("x", encoding="utf-8") as f:
            f.write(generated)
        print("Wrote extracted stage test:", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    project = '''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
<ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup>
<ItemGroup><ProjectReference Include={core} /></ItemGroup></Project>'''.format(core=quoteattr(str(core)))
    with tempfile.TemporaryDirectory(prefix="enf-planar-shadow-") as temp:
        folder = Path(temp)
        (folder / "Program.cs").write_text(generated, encoding="utf-8")
        (folder / "Probe.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "-c", "Release", "--project", str(folder / "Probe.csproj")], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
