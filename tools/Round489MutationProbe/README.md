# Measurement, UDP/STOP, Manchester and period mutation controls

Each case creates a temporary source mutant outside the repository, compiles
it with the response file produced by `net472_compile_probe.py` from the SAME
snapshot, and requires a specific probe assertion to fail. Failure to compile,
a stale/mismatched response path, timeout, or a different error is NOT a
caught mutant. UI mutants run extracted methods with fake collaborators.
These checks are synthetic and do not imply real Windows/WPF, hardware,
network authentication, acquisition continuity or standard conformance.

```bash
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"
C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
O="$HOME/sessionwork/round489-new" # NEW scratch path outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/Round489MutationProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --refs "$REF" --core-dir "$O/core" --out "$O/mutants"
```
