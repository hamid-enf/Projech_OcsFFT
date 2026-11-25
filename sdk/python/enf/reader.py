"""ENF OcsFFT file readers — the Python SDK core (v1).

Reads the platform's capture files bit-exactly, with the SAME strict
integrity rules as the C# engine (Core/Capture/CaptureFile.cs and
SessionFile.cs):

  .enfcap   [7-byte magic "ENFCAP1"][4-byte LE header length][JSON header]
            [payload: float64 little-endian samples]
  .enfsession [8-byte magic "ENFSESS1"][4-byte LE header length][JSON header]
            [payload: every channel's float64s, captures in order,
             channels in order]

Every inconsistency raises (EnfFormatError / EnfSchemaError) — never a
silent partial read. The payload checksum (FNV-1a 64) is ALWAYS verified.

Stdlib only; numpy is optional (Capture.numpy() / time_axis()).
"""

from __future__ import annotations

import json
import math
import struct
from datetime import datetime

__all__ = [
    "EnfError", "EnfFormatError", "EnfSchemaError",
    "Capture", "AnalogChannel", "DigitalGroup", "CaptureEvent", "UnifiedCapture",
    "Session", "SessionCapture", "SessionResult",
    "read_capture", "read_unified", "read_session",
]

CAPTURE_MAGIC = b"ENFCAP1"     # 7 bytes — v1 analog, v2/v3 unified
SESSION_MAGIC = b"ENFSESS1"    # 8 bytes — schema 1
SCHEMA_VERSION = 1
UNIFIED_SCHEMA_VERSION = 2
SEGMENTED_UNIFIED_SCHEMA_VERSION = 3
MAX_SAMPLES = 50_000_000       # the documented 400 MB v1 payload ceiling
MAX_UNIFIED_PAYLOAD_BYTES = 1024 * 1024 * 1024  # 1 GiB v2 payload ceiling
HEADER_MAX_BYTES = 1024 * 1024

_FNV_OFFSET = 0xCBF29CE484222325
_FNV_PRIME = 0x100000001B3
_MASK64 = 0xFFFFFFFFFFFFFFFF


class EnfError(Exception):
    """Base class of every SDK refusal."""


class EnfFormatError(EnfError):
    """The file is corrupt, damaged or not an ENF file at all."""


class EnfSchemaError(EnfError):
    """The file uses a schema version this SDK does not read."""


def _fnv1a64_hex(data: bytes) -> str:
    """FNV-1a 64 over the payload, uppercase 16 hex digits (the C# form)."""
    h = _FNV_OFFSET
    for byte in data:
        h = ((h ^ byte) * _FNV_PRIME) & _MASK64
    return "%016X" % h


def _split_container(raw: bytes, magic: bytes, kind: str):
    """[magic][4-byte LE header length][JSON header][payload] — strict."""
    header_offset = len(magic) + 4
    if len(raw) < header_offset:
        raise EnfFormatError(kind + ": file too small for header")
    if not raw.startswith(magic):
        raise EnfFormatError(kind + ": bad magic")
    header_length = struct.unpack_from("<i", raw, len(magic))[0]
    if header_length <= 0 or header_length > HEADER_MAX_BYTES:
        raise EnfFormatError(
            kind + ": implausible header length: %d" % header_length)
    payload = raw[header_offset + header_length:]
    if len(payload) % 8 != 0:
        raise EnfFormatError(kind + ": payload length is not a multiple of 8")
    if len(payload) // 8 > MAX_SAMPLES:
        raise EnfFormatError(kind + ": sample count exceeds ceiling")
    try:
        header = json.loads(
            raw[header_offset:header_offset + header_length].decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as ex:
        raise EnfFormatError(kind + ": header is not valid JSON: %s" % ex)
    if not isinstance(header, dict):
        raise EnfFormatError(kind + ": header is not a JSON object")
    return header, payload


def _verify_common(header: dict, payload: bytes, kind: str) -> None:
    if header.get("schema_version") != SCHEMA_VERSION:
        raise EnfSchemaError(
            "%s: unsupported schema version: %r (this SDK reads v%d)"
            % (kind, header.get("schema_version"), SCHEMA_VERSION))
    if header.get("checksum_fn") != "fnv1a64":
        raise EnfFormatError(
            kind + ": unknown checksum function: %r" % header.get("checksum_fn"))
    stored = header.get("payload_checksum", "")
    if not isinstance(stored, str) or not stored:
        raise EnfFormatError(kind + ": checksum declaration missing")
    if _fnv1a64_hex(payload) != stored.upper():
        raise EnfFormatError(kind + ": payload checksum mismatch — file is damaged")


def _parse_timestamp(text):
    """ISO-8601 round-trip ('o') timestamps; None when unknown (honest)."""
    if not isinstance(text, str) or not text:
        return None
    try:
        return datetime.fromisoformat(text.replace("Z", "+00:00"))
    except ValueError:
        return None


class Capture:
    """One schema-1 analog capture; time axes use retained samples only.

    Gaps are reported (file index, missing count) pairs, not evidence that
    unreported losses never occurred. The header itself is not checksummed.
    """

    def __init__(self, sample_rate, samples, created_utc, source_type,
                 source_params, schema_version, annotations, gaps=(),
                 gaps_total_missing=0, gaps_truncated=False, interrupted=False):
        self.sample_rate = float(sample_rate)
        self.samples = samples                 # list[float]
        self.created_utc = created_utc         # datetime | None
        self.source_type = source_type         # str
        self.source_params = source_params     # dict
        self.schema_version = schema_version   # int
        self.annotations = annotations         # dict | None ({points, regions})
        self.gaps = tuple(gaps)                # retained-grid (index, missing) pairs
        self.gaps_total_missing = gaps_total_missing
        self.gaps_truncated = gaps_truncated
        self.interrupted = interrupted         # absent flag is not proof of completion

    def __len__(self):
        return len(self.samples)

    @property
    def duration(self):
        """Capture length in seconds."""
        return len(self.samples) / self.sample_rate

    def times(self):
        """The per-sample time axis (seconds) as a plain list."""
        step = 1.0 / self.sample_rate
        return [i * step for i in range(len(self.samples))]

    def numpy(self):
        """The samples as a NumPy float64 array (requires numpy)."""
        import numpy as np
        return np.asarray(self.samples, dtype=np.float64)

    def time_axis(self):
        """The time axis as a NumPy array (requires numpy)."""
        import numpy as np
        return np.arange(len(self.samples), dtype=np.float64) / self.sample_rate

    def __repr__(self):
        return "Capture(rate=%g Hz, %d samples, source=%r)" % (
            self.sample_rate, len(self.samples), self.source_type)


def _gap_integer(value, name):
    """An Int64 JSON integer, never a rounded floating-point encoding."""
    if isinstance(value, bool):
        raise EnfFormatError(".enfcap: %s must be an integer" % name)
    if isinstance(value, int) and -(2 ** 63) <= value <= 2 ** 63 - 1:
        return value
    raise EnfFormatError(".enfcap: %s must be an Int64 JSON integer" % name)


def _metadata_flag(value, name):
    if isinstance(value, bool):
        return value
    if isinstance(value, str):
        text = value.strip().lower()
        if text in ("true", "1"):
            return True
        if text in ("false", "0"):
            return False
    elif isinstance(value, int):
        if value == 0:
            return False
        if value == 1:
            return True
    raise EnfFormatError(".enfcap: %s must be true or false" % name)


def _validate_analog_gaps(source, sample_count):
    """Check the v1 retained-grid ledger without inventing missing seams."""
    has_total = "gaps_total_missing" in source
    total = 0
    if has_total:
        value = source["gaps_total_missing"]
        if isinstance(value, str):
            text = value.strip()
            digits = text[1:] if text.startswith(("+", "-")) else text
            if not digits or any(ch < "0" or ch > "9" for ch in digits):
                raise EnfFormatError(".enfcap: gaps_total_missing must be an integer")
            try:
                value = int(text)
            except ValueError:
                raise EnfFormatError(".enfcap: gaps_total_missing is outside Int64")
        total = _gap_integer(value, "gaps_total_missing")
        if total < 0:
            raise EnfFormatError(".enfcap: gaps_total_missing must be nonnegative")
    truncated = (_metadata_flag(source["gaps_truncated"], "gaps_truncated")
                 if "gaps_truncated" in source else False)
    if truncated and not has_total:
        raise EnfFormatError(".enfcap: a truncated gap ledger requires gaps_total_missing")

    gaps = source.get("gaps")
    if gaps is None:
        if total != 0 or truncated:
            raise EnfFormatError(".enfcap: gap loss metadata is present without a gap list")
        return (), total, truncated
    if not isinstance(gaps, list):
        raise EnfFormatError(".enfcap: gaps must be a list of [index, missing] pairs")
    previous, kept, normalized = -1, 0, []
    for pair in gaps:
        if not isinstance(pair, list) or len(pair) != 2:
            raise EnfFormatError(".enfcap: gap entry must be an [index, missing] pair")
        index = _gap_integer(pair[0], "gap index")
        missing = _gap_integer(pair[1], "gap missing")
        if index < 0 or index > sample_count or index < previous or missing <= 0:
            raise EnfFormatError(".enfcap: invalid gap index, order, or missing count")
        if missing > (2 ** 63 - 1) - kept:
            raise EnfFormatError(".enfcap: gap missing counts overflow Int64")
        previous, kept = index, kept + missing
        normalized.append((index, missing))
    if (not truncated and total != kept) or (truncated and total < kept):
        raise EnfFormatError(".enfcap: gaps_total_missing disagrees with the ledger")
    return tuple(normalized), total, truncated


def read_capture(path) -> Capture:
    """Load a .enfcap file (schema 1) — payload-checksummed; header is not hashed."""
    with open(path, "rb") as handle:
        raw = handle.read()
    header, payload = _split_container(raw, CAPTURE_MAGIC, ".enfcap")
    _verify_common(header, payload, ".enfcap")

    sample_count = len(payload) // 8
    stored_count = header.get("sample_count", -1)
    if stored_count != sample_count:
        raise EnfFormatError(
            ".enfcap: sample_count mismatch: header says %r, file holds %d"
            % (stored_count, sample_count))
    sample_rate = header.get("sample_rate", 0)
    if not isinstance(sample_rate, (int, float)) or not sample_rate > 0:
        raise EnfFormatError(".enfcap: missing or invalid sample_rate")

    source = header.get("source_params")
    if source is None:
        source = {}
    if not isinstance(source, dict):
        raise EnfFormatError(".enfcap: source_params must be an object")
    gaps, total_missing, truncated = _validate_analog_gaps(source, sample_count)
    interrupted = _metadata_flag(header["interrupted"], "interrupted") if "interrupted" in header else False
    samples = list(struct.unpack("<%dd" % sample_count, payload))
    return Capture(
        sample_rate=sample_rate,
        samples=samples,
        created_utc=_parse_timestamp(header.get("created_utc", "")),
        source_type=header.get("source_type", "") or "",
        source_params=source,
        schema_version=header["schema_version"],
        annotations=header.get("annotations"),
        gaps=gaps,
        gaps_total_missing=total_missing,
        gaps_truncated=truncated,
        interrupted=interrupted,
    )


class AnalogChannel:
    """One analog channel inside a schema-2 UnifiedCapture (.enfcap v2)."""

    def __init__(self, name, samples, sample_rate, probe_scale=1.0, unit="V"):
        self.name = str(name)
        self.samples = samples
        self.sample_rate = float(sample_rate)
        self.probe_scale = float(probe_scale)
        self.unit = str(unit)

    def __len__(self):
        return len(self.samples)

    @property
    def duration(self):
        return len(self.samples) / self.sample_rate if self.sample_rate > 0 else 0.0

    def scaled_samples(self):
        """Probe-scaled engineering samples (samples[i] * probe_scale)."""
        if self.probe_scale == 1.0:
            return list(self.samples)
        return [s * self.probe_scale for s in self.samples]

    def numpy(self, scaled=False):
        import numpy as np
        arr = np.asarray(self.samples, dtype=np.float64)
        return arr * self.probe_scale if scaled and self.probe_scale != 1.0 else arr

    def time_axis(self):
        import numpy as np
        return np.arange(len(self.samples), dtype=np.float64) / self.sample_rate

    def __repr__(self):
        return "AnalogChannel(%r, %g Hz, %d samples, x%g %s)" % (
            self.name, self.sample_rate, len(self.samples), self.probe_scale, self.unit)


class DigitalGroup:
    """Packed digital lanes; segment starts mark unknown continuity, not its duration.

    The duration property uses retained samples only. It omits unknown time
    at discontinuities and is not an authoritative wall-clock duration.
    """

    def __init__(self, name, words, lane_count, sample_rate, segment_starts=None):
        self.name = str(name)
        self.words = words            # list[int] (uint32 bitmasks; bit 0 = lane 0)
        self.lane_count = int(lane_count)
        self.sample_rate = float(sample_rate)
        self.segment_starts = list(segment_starts or [])

    def __len__(self):
        return len(self.words)

    @property
    def duration(self):
        return len(self.words) / self.sample_rate if self.sample_rate > 0 else 0.0

    def level(self, lane: int, sample: int) -> int:
        """Logic level (0 or 1) of `lane` at `sample`."""
        if lane < 0 or lane >= self.lane_count:
            raise IndexError("lane out of range: %d (lane_count=%d)" % (lane, self.lane_count))
        if sample < 0 or sample >= len(self.words):
            raise IndexError("sample out of range: %d" % sample)
        return (self.words[sample] >> lane) & 1

    def lane_bits(self, lane: int):
        """Extract one lane across all samples as list[int] of 0/1."""
        if lane < 0 or lane >= self.lane_count:
            raise IndexError("lane out of range: %d (lane_count=%d)" % (lane, self.lane_count))
        return [(w >> lane) & 1 for w in self.words]

    def numpy(self):
        import numpy as np
        return np.asarray(self.words, dtype=np.uint32)

    def __repr__(self):
        return "DigitalGroup(%r, %d lanes @ %g Hz, %d words)" % (
            self.name, self.lane_count, self.sample_rate, len(self.words))


class CaptureEvent:
    """One typed point or span event on a UnifiedCapture timeline."""

    def __init__(self, time_seconds, kind, source="", label="",
                 lane=-1, channel=-1, end_seconds=None):
        self.time_seconds = float(time_seconds)
        self.end_seconds = None if end_seconds is None else float(end_seconds)
        self.kind = str(kind)
        self.source = str(source or "")
        self.label = str(label or "")
        self.lane = int(lane)
        self.channel = int(channel)

    @property
    def is_span(self) -> bool:
        return self.end_seconds is not None

    def __repr__(self):
        span = "" if self.end_seconds is None else ("..%g" % self.end_seconds)
        return "CaptureEvent(t=%g%s s, kind=%r, label=%r)" % (
            self.time_seconds, span, self.kind, self.label)


class UnifiedCapture:
    """Multi-domain capture, or transparently upgraded schema 1.

    v1_gaps, v1_gaps_total_missing, v1_gaps_truncated and interrupted apply
    only to a v1 analog capture. They are None for v2/v3, which have no
    specified per-analog-channel loss ledger in this model.
    """

    def __init__(self, schema_version, created_utc, source_type, source_params,
                 analog, digital, annotations, events, trigger=None, notes=None,
                 v1_gaps=None, v1_gaps_total_missing=None, v1_gaps_truncated=None,
                 interrupted=None):
        self.schema_version = int(schema_version)
        self.created_utc = created_utc
        self.source_type = str(source_type or "")
        self.source_params = dict(source_params or {})
        self.analog = list(analog)
        self.digital = list(digital)
        self.annotations = annotations
        self.events = list(events)
        self.trigger = trigger
        self.notes = notes
        self.v1_gaps = None if v1_gaps is None else tuple(v1_gaps)
        self.v1_gaps_total_missing = v1_gaps_total_missing
        self.v1_gaps_truncated = v1_gaps_truncated
        self.interrupted = interrupted

    @property
    def primary_sample_rate(self) -> float:
        if self.analog:
            return self.analog[0].sample_rate
        if self.digital:
            return self.digital[0].sample_rate
        return 0.0

    @property
    def duration(self) -> float:
        best = 0.0
        for ch in self.analog:
            best = max(best, ch.duration)
        for grp in self.digital:
            best = max(best, grp.duration)
        return best

    def channel(self, name: str) -> AnalogChannel:
        for ch in self.analog:
            if ch.name == name:
                return ch
        raise KeyError("analog channel not found: %r" % name)

    def group(self, name: str) -> DigitalGroup:
        for grp in self.digital:
            if grp.name == name:
                return grp
        raise KeyError("digital group not found: %r" % name)

    def events_between(self, from_seconds: float, to_seconds: float):
        return [e for e in self.events if from_seconds <= e.time_seconds <= to_seconds]

    def __repr__(self):
        return "UnifiedCapture(v%d, %d analog, %d digital, %.6g s)" % (
            self.schema_version, len(self.analog), len(self.digital), self.duration)


def read_unified(path) -> UnifiedCapture:
    """Load .enfcap v2/v3 natively, or transparently wrap v1 analog.

    Both unified schemas verify the FNV-1a 64 payload checksum and all
    descriptor lengths before unpacking. V3 appends checksum-protected seam
    indices per digital group, with mandatory strict integer counts. A seam
    marks unknown continuity, not a known length of missing time.
    """
    with open(path, "rb") as handle:
        raw = handle.read()

    header_offset = len(CAPTURE_MAGIC) + 4
    if len(raw) < header_offset:
        raise EnfFormatError(".enfcap: file too small for header")
    if not raw.startswith(CAPTURE_MAGIC):
        raise EnfFormatError(".enfcap: bad magic")
    header_length = struct.unpack_from("<i", raw, len(CAPTURE_MAGIC))[0]
    if header_length <= 0 or header_length > HEADER_MAX_BYTES:
        raise EnfFormatError(".enfcap: implausible header length: %d" % header_length)
    payload_offset = header_offset + header_length
    payload_length = len(raw) - payload_offset
    if payload_length < 0:
        raise EnfFormatError(".enfcap: file is shorter than its header declares")

    try:
        header = json.loads(raw[header_offset:payload_offset].decode("utf-8"))
    except (ValueError, UnicodeDecodeError) as ex:
        raise EnfFormatError(".enfcap: header is not valid JSON: %s" % ex)
    if not isinstance(header, dict):
        raise EnfFormatError(".enfcap: header is not a JSON object")

    version = header.get("schema_version", 0)
    if version == SCHEMA_VERSION:
        v1 = read_capture(path)
        return UnifiedCapture(
            schema_version=SCHEMA_VERSION,
            created_utc=v1.created_utc,
            source_type=v1.source_type,
            source_params=v1.source_params,
            analog=[AnalogChannel("CH1", v1.samples, v1.sample_rate, 1.0, "V")],
            digital=[],
            annotations=v1.annotations,
            events=[],
            v1_gaps=v1.gaps,
            v1_gaps_total_missing=v1.gaps_total_missing,
            v1_gaps_truncated=v1.gaps_truncated,
            interrupted=v1.interrupted,
        )
    if version not in (UNIFIED_SCHEMA_VERSION, SEGMENTED_UNIFIED_SCHEMA_VERSION):
        raise EnfSchemaError(
            ".enfcap: unsupported schema version: %r (this SDK reads v1, v2 and v3)"
            % (version,))
    segmented = version == SEGMENTED_UNIFIED_SCHEMA_VERSION

    if payload_length > MAX_UNIFIED_PAYLOAD_BYTES:
        raise EnfFormatError(
            ".enfcap: payload exceeds the load ceiling: %d bytes (max %d)"
            % (payload_length, MAX_UNIFIED_PAYLOAD_BYTES))
    if header.get("checksum_fn") != "fnv1a64":
        raise EnfFormatError(
            ".enfcap: unknown checksum function: %r" % header.get("checksum_fn"))
    stored = header.get("payload_checksum", "")
    if not isinstance(stored, str) or not stored:
        raise EnfFormatError(".enfcap: checksum declaration missing")
    payload = raw[payload_offset:]
    if _fnv1a64_hex(payload) != stored.upper():
        raise EnfFormatError(".enfcap: payload checksum mismatch — file is damaged")

    # Pass 1: validate descriptors & byte budget before unpacking samples.
    expected_bytes = 0
    analog_entries = []
    analog_raw = header.get("analog")
    if analog_raw is not None:
        if not isinstance(analog_raw, list):
            raise EnfFormatError(".enfcap: analog field must be a list")
        for entry in analog_raw:
            if not isinstance(entry, dict):
                raise EnfFormatError(".enfcap: analog channel descriptor is not an object")
            count = entry.get("sample_count", -1)
            if not isinstance(count, int) or isinstance(count, bool) or count <= 0:
                raise EnfFormatError(".enfcap: analog channel needs a positive integer sample_count")
            if count > MAX_SAMPLES:
                raise EnfFormatError(".enfcap: analog channel exceeds %d-sample ceiling" % MAX_SAMPLES)
            expected_bytes += 8 * count
            analog_entries.append(entry)

    digital_entries = []
    digital_raw = header.get("digital")
    if digital_raw is not None:
        if not isinstance(digital_raw, list):
            raise EnfFormatError(".enfcap: digital field must be a list")
        for entry in digital_raw:
            if not isinstance(entry, dict):
                raise EnfFormatError(".enfcap: digital group descriptor is not an object")
            count = entry.get("sample_count", -1)
            if not isinstance(count, int) or isinstance(count, bool) or count <= 0:
                raise EnfFormatError(".enfcap: digital group needs a positive integer sample_count")
            expected_bytes += 4 * count
            if segmented:
                seam_count = entry.get("segment_count")
                if (not isinstance(seam_count, int) or isinstance(seam_count, bool)
                        or seam_count < 0 or seam_count >= count):
                    raise EnfFormatError(".enfcap: invalid or missing segment_count")
                expected_bytes += 4 * seam_count
            digital_entries.append(entry)

    if expected_bytes > MAX_UNIFIED_PAYLOAD_BYTES:
        raise EnfFormatError(".enfcap: declared payload exceeds 1 GiB ceiling")
    if expected_bytes != payload_length:
        raise EnfFormatError(
            ".enfcap: payload length mismatch: descriptors declare %d bytes, file holds %d"
            % (expected_bytes, payload_length))

    # Pass 2: unpack & enforce UnifiedCapture.Validate() invariants.
    seen_names = set()
    analog_channels = []
    cursor = 0
    for entry in analog_entries:
        name = str(entry.get("name", "") or "").strip()
        if not name:
            raise EnfFormatError(".enfcap: every analog channel needs a name")
        if name in seen_names:
            raise EnfFormatError(".enfcap: duplicate channel/group name %r" % name)
        seen_names.add(name)
        fs = entry.get("sample_rate", 0.0)
        if not isinstance(fs, (int, float)) or isinstance(fs, bool) or not math.isfinite(fs) or fs <= 0:
            raise EnfFormatError(".enfcap: analog channel %r needs a positive sample_rate" % name)
        scale = entry.get("probe_scale", 1.0)
        if not isinstance(scale, (int, float)) or isinstance(scale, bool) or not math.isfinite(scale) or scale <= 0:
            raise EnfFormatError(".enfcap: analog channel %r needs a positive probe_scale" % name)
        unit = str(entry.get("unit", "V") or "").strip()
        if not unit:
            raise EnfFormatError(".enfcap: analog channel %r needs a unit label" % name)
        count = entry["sample_count"]
        samples = list(struct.unpack_from("<%dd" % count, payload, cursor))
        cursor += 8 * count
        analog_channels.append(AnalogChannel(name, samples, fs, scale, unit))

    digital_groups = []
    for entry in digital_entries:
        name = str(entry.get("name", "") or "").strip()
        if not name:
            raise EnfFormatError(".enfcap: every digital group needs a name")
        if name in seen_names:
            raise EnfFormatError(".enfcap: duplicate channel/group name %r" % name)
        seen_names.add(name)
        lanes = entry.get("lane_count", 0)
        if not isinstance(lanes, int) or isinstance(lanes, bool) or lanes < 1 or lanes > 32:
            raise EnfFormatError(".enfcap: digital group %r lane_count must be 1..32" % name)
        fs = entry.get("sample_rate", 0.0)
        if not isinstance(fs, (int, float)) or isinstance(fs, bool) or not math.isfinite(fs) or fs <= 0:
            raise EnfFormatError(".enfcap: digital group %r needs a positive sample_rate" % name)
        count = entry["sample_count"]
        words = list(struct.unpack_from("<%dI" % count, payload, cursor))
        cursor += 4 * count
        digital_groups.append(DigitalGroup(name, words, lanes, fs))

    if segmented:
        for entry, group in zip(digital_entries, digital_groups):
            count = entry["segment_count"]
            starts = list(struct.unpack_from("<%dI" % count, payload, cursor))
            cursor += 4 * count
            previous = 0
            for start in starts:
                if start <= previous or start >= len(group.words):
                    raise EnfFormatError(".enfcap: segment starts must be strictly increasing inside the group")
                previous = start
            group.segment_starts = starts

    events = []
    raw_events = header.get("events")
    if isinstance(raw_events, list):
        for item in raw_events:
            if not isinstance(item, dict):
                continue
            t = item.get("t", -1.0)
            kind = str(item.get("kind", "") or "").strip()
            if not isinstance(t, (int, float)) or isinstance(t, bool) or not math.isfinite(t) or t < 0.0 or not kind:
                continue
            end_raw = item.get("end", None)
            end_val = None
            if end_raw is not None:
                if not isinstance(end_raw, (int, float)) or isinstance(end_raw, bool) or math.isnan(end_raw) or end_raw < t:
                    raise EnfFormatError(".enfcap: span event end must be >= start")
                end_val = float(end_raw)
            events.append(CaptureEvent(
                time_seconds=t,
                kind=kind,
                source=item.get("source", "") or "",
                label=item.get("label", "") or "",
                lane=int(item.get("lane", -1)),
                channel=int(item.get("channel", -1)),
                end_seconds=end_val,
            ))

    trigger = header.get("trigger") if isinstance(header.get("trigger"), str) else None
    notes = header.get("notes") if isinstance(header.get("notes"), str) else None

    return UnifiedCapture(
        schema_version=version,
        created_utc=_parse_timestamp(header.get("created_utc", "")),
        source_type=header.get("source_type", "") or "",
        source_params=header.get("source_params") if isinstance(header.get("source_params"), dict) else {},
        analog=analog_channels,
        digital=digital_groups,
        annotations=header.get("annotations"),
        events=events,
        trigger=trigger,
        notes=notes,
    )


class SessionCapture:
    """One multi-channel capture embedded in a .enfsession."""

    def __init__(self, label, sample_rate, created_utc, trigger_index,
                 channel_names, channels, annotations):
        self.label = label
        self.sample_rate = float(sample_rate)
        self.created_utc = created_utc
        self.trigger_index = trigger_index     # -1 = none
        self.channel_names = list(channel_names)
        self.channels = channels               # list[list[float]]
        self.annotations = annotations         # dict | None

    def channel(self, name):
        """The channel's samples by name (KeyError when absent)."""
        return self.channels[self.channel_names.index(name)]

    def __repr__(self):
        return "SessionCapture(%r, %g Hz, %d channel(s))" % (
            self.label, self.sample_rate, len(self.channel_names))


class SessionResult:
    """One measurement row. pass_ is True/False, or None = informational."""

    def __init__(self, name, channel, value, unit, pass_):
        self.name = name
        self.channel = channel
        self.value = value
        self.unit = unit
        self.pass_ = pass_

    def __repr__(self):
        return "SessionResult(%r=%r %s)" % (self.name, self.value, self.unit or "")


class Session:
    """A .enfsession container: embedded captures + config + results."""

    def __init__(self, name, app_tag, created_utc, captures, config, results):
        self.name = name
        self.app_tag = app_tag
        self.created_utc = created_utc
        self.captures = captures   # list[SessionCapture]
        self.config = config       # dict (opaque workbench scalars)
        self.results = results     # list[SessionResult]

    def __repr__(self):
        return "Session(%r, %d capture(s))" % (self.name, len(self.captures))


def read_session(path) -> Session:
    """Load a .enfsession file (schema 1) — strict, checksum-verified."""
    with open(path, "rb") as handle:
        raw = handle.read()
    header, payload = _split_container(raw, SESSION_MAGIC, ".enfsession")
    _verify_common(header, payload, ".enfsession")

    entries = header.get("captures")
    if not isinstance(entries, list):
        raise EnfFormatError(".enfsession: session has no captures key")

    # The counts must sum to the payload (the v1 container rule).
    total = 0
    captures = []
    for index, entry in enumerate(entries):
        if not isinstance(entry, dict):
            raise EnfFormatError(".enfsession: capture entry is not an object")
        sample_rate = entry.get("sample_rate", 0)
        if not isinstance(sample_rate, (int, float)) or not sample_rate > 0:
            raise EnfFormatError(
                ".enfsession: capture %d: sample rate must be positive" % index)
        names = entry.get("channel_names")
        counts = entry.get("channel_counts")
        if not isinstance(names, list) or not isinstance(counts, list) \
                or len(names) != len(counts):
            raise EnfFormatError(
                ".enfsession: capture %d: channel_names/channel_counts mismatch" % index)
        channels = []
        for name, count in zip(names, counts):
            if not isinstance(count, int) or count < 0:
                raise EnfFormatError(
                    ".enfsession: capture %d: bad channel count %r" % (index, count))
            if total + count > len(payload) // 8:
                raise EnfFormatError(
                    ".enfsession: channel counts exceed the payload")
            chunk = payload[total * 8:(total + count) * 8]
            channels.append(list(struct.unpack("<%dd" % count, chunk)))
            total += count
        captures.append(SessionCapture(
            label=entry.get("label", "") or "",
            sample_rate=sample_rate,
            created_utc=_parse_timestamp(entry.get("created_utc", "")),
            trigger_index=int(entry.get("trigger_index", -1)),
            channel_names=[str(n) for n in names],
            channels=channels,
            annotations=entry.get("annotations"),
        ))
    if total != len(payload) // 8:
        raise EnfFormatError(
            ".enfsession: channel counts sum to %d but the payload holds %d"
            % (total, len(payload) // 8))

    results = []
    for row in header.get("results") or []:
        if not isinstance(row, dict):
            raise EnfFormatError(".enfsession: result row is not an object")
        pass_value = row.get("pass")
        results.append(SessionResult(
            name=row.get("name", "") or "",
            channel=row.get("channel", "") or "",
            value=row.get("value"),
            unit=row.get("unit", "") or "",
            pass_=pass_value if pass_value in (True, False) else None,
        ))

    return Session(
        name=header.get("name", "") or "",
        app_tag=header.get("app_tag", "") or "",
        created_utc=_parse_timestamp(header.get("created_utc", "")),
        captures=captures,
        config=header.get("config") or {},
        results=results,
    )
