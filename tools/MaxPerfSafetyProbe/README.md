# MaxPerf / STOP acknowledgement safety — R524

The actual `EnfDevice` is exercised with a synthetic control/datagram plane,
including STOP failure, lost/negative/unsupported MAXPERF ACK, a confirmed
ON/OFF cycle, faulted SID, parallel START, SET_LOGIC, Configure and Close.
The **actual extracted UI toggle/close helpers** run against fake controls and
a fake board. Capture/Live/connection/close wiring is checked separately in
source with 11 negative controls. These are not WPF, Windows, real UDP, MCU or
hardware tests, and an OK is a protocol acknowledgement, not a physical
measurement. The old UI close behavior is modeled from its checked source in
the baseline wrapper; the current close helper itself is extracted unchanged. The
final host/UI fixtures reported 15/0 and 16/0; 20/20 host and 12/12 UI compilable
mutants were caught with named assertions (synthetic only).

A failed STOP remains a separate in-memory uncertainty from MAXPERF: an ACK
for `MAXPERF(0)` alone cannot establish ADC STOP. Within one `EnfDevice`, an
uncertain transition blocks ADC START and SET_LOGIC and retains UI holds until
resolved. The host does not auto-reapply DAC after an unconfirmed ADC STOP (the firmware
OFF hook itself may restart tones; that is not proven safe here). MAXPERF
cannot be enabled after a refused STOP; reset the actual board
and reconnect if it remains unconfirmed. A new device object loses the host's
memory: reconnecting by itself is **not** proof that physical hardware reset.
Different clients, other command paths, firmware's void hardware hooks and the
hardware itself are outside this host-only lock. The STM32 freeze fault in
R523 requires genuine device/port reset; an unsupported old board and an
offline UI must not be described as hardware-quiesced.

Rebuild from a fixed source snapshot, with a new output directory outside it:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/maxperf-fresh"
python3 tools/AdcWireProbe/run_firmware.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/control"
python3 tools/MaxPerfSafetyProbe/run_host.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/control/product" --out "$O/host"
python3 tools/MaxPerfSafetyProbe/run_host_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --control "$O/control" --out "$O/host-mutants"
python3 tools/MaxPerfSafetyProbe/run_ui.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/ui"
python3 tools/MaxPerfSafetyProbe/run_ui_mutations.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$O/ui-mutants"
python3 tools/MaxPerfSafetyProbe/test_wiring.py
```

Each host mutation requires the same-source hashed control, a successful
compile and the named behavioral failure. One mutation deliberately removes
both the STOP exception propagation **and** the subsequent STOP-failure recheck;
removing only the first was caught by the second, so that equivalent mutant is
not counted. UI mutants likewise compile and fail named assertions. A compile
error or timeout is never a caught mutant.
