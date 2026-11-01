# Report regression probes — R282.432

The repository root is the working directory. These probes link **product C#** into a small host, use synthetic fixtures, and do not execute the uploaded report's code. They are not a Windows/WPF build, an electrical measurement, or a board test. The separate `tools/StartRaceProbe` default gate intentionally fails while the reproduced START race remains unfixed.

## Rebuild on Linux with the previously verified local toolchain

The tool cache is disposable: see `docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md` for sources, checksums, reference assemblies, OpenSSL 1.1 and the meaning of the third-party WPF metadata. In this session, the SDK was 3.1.102, runtime 3.1.2, and the refs were .NET Framework 4.7.2. Use an output directory **outside** the checkout; `EncoderSafetyProbe` and `StartRaceProbe` refuse an output inside it.

```bash
R="$HOME/.cache/ocsfft-lab-tools"
OUT="$HOME/sessionwork/probe-rebuild"
export LD_LIBRARY_PATH="$R/openssl/lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
python3 tools/ReportRegressionProbe/prbs_period_proof.py
python3 tools/ReportRegressionProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$OUT/signals"
python3 tools/ReportRegressionProbe/test_editor_seams.py
python3 tools/ReportRegressionProbe/test_format_contract.py
python3 tools/ReportRegressionProbe/test_static_policy.py
python3 tools/mirrors/mirror_r224.py
python3 tools/ReportRegressionProbe/run_editor_ui_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$OUT/editor" --wpf-refs "$R/unverified-wpf-refs"
python3 tools/EncoderSafetyProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$OUT/net472" --ui --wpf-refs "$R/unverified-wpf-refs"
python3 tools/StartRaceProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$OUT/net472" --expect-known-race
# The real acceptance gate; expect exit 1 and two conservation failures until fixed:
python3 tools/StartRaceProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$OUT/net472"
```

Omit `--wpf-refs` where no WPF metadata is available. It only type-checks extracted method bodies using a wrapper; the real WPF assembly, XAML, build and device are not run. The encoder runner first compiles Core, Transport, Licensing and Core.Tests, then uses real transport/product code with a scripted fake board. The START runner uses those DLLs and the actual parser with a fake board: the no-early-data control must pass, the two early-data assertions must conserve every payload, and `--expect-known-race` merely recognizes the known failures. It does not mark them repaired.

The pure signal host checks PRBS prefixes/chunk/reset, both IQ views, Gaussian zero and parameters, Arb history including metadata and a bounded independent random timeline, sequence/trigger count, numeric formats and finite expression policies. The GF(2) proof verifies period of every supported tap table order by polynomial arithmetic plus negative controls, not standard-compliant BERT sequence choice. The editor fixture executes six extracted product methods with fake controls; the seam guard checks wiring and intentionally mutated variants. The one native chart preview is tested by `tools/NativeChartProbe/run_linux.py --wpf-stubs` and five compilable mutations selected by `--contains 'arb 432'`; its fixture is a snapshot, not live acquisition.

See the consolidated review and per-round results in `docs/REPORTS_REVIEW_2026-11-01.md` and `docs/CHART_LAB_PROGRESS_2026-11-01.md`. The optional current Windows card is in `docs/MANUAL_TESTS.md`; previous deferred cards are not assumed to have been run.

`test_static_policy.py` exercises the pinned SHA-256 exception for the exact user-provided report ZIP, rejects tampering and unexpected/nested archives, verifies that both XAML handler scanners still reject an unwired handler, and checks that all three checkout markers require history metadata and that the project excludes the unrelated fake-UI entry point. The Arb event forwarder is in the ordinary code-behind; the optional preview remains in its partial file.
