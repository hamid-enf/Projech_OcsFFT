# R529: repair four stale static gates without weakening them

An immutable R526 snapshot produced **4 failures / 542 static checks**. The
old `Round476MutationProbe` separately stopped at its eighth mutation after
seven real kills because R526 extended the MSO operation enum. Neither result
is a full passing battery. The repairs are:

* Update the `unknown math operation` mutation to the current exclusive upper
  bound `IntegralSeconds`. All **27/27** historical named mutants must compile
  and fail their own required assertion; setup and compiler failures are not
  kills.
* R251m now checks the saturated per-stage and run-level overflow sums **in
  the live StopRunDevice method**, including propagation of the stage flag;
  the previous exact `dropped += stagingDropped` was superseded by R518.
* R282ao and R32 share a brace-balanced, comment/string-stripped check of
  `PumpOnce`: verdict and fast rebase under the gate, conditional expensive
  growth and notice logging outside it, and post-growth rebase under it.
  This is a conservative structural approximation, **not** a C# compiler,
  general lock proof, thread test, or proof of no data loss.
* The R526 voltage-only cursor wrapper is an exact path/name/kind exemption in
  the public compatibility census. `MsoPhysicalMathProbe` separately
  exercises analog success and math refusal. Other paths/names/kinds are not
  whitelisted; the product's generic-value API did not justify deleting the
  old public API.

The targeted checks report **31/0** with no external snapshot. With the
immutable R526 snapshot path they additionally verify the three actual old
R251m/R282ao/R32 failures, for **34/0**. Controls cover missing/duplicated or
comment-only code, unchecked accounting, missed saturation flag, growth or
logging inside the lock, missing rebases, bypassed growth condition, delayed
notice clear, API-exemption scope, and harmless whitespace. The census rerun
reports **6/6**, not a Windows or board result.

```sh
python3 tools/Round529StaticGuards/test_guards.py
# Optional historical comparison, after extracting the committed R526 tree:
B="$HOME/.cache/ocsfft-lab-tools/r526-snapshot-fresh"
mkdir -p "$B"
git archive ee12b34 | tar -x -C "$B"
python3 tools/Round529StaticGuards/test_guards.py --baseline-root "$B"
```

Use the pinned runtime and fresh Core in the
[build/test playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md),
then invoke `tools/Round476MutationProbe/run_linux.py` with `--dotnet`, `--csc`,
`--runtime-dir`, `--core-dir` and a new external `--out`. The battery registers
both the standalone guard controls and the complete historical mutation step;
the static suite also invokes the controls. Full battery/static results must
be reported separately for their exact immutable snapshot and exit status.
