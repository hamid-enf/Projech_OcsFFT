# Point interpolation and DAC plan: R282.505

`Smooth` retains its legacy raised-cosine curve and zero slope at every
anchor. `Monotone cubic` is an explicitly selected PCHIP-style interpolator:
actual unequal anchor spacings, harmonic interior and limited one-sided
endpoint derivatives, exact anchor samples, constant holds outside the anchors,
and no segment overshoot. It is not periodic, band-limited, an anti-alias
filter, or a physical-output guarantee. Non-finite anchors and unrepresentable
derivatives are rejected for the new mode; the three older modes are unchanged.
At the loop seam, an unequal last/first sample is a discrete wrap step and
may be normal; equal values do not prove matching slopes or seamless hardware.

Compute now takes the same **active channel calibration snapshot**, after the
same effective loop/first-return stage and before `EncodeForPin`, as Send. It
reports the unchanged authored finite range, code-equivalent ideal volts before
physical gain/offset, clipped count, DC-shift OFF versus ON including zero
shift, and the min/max midpoint (not the time mean). This is a **plan under
current settings**, not a pin measurement: settings/calibration can change
before Send, analog errors and DAC load are not measured, and clipping remains
possible. It does not promise sample-perfect output or actual clock accuracy.

## Independent evidence and limits

- Before the change, PointWave baseline had 2 passes and stopped early on the
  missing optional enum; no randomized cubic cases ran in that baseline.
  Current Core: **11/0**, including independent exact PCHIP fractions for
  uneven anchors, 4,000 seeded irregular shapes, monotonic/boundary/anchor
  checks, a dense local extremum, legacy compatibility and invalid numerics.
- Actual editor handler bodies compiled against fake controls and real Core:
  old baseline **2/8** after correcting a false-positive collinear fixture;
  final **13/0**, including A/B calibration and independent code oracles,
  DC shift OFF/ON/zero, unchanged authored data and accurate plan wording.
  These are not WPF execution or hardware tests.
- Thirteen compiled Core/UI mutations (**13/13**) assert a named behavioural
  failure for each faulty change, XML has seven negative controls, and the R230 static-policy
  negative control rejects the old unmeasured-pin claim. See current run logs
  for exit and counts; mutation behavior is not a substitute for board tests.

## Reproduce on Linux

Build current Core first (use fresh output paths outside the checkout):

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; REF="$R/refs/v4.7.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$HOME/sessionwork/point-build"
python3 tools/PointWaveIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$HOME/sessionwork/point-build" --out "$HOME/sessionwork/point-core"
for script in run_linux.py run_mutations.py; do
  python3 "tools/ArbPointPlanProbe/$script" --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$HOME/sessionwork/point-build" --out "$HOME/sessionwork/point-${script%.py}"
done
python3 tools/ArbPointPlanProbe/test_xaml.py
PYTHONPATH="$HOME/.cache/ocsfft-pydeps" OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 python3 tools/ArbPointPlanProbe/test_static_policy.py
```

`tools/Round464Battery/run_linux.py` includes these checks, but a separate run
of an older snapshot does not. The .NET Framework reference assemblies and
fake controls are not an actual Windows/WPF build or a DAC/board capture.
