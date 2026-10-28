#!/usr/bin/env python3
"""Independently verify returned-word tap requests with exact integer ratios.

Uses positive IEEE-754 doubles and seeded random counts. This is a numeric
oracle, not WPF, board timing, provenance or physical synchronization.
--emit-cs creates a NEW source; --assembly runs a previously built adapter.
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
    rng = random.Random(20261029)
    rates = [1.0, 3.0, 10.0, 1000.0, 3700.0, 48000.0, 1e8,
             0.1, 0.3, 1e-300, 1e300]
    lengths = [1, 2, 3, 15, 16, 17, 100, 524288, 1999999,
               2000000, 2000001, LIMIT - 1, LIMIT, LIMIT + 1, 2147483647]
    for index in range(count):
        words = rng.choice(lengths) if index % 4 else rng.randint(1, 2147483647)
        digital = rng.randint(1, MAX_FINITE_BITS)
        analog = rng.randint(1, MAX_FINITE_BITS)
        if index % 5 == 0:
            digital, analog = encoded(rng.choice(rates)), encoded(rng.choice(rates))
        elif index % 5 == 1:
            analog = digital
        elif index % 5 == 2:
            analog = max(1, min(MAX_FINITE_BITS, digital + rng.choice([-1, 1])))
        yield words, digital, analog


def expected(words, digital_bits, analog_bits):
    dn, dd = number(digital_bits).as_integer_ratio()
    an, ad = number(analog_bits).as_integer_ratio()
    numerator = words * an * dd
    denominator = ad * dn
    projected = (numerator + denominator - 1) // denominator
    return max(16, min(LIMIT, projected)), numerator > LIMIT * denominator


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--assembly", type=Path)
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--cases", type=int, default=50000)
    args = parser.parse_args()
    if not 1 <= args.cases <= 250000:
        parser.error("--cases must be between 1 and 250000")
    template = (HERE / "ReturnedProjectionOracle.template").read_text(encoding="utf-8")
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(template)
        print("Wrote returned-word projection oracle to", args.emit_cs)
        return 0
    vectors = list(cases(args.cases))
    stdin = "".join("{} {:016x} {:016x}\n".format(*case) for case in vectors)
    with tempfile.TemporaryDirectory(prefix="enf-mso-returned-oracle-") as temp:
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
    for index, (case, fields) in enumerate(zip(vectors, lines)):
        if len(fields) != 4:
            print("Malformed oracle output at", index, fields, file=sys.stderr)
            return 1
        ok, actual, capped = map(int, fields[1:])
        wanted, want_cap = expected(*case)
        if ok != 1 or actual != wanted or bool(capped) != want_cap:
            print("Mismatch", index, case, "actual", actual, capped,
                  "expected", wanted, int(want_cap), file=sys.stderr)
            return 1
    print("Exact returned-word tap requests: {0}/{0} passed; seed 20261029.".format(len(vectors)))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
