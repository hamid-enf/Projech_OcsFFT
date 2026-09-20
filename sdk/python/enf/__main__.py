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
            cap = enf.read_capture(path)
            print("%s: .enfcap v%d" % (path, cap.schema_version))
            print("  sample rate : %g Hz" % cap.sample_rate)
            print("  samples     : %d  (%.6g s)" % (len(cap), cap.duration))
            print("  source      : %r  params=%r" % (cap.source_type, cap.source_params))
            print("  created     : %s" % (cap.created_utc or "unknown"))
            if cap.annotations:
                points = cap.annotations.get("points") or []
                regions = cap.annotations.get("regions") or []
                print("  annotations : %d point(s), %d region(s)"
                      % (len(points), len(regions)))
            print("  checksum    : verified (fnv1a64)")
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
