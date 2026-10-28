"""CLI: python -m enf FILE [FILE …] — inspect ENF capture files."""

from __future__ import annotations

import sys

import enf


def describe(path):
    try:
        with open(path, "rb") as handle:
            magic = handle.read(8)
    except OSError as ex:
        print("%s: cannot open (%s)" % (path, ex))
        return 1

    try:
        if magic.startswith(b"ENFCAP1"):
            uni = enf.read_unified(path)
            if uni.schema_version == 1 and len(uni.analog) == 1 and not uni.digital:
                ch0 = uni.analog[0]
                print("%s: .enfcap v%d" % (path, uni.schema_version))
                print("  sample rate : %g Hz" % ch0.sample_rate)
                print("  samples     : %d  (%.6g s on retained grid)" % (len(ch0), ch0.duration))
                print("  source      : %r  params=%r" % (uni.source_type, uni.source_params))
                print("  created     : %s" % (uni.created_utc or "unknown"))
                if uni.interrupted:
                    print("  interrupted : yes — checkpointed or stopped prefix")
                if uni.v1_gaps_total_missing or uni.v1_gaps_truncated:
                    print("  gap ledger  : %d kept entries, %d reported missing; truncated=%s"
                          % (len(uni.v1_gaps), uni.v1_gaps_total_missing, uni.v1_gaps_truncated))
                    print("  time warning: time axes use retained samples; missing time is not reconstructed")
            else:
                print("%s: .enfcap v%d (unified mixed-signal)" % (path, uni.schema_version))
                print("  duration    : %.6g s  (primary rate %g Hz)" % (uni.duration, uni.primary_sample_rate))
                print("  source      : %r  params=%r" % (uni.source_type, uni.source_params))
                print("  created     : %s" % (uni.created_utc or "unknown"))
                for ch in uni.analog:
                    print("    analog    : %r — %d samples @ %g Hz (x%g %s)"
                          % (ch.name, len(ch), ch.sample_rate, ch.probe_scale, ch.unit))
                for grp in uni.digital:
                    print("    digital   : %r — %d words (%d lanes) @ %g Hz; %d gap boundary/boundaries"
                          % (grp.name, len(grp), grp.lane_count, grp.sample_rate, len(grp.segment_starts)))
                if any(grp.segment_starts for grp in uni.digital):
                    print("  time warning: duration/time axes use retained samples only; "
                          "missing time at gaps is unknown")
                if uni.events:
                    print("  events      : %d event(s)" % len(uni.events))
            if uni.annotations:
                points = uni.annotations.get("points") or []
                regions = uni.annotations.get("regions") or []
                print("  annotations : %d point(s), %d region(s)"
                      % (len(points), len(regions)))
            print("  checksum    : payload verified (fnv1a64); header not covered")
            return 0
        if magic.startswith(b"ENFSESS1"):
            session = enf.read_session(path)
            print("%s: .enfsession v1" % path)
            print("  name        : %r  app_tag=%r" % (session.name, session.app_tag))
            print("  captures    : %d" % len(session.captures))
            for capture in session.captures:
                print("    - %r: %g Hz, %d channel(s) %s, trigger=%d"
                      % (capture.label, capture.sample_rate, len(capture.channel_names),
                         capture.channel_names, capture.trigger_index))
            if session.config:
                print("  config      : %d key(s)" % len(session.config))
            for result in session.results:
                state = "" if result.pass_ is None else \
                    ("  [PASS]" if result.pass_ else "  [FAIL]")
                print("    result    : %s = %r %s%s"
                      % (result.name, result.value, result.unit, state))
            print("  checksum    : verified (fnv1a64)")
            return 0
        print("%s: not an ENF file (bad magic)" % path)
        return 1
    except enf.EnfError as ex:
        print("%s: %s" % (path, ex))
        return 1


def main(argv):
    if not argv:
        print("usage: python -m enf FILE [FILE ...]")
        return 2
    worst = 0
    for path in argv:
        worst = max(worst, describe(path))
    return worst


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
