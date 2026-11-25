#!/usr/bin/env python3
"""Constants that are also, somewhere else, live values.

D-24/D-25 were one shape twice: GraticuleHalfDivisions is a CONSTANT (4),
but the axis it stands for is not -- SetAxisAutoRange hands _yMin/_yMax to
the chart and they move with the data. Three consumers kept comparing
against the literal 4 after the axis had stopped meaning 4 divisions.

This finds that shape: a named constant, read in a method, in a comparison
or arithmetic where a LIVE range is also read nearby.

METHOD
  Parse with tree-sitter. Find `const` declarations in the file. For each
  constant C, find every method that reads C, and check whether that same
  method ALSO reads a value from a "live range" source -- here, a call
  whose name matches (Visible|AutoRange|AxisRange) -- WITHIN 25 LINES.

  v1 had no distance requirement and reported two methods:
    UpdateTriggerLevelMarker  the real D-24/D-25 defect
    SlideRollingCursors       a false positive, 52 lines apart: a drag
                              hold-off constant at L22264 and a visible
                              X range at L22316, used for unrelated work
  So the radius is part of the definition. 25 lines covers every case
  where a reader would see the two in the same glance.

  A hit is not a defect. It is the sentence "in this method, two
  different ideas of the same range sit within a few lines of each other".

LIMITS
  * Name-based, so it is only as good as the call-name vocabulary below.
    A live range reached through a field instead of a call is invisible.
  * Does not compare WHICH lines use which -- a method that uses the
    constant for a label and the live range for a test is clean and will
    still be listed.
  * Reads the window file only.

Requires: pip install tree-sitter tree-sitter-c-sharp
"""
import os, re, sys

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"
LIVE_CALL = re.compile(r'\b(TryGetVisible\w*Range|GetVisible\w*Range|AutoRange\w*|AxisRange\w*)\s*\(')


def main():
    import tree_sitter_c_sharp as tscs
    from tree_sitter import Language, Parser
    lang = Language(tscs.language())
    parser = Parser(lang)

    here = os.path.dirname(os.path.abspath(__file__))
    root = os.path.abspath(os.path.join(here, '..', '..'))
    path = os.path.join(root, TARGET)
    raw = open(path, 'rb').read()
    src = raw[3:] if raw.startswith(b'\xef\xbb\xbf') else raw
    tree = parser.parse(src)

    def text(n):
        return src[n.start_byte:n.end_byte].decode('utf-8', 'replace')

    consts = []

    def collect(n):
        if n.type == 'field_declaration':
            t = text(n)
            if re.search(r'\bconst\b', t):
                m = re.search(r'\bconst\s+[\w\[\]\.]+\s+([A-Za-z_]\w*)', t)
                if m:
                    consts.append(m.group(1))
        for c in n.children:
            collect(c)

    collect(tree.root_node)
    consts = sorted(set(consts))

    methods = []

    def walk(n, cls=None):
        if n.type == 'method_declaration':
            name = ''
            for c in n.children:
                if c.type == 'identifier':
                    name = text(c)
                    break
            body = None
            for c in n.children:
                if c.type == 'block':
                    body = c
            if body is not None:
                methods.append((name, src[:n.start_byte].count(b'\n') + 1, text(body)))
        for c in n.children:
            walk(c, cls)

    walk(tree.root_node)

    hits = 0
    for cname in consts:
        for mname, line, body in methods:
            if cname not in body:
                continue
            body_lines = body.split('\n')
            const_at = [i for i, l in enumerate(body_lines) if cname in l]
            live_at = [i for i, l in enumerate(body_lines) if LIVE_CALL.search(l)]
            close = [(c, v) for c in const_at for v in live_at if abs(c - v) <= 25]
            if not close:
                continue
            live = LIVE_CALL.findall(body)
            if live:
                hits += 1
                print(f"  {mname:<40} L{line:<7}")
                print(f"      fixed: {cname}")
                print(f"      live : {', '.join(sorted(set(live)))}")
                print(f"      nearest pair: {min(abs(c - v) for c, v in close)} line(s) apart")

    print()
    print(f"constants found: {', '.join(consts) if consts else '(none)'}")
    print(f"methods holding BOTH a fixed constant and a live range within 25 lines: {hits}")
    print("  Each is a place where two ideas of 'the range' meet. Read the")
    print("  lines before deciding which one each comparison meant.")
    return 0


if __name__ == '__main__':
    sys.exit(main())
