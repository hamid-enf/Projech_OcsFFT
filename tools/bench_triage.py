#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""bench_triage — the bench log's own triage: one command, every number.

The standing law («بدون عدد، نه نظریه») made repeatable: parse a bench
log (the ocsfft-*.log the user drops, or a preserved
docs/logs/bench-*.log) and print the session map, the per-rung census
table, the outlier seconds (the storm class, the tick cost, the draw,
the fold-cap breaks, the freeze seconds), the B7 acceptance per DWELL
rung (stride/cadence/advance/staleness), and the wire's finals.

  python3 tools/bench_triage.py docs/logs/bench-2026-10-06-r282at-B7-463lines.log
  python3 tools/bench_triage.py <log> verify     # self-test on the B7 bench's own numbers

Pure stdlib; tolerant of BOM and \\r\\n. Exit 0 always (a triage tool
reports, it does not gate); `verify` exits 1 on any mismatch.
"""
import re
import sys
import statistics as st

CENSUS = "census build="


def parse(path):
    text = open(path, "rb").read().decode("utf-8-sig", "replace")
    lines = text.replace("\r\n", "\n").splitlines()
    cens = []
    events = {"starts": [], "runs": [], "finals": [], "exits": [],
              "freeze_on": [], "freeze_off": []}
    for i, l in enumerate(lines):
        if CENSUS in l:
            cens.append((i + 1, l))
        elif "OcsFFT starting" in l:
            events["starts"].append((i + 1, l))
        elif "Run start" in l:
            events["runs"].append((i + 1, l))
        elif "ENF board finals" in l:
            events["finals"].append((i + 1, l))
        elif "exited cleanly" in l:
            events["exits"].append((i + 1, l))
        elif "UI freeze detected" in l:
            events["freeze_on"].append((i + 1, l))
        elif "UI freeze ended" in l:
            events["freeze_off"].append((i + 1, l))
    return lines, cens, events


def num(l, key):
    m = re.search(re.escape(key) + r"=(-?[\d.]+)", l)
    return float(m.group(1)) if m else None


def cfg_of(l):
    m = re.search(r"cfg=(\d+)ch/(\d+)k/([\d.]+)ms", l)
    if not m:
        return None
    return dict(ch=int(m.group(1)), fs=int(m.group(2)) * 1000.0,
                w_ms=float(m.group(3)), cfg=m.group(0)[4:])


def ser_pts(l):
    """The ser unit law (R282at-B8, agent 2): FormatRate prints <1000
    BARE and >=1000 with a 'k' — ser=456 is 456 POINTS, ser=16.3 k/ch is
    16300. Every consumer reads points; the legend's misread (the
    '456k breach') was this exact unit trap."""
    m = re.search(r"ser=([\d.]+)\s*(k?)\s*/ch", l)
    if not m:
        return None
    return float(m.group(1)) * (1000.0 if m.group(2) == "k" else 1.0)


def row(l):
    r = cfg_of(l)
    if r is None:
        return None
    r["ln"] = 0
    r["t"] = int(re.search(r"t=(\d+)s", l).group(1))
    r["ser_pts"] = ser_pts(l)
    m_cint = re.search(r"cint=([\d.]+)", l)
    r["cint"] = float(m_cint.group(1)) if m_cint else None   # B8+: the census's own true interval
    m_fgap = re.search(r"fgap=([\d.]+)ms", l)
    r["fgap"] = float(m_fgap.group(1)) if m_fgap else None   # B9+: the run's worst frame gap, latched
    m_fftms = re.search(r"fftms=([\d.]+)ms", l)
    r["fftms"] = float(m_fftms.group(1)) if m_fftms else None   # B9+: the FFT live tick's own worst cost
    xq = re.search(r"xq=(-?\d+)\.\.(-?\d+)ms", l)
    for k in ("fps", "fmax", "gN", "upd", "rnd", "pin", "rwr", "dmax",
              "tmax", "utk", "tf", "pmax", "srs", "adv", "ser", "vis",
              "etk", "duty", "lag", "mir"):
        r[k] = num(l, k)
    r["xq"] = (int(xq.group(1)), int(xq.group(2))) if xq else None
    r["ln"] = 0
    return r


def vmin(rs, k):
    vals = [r[k] for r in rs if r.get(k) is not None]
    return min(vals) if vals else None

def vmax(rs, k):
    vals = [r[k] for r in rs if r.get(k) is not None]
    return max(vals) if vals else None

def vmed(rs, k):
    vals = [r[k] for r in rs if r.get(k) is not None]
    return st.median(vals) if vals else None

def fmt(v, spec="%2.0f"):
    return (spec % v) if v is not None else "?"


def slide_law(w_s, etk_s):
    """The B7 span law: min(W/8, max(pull interval, W/10)) — the 48 ms
    floor mirrors the label-stability floor's own clamp."""
    if w_s <= 0:
        return 0.048
    if etk_s <= 0:
        etk_s = 0.016
    return min(w_s / 8.0, max(max(etk_s, 0.048), w_s / 10.0))


def expected_ser_pts(w_s, fs, etk_s):
    """The fold's own arithmetic (the B4 law): budget, stride, buckets."""
    slide = slide_law(w_s, etk_s)
    span_pts = (w_s + slide) * fs
    budget = 8192   # the B4 law: the screen's own cap (the live fold's ceiling)
    stride = max(1, int(-(-int(span_pts) // budget)))
    buckets = min(budget, int(-(-int(span_pts) // stride)))
    return 2 * buckets, stride


def main(path, verify=False):
    lines, cens, ev = parse(path)
    rows = []
    for ln, l in cens:
        r = row(l)
        if r:
            r["ln"] = ln
            rows.append(r)

    print("== SESSION ==")
    print("  starts=%d runs=%d finals=%d clean_exits=%d freeze_pairs=%d"
          % (len(ev["starts"]), len(ev["runs"]), len(ev["finals"]),
             len(ev["exits"]), min(len(ev["freeze_on"]), len(ev["freeze_off"]))))
    for ln, l in ev["freeze_off"]:
        m = re.search(r"unresponsive for ([\d.]+) ms", l)
        if m and float(m.group(1)) >= 2000:
            print("  FREEZE %.0f ms  (line %d)" % (float(m.group(1)), ln))

    # ---- the rung table (dwell = n>=3 rows; churn rows ride the same table)
    rungs = {}
    for r in rows:
        rungs.setdefault(r["cfg"], []).append(r)
    print("\n== RUNGS (census rows; * = dwell n>=3) ==")
    hdr = ("%-18s %4s %7s %5s %5s %6s %5s %5s %6s %5s %5s %5s %6s %6s %11s")
    print(hdr % ("rung", "n", "fps", "tf", "utk", "pmax", "rwr", "upd",
                 "srs", "adv", "ser", "vis", "fgap", "fftms", "xq(med)"))
    for cfg, rs in rungs.items():
        dwell = len(rs) >= 3
        xq = rs[len(rs) // 2]["xq"]
        fmin, fmax = vmin(rs, "fps"), vmax(rs, "fps")
        print(hdr % (
            ("* " if dwell else "  ") + cfg, len(rs),
            ("%0.f-%0.f" % (fmin, fmax)) if fmin is not None else "?",
            fmt(vmin(rs, "tf")), fmt(vmax(rs, "utk")), fmt(vmax(rs, "pmax"), "%5.1f"),
            fmt(vmax(rs, "rwr")), fmt(vmax(rs, "upd")), fmt(vmax(rs, "srs")),
            fmt(vmax(rs, "adv")), fmt(vmax(rs, "ser_pts"), "%6.0f"), fmt(vmax(rs, "vis"), "%5.1f"),
            fmt(vmax(rs, "fgap"), "%5.0f"), fmt(vmax(rs, "fftms"), "%5.0f"),
            ("%d..%d" % xq) if xq else "-"))

    # ---- the outlier seconds (the named classes)
    print("\n== OUTLIERS ==")
    def flag(name, pred):
        hits = [r for r in rows if pred(r)]
        for r in hits[:12]:
            print("  %-10s %-16s t=%4ds fps=%s tf=%s upd=%s rwr=%s utk=%s pmax=%s srs=%s ser=%s (line %d)"
                  % (name, r["cfg"], r["t"], fmt(r["fps"]), fmt(r["tf"]), fmt(r["upd"]),
                     fmt(r["rwr"]), fmt(r["utk"]), fmt(r["pmax"], "%5.1f"), fmt(r["srs"]),
                     fmt(r["ser_pts"], "%6.0f"), r["ln"]))
        return len(hits)
    storm_n = 0
    # R282at-B8 (agent 1's correction): upd/rnd/pin/rwr are READ-AND-RESET
    # totals over the census's own interval — a stretched second reads as a
    # burst. cint= names the interval (B8 benches onward); pre-B8 logs get
    # the caveat, and the true per-second rate rides the line when cint is
    # there.
    have_cint = any(r.get("cint") for r in rows)
    for cfg, rs in rungs.items():
        med_upd = st.median([r["upd"] or 0 for r in rs])
        hits = [r for r in rs if (r["upd"] or 0) >= 150 and (r["upd"] or 0) >= 3.0 * max(1.0, med_upd)]
        storm_n += len(hits)
        for r in hits[:6]:
            rate = (" upd/s=%.0f" % (r["upd"] / 2.0 / r["cint"])) if r.get("cint") else ""
            print("  STORM      %-16s t=%4ds fps=%s tf=%s upd=%s%s rwr=%s utk=%s pmax=%s (line %d)"
                  % (cfg, r["t"], fmt(r["fps"]), fmt(r["tf"]), fmt(r["upd"]), rate,
                     fmt(r["rwr"]), fmt(r["utk"]), fmt(r["pmax"], "%5.1f"), r["ln"]))
    if not have_cint:
        print("  (caveat: no cint= in this log — pre-B8 census intervals are"
              " unknown; a STORM row may be a stretched interval's average,"
              " agent 1's B7 find: upd=544 over 5.75 s = 47.3/s, no burst)")
    for name, pred in (
            ("TICK", lambda r: (r["utk"] or 0) >= 50),
            ("FREEZE_S", lambda r: (r["fps"] or 99) <= 15),
            ("DRAW", lambda r: (r["dmax"] or 0) >= 100),
            ("SER_CAP", lambda r: (r["ser_pts"] or 0) >= 20480.0),   # points: > the B4 budget (8192 buckets x 2 + eps)
            ("GAPS", lambda r: (r["gN"] or 0) >= 5),
            ("SRS", lambda r: (r["srs"] or 0) >= 100)):
        n = flag(name, pred)
        if n == 0:
            print("  %-10s none" % name)
    if storm_n == 0:
        print("  %-10s none" % "STORM")

    # ---- the B7 acceptance, per DWELL rung
    print("\n== B7 ACCEPTANCE (dwell rungs; a cap breach on a knob-turn second is a")
    print("   transition artifact — read the per-row outliers before calling FAIL) ==")
    print("%-18s %-22s %-24s %-16s %-14s" % ("rung", "stride(ser)", "cadence(rwr)", "advance(adv)", "staleness(srs)"))
    for cfg, rs in sorted(rungs.items()):
        if len(rs) < 3:
            continue
        base = rs[len(rs) // 2]
        w_s = base["w_ms"] / 1000.0
        fs = base["fs"]
        etk_med = vmed(rs, "etk")
        etk_s = (etk_med if etk_med is not None else 17.0) / 1000.0
        ser_max = max(r["ser_pts"] or 0 for r in rs)
        exp_pts, stride = expected_ser_pts(w_s, fs, etk_s)
        ser_v = "PASS" if ser_max <= max(16400.0, 1.15 * exp_pts) else "FAIL"
        quantum = max(etk_s, w_s / 10.0)
        fps_m = vmed(rs, "fps")
        fps_med = fps_m if fps_m is not None else 30.0
        exp_rwr = base["ch"] * min(fps_med, 1.0 / quantum)
        rwr_m = vmed(rs, "rwr")
        rwr_med = rwr_m if rwr_m is not None else 0.0
        cad_v = "PASS" if abs(rwr_med - exp_rwr) <= max(0.5 * exp_rwr, 8) else "LOOK(%0.f vs %.0f)" % (rwr_med, exp_rwr)
        adv_cap_ms = 1000.0 * min(w_s / 8.0, quantum)
        adv_max = max(r["adv"] or 0 for r in rs)
        adv_v = "PASS" if adv_max <= adv_cap_ms + 2.0 else "FAIL"
        srs_bound = 1000.0 * max(etk_s + 0.017, w_s / 10.0)
        srs_max = max(r["srs"] or 0 for r in rs)
        srs_v = "PASS" if srs_max <= srs_bound + 40.0 else "FAIL"
        print("%-18s %-22s %-24s %-16s %-14s" % (
            cfg,
            "%s %.1fk(exp %.1fk s%d)" % (ser_v, ser_max / 1000.0, exp_pts / 1000.0, stride),
            "%s %.0f/s" % (cad_v, rwr_med),
            "%s %.0f<=%.0fms" % (adv_v, adv_max, adv_cap_ms),
            "%s %.0f<=%.0fms" % (srs_v, srs_max, srs_bound)))

    # ---- the wire
    print("\n== WIRE (finals) ==")
    for ln, l in ev["finals"]:
        m = re.search(r"produced (\d+), sent (\d+), dropped (\d+)", l)
        w = re.search(r"wire: (\d+) dseq gap\(s\), \d+ garbage datagram\(s\), (\d+) overflow event\(s\), (\d+) sample\(s\) unaccounted, (\d+) sample\(s\) emitted", l)
        if m and w:
            print("  line %d: produced=%s sent=%s dropped=%s | dseq_gaps=%s unaccounted=%s emitted=%s"
                  % (ln, m.group(1), m.group(2), m.group(3), w.group(1), w.group(3), w.group(4)))
    return rows, rungs, ev


def verify(path):
    """The tool's self-test on the B7 bench's own numbers (the hand
    triage's verdicts, now asserted): a triage tool that cannot
    reproduce the round's own evidence is itself a bug."""
    rows, rungs, ev = main(path)
    bad = []
    def want(cond, msg):
        if not cond:
            bad.append(msg)
    want(len(ev["starts"]) == 1, "sessions != 1")
    want(len(ev["runs"]) == 3, "runs != 3")
    want(len(ev["exits"]) == 1, "clean exits != 1")
    big = [float(re.search(r"unresponsive for ([\d.]+) ms", l).group(1))
           for _, l in ev["freeze_off"]]
    want(any(d >= 6000 for d in big), "no >=6s freeze found")
    dwell = rungs.get("2ch/100k/50ms", [])
    want(len(dwell) == 180, "50ms dwell rows != 180 (%d)" % len(dwell))
    med_fps = st.median([r["fps"] for r in dwell if r["fps"] is not None])
    want(40 <= med_fps <= 45, "50ms median fps %.0f not in [40,45]" % med_fps)
    storms = [r for cfg, rs in rungs.items()
              for r in rs
              if (r["upd"] or 0) >= 150 and (r["upd"] or 0) >= 3.0 * max(1.0, st.median([x["upd"] or 0 for x in rs]))]
    want(len(storms) == 2, "storm rows != 2 (%d)" % len(storms))
    want(sorted(r["t"] for r in storms) == [27, 33], "storm rows not t=27/33")
    utk_max = max((r["utk"] or 0) for r in rows)
    want(utk_max == 270, "utk max != 270 (%.0f)" % utk_max)
    ser_top = max((r["ser_pts"] or 0) for r in rows)
    want(16000 <= ser_top <= 16400, "ser max must sit at the B4 budget cap 16.4k pts (%.0f)" % ser_top)
    rows_02 = [r for r in rungs.get("2ch/1000k/0.2ms", []) if r["ser_pts"] is not None]
    want(rows_02 and all(454 <= r["ser_pts"] <= 456 for r in rows_02),
         "the 0.2ms dwell's ser must read 454-456 POINTS (the unit law, agent 2)")
    # agent 1's interval arithmetic: the t=33 "storm" row's census interval
    # is the previous census line's timestamp to its own — 5.749 s, so
    # 544 appends = 47.3 passes/s per channel, NOT a 272/s burst
    import datetime
    _, cens, _ = parse(path)
    line33 = next((ln for ln, l in cens if " t=33s" in l), None)
    if line33 is not None:
        ts = lambda l: datetime.datetime.strptime(re.match(r"(\d\d:\d\d:\d\d\.\d\d\d)", l).group(1), "%H:%M:%S.%f")
        prev_ln, prev = max((ln2, l) for ln2, l in cens if ln2 < line33)
        cur = next(l for ln2, l in cens if ln2 == line33)
        interval = (ts(cur) - ts(prev)).total_seconds()
        want(5.0 <= interval <= 6.5, "the t=33 storm row's census interval %.3f not in [5,6.5]" % interval)
        want(abs(544.0 / 2 / interval - 47.3) < 2.0,
             "the storm's true rate %.1f != ~47.3 passes/s (agent 1's correction)" % (544.0 / 2 / interval))
    rung_1s = rungs.get("2ch/1000k/1000ms", [])
    want(rung_1s and min(r["fps"] or 99 for r in rung_1s) == 7, "1s rung min fps != 7")
    fin = max((l for _, l in ev["finals"]),
              key=lambda l: int(re.search(r"produced (\d+)", l).group(1)))
    want("produced 125155031" in fin, "finals produced mismatch")
    want("28 dseq gap(s)" in fin, "finals dseq gaps mismatch")
    want("337259 sample(s) unaccounted" in fin, "finals unaccounted mismatch")
    print("\n%s" % ("VERIFY: all assertions PASS (the tool reproduces the hand triage)"
                    if not bad else "VERIFY FAILED:\n  - " + "\n  - ".join(bad)))
    return 0 if not bad else 1


if __name__ == "__main__":
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(0)
    p = sys.argv[1]
    if len(sys.argv) > 2 and sys.argv[2] == "verify":
        sys.exit(verify(p))
    main(p)
