# Synthetic SPI audit

This uses the actual host SPI decoder on the four report vectors, independently
constructed clock/CS/data fixtures, timing and uncertainty cases, long
transactions and first/latest observed bit-guide policies. The report vectors
are internal round trips, not independent protocol certification; neither this
probe nor the host C reference runs on the board.

The shared `LogicFilter.BuildSeamIndexArray` phase test checks signed `Int32`
boundaries, 10,000 deterministic cases against an `Int64` oracle, and explicit
versus equivalent uniform seams in all four SPI modes, both CS polarities and
both guide policies. The original overflowing normalization failed three added
assertions (53/3); the corrected version passes 56/0 in both ordinary and
`-checked+` Core builds. Four compilable `-checked+` mutants cover overflow,
negative phases, a shifted seam, and an unnecessary final increment. These cases prove only the
specified synthetic host behavior; they do not prove acquisition continuity,
physical timing, firmware throughput, or that gap metadata was reported.
The observed-rate warning also reports an arithmetic 8-samples-per-clock target
using the shortest measured period, with hardware/aliasing caveats. It never
measures across a seam, requires four full periods and handles overflow. At
20 MS/s and a four-sample observed period, for example, the target is 40 MS/s;
that is not a claim the board supports it. `run_rate_mutations.py` rebuilds a
fresh checked control and six compilable named negative controls; its manifest
hashes inputs and its logs stay outside the checkout.

Build Core with `tools/net472_compile_probe.py`, then use the fresh build and a
new output directory outside the checkout:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/SpiAuditProbe/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir /absolute/fresh/build --out /new/path/audit
python3 tools/SpiAuditProbe/run_seam_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir /absolute/fresh/build --out /new/path/mutations
python3 tools/SpiAuditProbe/run_rate_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$T/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir /absolute/fresh/build --out /new/path/rate-mutations
```

The mutation runner requires `OcsFFT.Core.rsp` from that same checkout and
fresh build; setup/compile failures are not counted as killed mutants.
