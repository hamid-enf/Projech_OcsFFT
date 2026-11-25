# Experimental ADC packing helper and independent oracle

This is a **cross-language experiment and product helper test** for `Debugs_v0.11.zip`,
`session_3_logic/OcsFFT_Debug_Package.zip` →
`OcsFFT_Debug_Package/LA_Round3_HW_Decode_ADC_Guide_fa.md`, section **E.4**.
The final digital master explicitly excluded ADC from its own work scope;
the owner later explicitly requested it. It was omitted from our initial
162-row status audit and is now tracked separately as open.

`adc_pack.c` accepts signed 16-bit *normalized, RAW-quantized* samples,
pre-validates that no meaningful bit would be discarded, converts each to the
report's unsigned ADC code, and packs contiguous least-significant bits first.
`PackedDecoder.cs` independently recovers the exact normalized samples. Each
chunk requires an explicit **real sample count**, an exact byte length and
zero high padding; the prototype never keeps bit state across packets. With
2/4-sample groups, the report's 12/10/14-bit byte layouts follow exactly.
Tests include 8 and 16 as mathematical controls; **their offset-binary test
payloads are not the existing signed I8/I16 legacy wire format**. No existing
mode has changed. Averaged, RMS, SUM and packed MINMAX semantics are **not**
implemented here; they must not be inferred from RAW.

`firmware/enf/enf_pack.c` now also contains the bounded
`ENF_RawAdcPackSize`/`ENF_RawAdcPack` helpers, and the Transport assembly
contains the internal accumulator-based `EnfPackedAdc.Decode`. A versioned,
strictly session-guarded format-7 parser and the portable firmware sender are
now connected via an opt-in START negotiated for RAW10/12/14. Legacy START
and the Scope option's default remain unchanged. See the actual wire tests in
[`AdcWireProbe`](../AdcWireProbe/README.md) and command-plane integration in
[`AdcHandshakeProbe`](../AdcHandshakeProbe/README.md). This helper experiment
alone is not that product integration. RAW8 remains signed legacy I8, as the
current 8-bit `port_engine_sample` returns signed 8-bit values. No performance,
real-time budget, ARM link or physical-board acceptance is established.

## Why a versioned wire code is required

The existing ENF stream carries a format in **three bits** (`FLAGS` bits
1..3). The report suggests `P10=7`, `P12=8`, `P14=9`; 8 and 9 do **not**
fit those three bits. Using them directly would misinterpret data. Any product
version needs an explicit, capability-negotiated representation, an agreed
count for each channel/chunk, atomic staging, a truthful sample/grid advance
and continuity handling, fallback for old peers, and tests against real ENF
framing and session/STOP behavior. A final count available only at end of
session must not cause padded samples to be displayed as real in the meantime.
The separate packet ledger here models these requirements with synthetic
metadata; it is **not** the real `EnfStreamParser`, firmware scheduler,
capability negotiation or a hardware test. The separately guarded product
parser and its tests live in [`AdcWireProbe`](../AdcWireProbe/README.md).

For full groups, arithmetic payload savings against legacy I16 are 37.5% at
10-bit, 25% at 12-bit and 12.5% at 14-bit; legacy RAW8 already uses one
byte/sample. Headers, small tails, CPU costs, acquisition and link throughput
are **not measured**. No MCU cycle-rate or zero-loss claim follows.

## Reproduce

Use a C99 GCC with ASan/UBSan, Python 3 and the repository's Linux/reference
.NET test setup from `docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/AdcPackingProbe/run.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/adc-pack-fresh"
python3 tools/AdcPackingProbe/run_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --control "$HOME/sessionwork/adc-pack-fresh" \
  --out "$HOME/sessionwork/adc-pack-mutants-fresh"
```

Both output directories must be new and outside the checkout. The mutation
runner verifies the successful control's pre/post source hashes and vector
hash. The runner tests the standalone C reference **and actual firmware C
helper** normally and with ASan/UBSan against a bit-by-bit C oracle and
bounds; a separate Python big-integer oracle checks every possible
8/10/12/14/16-bit ADC code and packet tails. C-produced vectors are decoded
by both the bit-by-bit reference and, via reflection, the **freshly compiled
Transport assembly**; malformed lengths/counts/padding must be rejected.
Selected mutations are run on both implementations. The packet-loss/duplicate/
restart check is a **model only**. This is neither Windows/WPF nor an ARM
build of STM32 firmware and cannot establish physical accuracy or throughput.
