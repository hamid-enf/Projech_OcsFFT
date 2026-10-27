# Capture/session format notes (2026-10-27)

These notes describe the current source, not evidence of Windows or hardware
acceptance. The `.enfcap` magic `ENFCAP1` is seven bytes; the `.enfla`
magic `ENFLAS01` is eight. Each is followed by a four-byte little-endian
JSON-header length, the UTF-8 JSON header, and the payload.
Payload checksums are FNV-1a-64; they detect accidental corruption, not
malicious modification or capture loss.

## Current board profile and storage width

The current STM32 LA exposes only D0..D6 (PH8, PH9, PH11..PH15); PH10 is PWM and Port D is retired. A loaded capture is intersected with that profile for display, trigger, decoding, statistics, selected-lane CSV/VCD and MSO math. This availability rule is **not** a migration that rewrites sample words. LA session `.enfla` preserves raw 16-bit words, saved lane settings and known seam indices where available; the unified Core serializer likewise retains 16-lane group words and seam indices. Future boards require an explicit descriptor; the current descriptor does not define per-group topology for a wider board, so an ambiguous partial-group capture is refused rather than guessed.

**MSO is a derived view, not a lossless `.enfcap` editor.** Opening aligns/crops or resamples the first digital group and may ignore other groups; chart/math do not represent recorded seam indices. Export saves the aligned view, not all source groups, events, metadata or seam markers. To protect data, the open source path cannot be overwritten by that export and a warning requires confirmation; new multiburst captures also warn that their aligned export loses seam markers. Keep the original file. Normalized path comparison protects the ordinary same-path case, not every possible filesystem alias. Extracted control-stub tests are not a real WPF test.

Legacy `.enfla` data of unknown provenance is retained as received and saved with unknown/displayed provenance; it cannot be recovered as original raw data. Newly chosen display filters can be applied while viewing it, but their post-reload reconstruction is not guaranteed for unknown-provenance input. CSV/VCD are selected-display exports, not lossless substitutes for the original session and not carriers of seam durations.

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
