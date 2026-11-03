# Histogram and jitter statistics — R282.507

## Contract and limits

- Histogram bars, mode and nearest-rank percentile remain based on bins. The
  existing `Mean`/`StdDev` properties still represent *bin-center* moments
  (the numerically safer arithmetic can change rounding). New `SampleMean`
  and `SamplePopulationStdDev` use the original finite input values, not bin
  centers, and divide the latter variance by N. Normalizing relative to the
  input span avoids overflow from a large DC offset; a span or bin width that
  cannot be represented is explicitly refused. Flat values, even 1e308,
  have zero population spread. The UI now displays these sample moments and
  labels bin-derived mode/median. It uses the selected gate's displayed,
  **possibly conditioned**, samples, or the measured periods of those
  samples—not independently verified raw input. No Sheppard correction or
  assumed continuous/uniform distribution is required.
- Existing TIE RMS stays `sqrt(SSE / K)` for K observed OLS edge residuals;
  period sigma is population over N measured periods; C2C RMS uses N-1
  adjacent period differences. These are different populations, not a claim
  of an unbiased sample standard deviation. The added OLS residual standard
  error is `sqrt(SSE / (K-2))` when K>=3; otherwise it is NaN. Its *variance*
  estimate is unbiased only under the applicable independent, equal-variance
  residual model; taking the square root is not an unbiased sigma estimator.
  This is not a measured voltage-noise/slew floor, clock-source characterization,
  physical calibration, or standard-conformance certification.
- Removed `DeepMeasure` computation from Measurement Suite only: `_deep` was
  never read. Scope's own DeepMeasure is intentionally retained. DeepMeasure's
  integer period/duty and global thresholds still require their own work;
  no claim is made that they are accurate for a 20.5-sample period.

## Evidence

The actual Core synthetic probe changed from **5 passed / 10 failed** to
**15/0**: exact rational jitter fixture (six known edge times), 1,000 seeded
histograms against a separate Decimal mean/variance oracle, bin-count parity,
large offsets/flat values, explicit range refusal, and NaN/too-few-edge cases.
The extracted real histogram display method with fake controls changed from
**2/3 to 5/0**; one additional new jitter-summary case gives **6/0** total.
The real render/refresh handlers with a fake IEEE engine and hub went from
**34/1 to 35/0**, with calls to the unused DeepMeasure counted. These fake
controls are not WPF. Compiled named-failure mutants and XML negative controls
exercise the formulas, labels, unused pass and retained Scope consumer.

The old R440 SPI matcher mutant accidentally targeted the later *non-byte*
condition rather than the *uncertain* condition; it correctly failed to catch
its named expected failure. Anchors are now distinct and an independent
non-byte label case is included. This corrects a test, not SPI product code.

## Linux recipe

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"; REF="$R/refs/v4.7.2"
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$HOME/sessionwork/measurement-build"
for script in run_linux.py run_ui.py run_mutations.py; do
  python3 "tools/MeasurementHistogramJitterProbe/$script" --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$HOME/sessionwork/measurement-build" --out "$HOME/sessionwork/measurement-${script%.py}"
done
python3 tools/MeasurementHistogramJitterProbe/test_wiring.py
python3 tools/MeasurementStatsProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$HOME/sessionwork/measurement-build" --out "$HOME/sessionwork/measurement-stats"
```

All output directories must be new and outside the checkout. `Round464Battery`
registers these steps, but a historical battery on another snapshot does not
cover them. No step is a Windows/WPF/SciChart, hardware or throughput test.
