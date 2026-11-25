> **Latest bounded update, CAP-M9..M13:** the single-shot request is replanned, observed feed epochs and channel-end checks protect MSO, triggered snapshots stop at their latest window, and mixed multi-burst is refused. These checks are not producer tokens, atomic multi-channel capture, physical sync or proof of completeness. Current card and detailed results: [`TEST_QUEUE.md`](TEST_QUEUE.md) / [`MSO_FRESH_EPOCH_BURSTS_2026-10-28.md`](MSO_FRESH_EPOCH_BURSTS_2026-10-28.md). The older follow-ups below describe their historical snapshots.

# Analog v1 gap ledger and interrupted-prefix audit — 2026-10-28

This is bounded progress toward phases 1–4, not their acceptance. The changes
concern synthetic/file replay and metadata; they do not establish that a real
board or transport reports every acquisition loss. Keep SciChart until the
phase gate is actually met.

## CAP-M8 follow-up: bounded single-shot MSO output span

The relative mixed grid now uses the returned word count and selected rates
for a single board attempt, with exact floor, capped output and a short-view
warning. Synthetic Capture **945/0** with 41 M8 checks and fake handler
**115/0** do not validate Windows/WPF or a board. The earlier tap request is
not replanned; multiburst, acquisition generation, provenance, seams and
physical sync remain open. The then-current test was CAP-M8; current card [`TEST_QUEUE.md`](TEST_QUEUE.md); details
[`MSO_SINGLE_SHOT_SPAN_2026-10-28.md`](MSO_SINGLE_SHOT_SPAN_2026-10-28.md).

## CAP-M7 follow-up: bounded MSO depth and tap request

MSO now validates depth/rate and representable duration, retains count through
unit changes, caps the exact relative tap count and bounds each snapshot buffer
by ring capacity. Synthetic Capture **904/0**, fake window **84/0**, fake file
**69/0** and actual hub with synthetic feeds **31/0** are not Windows/WPF or
board evidence. `tapAsk` uses the initial header, not an atomic fresh-generation
contract. Rate/provenance, seam handling and physical synchronization remain
open. Historical test [`CAP-M7`](TEST_QUEUE.md); details
[`MSO_DEPTH_INTEGRITY_2026-10-28.md`](MSO_DEPTH_INTEGRITY_2026-10-28.md).

## CAP-M6 follow-up: bounded Live MSO numeric checks

The selected Scope Tap snapshot is checked for non-finite samples before crop;
aligned output must be finite and within a conservative RMS bound before the
old view is replaced. Synthetic Capture **706/0**, fake-window **61/0** and
real hub with synthetic feeds **23/0** are not WPF, Windows or board acceptance.
This neither fixes the rate/provenance race nor makes seams visible. Historical
test [`CAP-M6`](TEST_QUEUE.md); details
[`MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md`](MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md).

## CAP-M5 follow-up: bounded Scope Tap slot identity

The current hub has two physical analog rings. MSO now refuses sparse or
unequal snapshot rows and refreshes after a board attempt even on errors; a
fresh empty/refused tap cannot silently revive the initial rows. Synthetic
Capture **626/0**, extracted fake-control handlers **42/0** and actual hub
rings with synthetic feeds **13/0** are not WPF, Windows or board acceptance.
Equal lengths are not generation or sync proof; a header rate can change over
old ring samples. The historical test is [`CAP-M5`](TEST_QUEUE.md); details
[`MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md`](MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md).

## CAP-M4 follow-up: bounded MSO time grid

Equal-rate samples now keep their indices, unequal binary-double rates use a
rational cursor with exact boundary fallback, and unrepresentable output durations
are refused. The file handler chooses depth using the faster displayed rate.
Synthetic Capture **600/0** with 54 CAP-M4 checks and fake-window handlers
**65/0** are not Windows/WPF/board validation; actual sync, reported/unreported
seams, physical origin and Live atomic snapshotting remain open. Details:
[`MSO_TIMEBASE_INTEGRITY_2026-10-28.md`](MSO_TIMEBASE_INTEGRITY_2026-10-28.md);
the historical one-command test is [`CAP-M4`](TEST_QUEUE.md).

## CAP-M3 follow-up: bounded MSO numerical checks

The MSO file path validates selected descriptor types, exact effective V units,
source/scaled finiteness and zero-underflow, and a conservative aligned RMS
magnitude bound. Missing legacy descriptors still default to V/1; unselected
channels, other consumers and Live input integrity are not covered. Synthetic
Capture **546/0** with 84 CAP-M3 checks and 162 skipped cases and fake-window
handlers **62/0** are not Windows/WPF/board evidence. The former extreme-rate fixture is now refused by CAP-M4 for
an unrepresentable duration; see [`MSO_FILE_NUMERIC_SAFETY_2026-10-28.md`](MSO_FILE_NUMERIC_SAFETY_2026-10-28.md).
The historical CAP-M3 test is in [`TEST_QUEUE.md`](TEST_QUEUE.md).

## CAP-M2 follow-up: conservative MSO export refusal

New aligned MSO export is blocked for a nonzero multi-burst attempt marker,
active Live or an in-flight capture; identity and state are rechecked after
modal dialogs. The marker is not a reliable post-alignment seam index, and no
boundary or missing duration is inferred. Synthetic capture **462/0** (66
CAP-M2 checks, 162 cases skipped) and fake-window handlers **54/0** are not
Windows/WPF/board validation. The previous handler was **33/21** under the
same fake controls. An old-handler fixture confirmed that flattened legacy
exports can still be accepted despite a warning in `Notes`; the note is not a
machine ledger. Previous test and details: [`TEST_QUEUE.md`](TEST_QUEUE.md),
[`MSO_LIVE_EXPORT_SAFETY_2026-10-28.md`](MSO_LIVE_EXPORT_SAFETY_2026-10-28.md).

## CAP-M1 follow-up: conservative MSO file refusal

MSO now preflights whole-file known integrity before creating an aligned,
possibly cropped/resampled view. It refuses known v1 loss/interruption/provenance,
unowned v2/v3 gap keys and every digital-group boundary; it permits supported
analog-only and digital-only captures, rejects differing displayed analog rates
and refuses a first digital group wider than 16 lanes. The export requires a new
destination and does not stamp current board calibration on old samples. This
is not seam-aware analysis, Live same-generation snapshotting or proof of lossless
capture. Synthetic capture **396/0** (47 checks, 162 cases skipped), extracted
handler stubs **24/0** and net472 non-WPF compilation are not Windows/WPF or
board acceptance. Unit/non-finite-data handling and Live same-generation
snapshots remain open. CAP-M2 above blocks new multi-burst export; the earlier
`CAP-M1` Windows test in [`TEST_QUEUE.md`](TEST_QUEUE.md) was not reported.
Details: [`MSO_FILE_INTEGRITY_2026-10-28.md`](MSO_FILE_INTEGRITY_2026-10-28.md).

## CAP-A1 follow-up: conservative direct-analysis refusal

`EyeJitterWindow` and `MeasurementSuiteWindow` now call `DirectAnalysisIntegrity`
after the strict loader and before publishing file data. It refuses known v1
loss, interruption/recovery or any recorded v1 provenance (including RAW),
exact unowned v2/v3 gap keys and nonempty digital segment lists anywhere in
the file. This deliberately refuses some analog-only uses when a digital group
has a seam; it is not channel-aware or seam-aware analysis. Clean v1/v2 and
v3 without boundaries remain eligible, with a visible unverified-continuity
and provenance label. An accepted file is not evidence of lossless acquisition.
Eye uses a separate file slot and invalidates it on a failed open; Measurement
retains the previous valid source on preflight failure and states so. A later
render failure is reported as potentially incomplete, not as a retained source.

The extracted actual handlers with fake controls reproduced **6 passed / 22
failed** on the prior code and passed **38/0** afterwards. The synthetic capture
section was **349/0** (162 other cases skipped), including 33 CAP-A1 checks;
selected Core, handler and static mutations were detected **12/12**, **10/10**
and **12/12**, respectively. The sequential static CLI passed **476/476**; the
CAP-A1 pin check was strengthened after it began and rerun separately. Four
existing golden capture files remained accepted with unchanged SHA-256 hashes;
this is a limited corpus, not hardware validation. Direct Roslyn net472
compilation of non-WPF projects, the focused runner and fake-window harness is
not Windows MSBuild,
WPF execution or board testing. The Windows `CAP-A1` command in the test queue
has not yet been reported. At that point MSO lacked the v1 analog-gap guard;
CAP-M1 above adds conservative refusal. Live and same-generation snapshots
remain open, and the header is not checksummed.
The public arrays and metadata remain mutable, so this guard is not an atomic
snapshot and cannot prove unreported losses absent.

## CAP-R1 follow-up: conservative replay refusal

The previously reproduced silent replay below is now blocked at
`FileBackend.Open`, before state/capabilities or frames are published. The
whole file is refused for v1 reported loss, interruption/recovery or explicit
provenance; exact unowned v2/v3 gap keys; or any nonempty digital segment
boundary list. The original is preserved and can still be read through the
capture API. Clean v1/v2 and v3 without boundaries remain replayable, including
16-lane software words. A valid empty v1 ledger is allowed. This is not a
seam-aware replay implementation, not a claim that reported metadata is
complete, and not a fix for direct consumers such as MSO, Eye and Measurement.

The expanded synthetic capture section was **297/19** on the old backend and
**316/0** on the guarded version (162 unrelated cases skipped, 25 CAP-R1
assertions). Ten selected runtime and thirteen static mutants were detected.
An independent pass over 13 existing synthetic/golden files gave **38/38**
assertions with unchanged hashes. Separately, three existing device border,
bridge and pump cases were selected in a scratch-filtered synthetic runner:
**88/0** with 172 other cases skipped, including TCP. Python SDK was **29/29**;
all **475/475** static checks passed in an independent two-process runner
(the sequential CLI was not rerun). The defensive recovery branch is present,
but the strict file loader used by `FileBackend.Open` does not produce
recovered placeholders, so that branch was not independently exercised. The focused
runner fails closed when tests are skipped or the guard is removed; on the
synthetic runtime it returned `CAP-R1 PASS`. Direct compilation against
net472 references is not Windows MSBuild or execution. `CAP-R1` in the test
queue is the one-command Windows follow-up and has not yet been reported.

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

The follow-up `CAP-G2` work snapshots the validated v1 gap entries, total and
truncation flag privately on wrapping, then rechecks current raw metadata and
returns a fresh typed gap array from `ToAnalog`. Removing or changing the
original ledger, including a later-added loss, is refused; semantically equal
encodings and unrelated metadata edits are allowed. A declared ledger with no
sample grid is refused. Welch now sees and splits known interior v1 seams on
this explicit one-channel round-trip, and still refuses truncated ledgers or
raw/typed disagreement. Unified v2/v3 have no analog gap owner in their
schema; `ToAnalog` does not guess one. Safe multi-channel persistence and a
consumer audit remain open; keep the original v1 capture. No missing elapsed
time or per-channel ownership is invented.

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
hashes, but only for the enumerated single-analog v1 headers. In the previous
round, the capture subset was **272/0**, Python SDK **29/29**, parity **1440/1440**,
fixture verification **7/7**, extracted handler **8/8**, selected static
mutations **20/20** and the independent two-process static runner **474/474**
(the sequential CLI was not rerun). The broader synthetic Core run was
**3647/2**, exit 1,
with two Windows-path-dependent failures and TCP omitted. These do not validate
hardware, all historical files, WPF or unrelated consumers. See the runtime,
compiler and coverage details in [`SESSION_LOG.md`](SESSION_LOG.md).

## Follow-up evidence and consumer audit — CAP-G2

Against the previous `179508c` bridge, the expanded self-test was red
**272/19**: removing the entire original raw ledger or changing it could yield
an apparently clean or inconsistent projection. With the single-v1 snapshot
and semantic recheck, the final capture subset was **291/0** (161 other Core
cases skipped). Ten selected runtime mutants plus the unmodified previous
bridge were all detected **11/11**; two mutants surfaced as an uncaught
self-test-case error rather than a named assertion. Fourteen selected static
mutants were also detected. The updated scanner compares `ToAnalog` gap
entries, total and truncation as well as Load/ReadHeader; the independent
C#/Python oracle was **1440/1440** (240 valid, 1200 refused), and seven real
C# fixture files passed both Python APIs. FFT subset **661/0** (149 skipped),
Python SDK with NumPy **29/29**, and four non-WPF net472 targets compiled
(265/15/4/1 sources); none is a Windows/WPF or hardware result. The broad
Linux synthetic runner omitted TCP and ended **3666/2**, exit 1, on two
Windows-path-specific HTML report/notebook tests. The native FFTA section was
unavailable/skipped, and the synthetic compile excluded Framework-only
ScriptHost. The independent two-process static run passed **474/474** with
local numerical dependencies and the project tools import path; the sequential
CLI was not rerun.

Source inspection in the earlier CAP-G2 baseline, not a WPF/device test, found
that consumers could bypass `ToAnalog`: `FileBackend.RunReplay` sends
`DeviceFrame` slices without carrying v1 analog gaps or v3 digital
`SegmentStarts`; `EyeJitterWindow` and `MeasurementSuiteWindow` read
`Analog[0]` directly; and the MSO open warning at that stage
checked digital segment arrays, not the v1 analog loss flag. Thus a
successful bridge/PSD test is **not** a guarantee for replay, eye analysis,
measurement or MSO correlation. Do not infer a seam from frame length or split
positions. CAP-R1, CAP-A1 and CAP-M1 subsequently added the conservative
refusals described above; seam-aware handling still needs work.

A separate synthetic replay audit reproduced the first issue rather than
merely inferring it: two eight-sample v1 files differing only by a known gap
at index 3 (five missing) produced identical single replay frames, and the
`DeviceStreamSource` gap counter remained zero. Two eight-word digital files,
one with v3 `SegmentStarts=[3]` and one without, also produced identical
single replay frames. This was a **known baseline integrity failure**, not a
passing product test; CAP-R1 now refuses these cases, not seam-aware playback.
The precise missing duration of the v3 seam must not be invented.

The checkout verifier previously suggested a destructive reset to a historical
branch on a stale tree. Its stale-path output now asks only to inspect the
current branch and local changes; it never executes git updates. Separately,
the R166 static triage fixture used a fixed `tools/_triage_fixture.log`, which
could overwrite and delete a pre-existing file; it now uses its own unique
temporary directory. `tools/test_verification_safety.py` was red **1/2** before
the scratch fix and green **2/2** after it, on an isolated copied tree. The
real stale-path fixture and R168 guard also pass with safe advice.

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
- The user gave only general feedback on the earlier CAP/S1P instructions;
  it is not a per-card or hardware report. The focused `CAP-R1` Windows
  command was not reported; at that point `CAP-A1` was the short current test. Earlier
  long cards are not repeated by default.
