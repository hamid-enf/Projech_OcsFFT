#!/usr/bin/env python3
"""Example-sweep log evaluator (2027-01-05).

Usage: python3 analyze_run_log.py <logfile> [...more logs]

Parses one or more OcsFFT daily logs, groups everything by sim run
(SIM start .. SIM stop), and prints a per-run evaluation table:
stop stats, SIMTRACE telemetry ranges, FSCALE_CROSS events, last
METER means, and RUN_EVAL regulator verdicts (present from the
2027-01-05 example-sweep expansion; older logs simply lack them).

Regulation heuristic (printed, never hidden):
  - fb-sensed switching classes (2 buck, 3 boost, 10 flyback-ctrl)
    with regVfbV > 0: ratio = vfb / regVfbV
  - otherwise, if regVoutV > 0: ratio = vout / regVoutV
  ratio in [0.90, 1.10] -> REG-OK, below -> LOW, above -> HIGH.
  Class 4 (inverting) and adj-linear parts need manual judgement;
  the raw numbers are always printed next to the tag.
"""
import re
import sys


def fnum(pat, s):
    m = re.search(pat, s)
    if not m:
        return None
    try:
        return float(m.group(1))
    except ValueError:
        return None


def kv(s, key):
    # space-anchored: bare "t=" would match inside "sheet=Example"
    # (and "h=" inside "ph=") — all log fields are space-separated.
    return fnum(r"(?:^|\s)" + re.escape(key) + r"=([-\d\.E+]+)", s)


class Run:
    def __init__(self, n, sheet):
        self.n = n
        self.sheet = sheet
        self.traces = []
        self.meters = {}
        self.crosses = []
        self.stop = {}
        self.evals = []
        self.frozen = 0


def parse(path):
    runs = {}
    order = []
    cur = None
    for raw in open(path, encoding="utf-8-sig", errors="replace"):
        ln = raw.rstrip("\n")
        if "UI freeze detected" in ln and cur is not None:
            cur.frozen += 1
        m = re.search(r"SIM start run=(\d+) sheet=(.*?) components=", ln)
        if m:
            cur = Run(int(m.group(1)), m.group(2).strip())
            runs[cur.n] = cur
            order.append(cur.n)
            continue
        m = re.search(r"SIM stop run=(\d+)", ln)
        if m:
            r = runs.get(int(m.group(1)), cur)
            if r is not None:
                for k in ("t", "wall_s", "ratio_rt", "maxStepMs",
                          "retry", "factor", "gaps", "dropped"):
                    v = kv(ln, k)
                    if v is not None:
                        r.stop[k] = v
                cur = r
            continue
        m = re.search(r"RUN_EVAL run=(\d+) reg=(\d+) (.*)", ln)
        if m:
            r = runs.get(int(m.group(1)), cur)
            if r is not None:
                r.evals.append(m.group(3))
            continue
        if "SIMTRACE" in ln and cur is not None:
            cur.traces.append({
                "simT": kv(ln, "simT"), "h": kv(ln, "h"),
                "fscale": kv(ln, "fscale"), "trip": kv(ln, "trip"),
                "duty": kv(ln, "duty"), "iswpk": kv(ln, "iswpk"),
                "vfb": kv(ln, "vfb"),
            })
            continue
        if "FSCALE_CROSS" in ln and cur is not None:
            cur.crosses.append(ln.split("FSCALE_CROSS", 1)[1].strip())
            continue
        m = re.search(r"METER id=(\S+) kind=\S+ t=([\d\.]+).*mean=([\d\.]+)", ln)
        if m and cur is not None:
            cur.meters[m.group(1)] = (float(m.group(2)), float(m.group(3)))
            continue
    return [runs[n] for n in order]


def rng(vals):
    v = [x for x in vals if x is not None]
    if not v:
        return "-"
    return f"{min(v):.3g}..{max(v):.3g} (last {v[-1]:.3g})"


def verdict(ev, traces=None):
    cls = kv(ev, "cls")
    vfb, rv = kv(ev, "vfb"), kv(ev, "regVfbV")
    vout, ro = kv(ev, "vout"), kv(ev, "regVoutV")
    if cls is not None and int(cls) == 4:
        return "INVERTING (judge manually)"
    if cls == 10.0 and rv and rv > 0 and traces:
        # 2027-01-08: RUN_EVAL vfb is one instantaneous sample of a
        # ripple-bearing FB node (sweep3 run3 read 3.04 while the
        # tick median sat at ~2.5). Judge by the tick median over
        # regulated-region samples when enough exist.
        vals = sorted(t["vfb"] for t in traces
                      if t.get("vfb") is not None and t["vfb"] > 0.5 * rv)
        if len(vals) >= 5:
            med = vals[len(vals) // 2]
            r = med / rv
            tag = "REG-OK" if 0.90 <= r <= 1.10 else \
                ("LOW" if r < 0.90 else "HIGH")
            return f"{tag} (cls10 tick-median vfb/regVfbV={r:.3f}, n={len(vals)})"
    if cls == 10.0 and rv and rv > 0 and vfb is not None \
            and abs(vfb) < 0.05 * rv:
        return "COMP-MODE (fb~0 expected; secondary output not " \
            "in RUN_EVAL - inconclusive)"
    if cls == 2.0 and ro and rv and abs(ro - rv) > 1e-9 \
            and vfb is not None:
        # fixed-output buck: Adj pin sits on the output node, so
        # raw vfb IS the output voltage (target = regVoutV)
        r = vfb / ro
        tag = "REG-OK" if 0.90 <= r <= 1.10 else ("LOW" if r < 0.90 else "HIGH")
        return f"{tag} (fixed: vfb/regVoutV={r:.3f})"
    if cls in (2.0, 3.0, 10.0) and rv and rv > 0 and vfb is not None:
        r = vfb / rv
        tag = "REG-OK" if 0.90 <= r <= 1.10 else ("LOW" if r < 0.90 else "HIGH")
        return f"{tag} (vfb/regVfbV={r:.3f})"
    if ro and ro > 0 and vout is not None:
        r = vout / ro
        tag = "REG-OK" if 0.90 <= r <= 1.10 else ("LOW" if r < 0.90 else "HIGH")
        return f"{tag}? (vout/regVoutV={r:.3f}, heuristic)"
    return "no-target (judge manually)"


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    allruns = []
    for path in sys.argv[1:]:
        allruns.extend(parse(path))
    print(f"# Sweep evaluation — {len(allruns)} run(s)\n")
    print("| run | sheet | t_stop | wall_s | ratio_rt | ticks | "
          "fscale | vfb | duty(last) | trip(last) | verdict |")
    print("|---|---|---|---|---|---|---|---|---|---|---|")
    for r in allruns:
        st = r.stop
        ev_txt = "; ".join(verdict(e, r.traces) for e in r.evals) or "no RUN_EVAL"
        print(f"| {r.n} | {r.sheet} | {st.get('t', '-')} | "
              f"{st.get('wall_s', '-')} | {st.get('ratio_rt', '-')} | "
              f"{len(r.traces)} | {rng([t['fscale'] for t in r.traces])} | "
              f"{rng([t['vfb'] for t in r.traces])} | "
              f"{r.traces[-1]['duty'] if r.traces else '-'} | "
              f"{r.traces[-1]['trip'] if r.traces else '-'} | {ev_txt} |")
    print()
    for r in allruns:
        print(f"## run {r.n} — {r.sheet}")
        st = r.stop
        print(f"- stop: t={st.get('t')} wall_s={st.get('wall_s')} "
              f"ratio_rt={st.get('ratio_rt')} maxStepMs={st.get('maxStepMs')} "
              f"retry={st.get('retry')} factor={st.get('factor')} "
              f"gaps={st.get('gaps')} dropped={st.get('dropped')} "
              f"ui_freeze_ticks={r.frozen}")
        print(f"- h range: {rng([t['h'] for t in r.traces])}; "
              f"iswpk: {rng([t['iswpk'] for t in r.traces])}")
        if r.meters:
            print("- meters (last): " + ", ".join(
                f"{k} mean={v[1]:.4g}A @t={v[0]:.3f}" for k, v in r.meters.items()))
        if r.crosses:
            print(f"- FSCALE_CROSS x{len(r.crosses)}:")
            for c in r.crosses:
                print(f"  - {c}")
        if r.evals:
            print("- RUN_EVAL:")
            for e in r.evals:
                print(f"  - {e}  => {verdict(e)}")
        else:
            print("- RUN_EVAL: none (pre-2027-01-05 log)")
        print()
    return 0


if __name__ == "__main__":
    sys.exit(main())
