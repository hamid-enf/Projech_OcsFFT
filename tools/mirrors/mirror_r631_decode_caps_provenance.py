#!/usr/bin/env python3
# =====================================================================
# R631 - the app may not tell the user what the board can do until the
# board has been asked.
#
# WHAT WAS WRONG. R606 built EnfDevice.QueryDecodeCaps (0x24), R628 gave
# the board a handler to answer it with and R630 made the answer worth
# having. Nothing in the app ever called it. The one sentence the user
# reads -- the offload line beside the decoder he picked -- was built
# like this:
#
#     string plan = DecoderFleet.PlanFor(name, HwProtocols.CurrentCaps);
#
# HwProtocols.CurrentCaps is `0x07FE`, a compile-time constant meaning
# "all ten engines". So the app printed "SPI: board" for a board flashed
# before the feature existed, and PlanFor's own summary -- "Where this
# decoder will ACTUALLY run, given what the board said it can do. Never
# a guess" -- was false at its only call site. A protocol analyzer that
# cannot be trusted about WHERE a number was decoded is not much of a
# protocol analyzer.
#
# WHAT THIS MIRROR PINS. Not the wording, which will change. The three
# properties that make the sentence honest:
#
#   1. the claim comes from the board (QueryDecodeCaps is really called)
#   2. an answer belongs to the board that gave it, and never outlives
#      it -- a cached capability word reused for the next board is the
#      same lie with an extra step
#   3. when nothing has answered, the sentence SAYS the constant is an
#      assumption rather than passing it off as the board's word
#
# plus the cross-assembly constant that has no compiler to defend it:
# Core's HwProtocols.CapsVersion, Transport's EnfProtocol.DecodeWireVersion
# and the firmware's ENF_DEC_WIRE_VERSION are one number in three files.
# =====================================================================
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def read(*parts):
    return io.open(os.path.join(ROOT, *parts), encoding="utf-8-sig").read()


LA = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
          "LogicAnalyzerWindow.xaml.cs")
FLEET = read("OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
             "DecoderFleet.cs")
PROTO = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfProtocol.cs")
ENF_H = read("firmware", "enf", "enf.h")
CTL = read("firmware", "enf", "enf_ctl.c")
DEC = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfDevice.Decode.cs")

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


def code_only_cs(src):
    """C# source with comments blanked, line structure preserved.

    R629 caught tools/mirror_integrity.py reading a CLAIM STRING as code
    and crying wolf over it. This mirror made the identical mistake on
    its first run: L14 counts the uses of HwProtocols.CurrentCaps, and
    the comment that EXPLAINS why the constant was demoted counted as a
    use of it. A rule about code must be applied to code.
    """
    out = []
    i = 0
    n = len(src)
    while i < n:
        c = src[i]
        two = src[i:i + 2]
        if two == "//":
            while i < n and src[i] != "\n":
                out.append(" ")
                i += 1
        elif two == "/*":
            while i < n and src[i:i + 2] != "*/":
                out.append("\n" if src[i] == "\n" else " ")
                i += 1
            out.append("  ")
            i += 2
        elif c == '"' and src[i - 1:i] == "@":
            out.append(c)
            i += 1
            while i < n:
                if src[i] == '"' and src[i + 1:i + 2] == '"':
                    out.append("  ")
                    i += 2
                    continue
                out.append(src[i])
                if src[i] == '"':
                    i += 1
                    break
                i += 1
        elif c == '"' or c == "'":
            quote = c
            out.append(c)
            i += 1
            while i < n:
                if src[i] == "\\":
                    out.append("  ")
                    i += 2
                    continue
                out.append(src[i])
                i += 1
                if src[i - 1] == quote:
                    break
        else:
            out.append(c)
            i += 1
    return "".join(out)


def method_body(src, signature):
    """The text of one C# method, by brace walking (never a regex)."""
    i = src.index(signature)
    i = src.index("{", i)
    depth = 0
    for j in range(i, len(src)):
        if src[j] == "{":
            depth += 1
        elif src[j] == "}":
            depth -= 1
            if depth == 0:
                return src[i:j + 1]
    raise AssertionError("unbalanced braces after " + signature)


print("=" * 70)
print("R631 - the offload sentence must come from the board")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the board is actually asked
# ---------------------------------------------------------------------
print("\n-- 1. somebody finally calls 0x24 --")
check("L1 the Logic Analyzer calls QueryDecodeCaps",
      "QueryDecodeCaps()" in LA,
      "")
check("L2 ... off the UI thread, because it is a serial round trip",
      "Task.Run" in method_body(LA, "private void EnsureBoardDecodeCaps()"),
      "")
check("L3 ... and the answer comes back through the dispatcher",
      "Dispatcher.BeginInvoke"
      in method_body(LA, "private void EnsureBoardDecodeCaps()"),
      "")

ensure = method_body(LA, "private void EnsureBoardDecodeCaps()")
check("L4 a capture in flight is never interrupted to ask a question "
      "whose answer cannot change mid-capture",
      "_boardCaptureBusy" in ensure and "_liveRunning" in ensure,
      "")
check("L5 one question per board, even when the link throws - a window "
      "that re-asks a dead port on every repaint hangs on a dead port",
      "_decodeCapsQuerying" in ensure
      and re.search(r"_decodeCapsFor\s*=\s*board\s*;", ensure) is not None
      and "catch (Exception)" in ensure,
      "")

# ---------------------------------------------------------------------
# 2. an answer belongs to the board that gave it
# ---------------------------------------------------------------------
print("\n-- 2. an answer may not outlive the board that gave it --")
check("L6 the answer is stored with the device it describes",
      "_decodeCapsFor" in LA and "_boardDecodeCaps" in LA,
      "")
check("L7 a reply that arrives after the window moved on is discarded",
      "!object.ReferenceEquals(board, _displayedBoard)" in ensure,
      "")
check("L8 no board means no claim - the cache is cleared, not kept",
      re.search(r"if\s*\(board\s*==\s*null\)\s*\{[^}]*_boardDecodeCaps\s*=\s*null",
                ensure, re.S) is not None,
      "")

tick = method_body(LA, "private void OnBoardMonitorTick(object sender, EventArgs e)")
check("L9 swapping boards drops the previous board's answer",
      "_boardDecodeCaps = null" in tick and "_decodeCapsFor = null" in tick,
      "")

eff = method_body(LA, "private int EffectiveDecodeCaps(out string provenance)")
check("L10 the stored answer is only used for the board on screen",
      "object.ReferenceEquals(_decodeCapsFor, _displayedBoard)" in eff,
      "")

# ---------------------------------------------------------------------
# 3. the constant may no longer masquerade as an answer
# ---------------------------------------------------------------------
print("\n-- 3. the constant is an assumption and must say so --")
offload = method_body(LA, "private string DescribeDecodeOffload(double rateHz)")
check("L11 the offload sentence no longer passes the constant to PlanFor",
      "PlanFor(name, HwProtocols.CurrentCaps)" not in offload,
      "")
check("L12 ... it passes what EffectiveDecodeCaps returned",
      "EffectiveDecodeCaps(out provenance)" in offload
      and "PlanFor(name, caps)" in offload,
      "")
check("L13 ... and prints where that came from in the same sentence",
      "+ provenance" in offload,
      "")

# Counted over CODE only: the comment explaining why the constant was
# demoted is not a use of it, and a law that cannot tell the two apart
# is the wolf-crying guard R629 had to fix.
la_code = code_only_cs(LA)
eff_code = code_only_cs(eff)
total = la_code.count("HwProtocols.CurrentCaps")
inside = eff_code.count("HwProtocols.CurrentCaps")
check("L14 every remaining use of the constant sits in the one method "
      "allowed to name it as an assumption",
      inside > 0 and total == inside,
      "%d uses in the file's CODE, %d of them inside EffectiveDecodeCaps "
      "(the file mentions it %d times counting prose)"
      % (total, inside, LA.count("HwProtocols.CurrentCaps")))

for phrase in ("not what yours will", "the board has not answered yet",
               "no board connected"):
    check("L15 the fallback sentence says %r" % phrase,
          phrase in eff,
          "")
check("L16 and a board that answered a REFUSAL is reported in its own "
      "words rather than as a capability",
      "_boardDecodeCaps.Fallback" in eff and "return 0;" in eff,
      "")
check("L17 a board that answered is quoted, not paraphrased",
      "_boardDecodeCaps.Describe()" in eff
      and "_boardDecodeCaps.ProtocolMask" in eff,
      "")

# ---------------------------------------------------------------------
# 4. one number in three files, with no compiler to enforce it
# ---------------------------------------------------------------------
print("\n-- 4. the wire version crosses two assemblies and a language --")
m = re.search(r"CapsVersion\s*=\s*(\d+)\s*;", FLEET)
core_ver = int(m.group(1)) if m else -1
m = re.search(r"DecodeWireVersion\s*=\s*(\d+)\s*;", PROTO)
transport_ver = int(m.group(1)) if m else -1
m = re.search(r"#define\s+ENF_DEC_WIRE_VERSION\s+(\d+)u", ENF_H)
fw_ver = int(m.group(1)) if m else -1
check("L18 Core, Transport and the firmware agree on the decode wire "
      "version - Core cannot reference Transport, so nothing but this "
      "law is holding them together",
      core_ver == transport_ver == fw_ver and fw_ver >= 2,
      "HwProtocols.CapsVersion = %d, EnfProtocol.DecodeWireVersion = %d, "
      "ENF_DEC_WIRE_VERSION = %d" % (core_ver, transport_ver, fw_ver))

# R659: and there must be exactly ONE version constant in the header.
# A second one, named more like "the caps version" than the live one and
# left behind at an older value, is not dead code -- it is a loaded gun
# pointed at the caps response.
stale = re.findall(r"#define\s+(ENF_DEC\w*VERSION\w*)\s+(\d+)u", ENF_H)
check("L18b the firmware header defines exactly one decode version "
      "constant - a stale twin beside the caps word is what a maintainer "
      "reaches for by name, and publishing it downgrades the wire and "
      "sends every protocol back to software decode",
      [n for n, _v in stale] == ["ENF_DEC_WIRE_VERSION"],
      "found %s" % (stale,))
check("L18c ... and the caps response publishes that constant, not a "
      "literal and not a neighbour",
      "ENF_DEC_WIRE_VERSION" in CTL and "ENF_DEC_CAPS_VERSION" not in CTL,
      "")

# the caps word must describe the protocols the fleet actually claims
m = re.search(r"CurrentCaps\s*=\s*0x([0-9A-Fa-f]+)\s*;", FLEET)
caps_word = int(m.group(1), 16) if m else 0
m = re.search(r"#define\s+ENF_DEC_PROTO_MAX\s+(\d+)u", ENF_H)
proto_max = int(m.group(1)) if m else 0
expected = ((1 << (proto_max + 1)) - 1) & ~1
check("L19 the assumed caps word is exactly bits 1..PROTO_MAX, so the "
      "assumption cannot drift from the firmware's protocol list",
      caps_word == expected,
      "CurrentCaps = 0x%04X, bits 1..%d = 0x%04X"
      % (caps_word, proto_max, expected))
check("L20 ... and it never claims bit 0, which is not a protocol",
      (caps_word & 1) == 0,
      "")

# ---------------------------------------------------------------------
# 5. the host still refuses a board it cannot speak to
# ---------------------------------------------------------------------
print("\n-- 5. the R630 refusals are still in force --")
check("L21 a version mismatch still falls back to host decode",
      "caps.Version != EnfProtocol.DecodeWireVersion" in DEC,
      "")
check("L22 a board claiming bit 0 is still distrusted",
      "which is not a protocol" in DEC,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r631_decode_caps_provenance: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r631_decode_caps_provenance: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
