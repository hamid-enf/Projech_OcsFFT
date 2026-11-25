#!/usr/bin/env python3
"""Exercise the actual ScopeTapHub and extracted MSO snapshot with fake feeds.

Includes large-ring and malformed-header cases. This is not WPF, hardware,
atomic multichannel capture, same-generation proof or physical synchronization.
--emit-cs creates a NEW source for a separately supplied compatible compiler.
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
    path = ROOT / "tools/MsoLiveNumericIntegrityProbe/check_real_hub.py"
    spec = importlib.util.spec_from_file_location("mso_m6_realhub", str(path))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    source = module.generated_source(window_source)
    marker = '        Console.WriteLine("CAP-M5/M6 real hub, synthetic feeds:'
    if source.count(marker) != 1:
        raise ValueError("real hub marker must occur exactly once")
    source = source.replace(marker, (HERE / "RealHubCases.template").read_text(encoding="utf-8") + marker)
    return source.replace("CAP-M5/M6 real hub, synthetic feeds:", "CAP-M5/M6/M7 real hub, synthetic feeds:")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--window-source", type=Path, help="alternate window source to extract")
    parser.add_argument("--emit-cs", type=Path, help="write generated source to this NEW file")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable")
    args = parser.parse_args()
    source = generated_source(args.window_source)
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(source)
        print("Wrote MSO depth real-ring probe to", args.emit_cs)
        return 0
    core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
    hub = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Services/ScopeTapHub.cs"
    project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" />
             <Compile Include={hub} /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)), hub=quoteattr(str(hub)))
    with tempfile.TemporaryDirectory(prefix="enf-mso-depth-real-hub-") as temp:
        directory = Path(temp)
        (directory / "RealHub.cs").write_text(source, encoding="utf-8")
        (directory / "RealHub.csproj").write_text(project, encoding="utf-8")
        return subprocess.run([args.dotnet, "run", "--project", str(directory / "RealHub.csproj"),
                               "-p:EnableNet10=true"], cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
