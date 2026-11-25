# Synthetic ADC RAW I8 host regression

This probe compiles against the real `EnfDevice`/`EnfStreamParser` and uses the
product's fake board, not Windows/WPF, STM32 firmware or a physical ADC. It
checks all 256 signed I8 wire codes on two channels, unchanged parser semantics,
channel profile, cloned Vref/trim, and I16 controls for 10/12/14/16 bits. A
second I16 frame is forced between staging and emission of a delayed I8 frame:
that interleaving deliberately exceeds the documented serial-source contract,
but checks that a pending frame keeps its own format. It is not a claim that a
production UDP source dispatches concurrently or that real acquisition loses
no samples.

Prerequisites: the pinned Linux toolchain in
[`docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md).
Use new output directories outside the checkout and compile the **current**
Core and Transport, not DLLs from another snapshot:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
O="$(mktemp -d "$HOME/adc8-raw-repro.XXXXXX")"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/net472_compile_probe.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$O/build"
python3 tools/Adc8RawProbe/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --core-dir "$O/build" --out "$O/raw-probe"
```

The pre-fix baseline was **7 passed / 3 failed** without the later forced
interleaving assertion. With the RAW fix and that assertion, this probe reports
**11 passed / 0 failed**. A scratch-only mutant that reads the parser's latest
format at emission instead of the pending snapshot reports **10/1**, failing
the forced-interleaving assertion. Exit 1 is a test failure and 2 is a
setup/runtime failure. It does not validate aggregate modes; the separate full diagnostic
currently reports 5 aggregate mismatches and exits 1. Never treat the RAW
result as evidence for those modes or the board.
