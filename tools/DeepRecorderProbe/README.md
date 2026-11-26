# Deep recorder synthetic probes

`run_linux.py` checks real Core `DeepRecorder` output against independent byte
packing, checksums and checkpoints. It also checks a manually grown,
placeholder-header capture against an immutable snapshot: the same two valid
reads may return 5,630 and 8,192 samples respectively. This is a controlled
fixture, not evidence of what caused a particular Windows result. The forced
GC used by this isolated probe is not performed by the product self-test.

After building the current Core DLL and an Oscilloscope-section runner using
`docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md`, the Linux/CoreCLR 3.1
probe can be run with `--dotnet`, `--csc`, `--runtime-dir`, `--core-dir` and a
new scratch `--out` directory. Set the runtime's OpenSSL path and
`DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` as in the playbook.

`check_recovery_mutation.py` recompiles the actual self-test in scratch. It
shortens only the copied bytes and forces the recorder's underlying stream to
flush before the next open, creating a deterministic cross-open difference.
The same-snapshot control must pass; a mutant restoring the old cross-open
count comparison must fail the named R82 assertion. It accepts `--dotnet`,
`--csc`, `--core-rsp` (the fresh Core compiler response file), `--runner-dir`
(containing `Run.dll`, `Run.runtimeconfig.json`, current Core and Transport,
and `Stub.dll`) and a new scratch `--out`. The response file must refer to the
current checkout and the Core DLL in `runner-dir`.

These are synthetic tests, not WPF/Windows, physical-board, actual crash, or
durability tests. A successful recovered load is explicitly unverified.
