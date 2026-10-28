# Analog v1 gap-metadata probe

This is a reproducible, **synthetic** cross-language probe. It uses the
actual `CaptureFile.Save`, `DeepRecorder`, `Load`, `ReadHeader` and
`LoadUnified` implementations, then verifies the files with the Python SDK.
Sample values and expected metadata are fixed; creation timestamps may vary.
It does not exercise WPF, an acquisition device, transport loss detection or
Windows builds by itself.

With .NET 10 SDK and Python 3, from the repository root:

```powershell
$out = Join-Path $env:TEMP ("enf-gap-probe-" + [guid]::NewGuid().ToString("N"))
dotnet run --project tools/CaptureGapProbe -p:EnableNet10=true -- $out
if ($LASTEXITCODE -ne 0) { throw "C# probe failed" }
python tools/CaptureGapProbe/verify_python.py $out
if ($LASTEXITCODE -ne 0) { throw "Python probe failed" }
python tools/CaptureGapProbe/check_parity.py
if ($LASTEXITCODE -ne 0) { throw "Parity probe failed" }
python tools/CaptureGapProbe/check_scope_stub.py
if ($LASTEXITCODE -ne 0) { throw "Extracted scope-stub probe failed" }
```

The output directory **must not already exist**; the generator refuses an
existing directory or file. It creates seven small files:

| File | Expected meaning |
| --- | --- |
| `typed.enfcap` | typed-only `[(0,2),(6,3),(16,1)]`, total 6, interrupted prefix |
| `empty-truncated.enfcap` | no retained positions, reported total 5, truncated |
| `recorder-checkpoint.enfcap` | actual checkpoint, index 6/missing 3, interrupted |
| `recorder-closed.enfcap` | same data and gap, normal close |
| `recorder-capped.enfcap` | 256 kept gaps, total 260, truncated |
| `recorder-overflow.enfcap` | Int64-overflow refusal, only the earlier interrupted prefix |
| `orphan-invalid.enfcap` | deliberately invalid header: positive total without list, **valid payload hash** |

The Python verifier checks both `read_capture` and `read_unified` v1 results.
The parity script creates 1,440 header variants in a fresh temporary directory,
checks them against an independent rule implementation, and compares C# Load,
ReadHeader and LoadUnified/ToAnalog with both Python entry points. With a compatible
precompiled probe it can instead run as
`python tools/CaptureGapProbe/check_parity.py -- <dotnet> <probe.dll>`.

`check_scope_stub.py` extracts the two current Scope methods and exercises
8 synthetic assertions against fake UI controls; it creates and removes its
own temporary fixtures and uses about 64 MB of scratch disk. It checks that an
empty truncated ledger is shown and that a lazy header-only open, including a
damaged payload, never claims a verified checksum. It is **not** a WPF test.
On a compiler-only setup, `--emit-cs <new-file>` emits the extracted source
for a separately supplied compatible compiler instead of invoking `dotnet`.

For an optional **real WPF** lazy-path check, generate three 4,000,001-sample
fixtures in another fresh temporary directory (approximately 92 MiB total):

```powershell
$large = Join-Path $env:TEMP ("enf-gap-large-" + [guid]::NewGuid().ToString("N"))
dotnet run --project tools/CaptureGapProbe -p:EnableNet10=true -- --large $large
if ($LASTEXITCODE -ne 0) { throw "Large fixture generator failed" }
```

`large-normal.enfcap` and `large-interrupted.enfcap` are valid synthetic files;
`large-damaged.enfcap` deliberately has one flipped payload byte and must fail
full `Load` checksum validation. Scope's header-only path will open it without
reading all bytes and must say **payload checksum not verified**; this warning
is not an actual integrity check. These files are generated outside the
checkout and are not checked into Git. Remove only the generated directory
when the user no longer needs it.

The v1 checksum covers only payload bytes, not the JSON header. Removing a
whole ledger from a header cannot be detected by this checksum. An empty or
absent ledger therefore does **not** prove a lossless physical recording;
seam-free duration and SDK time axes use the retained sample grid only.
