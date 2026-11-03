# SPI output plan → logic sampling advice

The real SPI encoder plan at 250 kHz SCLK has a 1 MHz DMA word clock. The
preview now recommends 8/10 times that *word* clock: 8/10 MS/s. The decoder
also warns when no reliable clock period was observed, because a phase-locked
capture can hide transitions. It does not claim a missing clock, actual pin
rate, selected LA rate, physical connection, hardware support, or losslessness;
higher capture rates can worsen loss. The existing observed-SCLK warning is
separate and continues to use observed full periods, not inferred bit borders.

Fixtures **7/0** use the actual encoder and decoder, including the encoder's
250 kHz synthetic preview sampled at 1 MS/s and a flat/no-observed-clock case;
the existing hand-built SPI matrix and report vectors remain **59/0**.
Four compiled mutants and two UI-wiring source mutations are caught. This is
not integrated Windows/WPF or physical-board evidence; the two windows do not
exchange selected/live LA rates and this advice does not change LA settings.

Build fresh product DLLs with `tools/net472_compile_probe.py`, then:

```sh
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
O="$(mktemp -d "$HOME/spi-advice.XXXXXX")"
python3 tools/SpiSamplingAdviceProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/probe"
python3 tools/SpiSamplingAdviceProbe/run_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$CORE" --out "$O/mutants"
python3 tools/SpiSamplingAdviceProbe/test_wiring.py
```
