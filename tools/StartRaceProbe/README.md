# START / STOP lifecycle probe

The probe runs the **actual** `EnfDevice`, parser and `DeviceStreamSource` on a
synthetic command/datagram source. A Scope staging block is extracted from the
actual window source and surrounded with stand-ins; there is no WPF runtime,
Windows, real network, STM32/DMA or physical board here. The fixture includes:

- data arriving before START ACK, ordered replay, SID, rejected/timeout START,
  reentrant Stop, Close, bounded buffering and cleanup;
- a first STOP held on the fake board while a second caller attempts STOP. On
  the old implementation the second command remained in flight after the
  first had returned Idle, and a new Configure could join its command queue.
  The new lifecycle lease refuses the overlapping command explicitly. It is
  not a successful STOP until the first caller actually receives a reply;
- deterministic injection of the lease for the short cleanup window tests
  refusal of Open, Configure and START; separate interleavings cover Close,
  blind STOP and reopen. A timeout and subsequent recovery are checked by the
  handshake fixture. No production private fields are altered by the app.

To rebuild with the Linux/Framework reference tools described in
`docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`:

```bash
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
R="$T/refs/v4.7.2"; P="$HOME/sessionwork/adc-stop-control-fresh"
python3 tools/AdcWireProbe/run_firmware.py --dotnet "$D" --csc "$C" --refs "$R" --out "$P"
python3 tools/StartRaceProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$R" --out "$P/product"
python3 tools/StartRaceProbe/test_scope_wiring.py -v
python3 tools/StartRaceProbe/run_stop_mutations.py --dotnet "$D" --csc "$C" --refs "$R" --control "$P" --out "$HOME/sessionwork/adc-stop-mutants-fresh"
```

Choose new output paths. The mutation runner first checks source hashes and
reruns the control; each isolated mutant must **compile** and fail its named
behavioral assertion. It also checks the relevant source hashes again after
all runs. Mutation catches are targeted tests, not exhaustive concurrency
proof. `run_firmware.py` separately builds the C sender under normal and
ASan/UBSan settings. The companion handshake test records the **still-open**
post-STOP late-packet issue: a valid packet can arrive after the reply but be
cleared while the host is Idle; the Scope pause is not a demonstrated drain.

Another ownership issue occurs **before** STOP: Scope disposes its taps first,
and the handshake probe shows `SamplesEmitted` can rise without a detached
tap receiving those samples. The product now labels the tail unverified
rather than reporting a zero wire estimate as delivery proof.
`python3 tools/StartRaceProbe/test_scope_tail_warning.py` guards the warning,
current ordering and the `_running` check that keeps an old verdict from
replacing an active run's hint. It uses source and negative tests only, not a
WPF scheduler or full generation proof. When the order is replaced with a
real bounded drain, replace the guard with an end-to-end proof; do not preserve
the unsafe order just to satisfy this test.

### Current planar staging and CoreCLR references

The extracted staging now compiles with explicit stand-ins in
`ScopeStagingStandins.cs`, including a **synchronous fake** planar retirement.
The recorder prepare/failed-start retirement methods and pump failure guard
are extracted from Scope; the fixture injects a temporary directory, exposes
the prepared recorder, and can reduce only the display-ring capacity. Those
stand-ins are not WPF, archive, real lossless capture, real pump, or the real
planar asynchronous cleanup gate. Successful and refused START are checked
on both legacy and planar paths. Future protocol v3 is the unknown-version fixture;
v2's unknown substage is checked separately without guessing its meaning.

When using locally built CoreCLR-compatible product DLLs in `$P` rather than
Framework reference assemblies, select `--runtime-dir` instead of `--refs`:

```bash
python3 tools/StartRaceProbe/run_linux.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$RT" --out "$P"
```

The DLLs must be built from the current source and compatible with the supplied
runtime. Any WMI/serial stubs in a Linux build only cover compilation and are
not device tests. Keep builds and probes sequential when they share DLLs.

For the staging control and compiled negative controls in isolated copies,
use a **new** output directory outside the checkout:

```bash
python3 tools/StartRaceProbe/run_scope_mutations.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$RT" --product-dir "$P" --out "$HOME/sessionwork/staging-mutants"
```

Mutants must fail their named checks: late taps, omitted planar retirement,
omitted early record attachment, a prematurely completed record-retirement
gate, an ignored failed-start verdict, a pump failure without the incomplete
flag, or a display-decimated recorder header rate. These are specific
behavioral tests using the stand-ins above, not proof of real WPF scheduling,
full app teardown, recording throughput or board delivery.
