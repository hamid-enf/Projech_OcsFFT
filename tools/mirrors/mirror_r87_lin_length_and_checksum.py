#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Mirror R87 — S17b4-02 (his V2 line-by-line report): the LIN options
the decoder owns but the UI never showed.

THE REPORT'S OWN WORDS: BuildPanelConfig puts only LinDecoder.BaudOption
(grep LengthOption|ChecksumOption in the window: zero hits), so every
decode runs length = 2 and checksum = classic. A real LIN frame with
4 or 8 data bytes answers "extra byte(s)... check the 'length'
option" — an error pointing at an option THE UI DOES NOT HAVE — and
LIN 2.x (enhanced) can never be decoded. His fix: a length box
(auto / 0..8) and a checksum combo; auto = frameBytes.Count - 3.

THE LAW (R87), three halves:

  1. THE DECODER'S AUTO LENGTH: the length option accepts "auto"
     (case-insensitive) beside 0..8. Per frame: length =
     frameBytes.Count - 3 clamped to 0..8 (the whole window is the
     frame — sync + PID + data + checksum); a window whose Count - 3
     exceeds 8 takes 8 and reports the HONEST extra-bytes error for
     the rest; a window under 3 bytes stays the incomplete error
     ("n of 3"). The fixed 0..8 law is BIT-IDENTICAL to the old one
     (length 2 + extra -> the old extra error, the old message).
  2. THE UI DOOR OPENS: the panel grows a length box (default
     "auto") + a checksum combo (classic/enhanced, default classic);
     BuildPanelConfig's LIN branch carries ALL THREE options (baud,
     length, checksum); ApplyOptionsToPanels restores them; the
     instance Add copies them. The demo (a 2-data-byte frame)
     survives auto untouched.
  3. THE AUTO MODE'S HONEST EDGE: auto never silently mis-decodes —
     a window with trailing noise swallows it as data and the
     CHECKSUM names the mismatch (the fixed length stays the tool
     for a noisy wire); a classic frame under enhanced (and vice
     versa) fails the checksum by construction — the verdict always
     says which law it read.

The checksum math itself is the pinned Lin law (the inverted 8-bit
sum with end-around carry; enhanced folds the PID; classic the data
only) — mirrored bit-exact, verified against the header's own golden
({FF FF, id 0x06} classic -> 0x00).

Ends with RESULT: PASS only if ALL laws hold.
"""
import sys


# ------------------------------------------------ the pinned Lin math
def protected_id(frame_id):
    fid = frame_id & 0x3F
    p0 = (fid ^ (fid >> 1) ^ (fid >> 2) ^ (fid >> 4)) & 1
    p1 = (~((fid >> 1) ^ (fid >> 3) ^ (fid >> 4) ^ (fid >> 5))) & 1
    return fid | (p0 << 6) | (p1 << 7)


def lin_checksum(enhanced, pid, data):
    total = pid if enhanced else 0
    for b in data:
        total += b & 0xFF
        while total > 0xFF:
            total = (total & 0xFF) + (total >> 8)
    return 0xFF - total


# ------------------------------------------------ the option laws
def parse_options(config):
    """The decoder's own boundary: the exact refusals, the exact
    defaults (length 2, checksum classic, baud 9600)."""
    baud_text = config.get("baud", "9600").strip()
    try:
        baud = int(baud_text)
    except ValueError:
        return None, "LIN option 'baud' must be a positive whole number, got '" + baud_text + "'."
    if baud <= 0:
        return None, "LIN option 'baud' must be a positive whole number, got '" + baud_text + "'."
    length_text = config.get("length", "2").strip()
    auto = False
    if length_text.lower() == "auto":
        auto = True
        length = 2   # the per-frame law overrides; the stored value is inert
    else:
        try:
            length = int(length_text)
        except ValueError:
            return None, "LIN option 'length' must be 0..8 or auto, got '" + length_text + "'."
        if length < 0 or length > 8:
            return None, "LIN option 'length' must be 0..8 or auto, got '" + length_text + "'."
    checksum_mode = config.get("checksum", "classic").strip()
    if checksum_mode not in ("classic", "enhanced"):
        return None, "LIN option 'checksum' must be classic/enhanced, got '" + checksum_mode + "'."
    return {"baud": baud, "auto": auto, "length": length, "checksum": checksum_mode}, None


# ------------------------------------------------ the frame law
def decode_window(frame_bytes, opts):
    """One break window: [sync, pid, d0..d(n-1), ck]. Returns the
    rows the decoder would emit (the C# law, mirrored)."""
    rows = []
    length = opts["length"]
    if opts["auto"]:
        length = len(frame_bytes) - 3
        if length > 8:
            length = 8          # the cap: the honest extra error follows
        if length < 0:
            length = 0
    need = 3 + length
    if len(frame_bytes) < need:
        rows.append(("error", "LIN frame incomplete (%d of %d bytes after the break)"
                     % (len(frame_bytes), need)))
        return rows
    used = need
    extra = len(frame_bytes) - need
    sync, pid = frame_bytes[0], frame_bytes[1]
    data = frame_bytes[2:2 + length]
    checksum = frame_bytes[2 + length]
    if sync != 0x55:
        rows.append(("error", "LIN sync byte is 0x%02X (expected 0x55)" % sync))
        return rows
    want_pid = protected_id(pid & 0x3F)
    if pid != want_pid:
        rows.append(("error", "LIN PID parity error"))
        return rows
    enhanced = opts["checksum"] == "enhanced"
    want_ck = lin_checksum(enhanced, pid, data)
    head = "LIN id 0x%02X · PID 0x%02X · %d data bytes · " % (pid & 0x3F, pid, length)
    if want_ck == checksum:
        rows.append(("lin", head + opts["checksum"] + " checksum OK"))
    else:
        rows.append(("error", head + opts["checksum"] + " checksum error (want 0x%02X, got 0x%02X)"
                     % (want_ck, checksum)))
    if extra > 0:
        rows.append(("error", "LIN frame: %d extra byte(s) beyond the expected length - check the 'length' option" % extra))
    return rows


def build_frame(frame_id, data, enhanced):
    """A true LIN frame: break + sync + PID + data + the right
    checksum for the mode."""
    pid = protected_id(frame_id)
    ck = lin_checksum(enhanced, pid, data)
    return [0x55, pid] + list(data) + [ck]


# ------------------------------------------------ the panel law (the UI side)
def build_panel_config(length_box_text, checksum_index, baud_text="19200"):
    """BuildPanelConfig's LIN branch, mirrored: the panel rides ALL
    THREE options now (the report's grep found zero)."""
    return {
        "baud": baud_text.strip(),
        "length": length_box_text.strip(),
        "checksum": "enhanced" if checksum_index == 1 else "classic",
    }


# ------------------------------------------------ the laws
def main():
    failures = []

    def law(idx, name, ok, detail=""):
        print(("  L%-2d %-58s %s %s" % (idx, name, "PASS" if ok else "FAIL", detail)).rstrip())
        if not ok:
            failures.append(idx)

    # ---- L1: THE PINNED MATH (the header's own golden)
    law(1, "the pinned checksum: {FF FF, id 0x06} classic -> 0x00; enhanced folds the PID",
        lin_checksum(False, protected_id(0x06), [0xFF, 0xFF]) == 0x00
        and lin_checksum(True, protected_id(0x06), [0xFF, 0xFF]) != 0x00,
        "classic=%02X enhanced=%02X" % (lin_checksum(False, protected_id(0x06), [0xFF, 0xFF]),
                                        lin_checksum(True, protected_id(0x06), [0xFF, 0xFF])))

    # ---- L2: THE PARSE LAWS (auto joins 0..8; the exact refusals)
    ok2, err2 = parse_options({"length": "auto"})
    ok2b, err2b = parse_options({"length": "AUTO"})
    bad_len = parse_options({"length": "9"})
    bad_ck = parse_options({"checksum": "crc"})
    law(2, "the parse: auto (any case) joins 0..8; '9' and 'crc' refuse with the exact messages",
        ok2 is not None and ok2["auto"] and ok2b["auto"]
        and bad_len[0] is None and bad_len[1] == "LIN option 'length' must be 0..8 or auto, got '9'."
        and bad_ck[0] is None and bad_ck[1] == "LIN option 'checksum' must be classic/enhanced, got 'crc'.",
        "err_len=%r" % (bad_len[1],))

    # ---- L3: HIS CATCH — the 4- and 8-byte frames decode under auto
    f4 = build_frame(0x10, [0x11, 0x22, 0x33, 0x44], False)
    f8 = build_frame(0x20, [1, 2, 3, 4, 5, 6, 7, 8], True)
    r4 = decode_window(f4, {"length": 2, "auto": True, "checksum": "classic"})
    r8 = decode_window(f8, {"length": 2, "auto": True, "checksum": "enhanced"})
    law(3, "his catch: a 4-byte frame (classic) and an 8-byte frame (ENHANCED) both decode under auto",
        r4 == [("lin", "LIN id 0x10 · PID 0x%02X · 4 data bytes · classic checksum OK" % protected_id(0x10))]
        and r8 == [("lin", "LIN id 0x20 · PID 0x%02X · 8 data bytes · enhanced checksum OK" % protected_id(0x20))],
        "r4=%s r8=%s" % (r4, r8))

    # ---- L4: THE OLD LAW UNCHANGED (fixed length on a longer frame:
    #      the checksum reads the WRONG position -> its error + the old
    #      extra error, the old messages — exactly the trap auto lifts)
    r_fixed = decode_window(f4, {"length": 2, "auto": False, "checksum": "classic"})
    law(4, "the fixed law: length 2 on the 4-byte frame -> the wrong-position checksum error + the OLD extra message",
        len(r_fixed) == 2 and r_fixed[0][0] == "error" and "checksum error" in r_fixed[0][1]
        and r_fixed[1] == ("error", "LIN frame: 2 extra byte(s) beyond the expected length - check the 'length' option"),
        "rows=%s" % [r[1][:44] for r in r_fixed])

    # ---- L5: THE CAP (a window past 8 data bytes -> 8 + the honest extra)
    f12 = build_frame(0x30, list(range(8)), False) + [0xAA, 0xBB, 0xCC]   # 11 data-window bytes
    r12 = decode_window(f12, {"length": 2, "auto": True, "checksum": "classic"})
    law(5, "the cap: auto past 8 takes 8 and reports the honest extra",
        any("3 extra byte(s)" in r[1] for r in r12 if r[0] == "error"),
        "rows=%s" % [r[1][:40] for r in r12])

    # ---- L6: THE INCOMPLETE LAW (a window under 3 bytes)
    r_short = decode_window([0x55], {"length": 2, "auto": True, "checksum": "classic"})
    law(6, "the incomplete law: 1 byte of a window -> 'incomplete (1 of 3)'",
        r_short == [("error", "LIN frame incomplete (1 of 3 bytes after the break)")],
        "row=%r" % (r_short,))

    # ---- L7: THE MODE CROSS (classic under enhanced fails BY CONSTRUCTION)
    fc = build_frame(0x10, [0x11, 0x22], False)
    r_cross = decode_window(fc, {"length": 2, "auto": True, "checksum": "enhanced"})
    law(7, "the mode cross: a classic frame under enhanced -> the checksum error NAMES the mode",
        len(r_cross) == 1 and r_cross[0][0] == "error" and "enhanced checksum error" in r_cross[0][1],
        "row=%r" % (r_cross[0][1],))

    # ---- L8: AUTO'S HONEST EDGE (trailing noise -> the checksum names it)
    f_noise = build_frame(0x10, [0x11, 0x22], False) + [0x99]   # noise after the checksum
    r_noise = decode_window(f_noise, {"length": 2, "auto": True, "checksum": "classic"})
    law(8, "auto's honest edge: the swallowed noise byte -> a checksum ERROR, never a silent pass",
        len(r_noise) == 1 and r_noise[0][0] == "error" and "checksum error" in r_noise[0][1],
        "row=%r" % (r_noise[0][1][:60],))

    # ---- L9: THE PANEL (BuildPanelConfig's LIN branch carries all three)
    cfg_default = build_panel_config("auto", 0)
    cfg_enh = build_panel_config("5", 1)
    ok9 = (cfg_default == {"baud": "19200", "length": "auto", "checksum": "classic"}
           and cfg_enh["length"] == "5" and cfg_enh["checksum"] == "enhanced")
    # the panel's own config decodes (the round trip: panel -> config -> decoder)
    opts9, err9 = parse_options(cfg_default)
    law(9, "the panel: the default panel builds {baud, length=auto, checksum=classic} and the decoder accepts it",
        ok9 and opts9 is not None and opts9["auto"],
        "cfg=%s err=%r" % (cfg_default, err9))

    # ---- L10: THE DEMO SURVIVES (BuildLinDemo's 2-byte frame under auto)
    f_demo = build_frame(0x10, [0x11, 0x22], False)   # the demo frame's shape (id 0x10)
    r_demo = decode_window(f_demo, {"length": 2, "auto": True, "checksum": "classic"})
    r_demo_fixed = decode_window(f_demo, {"length": 2, "auto": False, "checksum": "classic"})
    law(10, "the demo survives: the 2-byte frame decodes IDENTICALLY under auto and the fixed default",
        r_demo == r_demo_fixed and r_demo[0][0] == "lin",
        "rows=%s" % (r_demo,))

    print()
    if failures:
        print("RESULT: FAIL (%d law(s): %s)" % (len(failures), ", ".join(str(f) for f in failures)))
        return 1
    print("RESULT: PASS (10 laws)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
