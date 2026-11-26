# UDP faults and Scope fault-stop (R282.490)

R518: the immutable R516 battery stopped at **140/207** after **139 passes** because this old fixture invoked a deliberately refused STOP without catching the explicit exception introduced in R512. The fixture now requires the `STOP refused`/`0x01` exception, invalid finals, retained Faulted state and no automatic second STOP. The corrected fixture gives **25/1** on pre-R512 Core/Transport and **26/0** on current synthetic Core/Transport. This is a targeted rerun, not a new full-battery pass.

`UdpFaultProbe` uses the real source on a Linux loopback port and the real
`EnfDevice` with a fake board/transport. It tests a throwing subscriber,
continued delivery to other subscribers, intact preallocated dispatch slots, SID/DSEQ
fault context, lifetime counters, bounded stop/restart, persistent injected
receive failures with backoff, parser vs unrelated observers, and data/trace
callbacks. A faulted active SID still sends STOP once, preserving the faulted
state; a missing or refused ACK leaves finals invalid and cannot prove the
board stopped. Tests cover no automatic duplicate, an in-flight STOP against
concurrent START/Configure/STOP, and a distinct 127.0.0.2 loopback sender
which must be counted without dispatch. That is not network authentication.
`ScopeFaultStopProbe` extracts the actual Scope handler and runs it
with a deterministic fake dispatcher. The cases cover during-START faults,
same-board stale generations, different boards, idle and active stop.

```bash
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"
C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
O="$HOME/sessionwork/udp-new" # NEW scratch path outside the checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/UdpFaultProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/udp"
python3 tools/ScopeFaultStopProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/scope"
```

Fault reporting itself also isolates each `HandlerFault`, `ReceiveFailed`, and
`EnfDevice.Error` subscriber: one broken observer must not suppress later
observers. Separate saturating lifetime `errObsLife` and `udpDiagObsLife`
counters and rate-limited logs are diagnostics, not lost-sample counts. A fake
source without `UdpDatagramSource` diagnostics reports zero for the latter;
zero is not evidence that another source has no observer failures. The three
observer-fault regressions failed before the fix and pass in the synthetic
26/0 suite; their mutants are part of `Round489MutationProbe`.

A dispatch slot is shared among callbacks for a datagram and may be reused after
they return; consumers must not retain it. Different datagrams can use different
slots. Subscriptions
are snapshotted on add/remove, not per packet. Stop has a bounded join; an
attempted restart while the old worker still owns the buffer is rejected.
The counter `cbLife=udp/data/trace` (and `rxErrLife`) is cumulative for that
source/device instance; `>=` means saturation. These counters are NOT samples
lost, do not establish that the original fatal crash came from a callback,
and do not resolve late-packet/firmware STOP accounting. A Scope fault stops
rather than claiming capture completeness. Tests use Linux/fakes, not Windows,
physical UDP, DMA, throughput, WPF, or a guarantee of lossless acquisition.
