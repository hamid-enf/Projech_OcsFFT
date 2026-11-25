#!/usr/bin/env python3
"""Check planned + guarded mixed output with Python exact-ratio indices.

Default uses .NET 10; --emit-cs produces a NEW C# source; --assembly runs a
precompiled probe. The inputs are synthetic, not a WPF or hardware test.
"""
import argparse
import math
import random
import struct
import subprocess
import sys
import tempfile
from pathlib import Path
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def bits(value):
    return struct.unpack(">Q", struct.pack(">d", value))[0]


def number(value):
    return struct.unpack(">d", struct.pack(">Q", value))[0]


def cases(count):
    rng = random.Random(20261028)
    rates = [0.1, 0.3, 1.0, 3.0, 10.0, 1000.0, 1500.0, 2000.0, 3700.0, 1e8]
    for index in range(count):
        words, analog_count = rng.randint(1, 200), rng.randint(1, 200)
        digital, analog = bits(rng.choice(rates)), bits(rng.choice(rates))
        if index % 4 == 0:
            analog = digital
        elif index % 4 == 1:
            analog = digital + rng.choice([-1, 1])
        elif index % 4 == 2:
            digital, analog = bits(float(rng.randint(1, 100000))), bits(float(rng.randint(1, 100000)))
        yield words, analog_count, digital, analog


def expected(case):
    words, analog_count, digital_bits, analog_bits = case
    digital, analog = number(digital_bits), number(analog_bits)
    dn, dd = digital.as_integer_ratio()
    an, ad = analog.as_integer_ratio()
    if analog >= digital:
        count = min(analog_count, words * an * dd // (ad * dn), 4000000)
    else:
        count = min(words, analog_count * dn * ad // (dd * an), 4000000)
    output = []
    for i in range(count):
        if analog >= digital:
            index = i * dn * ad // (dd * an)
            output.append((index, 1.0 + i * 0.125))
        else:
            numerator, denominator = i * an * dd, ad * dn
            index, rem = divmod(numerator, denominator)
            if index >= analog_count - 1:
                index, rem = analog_count - 1, 0
            output.append((i, 1.0 + index * 0.125 + 0.125 * (rem / denominator)))
    return output


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help="dotnet host (default: dotnet)")
    parser.add_argument("--assembly", type=Path, help="previously compiled oracle assembly")
    parser.add_argument("--emit-cs", type=Path, help="write source to this NEW file")
    parser.add_argument("--cases", type=int, default=5000, help="seeded cases (1..25000)")
    args = parser.parse_args()
    if not 1 <= args.cases <= 25000:
        parser.error("--cases must be between 1 and 25000")
    template = (HERE / "AlignmentOracle.template").read_text(encoding="utf-8")
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(template)
        print("Wrote output-span alignment probe to", args.emit_cs)
        return 0
    vectors = list(cases(args.cases))
    stdin = "".join("{} {} {:016x} {:016x}\n".format(*case) for case in vectors)
    with tempfile.TemporaryDirectory(prefix="enf-mso-output-alignment-") as temp:
        directory = Path(temp)
        if args.assembly:
            command = [args.dotnet, str(args.assembly.resolve())]
        else:
            core = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/OcsFFT.Core.csproj"
            project = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <LangVersion>7.3</LangVersion><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable>
  </PropertyGroup>
  <ItemGroup><ProjectReference Include={core} AdditionalProperties="EnableNet10=true" /></ItemGroup>
</Project>
""".format(core=quoteattr(str(core)))
            (directory / "Alignment.csproj").write_text(project, encoding="utf-8")
            (directory / "Alignment.cs").write_text(template, encoding="utf-8")
            command = [args.dotnet, "run", "--project", str(directory / "Alignment.csproj"), "-p:EnableNet10=true"]
        result = subprocess.run(command, input=stdin, text=True, stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, cwd=ROOT)
    if result.returncode:
        print(result.stdout[-3000:], result.stderr[-3000:], file=sys.stderr)
        return result.returncode
    lines = [line.split() for line in result.stdout.splitlines() if line.startswith("R ")]
    if len(lines) != len(vectors):
        print("Alignment output count mismatch:", len(lines), "versus", len(vectors), file=sys.stderr)
        return 1
    samples = 0
    for index, (case, fields) in enumerate(zip(vectors, lines)):
        want = expected(case)
        if len(fields) != len(want) + 2 or int(fields[1]) != len(want):
            print("Alignment length mismatch", index, case, "actual", fields[:2],
                  "expected", len(want), file=sys.stderr)
            return 1
        for tick, (field, (want_word, want_analog)) in enumerate(zip(fields[2:], want)):
            parts = field.split(":")
            if len(parts) != 2 or int(parts[0]) != want_word or not math.isclose(
                    float(parts[1]), want_analog, rel_tol=1e-12, abs_tol=1e-12):
                print("Alignment value mismatch", index, "tick", tick, case, field,
                      "expected", want_word, want_analog, file=sys.stderr)
                return 1
        samples += len(want)
    print("Exact-grid output: {0}/{0} cases and {1} samples passed; seed 20261028.".format(len(vectors), samples))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
