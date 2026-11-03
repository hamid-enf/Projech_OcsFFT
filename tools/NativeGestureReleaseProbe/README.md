# Native heatmap, slice and non-robot mesh release (R534)

Runs the actual three Native surface handlers against the repository's fake-WPF
types and synthetic immutable cells/mesh. The same fixture can be run against
an archived earlier source directory with `--source-dir`. It covers left pan,
right/up zoom, non-robot mesh rotate, release with no final move, only one axis
changing, returning to the press point, the 3-pixel click threshold, preserved
selection/gaps, mismatched button, lost capture, and reentrant callbacks that
replace data, change view/visibility, or start a new gesture. Releasing at the
same position as the last move must not publish navigation twice.

The old vertex-selection regression now releases at the actual dragged point;
it previously returned to the press point while still asserting a moved view.
The separate new fixture explicitly verifies the return-to-press behavior.
`run_mutations.py` demands that each mutant compile and fail the named runtime
assertion; compiler failures and timeouts are not counted as catches.

```sh
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export LD_LIBRARY_PATH="$HOME/.cache/ocsfft-lab-tools/openssl/lib"
T="$HOME/.cache/ocsfft-lab-tools"; D="$T/sdk/dotnet"
C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
O="$HOME/sessionwork/new-native-release" # unused scratch outside checkout
COMMON="--dotnet $D --csc $C --runtime-dir $RT"
python3 tools/NativeGestureReleaseProbe/run_linux.py $COMMON --out "$O/probe"
python3 tools/NativeGestureReleaseProbe/run_mutations.py $COMMON --out "$O/mutants"
python3 tools/NativeChartProbe/run_linux.py $COMMON --out "$O/fake-wpf" --wpf-stubs
python3 tools/NativeChartProbe/run_linux.py $COMMON --out "$O/pure"
```

The historical baseline can be recreated with `git archive aa4f720` into a
scratch directory and `--source-dir` pointing to its `OcsFFT.Charting.Native`
folder. This does not change branches. Real WPF mouse routing, DPI, rendering,
performance, hardware and physical STFT are not tested; SciChart is unchanged.
The 3D robot surface is deferred and is not modified here. The full battery
registers the focused fixture and mutant runner but must be run separately on
an unchanged source snapshot.
