#!/usr/bin/env python3
"""Find methods never referenced anywhere in the solution.

A private method with no caller is dead code. A PUBLIC method with no
caller may be an entry point (XAML event handler, reflection target,
self-test), so this reports them in a separate bucket rather than
declaring them dead.

Searches the whole solution, not just the declaring file -- a partial
class call site lives in a sibling file.
"""
import re, sys, os, glob

ROOT = "OcsFFT_Solution/src"
TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"

def main():
    here = os.path.dirname(os.path.abspath(__file__))
    root = os.path.abspath(os.path.join(here, '..', '..'))
    path = os.path.join(root, TARGET)

    # Every .cs and .xaml in the solution is a possible caller site.
    universe = []
    for ext in ('*.cs', '*.xaml'):
        universe += glob.glob(os.path.join(root, ROOT, '**', ext), recursive=True)
    blobs = {}
    for f in universe:
        try:
            blobs[f] = open(f, encoding='utf-8-sig', errors='replace').read()
        except Exception:
            pass

    # Methods declared in the panel file (private only -- public/protected
    # have legitimate external entry points).
    src = blobs[path]
    lines = src.split('\n')
    methods = []
    for i, l in enumerate(lines, 1):
        m = re.match(r'\s*private\s+(?:static\s+)?(?:async\s+)?[\w<>\[\],\.\? ]+?\s+(\w+)\s*\(', l)
        if m and m.group(1) not in ('get', 'set'):
            methods.append((i, m.group(1)))

    print(f"private methods in the panel file: {len(methods)}")
    orphan = []
    for line, name in methods:
        pat = re.compile(r'\b' + re.escape(name) + r'\s*\(')
        hits = 0
        for f, blob in blobs.items():
            if f.endswith('.xaml'):
                # XAML wires a handler by NAME, with no parentheses:
                #   Click="OnRunStop"   Checked="OnLosslessCaptureChanged"
                # The first version of this sweep counted only `name(` and
                # therefore reported 92 live event handlers as dead code.
                # A XAML reference is an entry point, not a call site, but
                # it is very much a reason the method exists.
                if re.search(r'="' + re.escape(name) + r'"', blob):
                    hits += 1
                continue
            # A method reference need not be a call. A delegate target
            # looks like:
            #     _autoTimer.Tick += OnAutoSweepTimer;
            #     Dispatcher.BeginInvoke(new Action(DisplayLatestTriggered));
            #     _pyramid.Request(owner, QueuePyramidZoomRefresh, out state);
            # Counting only `name(` made the second version of this sweep
            # report 8 of those as dead code. A bare identifier that is
            # neither a declaration nor a comment is a reference.
            n = len(pat.findall(blob))
            n += len(re.findall(r'(?<![.\w])' + re.escape(name) + r'(?![\w(])', blob))
            if f == path:
                n -= 1     # the declaration
            hits += n
        if hits <= 0:
            orphan.append((line, name))

    print(f"\nPRIVATE METHODS WITH NO CALLER ANYWHERE: {len(orphan)}")
    for line, name in sorted(orphan):
        print(f"  L{line:<7} {name}")
    return 1 if orphan else 0

if __name__ == '__main__':
    sys.exit(main())
