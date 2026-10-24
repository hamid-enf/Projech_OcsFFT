"""enf — the ENF OcsFFT Python SDK (v1).

Load the platform's capture files into Python with the same strict
integrity rules as the C# engine:

    import enf

    cap = enf.read_capture("sine_1khz.enfcap")
    cap.sample_rate          # 100000.0
    cap.samples[25]          # 0.7 (bit-exact float64)
    cap.numpy()              # NumPy array (when numpy is installed)

    session = enf.read_session("run.enfsession")
    session.captures[0].channel("CH1")

Errors are honest: enf.EnfFormatError (corrupt/damaged — the FNV-1a
payload checksum is always verified) and enf.EnfSchemaError (a schema
this SDK does not read). Never a silent partial read.
"""

from .reader import (
    EnfError, EnfFormatError, EnfSchemaError,
    Capture, AnalogChannel, DigitalGroup, CaptureEvent, UnifiedCapture,
    Session, SessionCapture, SessionResult,
    read_capture, read_unified, read_session,
)

__version__ = "1.1.0"

__all__ = [
    "EnfError", "EnfFormatError", "EnfSchemaError",
    "Capture", "AnalogChannel", "DigitalGroup", "CaptureEvent", "UnifiedCapture",
    "Session", "SessionCapture", "SessionResult",
    "read_capture", "read_unified", "read_session",
    "__version__",
]
