# Manchester capture discontinuity (R282.492)

Independent synthetic half-bit waveform generation exercises both polarities,
start modes, both lanes, explicit and uniform seams, and whole-byte boundaries.
Baseline was 2 pass / 8 fail. Only complete prefix bytes before the first seam
are retained; later data is withheld because generic Manchester has no inherent
byte or frame delimiter and missing duration/phase is unknown. This does not
certify an IEEE/Thomas implementation, physical capture, or CAN-FD CRC.

```bash
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
R="$HOME/.cache/ocsfft-lab-tools"; D="$R/sdk/dotnet"
C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$R/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$R/refs/v4.7.2"
O="$HOME/sessionwork/manchester-new" # NEW scratch path outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
python3 tools/ManchesterSeamProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --core-dir "$O/core" --out "$O/seam"
```
