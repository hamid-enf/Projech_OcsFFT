# -*- coding: utf-8 -*-
"""R646 front B -- the gap, and what gets drawn over it.

A-PC-06 asks for segment-aware decode AND display after a gap, with no
fake stitching. B-7 asks that a word/bit boundary come from an observed
clock or sampling instant and never from dividing a span.

This mirror censuses the sixteen decoders, models the refusal the
product now applies to every decoder result, and holds the C# to it.

Run:  python3 tools/mirrors/mirror_r646_gap_decode.py
"""

import io
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src")
DEC = os.path.join(SRC, "OcsFFT.Core", "Signals", "Decoders")

FAILS = []


def law(ok, title, detail=""):
    print(("[ok]   " if ok else "[FAIL] ") + title + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILS.append(title)


def witness(name, value):
    print(">> %s = %s" % (name, value))


def read(path):
    if not os.path.exists(path):
        return ""
    return io.open(path, encoding="utf-8-sig").read()


# --------------------------------------------------------------------
# the law, transcribed
# --------------------------------------------------------------------

def spans_seam(start_s, end_s, seams, fs):
    if not seams or not (fs > 0.0):
        return False
    lo = min(start_s, end_s)
    hi = max(start_s, end_s)
    for s in seams:
        at = s / fs
        if lo < at < hi:
            return True
    return False


def build_seam_index_array(total, segment_length, segment_offset):
    """LogicFilter.BuildSeamIndexArray for the uniform-burst case."""
    if segment_length <= 0 or total <= 0:
        return []
    out = []
    for i in range(1, total):
        if (i + segment_offset) % segment_length == 0:
            out.append(i)
    return out


def enforce(rows, anns, bits, seams, fs):
    kept_rows = [r for r in rows if not spans_seam(r[0], r[1], seams, fs)]
    kept_anns = [a for a in anns if not spans_seam(a[0], a[1], seams, fs)]
    kept_bits = [b for b in bits if not spans_seam(b[0], b[1], seams, fs)]
    return (kept_rows, kept_anns, kept_bits,
            len(rows) - len(kept_rows), len(anns) - len(kept_anns),
            len(bits) - len(kept_bits))


# --------------------------------------------------------------------

PROTOCOL_FILES = [
    "SpiDecoder.cs", "UartDecoder.cs", "I2cDecoder.cs", "ParallelBusDecoder.cs",
    "Ps2Decoder.cs", "ManchesterDecoder.cs", "OneWireDecoder.cs", "I2sDecoder.cs",
    "JtagDecoder.cs", "NecIrDecoder.cs", "SmbusDecoder.cs", "ModbusDecoder.cs",
    "LinDecoder.cs", "DmxDecoder.cs", "CanWireDecoder.cs", "CanFdWireDecoder.cs",
]

# UART and I2C do their seam work in the shared byte extractors.
DELEGATES = {"UartDecoder.cs": "UartBytes.cs", "I2cDecoder.cs": "I2cBytes.cs"}


def main():
    print("mirror_r646_gap_decode")
    print("=" * 64)

    # ---------------- the census -------------------------------------
    print("\n-- which decoders ask whether there is a gap --")
    aware, blind = [], []
    for name in PROTOCOL_FILES:
        text = read(os.path.join(DEC, name))
        helper = read(os.path.join(DEC, DELEGATES.get(name, ""))) if name in DELEGATES else ""
        if "BuildSeamIndexArray" in text or "BuildSeamIndexArray" in helper:
            aware.append(name)
        else:
            blind.append(name)
    witness("census.protocols", len(PROTOCOL_FILES))
    witness("census.seam_aware", len(aware))
    witness("census.seam_blind", len(blind))
    witness("census.blind_names", ",".join(b.replace("Decoder.cs", "") for b in blind))
    law(len(PROTOCOL_FILES) == 16, "L1 the catalogue is the sixteen decoders the app offers")
    law(len(blind) == 3 and set(b.replace("Decoder.cs", "") for b in blind)
        == set(["Dmx", "CanWire", "CanFdWire"]),
        "L2 exactly three decoders never ask: DMX, CAN and CAN-FD. "
        "NEC-IR became seam-aware after this round (F-25/R651); "
        "A-PC-09 stays open for the three that remain",
        ", ".join(blind))

    # ---------------- the refusal, measured --------------------------
    print("\n-- the backstop every decoder result now passes through --")
    fs = 1000000.0
    seams = build_seam_index_array(1000, 250, 0)
    witness("seam.indices", ",".join(str(s) for s in seams))
    law(seams == [250, 500, 750],
        "L3 a 1000-sample capture in 250-sample bursts breaks at 250/500/750")

    rows = [(10e-6, 90e-6), (240e-6, 260e-6), (300e-6, 400e-6),
            (490e-6, 520e-6), (740e-6, 760e-6)]
    anns = [(20e-6, 40e-6), (745e-6, 755e-6)]
    bits = [(249e-6, 251e-6), (251e-6, 253e-6)]
    kr, ka, kb, dr, da, db = enforce(rows, anns, bits, seams, fs)
    witness("refuse.rows_dropped", dr)
    witness("refuse.annotations_dropped", da)
    witness("refuse.bitcells_dropped", db)
    witness("refuse.rows_kept", len(kr))
    law(dr == 3 and da == 1 and db == 1 and len(kr) == 2,
        "L4 three rows, one word and one bit cell spanned a gap and are gone",
        "kept %d rows" % len(kr))
    law(not spans_seam(200e-6, 250e-6, seams, fs)
        and not spans_seam(250e-6, 300e-6, seams, fs),
        "L5 touching a seam is honest; straddling it is not")
    law(not spans_seam(240e-6, 260e-6, [], fs),
        "L6 CONTROL: with no discontinuity nothing is refused")

    # ---------------- the C# carries the same law --------------------
    print("\n-- the C# says the same thing --")
    safe = read(os.path.join(DEC, "SeamSafeRows.cs"))
    window = read(os.path.join(SRC, "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs"))
    uart = read(os.path.join(DEC, "UartBytes.cs"))
    tests = read(os.path.join(SRC, "OcsFFT.Core", "SelfTest", "SeamSafeRowsTests.cs"))

    law("public static bool SpansSeam(" in safe
        and "public static SeamSafeVerdict Enforce(" in safe
        and "never adjacent on the wire" in safe,
        "L7 the refusal is a product law, not a window detail")
    law("SeamSafeRows.EnforceAndReport(decodeTarget, result);" in window,
        "L8 A-PC-06: the display path enforces it for EVERY decoder")
    law("bool seamChecked = decoder is SpiDecoder" not in window
        and "has not been verified for capture discontinuities" not in window,
        "L9 the hand-maintained list of seven 'verified' decoders -- and the "
        "sentence that drew the picture anyway -- are gone")
    law("internal static void DeclareInferredBitCells(" in uart
        and "DeclareInferredBitCells(result);" in uart
        and "DERIVED from the configured baud" in uart,
        "L10 B-7: an asynchronous bit cell declares its boundary is a guide")
    law("No cell is produced by dividing a word's span" in uart,
        "L11 B-7: and says explicitly that no cell comes from a span division")

    # no decoder may build a bit cell by cutting a word into equal pieces
    division = []
    for name in PROTOCOL_FILES + ["UartBytes.cs", "I2cBytes.cs", "ObservedClockBitGuide.cs"]:
        text = read(os.path.join(DEC, name))
        for m in re.finditer(r"BitAnnotations\.Add\(", text):
            window_txt = text[max(0, m.start() - 400):m.start()]
            if re.search(r"/\s*(?:bitCount|dataBits|bits|wordBits)\b", window_txt):
                division.append(name)
    witness("b7.span_division_sites", len(division))
    law(not division,
        "L12 B-7: no bit cell anywhere is produced by dividing a word's span",
        ",".join(division))

    for value in ("verdict.RowsDropped == 3", "AnnotationsDropped == 1",
                  "BitCellsDropped == 1", "seams[0] == 250"):
        law(value in tests, "L13 the battery asserts the measured witness", value)

    print()
    if FAILS:
        print("mirror_r646_gap_decode: %d LAW(S) FAILED" % len(FAILS))
        return 1
    print("mirror_r646_gap_decode: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
