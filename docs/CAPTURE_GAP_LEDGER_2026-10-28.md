# Analog v1 gap ledger and interrupted-prefix audit — 2026-10-28

This is bounded progress toward phases 1–4, not their acceptance. The changes
concern synthetic/file replay and metadata; they do not establish that a real
board or transport reports every acquisition loss. Keep SciChart until the
phase gate is actually met.

## Finding and fix

A valid payload checksum could coexist with orphan loss metadata, invalid gap
numbers or an overflowed sum. The v1 saver could discard a typed-only ledger,
drop the interrupted flag, and rehash unverified placeholder data as a clean
capture. A header exactly 1 MiB long was accepted by the format limit but the
header-only path failed to read it. C# and Python did not have the same v1
loss-metadata contract. A case-insensitive C# source dictionary also caused
reserved names to be serialized with casing the JSON reader did not recognize.

`Load`, `ReadHeader`, `Save`, the recorder and both Python SDK v1 entry points
now enforce the contract in [`CAPTURE_FORMATS.md`](CAPTURE_FORMATS.md). The
saver validates before opening a destination/temp file, clones the source
parameters, preserves interrupted prefixes and refuses recovered/unverified
samples. `DeepRecorder` refuses further appends and leaves the accepted prefix
interrupted if the reported total would overflow. Header-only reads still do
not verify payload. A rounded float, including a syntactically integral
`1.0`, is rejected for gap counts and flags: this is an intentional stricter
compatibility boundary for nonstandard old files, not a migration of them.

The Scope used to hide an empty but truncated ledger and claim a lazy-loaded
interrupted payload was checksum-verified. It now exposes the incomplete
ledger and warns **all** lazy opens that payload verification has not happened.
A full load names its verified payload without claiming exactly why the run
ended. The synthetic handler-stub demonstrates that a corrupt large file still
opens on the header-only path, correctly marked unverified; it does not fix or
verify the payload. Real WPF must still be tested.

## V1/unified boundary

An unchanged one-channel C# v1 wrapper now retains interruption, unverified
recovery and acquisition provenance in memory and exposes them via
`HasV1AnalogOrigin`, `V1Interrupted`, `V1Recovered`, `V1HasReportedLoss` and
`V1Provenance`. When any of these loss/integrity facts is present, `ToAnalog`
refuses a changed channel, sample-array identity, rate or single-domain
ownership rather than guessing. Because v2/v3 do not serialize the v1
flags/provenance or assign v1 gaps to an analog channel, `SaveUnified` refuses
such a wrapper before touching the destination. A later raw loss declaration
or malformed gap metadata is rechecked and also blocked, while the original
loss indication is sticky. This is not an atomic snapshot under concurrent
mutation. The shared sample array can still be mutated in place; immutability
is by convention, not enforced or audited by this check.

Gap data is retained **raw** in `SourceParams`, but `ToAnalog` still does not
hydrate the typed ledger. Welch explicitly refuses a raw/typed mismatch;
that guard does not prove that unrelated consumers handle it safely. Unified
v2/v3 have no analog gap owner in their schema. Full typed mapping, safe
multi-channel persistence and a consumer audit remain open; keep the original
v1 capture rather than treating a bridge as lossless. This change does not
invent missing time or per-channel ownership.

The Python v1 wrapper exposes typed v1 gaps and flags, but unlike C# it requires
an exact payload length and does not recover an unverified pre-checkpoint
placeholder. The C# loader may verify only the declared prefix and flag an
extra tail as interruption. The cross-language header oracle uses exact-length
fixtures and does not assert equivalence for trailing tails or recovery.

## Evidence and reproducibility

The first meaningful gap test was red (222 passed / 20 failed); the additional
interruption/header test was red (245/3). The comparer and one-MiB boundary
were separately red before their fixes. The actual extracted Scope handler
with fake controls was red **3/5** and green **8/0** after the display fix;
this is not a WPF build. The added v1 integrity bridge test was red **258/5**
before the state-preserving bridge and preflight refusal. A further test of
v1 gap ownership was red **265/2** before SaveUnified and multi-channel
projection were also guarded for a reported v1 loss; subsequent in-place raw
metadata changes were red **270/2** before the preflight was rechecked.

`tools/CaptureGapProbe/` contains a seven-file C# generator, a Python SDK
verifier, an independent 1,440-header parity oracle and an extracted-method
Scope stub. It can also generate three optional large synthetic lazy-open
fixtures under a new temp path; one is deliberately payload-corrupted. See its
[README](../tools/CaptureGapProbe/README.md). The oracle compares C# Load,
ReadHeader and LoadUnified with both Python entry points using valid payload
hashes, but only for the enumerated single-analog v1 headers. The final
capture subset was **272/0**, Python SDK **29/29**, parity **1440/1440**,
fixture verification **7/7**, extracted handler **8/8**, selected static
mutations **20/20** and the independent two-process static runner **474/474**
(the sequential CLI was not rerun). The broader synthetic Core run was
**3647/2**, exit 1,
with two Windows-path-dependent failures and TCP omitted. These do not validate
hardware, all historical files, WPF or unrelated consumers. See the runtime,
compiler and coverage details in [`SESSION_LOG.md`](SESSION_LOG.md).

## Open limits

- FNV-1a covers only payload, not JSON header. A whole ledger or flag can be
  removed while the payload checksum stays valid. Even a protected payload is
  not proof that the source reported all losses, and FNV is not authentication.
- An absent ledger or absent interrupted flag is not proof of continuity. Time
  axes, duration and plotted positions use the retained grid; missing elapsed
  time is not reconstructed. CSV/VCD and MSO derived views have additional
  limitations in `CAPTURE_FORMATS.md`.
- The lazy Scope path intentionally does not hash the full payload. Unverified
  data can therefore be displayed with the warning. Immutable/same-generation
  live snapshot identity, raw/typed bridge ownership for multi-channel data,
  every affected consumer, real Windows/WPF and board testing remain open.
- The interactive card `CAP-G1` is queued in `TEST_QUEUE.md`, not already
  passed. Existing general user feedback is not a per-card or hardware report.
