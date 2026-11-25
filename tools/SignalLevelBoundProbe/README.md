# Signal Lab panel level bound — R538

The old level readout called the carrier amplitude the output peak for AM,
DSB-SC and Sum, and derived a sine-wave dBm even when the waveform was not a
sine. The new `SignalLevelBound` computes a conservative *absolute* bound for
one plain edited panel. For known finite tone/table modulators it includes AM
`|A|(1+|depth|·|m|max)`, DSB `|A|·|m|max`, and Sum `|A|+|weight|·|m|max`;
tone DC and signed amplitudes are included. FM/PM/keying use carrier magnitude
only as a bound for successfully produced samples, even when the child has an
unknown bound. Arithmetic rounds outward; overflow, output noise/layers and
unsupported sources report **unknown**. AM/DSB/Sum require a known child.

The extracted actual UI handler now labels the number as a rounded bound, not a
measured peak or RMS/dBm; its displayed Vpp bound is not an observed Vpp.
It names excluded layers, channel B, routing and calibration. An above-10-V
bound means a sample *might* exceed a reference, not proof of clipping or any
physical pin rail. A custom load must be finite/positive and is SI-formatted.
This does not modify generation, routing, output clipping, DAC Vref or any
hardware, and it is not WPF/Windows execution.

The identical fake-UI fixture on R537 was **1 pass / 18 fail**, and on R538 is
**19/0**. The Core helper has **24/0** checks, including a deterministic
1800-recipe containment run against actual synthetic wave generation; **19/19**
compiled Core mutants and **10/10** fake-UI mutants were caught. These are
finite synthetic cases, not a general proof for all possible recipes or
sidebands. The R222 structural guard now checks the actual handler's bound and
unknown-power wiring rather than merely searching for the word `dBm`; its six
negative controls also try comment decoys. Mutants must compile and fail the
named assertion; a failed build is not a catch.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/signal-level-fresh" # new scratch paths outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
for probe in run_linux.py run_ui.py run_mutations.py run_ui_mutations.py; do
  python3 "tools/SignalLevelBoundProbe/$probe" --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/$probe-output"
done
python3 tools/SignalLevelBoundProbe/test_static_guard.py
```

## R540 — the effective (RMS) amplitude stops being "unknown"

`SignalLevelBound.TryEffectiveRms` returns the EXACT mean square in closed form
for the plain family: AM `A²/2·(1 + d²·E[m²])`, DSB-SC `A²/2·E[m²]` (the
modulator IS the depth — `Depth` is not used by the DSB generator), Sum
`A²/2 + w²·E[m²]`, constant-envelope FM/PM `A²/2`, and a single sine tone with
DC `DC² + a²/2`. The modulator must be exactly one pure sine (duty 1/2, zero
mean, no noise); tables, squares, multi-tone, sweeps and layers stay unknown.

The level readout keeps the R538 bound untouched and adds, only when the RMS is
known, `effective RMS ≈ … (computed from the recipe, not measured)` and — with a
declared load — `into 50 Ω ≈ … dBm into the declared load (computed, not
measured)`. Hi-Z answers `dBm needs a declared load`; unsupported panels keep
`RMS/dBm unknown`.

Evidence on the R540 tree: Core **32/0** (five of them compare the closed form
against RMS measured on 20 000 samples of the real generated wave, matching to
six decimals), Core mutants **23/23**, fake UI **22/0**, UI mutants **13/13**,
the narrow structural guard **1/1 with 7/7 comment-decoy controls**, the full
battery **259/259 exit zero** and static **543/543**. These are calculations,
not measurements: no load, no DAC rail, no Windows/WPF execution.
