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

## File formats (schema 1)

```
.enfcap     [7-byte magic "ENFCAP1"][4-byte LE header length]
            [JSON header][payload: float64 little-endian samples]
.enfsession [8-byte magic "ENFSESS1"][4-byte LE header length]
            [JSON header][payload: every channel's float64s,
             captures in order, channels in order]
```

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

* v1 reads `.enfcap` (schema 1) and `.enfsession` (schema 1).
* Unified v2 captures (mixed analog+digital, e.g. `mixed_2ch.enfcap`) are
  the next SDK increment.
* MATLAB lands via the MAT export (roadmap 3.5), not this SDK.
* Large payloads: checksum verification is a sequential pass (seconds for
  very large files) — deliberate: no silent data loss.
