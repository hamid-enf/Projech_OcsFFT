#!/usr/bin/env python3
"""Compare Core tap counts with independent exact Python integer ratios.

Default: compile/run the real planner with a .NET 10 SDK. --emit-cs writes a
NEW source file for a separately supplied compiler; --assembly runs such a
compiled assembly with the selected dotnet host. No WPF or hardware involved.
"""

import argparse
import random
import struct
import subprocess
import sys
import tempfile
from pathlib import Path
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
LIMIT = 4000000
MAX_FINITE_BITS = 0x7FEFFFFFFFFFFFFF


def number(bits):
    return struct.unpack(">d", struct.pack(">Q", bits))[0]


def encoded(value):
    return struct.unpack(">Q", struct.pack(">d", value))[0]


def cases(count):
    rng = random.Random(20261028)
    rates = [3700.0, 10000.0, 48000.0, 1000000.0, 10000000.0, 100000000.0,
             0.1, 0.3, 1e-300, 1e300]
    lengths = [16, 17, 100, 24576, 49152, 524288, LIMIT]
    for index in range(count):
        depth = rng.choice(lengths) if index % 4 else rng.randint(16, LIMIT)
        digital = rng.randint(1, MAX_FINITE_BITS)
        analog = rng.randint(1, MAX_FINITE_BITS)
        if index % 5 == 0:
            digital = encoded(rng.choice(rates))
            analog = encoded(rng.choice(rates))
        elif index % 5 == 1:
            analog = digital
        elif index % 5 == 2:
            analog = max(1, min(MAX_FINITE_BITS, digital + rng.choice([-1, 1])))
        yield depth, digital, analog


def expected(depth, digital_bits, analog_bits):
    dn, dd = number(digital_bits).as_integer_ratio()
    an, ad = number(analog_bits).as_integer_ratio()
    numerator, denominator = depth * an * dd, ad * dn
    capped = numerator > LIMIT * denominator
    projected = (numerator + denominator - 1) // denominator
    return max(16, min(LIMIT, projected)), capped


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet", help="dotnet host (default: dotnet)")
    parser.add_argument("--assembly", type=Path, help="previously compiled oracle assembly")
    parser.add_argument("--emit-cs", type=Path, help="write generated C# to a NEW file")
    parser.add_argument("--cases", type=int, default=50000, help="number of seeded cases (1..250000)")
    args = parser.parse_args()
    if not 1 <= args.cases <= 250000:
        parser.error("--cases must be between 1 and 250000")
    template = (HERE / "RatioOracle.template").read_text(encoding="utf-8")
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(template)
        print("Wrote exact-ratio probe to", args.emit_cs)
        return 0

    vectors = list(cases(args.cases))
    stdin = "".join("{} {:016x} {:016x}\n".format(*case) for case in vectors)
    with tempfile.TemporaryDirectory(prefix="enf-mso-depth-oracle-") as temp:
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
            (directory / "Oracle.csproj").write_text(project, encoding="utf-8")
            (directory / "Oracle.cs").write_text(template, encoding="utf-8")
            command = [args.dotnet, "run", "--project", str(directory / "Oracle.csproj"), "-p:EnableNet10=true"]
        result = subprocess.run(command, input=stdin, text=True, stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, cwd=ROOT)
    if result.returncode:
        print(result.stdout[-3000:], result.stderr[-3000:], file=sys.stderr)
        return result.returncode
    lines = [line.split() for line in result.stdout.splitlines() if line.startswith("R ")]
    if len(lines) != len(vectors):
        print("Oracle output count mismatch:", len(lines), "versus", len(vectors), file=sys.stderr)
        return 1
    old_mismatches = 0
    for index, (case, fields) in enumerate(zip(vectors, lines)):
        if len(fields) != 5:
            print("Malformed oracle output at", index, fields, file=sys.stderr)
            return 1
        ok, actual, capped, old = map(int, fields[1:])
        wanted, want_cap = expected(*case)
        if ok != 1 or actual != wanted or bool(capped) != want_cap:
            print("Mismatch", index, case, "actual", actual, capped,
                  "expected", wanted, int(want_cap), file=sys.stderr)
            return 1
        if old != wanted:
            old_mismatches += 1
    print("Exact tap ratio: {0}/{0} passed; seed 20261028; old floating expression differed on {1} cases (runtime-specific casts).".format(len(vectors), old_mismatches))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
