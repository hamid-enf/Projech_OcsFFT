#!/usr/bin/env python3
"""Check Core MSO output against independent exact Python clock ratios.

The checked integer indices, duration/crop and words are exact; analog ramp
values use a small tolerance because the Core interpolation permits a guarded
floating approximation. No physical synchronization or WPF is exercised.
--emit-cs writes a new C# source for a separately supplied compiler; --assembly
runs it with the selected dotnet host. Otherwise a .NET 10 SDK is required.
"""
import argparse
import math
import random
import struct
import subprocess
import sys
import tempfile
from fractions import Fraction
from pathlib import Path
from xml.sax.saxutils import quoteattr

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent


def bits(value):
    return struct.unpack(">Q", struct.pack(">d", value))[0]


def number(value):
    return struct.unpack(">d", struct.pack(">Q", value))[0]


def cases(count):
    wide_slow, wide_fast = 1.6132152331867213, 32540.164468609357
    adjacent = math.nextafter(1.0, math.inf)
    special = [
        (0.3, 0.9, 64, 64, 64), (0.9, 0.3, 64, 64, 64),
        (adjacent, 1.0, 64, 64, 64), (1.0, adjacent, 64, 64, 64),
        (wide_fast, wide_slow, 20173, 4, 20173),
        (wide_slow, wide_fast, 4, 20173, 20173),
        (1.0, 1.0, 13, 121, 1), (5.0, 3.0, 64, 17, 100),
        (3.0, 5.0, 17, 64, 100),
    ]
    rng = random.Random(20261030)
    common = [0.1, 0.3, 0.9, 1.0, 1.0000000000000002, 3.0, 5.0,
              1000.0, 1001.0, 1e6, 2e6, 1e-270, 1e270]
    for index in range(count):
        if index < len(special):
            yield special[index]
            continue
        def random_rate():
            if rng.randrange(3):
                return rng.choice(common)
            return math.ldexp(1.0 + rng.random(), rng.randint(-890, 890))
        analog, digital = random_rate(), random_rate()
        if index % 9 == 0:
            analog = digital
        elif index % 9 == 1:
            analog = math.nextafter(digital, math.inf)
        yield analog, digital, rng.randint(1, 100), rng.randint(1, 100), rng.randint(-4, 120)


def ratio(value):
    n, d = value.as_integer_ratio()
    return Fraction(n, d)


def expected(case):
    analog, digital, an, dn, limit = case
    fast = max(analog, digital)
    slow = min(analog, digital)
    slow_length = dn if analog >= digital else an
    fast_length = an if analog >= digital else dn
    q = ratio(slow) / ratio(fast)
    count = min(max(16, limit), fast_length, slow_length * q.denominator // q.numerator)
    return fast, count, q


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--assembly", type=Path)
    parser.add_argument("--emit-cs", type=Path)
    parser.add_argument("--cases", type=int, default=10000)
    args = parser.parse_args()
    if not 1 <= args.cases <= 100000:
        parser.error("--cases must be between 1 and 100000")
    template = (HERE / "AlignmentOracle.template").read_text(encoding="utf-8")
    if args.emit_cs is not None:
        with args.emit_cs.open("x", encoding="utf-8", newline="\n") as output:
            output.write(template)
        print("Wrote alignment oracle runner to", args.emit_cs)
        return 0
    vectors = list(cases(args.cases))
    stdin = "".join("{:016x} {:016x} {} {} {}\n".format(bits(a), bits(d), an, dn, limit)
                    for a, d, an, dn, limit in vectors)
    with tempfile.TemporaryDirectory(prefix="enf-mso-alignment-oracle-") as temp:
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
        print("Output count mismatch:", len(lines), "versus", len(vectors), file=sys.stderr)
        return 1
    checked = 0
    for case_index, (case, line) in enumerate(zip(vectors, lines)):
        analog, digital, an, dn, _ = case
        fast, count, q = expected(case)
        if len(line) != count + 3 or int(line[1]) != count or int(line[2], 16) != bits(fast):
            print("Count/rate mismatch", case_index, case, line[:3], "expected", count, fast, file=sys.stderr)
            return 1
        for tick, pair in enumerate(line[3:]):
            encoded_word, encoded_sample = pair.split(":")
            slow_index = tick * q.numerator // q.denominator
            digital_index = slow_index if analog >= digital else tick
            expected_word = digital_index | 0x80000000 | (0x8000 if digital_index & 1 else 0)
            actual_word = int(encoded_word, 16)
            actual_sample = number(int(encoded_sample, 16))
            position = Fraction(tick) if analog >= digital else tick * q
            if analog < digital and slow_index >= an - 1:
                position = Fraction(an - 1)
            expected_sample = float(position)
            if actual_word != expected_word or not math.isclose(actual_sample, expected_sample, rel_tol=1e-12, abs_tol=1e-10):
                print("Mismatch", case_index, case, "tick", tick, "word", actual_word, expected_word,
                      "analog", actual_sample, expected_sample, file=sys.stderr)
                return 1
            checked += 1
    print("Independent alignment oracle: {0}/{0} cases, {1} exact word/index and tolerant analog checks; seed 20261030.".format(len(vectors), checked))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
