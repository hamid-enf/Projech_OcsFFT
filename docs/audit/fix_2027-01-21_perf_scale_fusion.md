# Perf: row-scale fusion + reciprocal pivot tests in DenseLu.Factor

Date: 2027-01-21 (code), validated by the 01-22 run (see
`user_sweep_analysis_2027-01-22.md`). Follows
`fix_2027-01-21_perf_trusted_setmatrix.md`.

## Mechanism (related points, with verdicts)

`phSub` on 01-21 put Factor at 57–67% of substep time. Inside
`Factor()` two removable O(N²) costs remained:

1. **Separate row-scale scan.** Factor opened with its own
   O(N²) pass computing `scale[r] = max_j |A[r,j]|`. But
   `SetMatrix`/`SetMatrixTrusted` already loop every entry to
   copy it — the row max is free inside that loop.
   **Fix:** setters track the row max and store the INVERSE
   scale `1/max` into the owned `_scale` array, setting
   `_scaleCurrent`. Factor uses it directly; it recomputes only
   when stale (`SetEntry` / `SetComplexBlockMatrix` clear the
   flag). Zero inverse scale ⇔ entirely-zero row — the same
   singular throw as the old `m == 0` check, in the same row
   order, before any pivoting.
2. **Division in the pivot search.** The scaled-pivot test did
   `|A| / scale[r]` per candidate — one division per (k, r)
   pair. With inverse scales it becomes a multiply. The `1e-13`
   singularity threshold semantics are unchanged (multiply by
   reciprocal vs divide differ by <1 ulp; pivot choice can only
   flip on an exact tie, where either row is a valid pivot).
   DenseLuTests check solutions with tolerance, not pivot order.

**Safety point found in review:** elimination swaps `_scale`
entries along with rows, so `_scale` ends a Factor permuted.
Factor therefore invalidates `_scaleCurrent` right after using
it (same pattern as `_luCurrent`): a second `Factor()` without
a fresh setter — NewtonSolver, AcAnalysis, TransientSolver and
other non-PowerLab callers — recomputes scales instead of
reading permuted ones. All `_matrix` writers audited:
`SetMatrix`/`SetMatrixTrusted` fill (flag true),
`SetEntry`/`SetComplexBlockMatrix` clear (flag false),
constructors start false.

## Change

`DenseLu.cs` only: fused row-max in both copy setters,
`_scaleCurrent` flag (set/clear sites above), Factor consumes
inverse scales, pixel-identical singular-row diagnostics.

## Falsifiable prediction

- `FactorCalls` and all solution values unchanged; physics
  bit-identical apart from possible exact-tie pivot flips
  (no tolerance-visible effect).
- phSub Factor a few % lower (one fewer O(N²) scan + divisions
  → multiplies in the search).
- 01-22 partial evidence: factor/substep ≈ 2.85 and per-marced-
  substep cost unchanged within machine noise; no singular-row
  regressions. A clean ×1 run remains the strict check.
