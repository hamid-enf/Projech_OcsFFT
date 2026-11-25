# Strict fuzz of the report's digital twin (scratch only)

This reproduces the **audited ZIP's host C twin**, not `firmware/enf`, the PC
product's decoder, an actual wire protocol, or a connected board. The original
ZIP is never edited. `package_audit` verifies all inner manifests/CRCs; a new
caller-supplied scratch directory receives extracted source and generated files.

```sh
python3 tools/TwinStrictFuzzProbe/test_controls.py
python3 tools/TwinStrictFuzzProbe/run_linux.py --work "$HOME/sessionwork/NEW-TWIN-RUN"
```

Use a new, nonexistent output path outside the checkout. Requires GCC, Python
3, ASan and UBSan. The runner first compiles the **unmodified** twin with its
original strict flags; on the local GCC it fails on exactly two `sign-compare`
errors. It accepts only those two known diagnostics if the original fails.
It then changes only two byte-complement comparisons in a scratch copy and
instruments only the fuzzer. The comparison change is exhaustively equivalent
for all **65,536 byte pairs**; each of two wrong-operator mutations is caught.
This strict patched build/test is not presented as a successful original build.

Instrumentation exposed a further issue in the original fuzzer: with its
fixed-seed LCG, 1000 generated streams exercised traffic modes **0/488/0/512**;
modes 0 and 2 were absent. The scratch fuzzer now uses a deterministic
xorshift32 instead. It records traffic modes, extracted edges, all four SPI
modes, all eight input lane positions, both CS polarities and widths 1–32;
missing a bucket makes the default run fail. This is test-input coverage, not
proof of valid wiring, independent cases or protocol conformance.

One local run on 1000 changed-RNG streams counted **15,460,069 sample words**,
**7,746,677 extracted edge records**, traffic modes **233/217/269/281**, SPI
modes **244/245/272/239**, lane masks `ff/ff/ff/ff`, CS mask `3` and width mask
`ffffffff`. It took **15.28 s** including patched compilation, golden vectors
and wire verification (~60.7 million sample words/minute): twin **27/0** and
wire **26/0**. Sample words in a stream are correlated; this is *not* 15 million
independent fuzz cases, and the rate is not MCU throughput or a universal CI
performance guarantee. The random generator and its 1000 streams are only one
seed/configuration; future experiments should expand them.

The runner is an executable CI entry point, but **no GitHub Actions workflow is
installed or observed**: this session's Actions API returned HTTP 403. CI green
and the broader interpretation of the report's ≥10^7 random inputs/min remain
open. The sample and per-minute thresholds can be changed explicitly with
`--min-samples` and `--min-per-minute`; lowered thresholds are diagnostic only.
`--work` retains `original-build.log` and `patched-build-run.log` for audit.
