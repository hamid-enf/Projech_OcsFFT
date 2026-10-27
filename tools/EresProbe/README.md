# ERES block means — independent numerical probe

This Phase 3.3 probe checks the **offline numerical core**, not Windows/WPF,
live acquisition, ADC ENOB or hardware. It generates deterministic input and
12 C# output vectors for factors 2..64, with and without uneven seams. The
Python oracle applies SciPy `signal.lfilter` independently to each run and
checks every complete block, the input/output run map, dropped tails, sample
rate, centre delay and frequency response at the new Nyquist. The vectors are
scratch data and should not be committed.

Requirements: .NET 10 SDK, Python 3, NumPy and SciPy. From the repo root:

```bash
# Choose a new path: existing files are not overwritten.
dotnet run --project tools/EresProbe -p:EnableNet10=true -- /tmp/eres-vectors.jsonl
python3 tools/EresProbe/compare_scipy.py /tmp/eres-vectors.jsonl
# Optional scalar Core-only benchmark; not an end-to-end latency guarantee.
dotnet run --project tools/EresProbe -c Release -p:EnableNet10=true -- --bench
```

Windows PowerShell:

```powershell
$outfile = Join-Path $env:TEMP ("eres-" + [guid]::NewGuid().ToString("N") + ".jsonl")
dotnet run --project tools/EresProbe -p:EnableNet10=true -- $outfile
python tools/EresProbe/compare_scipy.py $outfile
```

A block mean is a boxcar low-pass followed by decimation; it is not a
brick-wall anti-alias filter. Its `+0.5 log2(K)` ideal noise-equivalent bits
assume independent equal-variance noise and are **not** measured ENOB. The
input's anti-aliasing, correlated noise, clipping, front-end bandwidth and
unreported loss are not proven by this test.

The optional benchmark reports median and maximum of 25 warmed scalar calls
on one 1,048,576-sample contiguous array. Output payload bytes count only
the result's double values, not input/snapshot arrays, result objects, GC,
or total allocations. No UI, file I/O, streaming or hardware latency is
included; these figures are not a performance guarantee.
