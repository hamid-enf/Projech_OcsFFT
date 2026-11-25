#!/usr/bin/env python3
"""Exercise extracted Scope capture-open methods with stubs, not real WPF.

Default: use a .NET 10 SDK in a temporary console project.  --emit-cs PATH
writes the generated C# once for a separately supplied compatible compiler.
The synthetic executable creates and removes its own GUID fixture directory;
peak disk use is about 64 MB. No capture device or existing data is touched.
"""

import argparse
from pathlib import Path
import subprocess
import tempfile
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def extract_method(source, signature):
    start = source.index(signature)
    brace = source.index("{", start)
    depth = 0
    index = brace
    quote = None
    line_comment = block_comment = escape = False
    while index < len(source):
        char = source[index]
        following = source[index + 1] if index + 1 < len(source) else ""
        if line_comment:
            if char == "\n":
                line_comment = False
        elif block_comment:
            if char == "*" and following == "/":
                block_comment = False
                index += 1
        elif quote:
            if escape:
                escape = False
            elif char == "\\":
                escape = True
            elif char == quote:
                quote = None
        elif char == "/" and following == "/":
            line_comment = True
            index += 1
        elif char == "/" and following == "*":
            block_comment = True
            index += 1
        elif char in ('"', "'"):
            quote = char
        elif char == "{":
            depth += 1
        elif char == "}":
            depth -= 1
            if depth == 0:
                return source[start:index + 1]
        index += 1
    raise ValueError("unterminated method: " + signature)


def generated_source():
    path = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
    source = path.read_text(encoding="utf-8-sig")
    holes = extract_method(source, "private static string RecordingHolesSentence(")
    handler = extract_method(source, "private void OnOpenCapture(object sender, RoutedEventArgs e)")
    template = (HERE / "ScopeStub.template").read_text(encoding="utf-8")
    if template.count("%HOLES%") != 1 or template.count("%HANDLER%") != 1:
        raise ValueError("scope stub placeholders must each occur exactly once")
    return template.replace("%HOLES%", holes).replace("%HANDLER%", handler)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--emit-cs", type=Path, help="write generated source to this NEW file instead of running")
    parser.add_argument("--dotnet", default="dotnet", help=".NET 10 SDK executable (default: dotnet)")
    args = parser.parse_args()
    generated = generated_source()
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(generated)
        print("Wrote extracted stub to", args.emit_cs)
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
    with tempfile.TemporaryDirectory(prefix="enf-scope-stub-project-") as temp:
        directory = Path(temp)
        (directory / "ScopeStub.cs").write_text(generated, encoding="utf-8")
        (directory / "ScopeStub.csproj").write_text(project, encoding="utf-8")
        result = subprocess.run([args.dotnet, "run", "--project", str(directory / "ScopeStub.csproj"),
                                 "-p:EnableNet10=true"], cwd=ROOT)
        return result.returncode


if __name__ == "__main__":
    raise SystemExit(main())
