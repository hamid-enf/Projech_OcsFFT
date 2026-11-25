# MSO alignment compatibility/performance probe

From the updated repository root on Windows, the short test is:

```powershell
dotnet run --project tools/MsoAlignmentPerfProbe -c Debug
```

Expected: `MSO-P1..P8 PASS` and exit code zero. The per-group case counts
must also pass. It needs the .NET SDK and .NET Framework 4.7.2 targeting
pack, but no board, capture file, WPF window, or SciChart. It compares the
current Core with test-only implementations frozen from commit `b04e4e0`.
It checks exact finite output bits, metadata and errors, input immutability,
independent output ownership, non-finite *classification* and the Live
numeric guard. The two single-domain source notes deliberately changed in R476;
the probe accepts only those exact replacements and checks the new derived-domain
flags. A missing flag or note is not proof of hardware provenance. The direct API does not promise a NaN payload/sign across
runtimes; Live and file display paths reject non-finite selected inputs.
The frozen copies are not product code or independent physical models.

Optional paired synthetic timings, on the same machine and process:

```powershell
dotnet run --project tools/MsoAlignmentPerfProbe -c Release -- --bench
```

Three warmups and nine alternating measurements are reported per case.
The `guarded` cases include a frozen Live numerical guard versus the current
one; neither includes ring snapshots, a WPF dispatcher or rendering. The
reported median is not a guarantee about latency, real devices, JITs, peak
RAM, snapshot acceptance, clock synchronization, or capture continuity.
Input arrays must remain stable for validation and alignment. A separate
synthetic stress fixture shares them only among concurrent **readers**.

Developers can also run the independent exact-ratio oracle with Python and a
.NET 10 SDK:

```text
python tools/MsoAlignmentPerfProbe/check_oracle.py --cases 10000
python tools/MsoAlignmentPerfProbe/check_contract.py
python tools/MsoAlignmentPerfProbe/test_static_guards.py
```

The oracle computes exact binary-double rates using Python integer ratios;
it checks duration/crop, digital index and word exactly, and an analog ramp
within a documented numerical tolerance. It can also emit a C# runner for a
different compatible compiler with `--emit-cs NEW_PATH`, then execute it
with `--assembly` and `--dotnet`. Static guards are selected structural
pins and cannot prove correctness or performance. Details, selected mutation
results, the open snapshot-refusal risk, and measurement limits are in
`docs/MSO_ALIGNMENT_PERFORMANCE_2026-10-30.md`.
