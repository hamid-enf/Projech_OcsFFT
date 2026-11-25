# Static guard correctness and performance — R282.503

This repairs test infrastructure, not acquisition hardware:

* The member model previously assigned `var x = new A().Decode()` type `A`
  even if `Decode` returned another type. It now walks project-known return
  types and stops when uncertain; a direct `new A()` still checks `A`.
  A `foreach (Action<T> observer in handlers) observer(...)` delegate is
  accepted within its foreach body without accepting the same undefined call
  in a sibling method or after the loop. Nested if/else, for, try/catch and
  unbraced examples are tested. The model is still
  a conservative heuristic, not a C# compiler, and unknown/generic members
  intentionally remain unchecked.
* The R55 guard accepts both a custom add/remove event and the original
  field-like event, **only** when the interface and implementation both
  carry `(byte[], int)` and a custom event has both accessors. Other R55
  buffer/length/handler checks remain. It is not a substitute for the UDP
  behavioral tests.
* The dead-code census indexes complete word tokens once for its two entire
  corpora instead of scanning megabytes per name. Exact old regex semantics
  remain for arbitrary/local strings, and negative examples retain method,
  field, gate and XAML-control coverage. This is not a proof that there is
  no dead code; the census has a documented whitelist and a heuristic scope.

## Evidence and reproduction

The previous immutable **R499** battery reached **145/146** passed but its
final static stage failed **5/538**: one missing BOM, the old R55 event
anchor, and three checks depending on the same R167 false positives. It was
not a passing battery. R501's separate mutable-tree run had six failures,
including a census timeout; do not conflate those two runs. The BOM was fixed
in R501.

On R502's identical source snapshot, old vs indexed census reported exactly
850 methods / 659 fields / 449 controls and the same six pre-existing
whitelisted findings. In this sandbox the two single runs took about 93.3 s
vs 17.1 s under concurrent load; timing is illustrative, not a benchmark
promise. The old R167 mirror had 28/30; the corrected mirror reported 30/30.
Targeted tests: member model 17, R55 event eight, census three, mutation
controls ten; Roslyn accepts a valid constructor-result/delegate fixture
and rejects CS1061, CS0103 and out-of-scope variants (4/4). All are synthetic/metadata.

```sh
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
export PYTHONPATH="$HOME/.cache/ocsfft-pydeps:$PWD/tools"
export OPENBLAS_NUM_THREADS=1 OMP_NUM_THREADS=1 MKL_NUM_THREADS=1
python3 tools/StaticGuardIntegrityProbe/test_member_model.py
python3 tools/StaticGuardIntegrityProbe/test_r55_event.py
python3 tools/StaticGuardIntegrityProbe/test_census.py
python3 tools/StaticGuardIntegrityProbe/run_mutations.py
python3 tools/StaticGuardIntegrityProbe/run_compiler_witness.py \
  --dotnet "$R/sdk/dotnet" --csc "$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$R/refs/v4.7.2" --out "$HOME/sessionwork/guard-compiler-new"
python3 tools/mirrors/mirror_r167_member_exists.py
python3 tools/mirrors/mirror_r282u.py --dump
python3 -c 'import static_checks as s; p=s.check_r33_using_coverage_round(); print(p); raise SystemExit(bool(p))'
```

The compiler output must be a new directory outside the checkout. A full
static suite is separate and may take many minutes; record its actual result
rather than inferring a pass from these focused tests. WPF/Windows, board,
STOP, packed ADC and physical capture are not verified here.
