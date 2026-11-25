#!/usr/bin/env python3
"""Find Dispatcher.BeginInvoke posts that carry no window-closed guard.

The scope window marshals results back from workers constantly. Every one
of those posts runs LATER than the code that scheduled it, and the window
can be closed in between. A post onto a shut-down dispatcher throws
OperationCanceledException into an unobserved task -- the result of the
work is simply lost, with no message.

The panel already knew this: _scopeFftClosed, _fileZoomPyramidClosed and
_logClosePending guard most of the late deliveries. This sweep finds the
ones that nothing guards.

A post counts as guarded when, inside its lambda body or within the six
lines before it, one of the panel's closed/shutdown flags appears.

WHAT THE NUMBER MEANS, AND WHAT IT DOES NOT

  It reports 67 of 75 sites unguarded. That is NOT 67 bugs, and reading
  it that way is the failure mode this whole programme exists to avoid.
  Most are benign: a post that repaints a value the next tick will repaint
  anyway loses nothing when the window is gone. A shut-down dispatcher
  drops the work and the process continues; nobody sees a fault.

  The class that DOES matter is narrower and worth naming: a post whose
  payload cannot be reconstructed -- a path, a count, a one-shot outcome
  message. When such a post is dropped the work succeeded and the record
  of it did not. That is how the .enflog seal lost its own path
  (OscilloscopeWindow.ScopeLogger.cs, R743e).

  So treat this as a SURVEY for that class, not a defect list. Read the
  payload before reading the count.
"""
import re, sys, os, glob

PANEL = "OcsFFT_Solution/src/OcsFFT.App/Views/"
FILES = sorted(glob.glob(os.path.join(PANEL, "OscilloscopeWindow*.cs")))
GUARDS = ('_scopeFftClosed', '_fileZoomPyramidClosed', '_logClosePending',
          'HasShutdownStarted', 'HasShutdownFinished', '_windowClosed',
          '_isClosing', '_closed')


def lambda_body(lines, start, limit=200):
    """Best-effort: from the BeginInvoke line, return the next `limit` lines
    up to the statement that closes the post."""
    depth = 0
    started = False
    out = []
    for i in range(start, min(start + limit, len(lines))):
        out.append(lines[i])
        for ch in lines[i]:
            if ch == '{':
                depth += 1
                started = True
            elif ch == '}':
                depth -= 1
        if started and depth <= 0:
            break
        # single-expression form: BeginInvoke(new Action(() => Foo(x)));
        if not started and lines[i].rstrip().endswith(';'):
            break
    return out


def main():
    total = 0
    unguarded = []
    for path in FILES:
        if not os.path.isfile(path):
            continue
        lines = open(path, encoding='utf-8-sig').read().split('\n')
        for i, l in enumerate(lines):
            if 'BeginInvoke' not in l:
                continue
            total += 1
            body = lambda_body(lines, i)
            ctx = '\n'.join(lines[max(0, i - 6):i] + body)
            if not any(g in ctx for g in GUARDS):
                unguarded.append((os.path.basename(path), i + 1, l.strip()[:70]))

    print(f"BeginInvoke sites in the panel: {total}")
    print(f"WITH NO CLOSED/SHUTDOWN GUARD IN SCOPE: {len(unguarded)}\n")
    for f, ln, txt in unguarded:
        print(f"  {f:<42} L{ln:<7} {txt}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
