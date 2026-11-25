# Logic CSV/VCD known discontinuities: R282.506

The product capture carries **retained-sample** seam indices, not missing
sample counts or wall-clock gap durations. Both exports now write those indices
as comments and explicitly say duration is unknown. Explicit `SegmentStarts`,
including an empty list, takes precedence over the uniform length/offset model.
CSV run-length output reinitializes at every seam, including an unchanged level;
Shift's uniform grid remains downsampled (it can omit the first sample in a
segment). Selected lanes are masked as before. An unsplit capture's reference
fixture remains byte-compatible, while high-rate CSV timestamps now use
round-trip formatting rather than collapsing at nanosecond precision.

VCD inserts an `x` interval between the last retained sample before a seam and
the first retained sample after it, then restores every selected lane at its
actual retained index. **The X interval is a symbolic placeholder, not a
measurement of missing duration.** Timestamps remain compressed retained-grid
time; some viewers may ignore `$comment` metadata. The export operates on the
currently displayed capture, which may be filtered, not independently verified
raw hardware data. It cannot recover undetected loss, absolute timing, samples,
or gap lengths. For a VCD time range/precision the 1 ps format cannot
represent, the exporter explicitly refuses before opening the output file;
other I/O failures can still leave a partial file. Near-integral coarse time
steps are used only when their total error stays within a quarter tick (plus
floating-point error); such an approximation is disclosed in the file. Existing
quantized 1 ps output also discloses floating-point rounding.

## Reproducible synthetic evidence

- Before: Core **3/13**, actual UI handler bodies with fake controls **3/3**.
  After: **16/0** and **6/0**. The Core oracle reconstructs selected samples,
  verifies sorted/deduplicated explicit and uniform seam metadata, interprets
  `x` without overwriting sample values, checks 400 seeded captures, hidden
  lanes, unchanged continuous CSV/VCD goldens, high-rate CSV precision,
  near-integer accumulated drift and timing refusal before file truncation.
- Named mutations recompile the actual C# sources and handlers. XML wiring
  has five negative controls. These tests do not run WPF, a real LA or board.
- Independent `vcdvcd==2.3.4` reads the one-lane example and sees the intended
  exact `x` events. This is not GTKWave/Vivado or a standard-conformance audit.

## Linux recipe

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; REF="$R/refs/v4.7.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$HOME/sessionwork/gap-build"
for script in run_linux.py run_ui.py run_mutations.py; do
  python3 "tools/LogicGapExportProbe/$script" --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$HOME/sessionwork/gap-build" --out "$HOME/sessionwork/gap-${script%.py}"
done
python3 tools/LogicGapExportProbe/test_xaml.py
# Optional independent parser (download to cache, never into the repo):
python3 -m pip install --target "$HOME/.cache/ocsfft-pydeps-vcd" 'vcdvcd==2.3.4'
PYTHONPATH="$HOME/.cache/ocsfft-pydeps-vcd" python3 tools/LogicGapExportProbe/check_external.py "$HOME/sessionwork/gap-run_linux/artifacts/external.vcd"
```

All outputs must be fresh directories outside the checkout. Four new steps are
registered in `tools/Round464Battery`; the optional external parser is separate.
