# Stream rate and adversarial index probes

R519 immutable full battery stopped **26/217**, after **25 passes**, because
this lexical rate guard still expected the pre-R518 `+=` form. R520 updates the
anchors to the actual saturation-aware `AddIndexAccounting` calls; the guard
now passes **1/1 + 8/8 negative controls**, index wiring **1/1 + 20/20**, and
R518 ring wiring **1/1 + 10/10**. This targeted rerun does not make the failed
full battery green; 191 R519 stages never ran.

These run the actual Core device tap and a synchronous fake device, not a real
capture, firmware, Windows or WPF. Index tests reject an entire frame whose
nonnegative sample interval cannot have a representable Int64 exclusive end;
rejections are counted per channel and may overlap later gap accounting. Gap
counters saturate *with flags* across reset epochs. Local ring coordinates can
be rebased by whole ring rotations, preserving contents and pending wire-gap
boundaries. These tests do not prove upstream producers or other counters safe.

Compile current Core with the playbook's pinned toolchain first; use new output
directories outside the checkout. `CORE` below must contain the current
`Enf.OcsFFT.Core.dll` and the `OcsFFT.Core.rsp` generated for this exact source
root by `tools/net472_compile_probe.py`:

```sh
T="$HOME/.cache/ocsfft-lab-tools"
CORE="$HOME/sessionwork/ACTUAL-CURRENT-CORE"
O="$(mktemp -d "$HOME/stream-index-repro.XXXXXX")"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$T/sdk/dotnet"; C="$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
R="$T/sdk/shared/Microsoft.NETCore.App/3.1.2"
python3 tools/StreamRateIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$R" --core-dir "$CORE" --out "$O/index" --index-overflow-diagnostic
python3 tools/StreamRateIntegrityProbe/run_linux.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$R" --core-dir "$CORE" --out "$O/rate"
python3 tools/StreamRateIntegrityProbe/check_index_wiring.py
python3 tools/StreamRateIntegrityProbe/run_index_accounting.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$R" --out "$O/scope-accounting"
python3 tools/StreamRateIntegrityProbe/run_index_mutations.py --dotnet "$D" --csc "$C" \
  --runtime-dir "$R" --core-dir "$CORE" --out "$O/mutations"
```

Results for this change: index **13/0**, rate **12/0**, Scope's extracted
accounting helper **4/0**, lexical UI wiring **1/1 plus 14/14 broken controls**,
and **6/6** isolated source mutants detected. The actual Scope auto-trim
handler also passed **60/0** against a fake UI/device, including direct and
pumped index rejection. A first metadata compile inadvertently used an older
Core and failed with missing members; using freshly built Core type-checked the
synthetic app. An initial full static run encountered an exact-occurrence guard
when the new live check used a third `foreach`; it was interrupted, then the
new check was rewritten to read one frozen-array snapshot and that historical
check passed in isolation. The full static result must be taken from a later,
complete run, not the interrupted one. Third-party WPF references are
unauthenticated metadata, not a Windows/WPF build or hardware proof.
