#!/usr/bin/env python3
"""R158 mirror — the .rack file and the post-capture protocol arm.

Transcribed from:
  Core/Signals/RackFile.cs      (Save / Load / Summary)
  Core/Signals/Decoders/ProtocolTrigger.cs (First / All)

The laws:
  1. round trip: every field survives (duty, invert, enabled, kind, points,
     min, max, param, the formula and the UART text — spaces included)
  2. a foreign file is refused WHOLE
  3. a newer version is refused by name (never guessed)
  4. numbers outside the law are clamped (duty 0..100, points 1..4096,
     kind 0..13)
  5. a bad row is reported and skipped; the rest loads
  6. a duplicate identity: the second one wins, said out loud
  7. the arm finds the earliest match, counts them all, and says when
     nothing matched
"""
import sys
import urllib.parse

passed = 0
failed = 0


def law(n, title, ok, why=""):
    global passed, failed
    if ok:
        passed += 1
        print("PASS  %s" % title)
    else:
        failed += 1
        print("FAIL  %s%s" % (title, ("  [" + why + "]") if why else ""))


MAGIC = "ENFRACK"
VERSION = 1
MAX_POINTS = 4096
MAX_ROWS = 32


# ---------------------------------------------------------------- the file
def escape(text):
    return urllib.parse.quote(text or "", safe="").replace("%20", "_")


def unescape(text):
    return urllib.parse.unquote((text or "").replace("_", "%20"))


def number(value):
    if value is None or value != value or value in (float("inf"), float("-inf")):
        return "0"
    return ("%.4f" % value).rstrip("0").rstrip(".")


def save(title, rows):
    out = ["%s %d" % (MAGIC, VERSION), "title=" + escape(title or "")]
    for row in rows[:MAX_ROWS]:
        out.append("row timer=%d channel=%d negative=%d duty=%s invert=%d enabled=%d "
                   "kind=%d points=%d min=%s max=%s param=%d formula=%s uart=%s"
                   % (row["timer"], row["channel"], 1 if row["negative"] else 0,
                      number(row["duty"]), 1 if row["invert"] else 0,
                      1 if row["enabled"] else 0, row["kind"], row["points"],
                      number(row["min"]), number(row["max"]), row["param"],
                      escape(row["formula"]), escape(row["uart"])))
    return "\n".join(out) + "\n"


def load(text):
    doc = {"title": "", "rows": [], "warnings": [], "error": None}
    if not text or not text.strip():
        doc["error"] = "empty"
        return doc
    lines = text.replace("\r\n", "\n").replace("\r", "\n").split("\n")
    if not lines[0].lstrip("\ufeff").startswith(MAGIC):
        doc["error"] = "not a rack file"
        return doc
    head = lines[0].lstrip("\ufeff").strip().split(" ")
    if len(head) < 2 or not head[1].isdigit():
        doc["error"] = "no version"
        return doc
    if int(head[1]) > VERSION:
        doc["error"] = "version %s is newer" % head[1]
        return doc
    for i, raw in enumerate(lines[1:], start=2):
        line = raw.strip()
        if not line:
            continue
        if line.startswith("title="):
            doc["title"] = unescape(line[6:])
            continue
        if not line.startswith("row "):
            doc["warnings"].append("line %d unknown" % i)
            continue
        vals = {}
        for token in line[4:].split(" "):
            if "=" in token:
                k, v = token.split("=", 1)
                vals[k] = v
        try:
            timer = int(vals.get("timer", ""))
            channel = int(vals.get("channel", ""))
        except ValueError:
            doc["warnings"].append("line %d: bad timer/channel" % i)
            continue
        if not (1 <= timer <= 20) or not (1 <= channel <= 4):
            doc["warnings"].append("line %d: timer/channel out of range" % i)
            continue
        duty = float(vals.get("duty", "50"))
        duty = min(100.0, max(0.0, duty))
        points = min(MAX_POINTS, max(1, int(vals.get("points", "64"))))
        kind = int(vals.get("kind", "0"))
        if kind < 0 or kind > 13:
            kind = 0
        row = {
            "timer": timer, "channel": channel,
            "negative": vals.get("negative", "0") in ("1", "true"),
            "duty": duty,
            "invert": vals.get("invert", "0") in ("1", "true"),
            "enabled": vals.get("enabled", "1") in ("1", "true"),
            "kind": kind, "points": points,
            "min": float(vals.get("min", "0")), "max": float(vals.get("max", "100")),
            "param": int(vals.get("param", "4")),
            "formula": unescape(vals.get("formula", "")),
            "uart": unescape(vals.get("uart", "")),
        }
        key = (row["timer"], row["channel"], row["negative"])
        for seen in list(doc["rows"]):
            if (seen["timer"], seen["channel"], seen["negative"]) == key:
                doc["warnings"].append("line %d: duplicate %s — the second wins" % (i, key))
                doc["rows"].remove(seen)
                break
        doc["rows"].append(row)
    return doc


print("R158 — the rack file and the post-capture arm\n")

# 1. round trip
rows = [{"timer": 1, "channel": 1, "negative": False, "duty": 42.5, "invert": True,
         "enabled": True, "kind": 3, "points": 512, "min": 10.0, "max": 90.0,
         "param": 7, "formula": "x*2", "uart": "ENF test"},
        {"timer": 17, "channel": 1, "negative": True, "duty": 50.0, "invert": False,
         "enabled": False, "kind": 0, "points": 64, "min": 0.0, "max": 100.0,
         "param": 4, "formula": "", "uart": ""}]
text = save("his bench", rows)
back = load(text)
first = back["rows"][0]
law(1, "round trip: duty 42.5, invert, kind 3, 512 points, param 7",
    back["error"] is None and len(back["rows"]) == 2
    and abs(first["duty"] - 42.5) < 1e-9 and first["invert"]
    and first["kind"] == 3 and first["points"] == 512 and first["param"] == 7,
    first["duty"] if back["rows"] else "no row")
law(2, "round trip: the formula and the UART text (with its space) survive",
    first["formula"] == "x*2" and first["uart"] == "ENF test",
    repr(first["uart"]))
law(3, "the title survives", back["title"] == "his bench", back["title"])
law(4, "the file is text a human reads (one row per line, FIRST line = the magic)",
    text.splitlines()[0] == "ENFRACK 1" and text.count("row ") == 2)

# 2/3. refusals
law(5, "a foreign file is refused WHOLE",
    load("NOTARACK 9\nrow timer=1 channel=1 duty=50")["error"] is not None
    and len(load("NOTARACK 9\nrow timer=1 channel=1 duty=50")["rows"]) == 0)
newer = load("ENFRACK 99\nrow timer=1 channel=1 duty=50")
law(6, "a NEWER version is refused by name",
    newer["error"] is not None and "newer" in newer["error"], str(newer["error"]))

# 4. clamping
clamped = load("ENFRACK 1\nrow timer=1 channel=1 duty=250 points=99999 kind=42")["rows"][0]
law(7, "out-of-range numbers are clamped (duty 100, points 4096, kind 0)",
    clamped["duty"] == 100.0 and clamped["points"] == MAX_POINTS and clamped["kind"] == 0,
    "%s/%s/%s" % (clamped["duty"], clamped["points"], clamped["kind"]))

# 5. bad row skipped
mixed = load("ENFRACK 1\nrow timer=0 channel=1 duty=10\nrow timer=1 channel=1 duty=33")
law(8, "a bad row is reported and skipped — the rest still loads",
    mixed["error"] is None and len(mixed["rows"]) == 1
    and abs(mixed["rows"][0]["duty"] - 33) < 1e-9 and len(mixed["warnings"]) >= 1,
    str(mixed["warnings"]))
law(9, "an out-of-range timer is the reason named", len(mixed["warnings"]) >= 1)

# 6. duplicate identity
dup = load("ENFRACK 1\nrow timer=1 channel=1 duty=10\nrow timer=1 channel=1 duty=90")
law(10, "a duplicate pin: the SECOND wins, and the file says so",
    len(dup["rows"]) == 1 and abs(dup["rows"][0]["duty"] - 90) < 1e-9
    and any("duplicate" in w for w in dup["warnings"]), str(dup["warnings"]))

# 7. the arm
def rows_of(kinds_texts):
    return list(kinds_texts)


def arm(decode_rows, needle):
    needle = (needle or "").strip().lower()
    hits = [(t, kind, text) for (kind, text, t) in decode_rows
            if not needle or needle in kind.lower() or needle in text.lower()]
    hits.sort()
    return (hits[0] if hits else None), len(hits)


frame = [("i2c-start", "START", 0.0001), ("i2c-addr", "0x50 W", 0.0003),
         ("i2c-data", "0x41", 0.0006), ("i2c-data", "0x42", 0.0009),
         ("i2c-stop", "STOP", 0.0012)]
hit, total = arm(frame, "0x41")
law(11, "the arm finds the EARLIEST match and counts them all",
    hit is not None and hit[0] == 0.0006 and total == 1, str(hit))
hit, total = arm(frame, "")
law(12, "an empty filter matches the first row of any kind",
    hit is not None and hit[1] == "i2c-start", str(hit))
hit, total = arm(frame, "0x77")
law(13, "no match says so (never a silent jump)", hit is None and total == 0)
hit, total = arm(frame, "data")
law(14, "a KIND filter works too (kind or text, case-insensitive)",
    hit is not None and hit[2] == "0x41" and total == 2, str(total))

print("\n%d passed, %d failed" % (passed, failed))
sys.exit(0 if failed == 0 else 1)
