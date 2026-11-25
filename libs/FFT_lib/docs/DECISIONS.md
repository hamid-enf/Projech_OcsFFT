# Standing decisions

Rulings that shaped the code. They exist so you do not re-litigate a
settled question, and so that when you *do* overturn one you know what
you are overturning. Each says what was decided and why.

If you break one of these, say so explicitly in your round document.
Breaking one silently is the failure mode this file exists to prevent.

---

## About correctness

**D-30 · A documented value is not changed until it is independently
re-derived.** When a test disagrees with the library, derive the
expected answer from first principles *before* touching either side.

**D-29 · An example's input is as suspect as the library.** Six
disagreements in the last two rounds were all caller-side: a
non-Hermitian spectrum, a base-10/base-2 confusion, a 50 m target from
a 7.5 m radar, `float` compared to a `double` literal, an unbalanced
input, a 1 kHz tone weighed against A-weighting (which is 0 dB there).
**Never once was the library wrong.**

**D-46 · A suspiciously round error factor points at the caller.**
Exactly ×0.5, exactly ×2, exactly ×N — that is a convention error, not
a numerical bug. The ×0.5 that looked like an FFT scaling defect was a
spectrum built without conjugate symmetry.

**D-35 · A metric forced to a perfect value by insufficient data must
refuse to report.** Coherence from one frame is 1.0 by construction.
It returns −1.0 and a status until two frames exist. A perfect number
that means nothing is worse than an error.

**D-32 · An unreliable diagnostic refuses, and says what would work.**
`ffta_drive` refuses a 0.41-bin sideband and reports that ≥20.1 s of
capture is required. The caller gets an action, not a shrug.

**D-39 · Report the honest resolution limit beside the requested one.**

**D-31 · A quantity with two incompatible standard definitions ships
both.** Voltage unbalance is 1.45380 % by Fortescue and 1.3356 % by
NEMA for the same input. Both are returned, named by their standard.

## About API shape

**D-36 · Circular-convolution hazards are enforced where sizes are
visible.** Correlation requires `fftSize ≥ 2·length` and returns
`FFTA_ERR_SIZE` otherwise. A wrapped tail is indistinguishable from a
real echo — the error must be impossible, not documented.

**D-37 · The conjugation convention is stated in the header.**
`gxy += conj(X)·Y`. Sign conventions silently mirror a phase result.

**D-33 · An inferable parameter is inferred,** not demanded.

**D-34 · Round-off-negative arguments to `sqrt` are clamped.**

**D-40 · Standards constants are stored at full precision.**
`G = 1.9952623149688795`, `FFTA_PEAK_TO_RMS_DB = 3.0103`.

**D-41 · Detection thresholds are derived from the false-alarm rate,
never tuned.** `alpha = N·(Pfa^(−1/N) − 1)`. The realised rate was
1.35e-03 against 1e-03 requested, identical at noise levels 100×
apart. **Rejected: hardcoded guard bands and tuned magic numbers** —
they work on the test signal and nothing else.

## About memory

**D-47 · The library allocates nothing.** No `malloc` anywhere in
`src/`, verified every run by `measure_memory.sh`. Callers own all
working memory. This is what makes it usable from an ISR and on a part
with no heap.

**D-48 · No mutable globals.** `.bss` is 0 bytes and that is checked.
It is what makes the library re-entrant.

**D-49 · Where a buffer size is not obvious, a function computes it.**
`FFTA_EasyRequiredBytes`, `FFTA_Fft2Bytes`, `FFTA_ZoomWorkComplex`.
`Fft2Bytes` returns 0 on overflow rather than a wrapped small value.

## About verification

**D-45 · A reference map is generated from the source, never hand
written.** A hand-written map goes stale on the next commit and the
next reader cannot tell which half is still true. Hence
`build_library_graph.py` and `measure_memory.sh`.

**D-43 · Sweep an example until it exhibits the phenomenon it
claims.** A demonstration can be numerically correct and demonstrate
nothing: a 200× radar target was found 2/2 by *both* CFAR variants, so
it proved no advantage. Masking only appears with moderate targets.

**D-42 · A refusal is a feature worth demonstrating.** Examples
deliberately trigger the refusal paths.

**D-50 · Unit tests and static analysis are not sufficient.** Neither
caught the two distortion bugs. Only an example exercising the
top-level API did. Every new module ships with a runnable example.

**D-51 · What cannot be verified is stated as unverified.** Host
numbers are labelled host numbers. ARM is labelled never-run (U-1).

## About process

**D-52 · A new `.c` must be added to BOTH source lists in
`firmware/enf/tests/run.sh`.** Dropping one fails silently — the
battery passes because it never compiled the new file. A rebase once
dropped six and nothing complained.

**D-53 · After any rebase, verify the build-list edits survived.**

**D-44 · Commit attribution is part of the deliverable.** Never
`git add -A` over someone else's uncommitted work.

---

## Rejected approaches — do not retry

Each of these was tried or proposed and found wrong.

| Rejected | Why |
|---|---|
| Hardcoded guard bands | work on one signal; `FFTA_WindowEnbwBins` is the honest driver |
| Relative-amplitude DC-leakage gates | scale-dependent |
| Guarding inside a per-sample hot loop | validate at entry |
| Re-applying 1/N on the CMSIS inverse | it already normalises; double scaling |
| Wrapping CWT/CISPR in the easy layer | they need parameters the easy layer hides |
| "DC = bin 0 alone" in THD+N | leakage puts DC in several bins |
| median + 10 dB as the only second-tone gate | fails on crowded spectra |
| per-scale COI filtering before a ridge argmax | removes the ridge |
| linear-in-Hz limit-line interpolation | limit lines are linear in log-f |
| substituting a default for a bad `dtSeconds` | hides caller error |
| comparing an FFT peak bin to an RMS limit | needs the 3.0103 dB term |
| renormalising even-order Chebyshev-I to 0 dB at DC | the ripple offset at DC is correct |
| FFT-based overlap-add in the easy layer | latency the caller did not ask for |
| `amp > 0.0f` as a presence test | noise is always > 0 |
| trusting "largest peak" for cepstrum quefrency | rahmonics outrank the fundamental |
