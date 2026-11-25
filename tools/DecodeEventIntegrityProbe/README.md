# Decoder event interval and frame integrity (R533)

Exercises the **actual** `DecodeEvents` adapter, `EventDatabase`,
`ProtocolMatcher`, and capture save/load against synthetic decoder rows. It
checks NaN, positive/negative infinity, and reversed ends; invalid frame starts;
point events; separate frame and instance scopes; a foreign-frame bad row;
legacy unscoped events; and non-SPI event types. Bad end/frame rows remain
visible with an uncertainty tag and cannot become matching bytes or join a
sequence. Positive infinity already failed the matcher before R533: its baseline
failure here is the missing diagnostic tag, not a newly discovered match.

The Linux load uses a model of the .NET Framework JSON number reader, not
Framework/WPF itself. Matching relies on the uncertainty label and honest
producer metadata; editing away that label or losing an unknown gap upstream
is not detected. Missing frame identity retains legacy matching semantics. This
is not protocol conformance, hardware sampling, losslessness or a Windows
acceptance test. Synthetic save/load here does not prove that every serializer
accepts non-finite doubles on every runtime.

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"
C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/new-decode-event-integrity" # unused scratch outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
COMMON="--dotnet $D --csc $C --runtime-dir $RT --core-dir $O/core"
python3 tools/DecodeEventIntegrityProbe/run_linux.py $COMMON --out "$O/test"
python3 tools/DecodeEventIntegrityProbe/run_mutations.py $COMMON --out "$O/mutants"
python3 tools/ProtocolPatternSafetyProbe/run_linux.py $COMMON --out "$O/pattern"
python3 tools/SpiByteEligibilityProbe/run_linux.py $COMMON --out "$O/byte-frame"
python3 tools/DecodeEventBatchProbe/run_linux.py $COMMON --out "$O/batch"
```

Mutants must compile and fail their explicitly named behavior; setup/compiler
failure or timeout is not a catch. For the baseline compile R532 (`8120e38`)
from a git archive without changing branches, then run the same test fixture
against that Core. The battery registers both this fixture and its mutations.
