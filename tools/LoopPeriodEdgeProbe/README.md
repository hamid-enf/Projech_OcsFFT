# Loop period interpolation boundary (R282.491)

Synthetic independent recomputation of the autocorrelation formula at the
last candidate lag. Baseline: 2 pass / 6 fail because lag `maxLag+1` was not
computed. The current code calculates that real neighbour while preserving
the original candidate-search range. The oracle checks the algorithm's
interpolation input, **not** physical frequency accuracy, anti-aliasing or DAC.

```bash
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"
C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
O="$HOME/sessionwork/loop-new" # NEW scratch path outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/LoopPeriodEdgeProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/edge"
python3 tools/LoopSeamRegressionProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REF" --core-dir "$O/core" --out "$O/regression"
```
