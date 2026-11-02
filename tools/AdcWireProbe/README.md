# Negotiated ADC RAW wire parser — synthetic tests

This probe compiles **the actual Transport assembly** afresh with Linux/.NET
Framework reference assemblies and tests its parser using an independent
bit-by-bit writer. It is not a Windows/WPF build, an ARM firmware build, a
real device test or a throughput benchmark.

The candidate v1 stream uses the previously unassigned three-bit format `7`.
Its data chunk body is `[version=1 u8][wire bits u8][real sample count u16
LE][offset-binary codes, least-significant bits first]`. Payload length must
be exact and unused high padding bits zero. `10/12/14` are the requested RAW
ADC widths; a whole-datagram `16` escape preserves every original I16 bit if a
source sample is not aligned. This escape is not the legacy signed-I16 wire.
The payload for 8 and 16 bit *normal* acquisitions remains the legacy I8/I16.
This format is enabled for a SID only through an internal per-session guard;
`Reset()` removes the permission. **There is no product START negotiation or
active firmware encoder yet**. An old session cannot opt into it accidentally.

Every expected selected channel must appear once, with the same count and
width. A bad packet — including any mixed control chunk — is discarded
atomically; it must not advance the sequence ledger. `PackedSampleCount`
provides the exact grid advance rather than calculating it from rounded byte
length. The probe also verifies a caller cannot supply a received length
larger than the byte buffer without being rejected safely.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/AdcWireProbe/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/wire-fresh"
python3 tools/AdcWireProbe/run_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --control "$HOME/sessionwork/wire-fresh" --out "$HOME/sessionwork/wire-mutants-fresh"
```

Output directories must be new and outside the checkout. The control hashes
all relevant C# inputs before/after the compile and tests; the mutation runner
requires a matching successful control, compiles each changed Transport DLL
outside the checkout and requires a **named** assertion failure, never a
build/setup failure. Before implementation the probe exposed the invalid
length exception and missing parser guard; its final result and mutations
must be reported from the actual run, not assumed. Handshake, firmware TX,
old/new endpoint compatibility, real ADC acquisition, loss, STOP/restart,
CPU/network budgets and hardware acceptance still require independent tests.
