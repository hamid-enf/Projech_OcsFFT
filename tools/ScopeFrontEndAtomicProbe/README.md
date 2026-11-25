# ScopeChannel per-chunk configuration snapshot

Runs the actual Core `ScopeChannel` with synthetic data and a concurrent
writer. Before the fix synchronized mid-chunk changes split DC/GND, bypass/BW,
and filter coefficients; an unsynchronized multi-field snapshot could produce
a hybrid. The eight checks cover both filter coefficients, coupling, BW,
next-chunk application, a held writer gate, and concurrent settings. Large
inputs remain whole. These are not a board, ADC, real timing, calibration, or
WPF test. Filter history remains caller-owned: simultaneous calls to `Process`
are not made safe here. A separate revision observation still refuses
provenance when configuration changes across processing, priming or snapshot.

After compiling the checkout's Core with `tools/net472_compile_probe.py` and
preparing the SDK/OpenSSL according to the playbook, use a **new** output
directory outside the checkout:

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/ScopeFrontEndAtomicProbe/run_linux.py \
  --dotnet "$R/sdk/dotnet" --csc "$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --runtime-dir "$R/sdk/shared/Microsoft.NETCore.App/3.1.2" \
  --core-dir "$HOME/sessionwork/ACTUAL-CURRENT-CORE" \
  --out "$HOME/sessionwork/NEW-FRONTEND-PROBE"
```

The runner is also part of `Round464Battery` and its negative controls are in
`Round489MutationProbe`. Source mutations must compile and fail a named check;
a compiler failure is not counted as a caught mutant.
