# Sequence step snapshot and validation (R532)

Uses the real Core `SequenceSource` and `SignalRecipe` with synthetic sources.
It edits the caller's `SequenceStep` objects after construction and checks the
emitted wave/wait/jump samples, repeat counts, sync/marker and reset. A custom
`IList` returns a different object on its second index read, exposing a
validate-then-reread bug without claiming an observed thread race. It also
checks unknown enum values and NaN/±Infinity wait/burst idle levels at engine
and recipe boundaries, plus valid Trigger behavior and shared child sources.

Steps are copied but child `ISampleSource` instances are **not** cloned.
Constructors are not atomic against simultaneous individual field edits;
callers must serialize those edits and must not concurrently operate on a child
source. Later edits to a step definition require creating a new sequence.
The tests do not cover physical DAC timing, Windows, WPF, anti-aliasing,
fractional duration drift or all Signal Lab recipe validations.

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"
C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"; REF="$T/refs/v4.7.2"
O="$HOME/sessionwork/new-sequence-snapshot" # unused scratch outside checkout
python3 tools/net472_compile_probe.py --dotnet "$D" --csc "$C" --refs "$REF" --out "$O/core"
COMMON="--dotnet $D --csc $C --runtime-dir $RT --core-dir $O/core"
python3 tools/SequenceSnapshotProbe/run_linux.py $COMMON --out "$O/test"
python3 tools/SequenceSnapshotProbe/run_mutations.py $COMMON --out "$O/mutants"
python3 tools/SequenceIntegrityProbe/run_linux.py $COMMON --out "$O/existing"
python3 tools/SignalDurationProbe/run_linux.py $COMMON --out "$O/duration"
```

Mutants must compile and fail the explicitly named behavioral assertion; a
compiler error, crash, or timeout is not counted as a catch. For the historical
comparison compile R531 (`67e46e9`) from an archive, not a branch switch, and
run this same fixture against its Core. Results are independent of hardware.
