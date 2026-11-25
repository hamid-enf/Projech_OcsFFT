# Capture/session format notes (2026-10-27)

These notes describe the current source, not evidence of Windows or hardware
acceptance. The `.enfcap` magic `ENFCAP1` is seven bytes; the `.enfla`
magic `ENFLAS01` is eight. Each is followed by a four-byte little-endian
JSON-header length, the UTF-8 JSON header, and the payload.
Payload checksums are FNV-1a-64; they detect accidental corruption, not
malicious modification or capture loss.

## Current board profile and storage width

The current STM32 LA exposes only D0..D6 (PH8, PH9, PH11..PH15); PH10 is PWM and Port D is retired. A loaded capture is intersected with that profile for display, trigger, decoding, statistics, selected-lane CSV/VCD and MSO math. This availability rule is **not** a migration that rewrites sample words. LA session `.enfla` preserves raw 16-bit words, saved lane settings and known seam indices where available; the unified Core serializer likewise retains 16-lane group words and seam indices. Future boards require an explicit descriptor; the current descriptor does not define per-group topology for a wider board, so an ambiguous partial-group capture is refused rather than guessed.

**MSO is a derived view, not a lossless `.enfcap` editor.** The file converter conservatively refuses whole captures with known v1 analog gaps/interruption/recovery/provenance, exact unowned v2/v3 gap keys, or any digital segment boundary; it also refuses differing sample rates among the first four displayed analog channels and a first digital group wider than 16 lanes. Valid analog-only and digital-only files still open with generated comparator or monitor traces identified. Other channels/groups may be ignored. Relative timing is assumed, and absence of reported loss is not proof of continuity or raw provenance. Opening while Live or a board capture is in flight is blocked; a failed preflight leaves any previous view in place. A saved `mso/aligned-view` is labelled as derived and may contain synthetic monitor/comparator traces; the current board calibration is not stamped onto older samples.

MSO export requires confirmation for an opened view and writes only a **new** destination through `SaveUnifiedNew` (`FileMode.CreateNew`); it never touches `destination + ".tmp"`. Existing destinations are refused, and an I/O failure may leave a partial new file. The prior `SaveUnified` API still uses its legacy overwrite/temp behavior for other callers. Linux hard/symbolic-link cases were tested, but Windows filesystem aliases remain unverified. New MSO export is refused while Live or a capture is in flight, and whenever the multi-burst attempt marker is nonzero; the marker is not converted into guessed seam indices. The view is rechecked after both modal dialogs. This is conservative and may refuse a partial attempt even when no boundary survives the crop. Earlier flattened exports can still be accepted because their human-readable note is not a gap ledger or replay guard; do not assume those files are continuous. Unit and numerical checks for the bounded MSO file view are described below; other consumers still need separate audit. Keep the original. See [`MSO_FILE_INTEGRITY_2026-10-28.md`](MSO_FILE_INTEGRITY_2026-10-28.md); extracted control-stub tests are not a real WPF test.

**MSO single-shot output span (CAP-M8).** With both streams in one board
attempt, the returned digital word count is projected to the faster grid using
the selected digital rate and the fresh tap rate, with exact binary-double
floor and a bounded output. A cap or smaller available view is disclosed.
This does not replan the initial tap request or change multi-burst, file or
single-source paths; it proves no origin, continuity, provenance or sync.
Details: [`MSO_SINGLE_SHOT_SPAN_2026-10-28.md`](MSO_SINGLE_SHOT_SPAN_2026-10-28.md).

**MSO depth and relative tap request (CAP-M7).** Preview, unit switching,
Live capture and file open validate finite positive values/rates and representable
spans. The relative request is capped using exact declared binary-double ratios;
each snapshot allocation is bounded by ring capacity, with a disclosure. The
initial header and requested LA rate size the request; a fresh tap or actual
LA rate can change without replanning. An extracted synthetic mixed example
showed that `words.Length` also caps the faster common-grid output before the
full digital span in that round; CAP-M8 above addresses only the single-shot output bound, while multi-burst and unavailable history remain open. This does not establish generation, provenance, continuity or sync.
Synthetic evidence and limits: [`MSO_DEPTH_INTEGRITY_2026-10-28.md`](MSO_DEPTH_INTEGRITY_2026-10-28.md).

**MSO Live numeric guard (CAP-M6).** Before publication, Live MSO scans
all samples in the selected Scope Tap snapshot for NaN/infinities, then checks
the aligned view for finiteness and a conservative RMS bound. A refusal keeps
the previous view; finite unused extremes are not rejected solely for their
magnitude. This does not alter file format, prove units, provenance, continuity,
generation or physical sync, or protect other tap consumers. Details:
[`MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md`](MSO_LIVE_NUMERIC_SAFETY_2026-10-28.md).

**MSO Live Scope Tap identity (CAP-M5).** The current hub has two physical
rings; a dense CH1-first prefix of equal-length snapshots is accepted, while
sparse slots, differing lengths and more than four slots are refused without
relabeling. The board path replaces the initial snapshot after its attempt,
including errors; a fresh empty/refused snapshot cannot reuse old samples.
A digital-only view still labels its synthetic monitor traces. Scope-only,
LA-held and mixed tap views disclose unverified timing/continuity. Equal tail
lengths, unchanged RunId/header or a zero loss counter do not prove a shared
generation, rate provenance, physical sync or continuity. The real-ring
synthetic probe also exhibits a new rate header over old samples; correcting
that requires an atomic generation/provenance design. This is not seam-aware
or a Windows/board verdict. [`MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md`](MSO_SCOPE_TAP_INTEGRITY_2026-10-28.md).

**MSO selected analog numerical policy.** The MSO-specific loader validates the types of present `unit` and `probe_scale` descriptors for up to four selected channels; omitted legacy keys still default to V and 1, and the header is not authenticated. Only the effective exact `V` unit is displayed, not `mV`/`A`. Every selected source sample and its actual scaling are checked before crop; non-finite values, scaling overflow and nonzero-to-zero underflow are refused. The aligned output is checked for finiteness and for the conservative magnitude `0.5 * sqrt(double.MaxValue / N)`, where N is the aligned view length; this bounds the existing RMS accumulation but is not a guarantee for all arithmetic. Non-displayed channels are not interpreted numerically. The generic loader and other consumers retain their own policies. Synthetic Live interpolation/comparator regressions do not establish Live input integrity. The shared file/Live alignment now maps binary-double sample-grid indices with exact boundary fallback and refuses an unrepresentable output duration; the earlier `double.Epsilon` fixture is refused. This cannot prove sync or continuity; see [`MSO_TIMEBASE_INTEGRITY_2026-10-28.md`](MSO_TIMEBASE_INTEGRITY_2026-10-28.md).

Legacy `.enfla` data of unknown provenance is retained as received and saved with unknown/displayed provenance; it cannot be recovered as original raw data. Newly chosen display filters can be applied while viewing it, but their post-reload reconstruction is not guaranteed for unknown-provenance input. CSV/VCD are selected-display exports, not lossless substitutes for the original session and not carriers of seam durations.

## `.enfcap` v1 analog: reported gaps and integrity (2026-10-28)

The optional `source_params.gaps` list uses `[retained_index, missing_count]`
pairs in the file's own sample grid. Indices are nondecreasing and in
`[0, sample_count]`; each missing count is positive. Equal indices are
allowed, and an index is **not** advanced by the missing count. Totals and
sums must fit nonnegative signed Int64. An untruncated total must equal the
sum; a truncated total must be at least that sum. A truncated ledger requires
an explicit total and list, including `gaps: []` when no positions were
retained. Nonzero loss or truncation without a list is refused. A legacy file
with no ledger remains readable, but absence is **not proof of continuity**.

Gap indices and missing counts must be JSON integer literals; the total may
also be a decimal integer string. Flags (`gaps_truncated`, `interrupted`)
accept booleans, integer 0/1 or strings `true`/`false`/`0`/`1`, ignoring
case and surrounding string whitespace. Floating literals, **even `1.0`**,
are refused for these fields because a JSON parser can round a fractional
value to an apparent integer. This intentionally tightens compatibility with
nonstandard old files that used floating encodings or inconsistent metadata:
keep the original and resolve such files explicitly; do not silently round,
drop the ledger, or rehash them as clean. No claim is made that every older
nonstandard capture will still open.

V1 `Save` validates before touching its temp/destination, preserves typed-only
loss data and an interrupted flag, and refuses conflicting raw/typed ledgers
or checksum-unverified `Recovered` samples. An ordinal copy canonicalizes
reserved names recognized by a case-insensitive source dictionary; the caller
is not mutated. The 1 MiB header limit is inclusive. If `DeepRecorder`'s
reported gap total would overflow Int64, it refuses that gap and subsequent
appends, and closes the previously accepted prefix as interrupted; it does
not invent a representable count for the refused gap.

C# `Load` verifies the declared payload prefix; a trailing tail is ignored and
marks interruption. `ReadHeader` validates structure and ledger **without
reading or verifying the payload**. The Scope lazy path (>4,000,000 samples)
now reports this for interrupted and ordinary files; full-load interruption
reports the verified payload separately. The Python SDK verifies the whole
payload and requires exact length, so it refuses a trailing checkpoint tail;
it does not implement C#'s opt-in unverified-placeholder recovery. Both SDK
v1 entry points expose typed gaps, total, truncation and interruption, and the
CLI warns that gap duration is not reconstructed. Their time axes still use
only retained samples.

**C# v1/unified bridge is limited, not lossless.** For an unchanged in-memory
single-channel wrapper, `HasV1AnalogOrigin`, `V1Interrupted`, `V1Recovered`,
`V1HasReportedLoss` and `V1Provenance` expose the original v1 state and
`ToAnalog` carries the flags, provenance and an isolated typed copy of the
original validated gap ledger back. The private original ledger is compared
semantically with the current raw `SourceParams` before projection; removing,
adding or changing a gap, total or truncation flag is refused, while equivalent
encodings and unrelated metadata changes are allowed. Create a new wrapper
from an explicitly amended `CaptureData` rather than editing the old wrapper's
gap declaration. A declared ledger without its original sample grid is refused.

When reported loss, one of those flags, or provenance is present, a changed
channel or sample-array identity, changed rate, or added channel/digital group
is refused rather than guessing its owner. Since v2/v3 do not assign v1 gaps
to an analog channel or persist those v1 flags and provenance, `SaveUnified`
refuses a v1 wrapper with any of them before touching the destination; keep
the original v1 file. The original loss indication is sticky. This is not an
atomic snapshot under concurrent mutation: the sample array is still shared,
and in-place sample edits cannot be detected by the identity guard.

Welch rejects a raw/typed mismatch and truncated ledgers rather than crossing
an untrusted seam. Other consumers that use `Analog[0]` directly do not gain
this protection automatically. V2/v3 raw gap metadata is not assigned to an
analog channel by `ToAnalog`; multi-channel ownership/persistence, UI consumers
and same-generation Live snapshots remain open.

**Conservative `FileBackend` replay preflight (CAP-R1).** Before publishing
capabilities/state or frames, it refuses the whole file if v1 reported loss,
interruption/recovery or explicit acquisition provenance is present; if v2/v3
`source_params` contains an exact reserved gap key (`gaps`,
`gaps_total_missing`, `gaps_truncated`) without a defined channel owner; or if
any digital group contains segment boundaries. Even selecting another clean
channel does not bypass this preflight. An empty valid v1 ledger and v3 with
zero boundaries are allowed. `CaptureFile` still reads supported original
files; this refusal does not rewrite or repair them. The strict loader used by
`FileBackend` does not create recovered placeholders; the recovery check is
defensive and was not separately exercised here. This is not seam-aware replay,
does not protect App consumers that read samples directly, and an absent report
does not prove continuity.

The v1 checksum covers payload bytes **only**, not the header. In particular,
removing an entire ledger without changing payload/checksum is undetectable;
FNV is not authentication and neither telemetry nor a clean-looking file
proves physical losslessness. See the synthetic evidence and open issues in
[`CAPTURE_GAP_LEDGER_2026-10-28.md`](CAPTURE_GAP_LEDGER_2026-10-28.md).

## `.enfcap` unified capture

* Schema 1 is the original analog capture; schema 2 is a unified analog and/or
  digital capture. The writer continues to use v2 when no digital group has
  discontinuity boundaries.
* Schema 3 is selected when any digital group has boundaries. Its payload is
  all analog float64 blocks in header order, then all digital uint32 word
  blocks, then one uint32 boundary-index block per digital group (including
  empty blocks). Numeric payload values are little-endian. Every v3 digital
  descriptor requires integer `sample_count` > 0 and integer `segment_count`
  from 0 through `sample_count - 1`; the number of stored indices must match.
* A boundary is a strictly increasing index in `[1, sample_count)`. Its value
  starts a new observed run; it is not a sample to discard and does not encode
  missing samples or elapsed time. Indices are per group and covered, together
  with the sample data, by `payload_checksum`.
* The current C# reader supports v1–v3. The Python SDK's `read_unified`
  supports v1–v3 and exposes `DigitalGroup.segment_starts`; `read_capture`
  remains the v1 analog API. Older readers must reject v3, rather than parse
  the new payload as a continuous v2 capture.

## `.enfla` logic analyzer session

* Schema 1 is the historical session: sample rate, lane count, opaque UI
  config and uint32 words. It carries neither discontinuities nor a guarantee
  that the words were unfiltered. Its unknown provenance cannot be repaired
  after the fact.
* Schema 2 adds required integer `words_count`, `segment_count`, and
  `words_kind` (`unfiltered` or `displayed`). Payload words are followed by
  the uint32 boundary indices, and the checksum covers both. Counts and
  boundaries are checked against the actual payload and sample range.
  Sessions with known original unfiltered words or any boundary use v2; an
  unsegmented document of unknown/displayed origin can still be written as
  v1. Legacy v1 remains readable. Old readers reject v2 instead of silently
  discarding its extra provenance.
* The current LA save/open and auto-resume paths store original words when
  known, restore the record's own rate and boundaries, and apply lane filters
  for display/decode. For v1/unknown or v2 `displayed` data, the original
  samples cannot be recovered; saved filters are not blindly reapplied.
  Saving/opening a session is blocked while Live, a board capture or connection
  is in progress so a previous frozen record is not silently saved instead.
  Closing during Live deliberately does not freeze the ring for auto-resume;
  a prior frozen capture may be the one saved. These UI paths still require a
  real Windows/WPF build and interaction test.

## Important limitations

* **Compressed sample grid:** Neither container can infer the duration of a
  missing run. `sample_count / sample_rate`, plotted positions and SDK time
  axes describe retained samples, not an authoritative wall-clock duration
  across gaps. Old files saved after their boundaries had already been lost
  cannot regain them automatically.
* **CSV/VCD:** Current LA exports contain the displayed (possibly filtered)
  words on a uniform sample grid. They do not preserve discontinuity markers
  or the time missing at a gap; use `.enfla` for the full LA session when
  available. A successful CSV/VCD export is not evidence of continuity.
* **Matcher provenance:** Per-group seam persistence and multi-group file
  round-trips do not establish which group owns each decoded event. The
  matcher only applies its seam protection for the explicitly supported
  single-digital-group/no-analog case; do not rely on it to prevent matches
  across gaps in mixed or multiple digital-group captures.
