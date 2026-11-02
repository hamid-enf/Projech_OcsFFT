# ADC timeline and SUM precision probe — R282.488

This is a **synthetic Linux test**, not a Windows/WPF, UDP, STM32/HAL or board test. `firmware_fixture.c` drives the actual portable C sender in RAW, SKIP, AVG, MINMAX, RMS and SUM modes. The runner builds it normally and with ASan/UBSan, demands identical datagrams, compiles the product Core/Transport against reference assemblies, feeds those datagrams to the actual parser and `EnfDevice` with a synthetic command plane, and verifies source hashes before and after. Cases include one/two channels, K=2/4/16, timestamps, a presumed dseq fallback, SUM fractional means, ADC8 scale warning, exact-half-range rejection, saturated missing counts, unrepresentable/missing timestamps and estimated-index propagation to a tap. The fixtures are deliberately small; the fallback assumption and physical timing are not proven.

Use the prerequisite setup in [the build playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md); the paths below are examples from that setup. Each `--out` must be NEW and **outside** the checkout:

```bash
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
REFS="$R/refs/v4.7.2"; O="$HOME/sessionwork/adc-timeline-example"
python3 tools/AdcTimelineProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REFS" --out "$O"
python3 tools/AdcTimelineProbe/run_mutations.py --dotnet "$D" --csc "$C" --control "$O" --out "${O}-mutants"
python3 tools/AdcTimelineProbe/run_diagnostic.py --dotnet "$D" --csc "$C" --refs "$REFS" --control "$O"
python3 tools/AdcTimelineProbe/test_scope_warning.py
python3 tools/StartRaceProbe/test_scope_tail_warning.py
```

The control writes `source-sha256.json`, `fixture.sha256` and per-step logs. The mutation and diagnostic runners refuse changed source/fixture hashes; after **any** hashed source or probe edit, rebuild the control in another fresh directory, never substitute a stale DLL. Twenty-four targeted mutants must compile and fail their named assertion. The two Python warning guards are source-level checks, not UI tests. The serial [battery](../Round464Battery/run_linux.py) includes the control, mutations, warning and Native cursor guards.

**The separate diagnostic is not a passing repair test.** It deliberately reproduces two open cases: a non-K-aligned aggregate shift cannot be represented as an exact boundary (now flagged as an estimated index), and an artificially injected near-`Int64.MaxValue` producer index wraps negative. Its exit zero means that both known limitations reproduced, not that they were fixed. If one changes, investigate it and update the diagnostic only after a separate positive regression and negative controls. The injection is not a real-duration/hardware test. The exact half-range dseq, saturated missing count and unusable timestamp cases are *positive* regressions in `Program.cs`. The warning preserves data but does not recover an unknown physical gap or persist an estimated-index flag in every saved format.

For product details, evidence, and separately open STOP, ADC8 and crash limitations, see [the R488 report](../../docs/ADC_TIMELINE_NATIVE_R488_2026-11-02.md). Keep scratch executables, logs and large generated data outside Git.
