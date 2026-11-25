# Experimental direct rolling chart and X-Y probe

`run.py` extracts the production Scope gate and native chart handoff methods,
compiles them with fake UI/chart state and a separately built Core assembly,
and runs static wiring guards, deterministic functional checks and three paced
8-second synthetic pump runs (pump-only, time chart, and X-Y). It tests the actual extracted methods, not WPF,
real mirror writes or the full application. Fake anchors advance from drained
indices. The pump-only baseline has no chart rendering, so its numbers are not
an old-versus-new renderer comparison. It samples the copied chart values,
checks every drained value, exercises non-default per-channel V/div and
position in points/envelopes, X-Y and cursor interpolation, lagging channel
heads, uncertainty and fallback, and overflow refusal. It reports scheduling-inclusive gate/build/copy
wall time and synthetic source debt; these do not establish network loss,
physical timing or tail latency. It alternates 0.5 ms point windows and 0.1 s
envelope windows; startup/history fallback can make some frames unavailable.
The direct-chart run also measures sampled direct cursor reads after the frame;
its cursor gate uses fake mirror endpoint metadata, not real WPF mirror writes.

Example with a locally installed SDK and matching Core assembly (replace paths
with your own SDK/runtime/build outputs):

```
python3 tools/PlanarDirectChartProbe/run.py \
  --dotnet /path/to/dotnet \
  --csc /path/to/sdk/Roslyn/bincore/csc.dll \
  --runtime-dir /path/to/shared/Microsoft.NETCore.App/version \
  --core /path/to/Enf.OcsFFT.Core.dll \
  --out /path/to/writable/scratch
```

See `docs/PLANAR_ACQUISITION_READINESS.md` for the experiment's activation,
eligibility rules, remaining compatibility consumers and limitations.
