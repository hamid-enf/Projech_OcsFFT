#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R681 mirror: the encoder wire's version, caps, length, continuation
and backward compatibility (B-4 and B14), plus the lab grader (SL-31).

The encoder half is a WIRE test.  Every claim is about bytes, so the
mirror builds the bytes -- it does not read the C# and agree with it.
A reply body is encoded here and decoded by a model of the shipped
parser; a chunk payload is built here and compared, byte for byte,
against what the shipped builder must produce.

The backward-compatibility claim is the one that is easy to assert and
easy to break, so it is tested in both directions:

  OLD BOARD, NEW HOST   a board that refuses 0x27 must leave the host
                        behaving EXACTLY as it did before this round --
                        same chunk size, same reserved byte, same number
                        of commands -- and must be recorded as an
                        assumption rather than an answer.

  NEW BOARD, OLD READER a chunk carrying a continuation flag must still
                        parse under the pre-R681 layout, because the flag
                        went into a byte that layout already skipped.

SL-31 is the lab grader: a relative tolerance has zero width at zero, so
a step that expects 0 admits exactly one double.  The model grades the
same answers both ways and the mirror asserts that the OLD rule fails a
measurement it should pass -- a revert control built into the mirror.
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))

TRANSPORT = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport")
PROTOCOL = os.path.join(TRANSPORT, "EnfProtocol.cs")
ENCODER = os.path.join(TRANSPORT, "EnfDevice.EncoderSync.cs")
DEVICE = os.path.join(TRANSPORT, "EnfDevice.cs")
LAB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Education",
                   "LabTemplate.cs")
ENF_H = os.path.join(ROOT, "firmware", "enf", "enf.h")

PASSED = [0]
FAILED = []


def check(cond, label):
    if cond:
        PASSED[0] += 1
    else:
        FAILED.append(label)


def read(path):
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


PROTOCOL_SRC = read(PROTOCOL)
ENCODER_SRC = read(ENCODER)
DEVICE_SRC = read(DEVICE)
LAB_SRC = read(LAB)
ENF_SRC = read(ENF_H)


def const_of(source, name):
    m = re.search(r"\b" + re.escape(name) + r"\s*=\s*(0x[0-9A-Fa-f]+|-?[0-9]+)", source)
    if m is None:
        return None
    return int(m.group(1), 0)


# ---------------------------------------------------------------------------
# 1. The command byte and the constants
# ---------------------------------------------------------------------------
CMD_CAPS = const_of(PROTOCOL_SRC, "CmdEncoderCaps")
check(CMD_CAPS == 0x27,
      "CmdEncoderCaps is %s, not 0x27" % (hex(CMD_CAPS) if CMD_CAPS else None))

# 0x27 may not collide with any other command on EITHER side.
commands = {}
for name, value in re.findall(
        r"public const byte (Cmd[A-Za-z0-9]+)\s*=\s*(0x[0-9A-Fa-f]+)", PROTOCOL_SRC):
    commands.setdefault(int(value, 16), []).append(name)
for value, names in commands.items():
    check(len(names) == 1,
          "command byte 0x%02X is claimed by %s" % (value, " and ".join(names)))

# This check used to require that 0x27 be FREE in the firmware, which was
# the right question while the board half was unwritten. The firmware now
# ANSWERS 0x27, so the question becomes agreement rather than vacancy: the
# byte must be claimed by ENF_CMD_ENCODER_CAPS and by nothing else. Left as
# "must be free", the law would have failed the moment the wire became
# real -- a mirror that only passes while the feature is missing.
firmware_commands = {}
for name, value in re.findall(
        r"#define (ENF_CMD_[A-Z_0-9]+)\s+(0x[0-9A-Fa-f]+)", ENF_SRC):
    firmware_commands.setdefault(int(value, 16), []).append(name)
for value, names in firmware_commands.items():
    check(len(names) == 1,
          "firmware command byte 0x%02X is claimed by %s"
          % (value, " and ".join(names)))
check(firmware_commands.get(0x27) == ["ENF_CMD_ENCODER_CAPS"],
      "0x27 in the firmware is %s, not ENF_CMD_ENCODER_CAPS alone"
      % (firmware_commands.get(0x27),))

WIRE_VERSION = const_of(PROTOCOL_SRC, "EncoderWireVersion")
check(WIRE_VERSION == 1, "EncoderWireVersion is %s, not 1" % WIRE_VERSION)
REPLY_BYTES = const_of(PROTOCOL_SRC, "EncoderCapsReplyBytes")
check(REPLY_BYTES == 7, "EncoderCapsReplyBytes is %s, not 7" % REPLY_BYTES)
LEGACY_CHUNK = const_of(PROTOCOL_SRC, "EncoderLegacyMaxChunkWords")
check(LEGACY_CHUNK == 255,
      "EncoderLegacyMaxChunkWords is %s -- the pre-R681 host sent 255"
      % LEGACY_CHUNK)
MAX_POINTS = const_of(PROTOCOL_SRC, "PwmPatternMaxPoints")
check(MAX_POINTS == 4096, "PwmPatternMaxPoints moved from 4096")

LEGACY = const_of(PROTOCOL_SRC, "PatChunkLegacy")
MORE = const_of(PROTOCOL_SRC, "PatChunkMore")
FINAL = const_of(PROTOCOL_SRC, "PatChunkFinal")
check(LEGACY == 0x00,
      "PatChunkLegacy must be 0x00 -- it is the value every pre-R681 chunk "
      "already carried, and that is the whole backward-compatibility story")
check((MORE, FINAL) == (0x01, 0x02),
      "the continuation flags are %s/%s, not 0x01/0x02" % (MORE, FINAL))
check(len({LEGACY, MORE, FINAL}) == 3,
      "two continuation values are the same")

FEATURES = {
    "EncoderFeatureContinuation": const_of(PROTOCOL_SRC, "EncoderFeatureContinuation"),
    "EncoderFeatureHeldStart": const_of(PROTOCOL_SRC, "EncoderFeatureHeldStart"),
    "EncoderFeatureFiniteRepeat": const_of(PROTOCOL_SRC, "EncoderFeatureFiniteRepeat"),
}
check(sorted(FEATURES.values()) == [1, 2, 4],
      "the feature bits are %s, not three distinct single bits"
      % sorted(FEATURES.values()))
for name, bit in FEATURES.items():
    check(bit != 0 and (bit & (bit - 1)) == 0,
          "%s (0x%X) is not a single bit" % (name, bit))

# ---------------------------------------------------------------------------
# 2. The caps reply, encoded and decoded as bytes
# ---------------------------------------------------------------------------
def build_reply(version, max_points, max_chunk, features):
    return bytes([
        version & 0xFF,
        max_points & 0xFF, (max_points >> 8) & 0xFF,
        max_chunk & 0xFF, (max_chunk >> 8) & 0xFF,
        features & 0xFF, (features >> 8) & 0xFF,
    ])


def parse_reply(body):
    """A model of the shipped parser. Returns (caps, error)."""
    if body is None or len(body) != REPLY_BYTES:
        return None, "length"
    caps = {
        "WireVersion": body[0],
        "MaxPoints": body[1] | (body[2] << 8),
        "MaxChunkWords": body[3] | (body[4] << 8),
        "Features": body[5] | (body[6] << 8),
        "Negotiated": True,
    }
    if caps["WireVersion"] != WIRE_VERSION:
        return None, "version"
    if caps["MaxPoints"] < 1:
        return None, "points"
    if caps["MaxChunkWords"] < 1:
        return None, "chunk"
    return caps, None


good = build_reply(1, 4096, 255, 0x0007)
check(len(good) == REPLY_BYTES, "the reply model is not %d bytes" % REPLY_BYTES)
caps, err = parse_reply(good)
check(err is None, "a well-formed caps reply was refused (%s)" % err)
check(caps["MaxPoints"] == 4096 and caps["MaxChunkWords"] == 255,
      "the caps reply round-trip lost its numbers: %s" % caps)
check(caps["Features"] == 7, "the feature mask did not round-trip")

# LENGTH is a refusal, not a parse-as-far-as-you-can.
for bad_length in (0, 1, 6, 8, 22):
    _c, e = parse_reply(bytes(bad_length))
    check(e is not None,
          "a %d-byte caps reply was accepted -- a host and a board that "
          "disagree must be refused by LENGTH, never half-parsed" % bad_length)

# A different wire version is refused, never adapted to.
_c, e = parse_reply(build_reply(2, 4096, 255, 0))
check(e == "version",
      "a board speaking encoder wire version 2 was not refused")
_c, e = parse_reply(build_reply(0, 4096, 255, 0))
check(e == "version", "a board reporting version 0 was not refused")

# Degenerate limits are refused: a board that claims zero points or a
# zero-word chunk would send the host into an upload loop that never ends.
_c, e = parse_reply(build_reply(1, 0, 255, 0))
check(e == "points", "a board claiming a 0-point table was accepted")
_c, e = parse_reply(build_reply(1, 4096, 0, 0))
check(e == "chunk", "a board claiming a 0-word chunk was accepted")

# The shipped parser must do all of the above.
check("body.Length != EnfProtocol.EncoderCapsReplyBytes" in PROTOCOL_SRC,
      "EnfEncoderCaps.TryParse no longer checks the exact reply length")
check(re.search(r"\n\s*if \(parsed\.WireVersion != EnfProtocol\.EncoderWireVersion\)\s*\n",
                PROTOCOL_SRC) is not None,
      "EnfEncoderCaps.TryParse no longer refuses a different wire version with "
      "a live, unguarded if")
check(re.search(r"if \(false[^)]*WireVersion", PROTOCOL_SRC) is None,
      "the wire-version refusal has been disabled with a constant-false guard")
check("parsed.MaxPoints < 1" in PROTOCOL_SRC and "parsed.MaxChunkWords < 1" in PROTOCOL_SRC,
      "EnfEncoderCaps.TryParse no longer refuses degenerate limits")

# ---------------------------------------------------------------------------
# 3. Backward compatibility, in both directions
# ---------------------------------------------------------------------------
def build_chunk(output, table, offset, count, continuation=0x00):
    payload = bytearray()
    payload.append(output & 0xFF)
    payload.append(continuation & 0xFF)
    payload.append(count & 0xFF)
    payload.append((count >> 8) & 0xFF)
    for i in range(count):
        v = table[offset + i]
        payload += bytes([v & 0xFF, (v >> 8) & 0xFF, (v >> 16) & 0xFF, (v >> 24) & 0xFF])
    return bytes(payload)


def parse_chunk_pre_r681(payload):
    """The reader as it existed BEFORE this round: byte 1 is a pad it
    does not look at. If the new writer breaks this, the change is not
    backward compatible."""
    output = payload[0]
    count = payload[2] | (payload[3] << 8)
    words = []
    for i in range(count):
        at = 4 + i * 4
        words.append(payload[at] | (payload[at + 1] << 8)
                     | (payload[at + 2] << 16) | (payload[at + 3] << 24))
    return output, words


TABLE = [i * 7 + 3 for i in range(600)]

# NEW BOARD, OLD READER: the flags must be invisible to the old layout.
legacy_bytes = build_chunk(2, TABLE, 0, 255, 0x00)
for flag in (0x00, 0x01, 0x02):
    flagged = build_chunk(2, TABLE, 0, 255, flag)
    check(len(flagged) == len(legacy_bytes),
          "a continuation flag changed the chunk LENGTH (flag 0x%02X)" % flag)
    out_a, words_a = parse_chunk_pre_r681(legacy_bytes)
    out_b, words_b = parse_chunk_pre_r681(flagged)
    check((out_a, words_a) == (out_b, words_b),
          "a pre-R681 reader decodes a flagged chunk (0x%02X) differently" % flag)
    check(flagged[0] == legacy_bytes[0] and flagged[2:] == legacy_bytes[2:],
          "a continuation flag changed a byte other than the reserved one")

# The legacy call must produce the pre-R681 bytes EXACTLY.
check(build_chunk(2, TABLE, 0, 255, 0x00)[1] == 0x00,
      "the default chunk no longer writes 0x00 into the reserved byte")

# OLD BOARD, NEW HOST: no caps, so nothing may change.
def plan_upload(caps, table_length):
    """Model of the shipped upload loop: returns the chunk sizes and the
    continuation byte each one carries."""
    chunk_words = min(caps["MaxChunkWords"], LEGACY_CHUNK)
    out = []
    sent = 0
    while sent < table_length:
        n = min(chunk_words, table_length - sent)
        if caps["Features"] & FEATURES["EncoderFeatureContinuation"]:
            flag = FINAL if sent + n >= table_length else MORE
        else:
            flag = LEGACY
        out.append((n, flag))
        sent += n
    return out


legacy_caps = {"WireVersion": 1, "MaxPoints": MAX_POINTS,
               "MaxChunkWords": LEGACY_CHUNK, "Features": 0, "Negotiated": False}
plan_legacy = plan_upload(legacy_caps, len(TABLE))
check([n for n, _f in plan_legacy] == [255, 255, 90],
      "an un-negotiated upload no longer chunks at 255: %s"
      % [n for n, _f in plan_legacy])
check(all(flag == LEGACY for _n, flag in plan_legacy),
      "an un-negotiated upload wrote a continuation flag to a board that "
      "never said it reads that byte")
check(legacy_caps["Negotiated"] is False,
      "the legacy caps claim to have been negotiated")
check(legacy_caps["Features"] == 0,
      "the legacy caps invent capabilities on an old board's behalf")

# A negotiated board that supports continuation gets MORE..MORE..FINAL,
# exactly one FINAL, and it is last.
modern = {"WireVersion": 1, "MaxPoints": MAX_POINTS, "MaxChunkWords": 128,
          "Features": FEATURES["EncoderFeatureContinuation"], "Negotiated": True}
plan_modern = plan_upload(modern, len(TABLE))
check([n for n, _f in plan_modern] == [128, 128, 128, 128, 88],
      "a board advertising 128-word chunks was not honoured: %s"
      % [n for n, _f in plan_modern])
flags = [f for _n, f in plan_modern]
check(flags.count(FINAL) == 1 and flags[-1] == FINAL,
      "the continuation flags are %s -- exactly one FINAL, and it is last" % flags)
check(all(f == MORE for f in flags[:-1]),
      "a non-final chunk did not carry MORE")
# A truncated upload is detectable: drop the last chunk and no FINAL
# arrives. That is the property continuation was added for.
check(FINAL not in [f for _n, f in plan_modern[:-1]],
      "a truncated upload still contains a FINAL, so truncation is invisible")

# A board that advertises MORE than the legacy chunk is clamped: the host
# does not take a board's word for something it cannot verify.
greedy = {"WireVersion": 1, "MaxPoints": MAX_POINTS, "MaxChunkWords": 4096,
          "Features": 0, "Negotiated": True}
check(max(n for n, _f in plan_upload(greedy, len(TABLE))) == LEGACY_CHUNK,
      "a board claiming 4096-word chunks was not clamped to %d" % LEGACY_CHUNK)

# A table longer than the board holds must be refused BEFORE the plan is
# sent -- discovering it from a failed echo means the output has already
# been reconfigured.
_fetch = ENCODER_SRC.find("EnfEncoderCaps caps = GetEncoderCaps();")
_batch = ENCODER_SRC.find("using (BeginCommandBatch())")
check(_fetch >= 0,
      "SetPwmPatternEx no longer fetches the caps through GetEncoderCaps()")
check(0 <= _fetch < _batch,
      "the caps are fetched AFTER the command batch opens -- the refusal has "
      "to happen while nothing is armed")
_guard = ENCODER_SRC.find("request.Points > caps.MaxPoints")
check(0 <= _guard < _batch,
      "the table-length refusal sits inside the command batch, so the output "
      "is already reconfigured when the plan turns out not to fit")
check(ENCODER_SRC.find("request.Points > caps.MaxPoints")
      < ENCODER_SRC.find("EnfProtocol.CmdSetPwmPattern,"),
      "the table-length refusal happens after the plan goes out")

# The negotiation happens once, and dies with the connection.
check(ENCODER_SRC.count("if (_encoderCaps != null) return _encoderCaps;") == 1,
      "GetEncoderCaps no longer memoises, so every upload pays a round trip")
check("_encoderCaps = null;" in DEVICE_SRC,
      "the negotiated caps are not cleared on Close -- the next board "
      "inherits the previous board's capabilities")
close_at = DEVICE_SRC.find("_state = DeviceState.Disconnected;",
                           DEVICE_SRC.find("_stream.Stop();"))
caps_at = DEVICE_SRC.find("_encoderCaps = null;")
check(caps_at >= 0 and abs(caps_at - close_at) < 2000,
      "the caps reset is not in the Close path where the rest of the "
      "per-connection state dies")

# An old board answering ST_BAD_CMD / ST_UNSUPPORTED is a LEGAL answer.
check("response.Status == EnfProtocol.StBadCmd" in ENCODER_SRC
      and "response.Status == EnfProtocol.StUnsupported" in ENCODER_SRC,
      "GetEncoderCaps no longer treats an old board's refusal as legal")
check("EnfEncoderCaps.Legacy()" in ENCODER_SRC,
      "GetEncoderCaps has no legacy fallback")
_legacy = re.search(r"public static EnfEncoderCaps Legacy\(\)(.*?)\n        \}",
                    PROTOCOL_SRC, re.S)
check(_legacy is not None, "EnfEncoderCaps.Legacy is gone")
_legacy_body = _legacy.group(1) if _legacy else ""
check(re.search(r"Features\s*=\s*0\s*,", _legacy_body) is not None,
      "EnfEncoderCaps.Legacy no longer assigns Features = 0 -- an old board "
      "has never been asked, so a capability invented on its behalf is the "
      "exact lie 0x27 exists to remove")
check(re.search(r"EncoderFeature", _legacy_body) is None,
      "EnfEncoderCaps.Legacy names a feature bit, so it is claiming a "
      "capability for a board that never answered")
check(re.search(r"Negotiated\s*=\s*false", _legacy_body) is not None,
      "EnfEncoderCaps.Legacy does not mark itself un-negotiated")

# The continuation value is validated, not trusted.
check("Continuation must be Legacy (0x00), More (0x01) or " in PROTOCOL_SRC,
      "BuildChunkPayload accepts an arbitrary continuation byte")

# ---------------------------------------------------------------------------
# 4. SL-31 -- the grader, with the old rule as a revert control
# ---------------------------------------------------------------------------
def passes_new(value, expected, tol_percent, tol_abs):
    band = tol_percent / 100.0 * abs(expected)
    if tol_abs > band:
        band = tol_abs
    return abs(value - expected) <= band


def passes_old(value, expected, tol_percent):
    return abs(value - expected) <= tol_percent / 100.0 * abs(expected)


# THE BUG, stated as a measurement: "the offset should read 0 V, +-5%".
check(not passes_old(0.0004, 0.0, 5.0),
      "the REVERT CONTROL did not catch: the old relative-only rule was "
      "supposed to fail a 0.4 mV reading against an expected 0 V")
check(passes_old(0.0, 0.0, 5.0),
      "the old rule did not even accept an exact zero")
check(passes_new(0.0004, 0.0, 5.0, 0.001),
      "the new rule still fails a 0.4 mV reading inside a 1 mV absolute band")
check(not passes_new(0.0012, 0.0, 5.0, 0.001),
      "the new rule accepted 1.2 mV in a 1 mV band")

# The absolute entry is a FLOOR: it must never narrow an existing band.
for expected, tol in ((10.0, 5.0), (-3.3, 2.0), (1e6, 0.1)):
    width = tol / 100.0 * abs(expected)
    for probe in (expected, expected + width, expected - width,
                  expected + width * 0.5):
        check(passes_old(probe, expected, tol) == passes_new(probe, expected, tol, 0.0),
              "a zero absolute tolerance changed the verdict for %g about %g"
              % (probe, expected))
    check(passes_new(expected + width, expected, tol, width * 0.1),
          "a SMALLER absolute band narrowed a wider relative one at %g" % expected)

# Inclusive on the boundary, both bands.
check(passes_new(10.5, 10.0, 5.0, 0.0), "the relative band is not inclusive")
check(passes_new(0.001, 0.0, 0.0, 0.001), "the absolute band is not inclusive")

# The shipped code must do all of it.
check("ToleranceAbsolute" in LAB_SRC, "LabStep.ToleranceAbsolute is gone")
# R682e: the max moved into LabTolerance.BandFor and did not change.
# It moved because SL-31's other half -- the player -- was still
# printing the pre-R681 rule, so the band is computed once now and
# described from the same function. This law follows it: the
# arithmetic pinned is identical, and the two extra lines make the
# single source mandatory.
check(re.search(r"return step\.ToleranceAbsolute > band \? "
                r"step\.ToleranceAbsolute : band;", LAB_SRC) is not None,
      "the grader no longer takes the WIDER of the two bands")
check("public static double BandFor(LabStep step)" in LAB_SRC,
      "LabTolerance.BandFor is gone -- the band must have one home")
check("double band = LabTolerance.BandFor(step);" in LAB_SRC,
      "Grade no longer calls BandFor, so the student's sentence and "
      "the grader's arithmetic can part company again")
check(re.search(r"Math\.Abs\(value - step\.ExpectedValue\) <= band", LAB_SRC) is not None,
      "the grader's comparison is no longer inclusive against the band")
check("step.ExpectedValue == 0.0 && step.ToleranceAbsolute <= 0.0" in LAB_SRC,
      "Validate no longer refuses a zero-expected step with no absolute "
      "tolerance -- the step would grade every real reading as wrong")
check('stepMap["tolerance_abs"]' in LAB_SRC,
      "the absolute tolerance is not written to JSON")
check('if (step.ToleranceAbsolute != 0.0)' in LAB_SRC,
      "the absolute tolerance is written unconditionally, so a pre-R681 "
      "template no longer round-trips to the same bytes")
check('Dicts.AsDouble(stepMap,\n                        "tolerance_abs", 0.0)' in LAB_SRC
      or 'Dicts.AsDouble(stepMap,' in LAB_SRC and '"tolerance_abs", 0.0' in LAB_SRC,
      "the absolute tolerance does not default to 0 when absent, so old "
      "files change meaning")
check("double.IsInfinity(step.ToleranceAbsolute)" in LAB_SRC,
      "Validate accepts an infinite absolute tolerance, which passes "
      "everything")

print("mirror_r681_encoder_wire: %d passed, %d failed" % (PASSED[0], len(FAILED)))
for f in FAILED:
    print("  [FAIL] " + f)
sys.exit(1 if FAILED else 0)
