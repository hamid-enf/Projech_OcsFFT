# Non-WPF .NET Framework 4.7.2 compiler probe

This is an additional, reproducible **type-check**, not a Windows solution
build or a test run. It passes the repository's non-WPF C# sources to Roslyn
against a supplied set of .NET Framework 4.7.2 reference assemblies, with the
.NET Framework conditional paths active. It compiles, in dependency order:

- `OcsFFT.Core` (including its SelfTest sources and Framework ScriptHost path),
- `OcsFFT.Transport`,
- `OcsFFT.Licensing`, and
- the `OcsFFT.Core.Tests` console-runner source.

The helper does not run MSBuild, generate assembly metadata, process XAML,
compile `OcsFFT.App`/`OcsFFT.Charting`, run the resulting programs, or verify
Windows, SciChart, FFTA native, ARM or hardware behavior. It supplies a common
set of reference DLLs directly; that is not a faithful replacement for each
project's MSBuild dependency resolution. **A real Windows/WPF Rebuild and
Windows self-test are still required.**

## Inputs

- A Roslyn `csc.dll`/`csc.exe` that can be launched by the specified `dotnet`
  host. It must accept C# 7.1; the actual project declares C# 7.3, so this
  intentionally tests only the subset accepted by that compiler setting.
- A directory containing the .NET Framework 4.7.2 reference DLLs named in
  `REFERENCES` in the script. One source used here is Mono's generated
  reference-assembly repository, pinned to commit
  [`680013abda911528f6befca67eed5669d80c85d5`](https://github.com/mono/reference-assemblies/tree/680013abda911528f6befca67eed5669d80c85d5/v4.7.2).
  These are metadata/reference assemblies, not a runtime and not Microsoft's
  Windows build environment. Do not use them as executable application DLLs.
- Python 3 and a scratch output directory. The helper replaces its own
  `Enf.OcsFFT.*` output files in that directory and removes a previous binary
  before each compile, so stale binaries cannot be mistaken for new output.

For example, on a Linux machine with a compatible runtime/compiler already
installed, the pinned reference DLLs can be downloaded **outside the Git
checkout** and the probe run as follows:

```bash
set -euo pipefail
mkdir -p "$HOME/.cache/ocsfft-net472-refs"
curl -fLsS 'https://codeload.github.com/mono/reference-assemblies/tar.gz/680013abda911528f6befca67eed5669d80c85d5' \
  | tar -xz -C "$HOME/.cache/ocsfft-net472-refs" --strip-components=1 --wildcards '*/v4.7.2/*'

# Set DOTNET and CSC to paths for a compatible dotnet host and Roslyn compiler.
python3 tools/net472_compile_probe.py \
  --dotnet "$DOTNET" --csc "$CSC" \
  --refs "$HOME/.cache/ocsfft-net472-refs/v4.7.2" \
  --out "$HOME/.cache/ocsfft-net472-probe"
```

Runtime-specific settings or native libraries may be necessary. In the
2026-10-27 sandbox, Roslyn 2.3.2 was run on .NET Core 3.1.23 with
`DOTNET_ROLL_FORWARD=Major`, `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` and a
locally built OpenSSL 1.1.1w on `LD_LIBRARY_PATH`; none of these tools or
binaries is committed. A real Windows .NET Framework build should use its own
supported compiler and platform SDK instead of treating this probe as a gate.

## Recorded result

On the source snapshot **`8765448`**, this probe compiled Core (253 source
files), Transport (15), Licensing (4), and the test-runner source (1), exit 0.
The same helper was also checked with an output path containing spaces and a
fake compiler that falsely returned success: the latter was rejected because
it produced no new binary. The resulting executables were **not run**.
The later addition of this helper and documentation does not alter the C#
snapshot; consult Git for subsequent changes and rerun as needed.
