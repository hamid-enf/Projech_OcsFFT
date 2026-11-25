# Crash evidence guards — synthetic, not a Windows crash test

`run_linux.py` compiles the actual `CrashWatch.cs` and `Logging.cs` in a
synthetic Core assembly and exercises `WriteReport` under .NET Core 3.1 on
Linux. The harness has a different entry-assembly version from Core to verify
that they are not misidentified. It checks report contents, containment of
an unwritable path and three compilable mutants with named failed assertions.
No Windows/WPF, native crash, WER, cdb, SOS, DAC, .NET 10 or board is run.

`test_wiring.py` inspects the per-app WER script, UTF-16LE `.reg` and ASCII
batch against the App assembly name, with targeted negative cases. An
optional `tree_sitter` / `tree_sitter_powershell` parser checks only grammar;
without it that individual test is skipped. The guard does not execute
PowerShell or cmd.exe, write the registry, collect a dump or validate symbols.
`test_triage_gate.py` independently checks that first-chance/runtime logs
without a located fatal stack yield UNKNOWN, and that the R166 guard accepts
that verdict while enforcing the tool's exit protocol. Compiler diagnostics,
structured managed stacks, and the LIVE/STALE fixtures remain eligible; an
UNKNOWN verdict is neither a diagnosis nor proof that no crash occurred.
The future `Round464Battery` includes this test. `tools/StartRaceProbe/
test_scope_tail_warning.py` is a separate source guard for the open Scope
teardown limitation, not a crash test.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
RT="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
# Optional grammar-only parser, installed outside the checkout:
python3 -m pip install --target "$T/powershell-parser" 'tree-sitter==0.26.0' 'tree-sitter-powershell==0.26.4'
python3 tools/CrashEvidenceProbe/run_linux.py --dotnet "$D" --csc "$C" --runtime-dir "$RT" --out "$HOME/sessionwork/crash-evidence-fresh"
PYTHONPATH="$T/powershell-parser" python3 tools/CrashEvidenceProbe/test_wiring.py
python3 tools/CrashEvidenceProbe/test_triage_gate.py
python3 tools/triage_log.py error.txt --quiet
```

The output directory must be new and outside the checkout. Tool setup and
limitations are in `docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`; the
optional grammar parser in this session was `tree-sitter==0.26.0` and
`tree-sitter-powershell==0.26.4`, installed into a cache, not the repository.
See `docs/CRASH_STOP_EVIDENCE_2026-11-02.md` for evidence and
`docs/B43_CRASH_EVIDENCE_KIT.md` for optional Windows collection and privacy.
Enabling future dumps cannot recover a past crash; never publish a full dump
without informed review.
