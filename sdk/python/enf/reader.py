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
import struct
from datetime import datetime

__all__ = [
    "EnfError", "EnfFormatError", "EnfSchemaError",
    "Capture", "Session", "SessionCapture", "SessionResult",
    "read_capture", "read_session",
]

CAPTURE_MAGIC = b"ENFCAP1"     # 7 bytes — schema 1
SESSION_MAGIC = b"ENFSESS1"    # 8 bytes — schema 1
SCHEMA_VERSION = 1
MAX_SAMPLES = 50_000_000       # the documented 400 MB payload ceiling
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
    """One single-channel .enfcap capture (schema 1)."""

    def __init__(self, sample_rate, samples, created_utc, source_type,
                 source_params, schema_version, annotations):
        self.sample_rate = float(sample_rate)
        self.samples = samples                 # list[float]
        self.created_utc = created_utc         # datetime | None
        self.source_type = source_type         # str
        self.source_params = source_params     # dict
        self.schema_version = schema_version   # int
        self.annotations = annotations         # dict | None ({points, regions})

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


def read_capture(path) -> Capture:
    """Load a .enfcap file (schema 1) — strict, checksum-verified."""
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

    samples = list(struct.unpack("<%dd" % sample_count, payload))
    return Capture(
        sample_rate=sample_rate,
        samples=samples,
        created_utc=_parse_timestamp(header.get("created_utc", "")),
        source_type=header.get("source_type", "") or "",
        source_params=header.get("source_params") or {},
        schema_version=header["schema_version"],
        annotations=header.get("annotations"),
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
