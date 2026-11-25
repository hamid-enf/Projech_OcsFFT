# ENF OcsFFT — Python SDK (v1)

Load the platform's capture files into Python — bit-exact, checksum-verified,
stdlib-only (NumPy optional). "Tests live in Git, diff cleanly, run anywhere."

## Install

Copy `sdk/python/` into your project, or add it to `PYTHONPATH`:

```
set PYTHONPATH=D:\Projech_OcsFFT\sdk\python
```

## Usage

```python
import enf

cap = enf.read_capture("sine_1khz.enfcap")
cap.sample_rate       # 100000.0
cap.samples[25]       # 0.7 — bit-exact float64
cap.duration          # 0.01 s
cap.times()           # [0.0, 1e-5, …] time axis
cap.numpy()           # np.float64 array (needs numpy)
cap.annotations       # {"points": [{"t":…, "label":…}], "regions": […]}

mixed = enf.read_unified("capture.enfcap")   # v1, v2 or segmented v3
la = mixed.group("LA")
la.segment_starts     # sample indices where continuity is unknown

session = enf.read_session("run.enfsession")
session.name, session.app_tag, session.config, session.results
cap0 = session.captures[0]
cap0.label, cap0.sample_rate, cap0.trigger_index, cap0.channel_names
cap0.channel("CH1")   # samples by channel name
```

CLI inspection:

```
python -m enf FILE [FILE …]
```

## File formats

```
.enfcap     [7-byte magic "ENFCAP1"][4-byte LE header length]
            [JSON header][payload: float64 little-endian samples]
.enfsession [8-byte magic "ENFSESS1"][4-byte LE header length]
            [JSON header][payload: every channel's float64s,
             captures in order, channels in order]
```

Unified `.enfcap` v2 holds analog and digital groups. A capture with digital
discontinuities uses v3: analog blocks, digital word blocks, then a
little-endian `uint32` segment-index block per digital group. Each group
has a required integer `segment_count` descriptor. Both the words and seam
indices are covered by the payload checksum. Continuous captures still use
v2. Old readers reject v3 rather than silently joining data across a gap.

A segment start marks unknown continuity; it does **not** give the number
of lost samples or reconstruct elapsed time. The SDK duration and time axes
for such a record describe the compressed stored-sample grid only. Files
written by older versions after discarding their seam metadata cannot recover
that information automatically.

Integrity (identical to the C# engine — Core/Capture/CaptureFile.cs,
SessionFile.cs): the FNV-1a 64 payload checksum is ALWAYS verified;
sample counts must match the payload exactly; any inconsistency raises
`EnfFormatError` / `EnfSchemaError` — never a silent partial read.

## Tests

```
python3 sdk/python/test_reader.py
```

Every golden value is mirrored from the C# `GoldenCorpusTests` — the same
fixtures, the same numbers — plus a corruption battery (bad magic, damaged
payload, wrong schema, count mismatch, truncation) and a byte-level writer
mirror of the container.

## Scope (honest)

* `read_capture` reads analog `.enfcap` v1; `read_unified` reads unified
  v2/v3 and transparently wraps v1. `read_session` reads `.enfsession` v1.
* Segment indices are available as `DigitalGroup.segment_starts`. This
  does not by itself establish event-to-group provenance for matching in a
  mixed or multi-group capture.
* MATLAB lands via the MAT export (roadmap 3.5), not this SDK.
* Large payloads: checksum verification is a sequential pass (seconds for
  very large files) — deliberate: no silent data loss.
