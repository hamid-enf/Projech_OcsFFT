# Finite logic-record integrity probe

Runs the production `EnfDevice.PullLogicLiveFrame`, parser and transport against
the synthetic `FakeEnfBoard`. It checks ordered multi-block assembly, first-index
gaps and overlaps, rate transitions, a block beyond requested depth, explicitly
noted partial records and empty records. It also distinguishes actual wire
statuses: 0x06 overrun retries at the legacy 35-pair limit, 0x05 busy and other
errors remain errors, and 0x03 at the end preserves a noted partial prefix.
The public direct `ReadLogicBlock` API still reports 0x03, 0x05 and 0x06 as
errors, and successful data is also checked. Synthetic fault injection lives
solely in the fake board. It does **not** execute firmware, WPF or a physical
board, validate the initially advertised rate against the hardware clock, or
establish loss-free acquisition.

Create a fresh `net472_compile_probe.py` build for this checkout, then run:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/LogicRecordIntegrityProbe/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --core-dir /absolute/fresh/build --out /new/path/outside/checkout
python3 tools/LogicRecordIntegrityProbe/run_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --core-dir /absolute/fresh/build --out /new/path/mutations
```

The mutation runner requires the matching build's `OcsFFT.Transport.rsp` and
counts a mutant only when it compiles and the named assertion fails. Short
records retain their actual words and expose a note, while invalid sequences
are rejected before expansion. This is a host integrity check, not a replay
promise. Some older firmware versions and physical behavior remain unverified.
