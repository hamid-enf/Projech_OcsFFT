#!/usr/bin/env python3
"""`out` parameters assigned in only some arms of their OWN switch.

D-18 was exactly this. FitTriggerParametersForFamilyCore declares
`out bool observedHit`, assigns it in five of twelve switch arms, and both
callers read the unassigned value as a fact about the world -- "I observed
nothing" -- and acted on it. Nothing threw. A knob quietly drifted back
after every re-arm of the AUTO trigger.

WHY THE COMPILER DOES NOT CATCH IT
  C# requires definite assignment before every return, so a method like
  that one assigns the parameter somewhere on the shared fall-through
  path and compiles cleanly. The code is CORRECT by the compiler's rule
  and WRONG as a report. That gap is the whole class.

METHOD
  Parse with tree-sitter. For each method declaring `out` parameters,
  walk its block; for every switch_statement, collect its own case
  labels and whether the arm body assigns the parameter. Report a switch
  as a gap only when it assigns the parameter in AT LEAST ONE arm but
  not all of them -- that is the signature of a partial report. A switch
  that never touches the parameter is unrelated (this is what v1 got
  wrong: it mixed every switch in the method together and reported
  TryReadTriggerOptions' PulseCondition switch against `out error`, which
  is assigned to null on the method's first line and is not a report).

LIMITS
  * Fall-through labels are still two labels with one body, so a shared
    arm can report as a gap. D-18's own case 9 was that. Read the arm.
  * A parameter assigned to a DIFFERENT value inside each arm is fine;
    this counts assignment, never correctness of the value.
  * No nested-switch attribution: arms are matched to the innermost
    enclosing switch, which is what we want, but a gap inside a lambda
    is reported against the switch, not the lambda.

Requires: pip install tree-sitter tree-sitter-c-sharp
"""
import os, sys

TARGET = "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs"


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

    def walk(n, out):
        if n.type == 'method_declaration':
            name = ''
            outs = []
            body = None
            for c in n.children:
                if c.type == 'identifier' and not name:
                    name = text(c)
                elif c.type == 'parameter_list':
                    for p in c.children:
                        if p.type == 'parameter':
                            ptxt = text(p)
                            if ptxt.strip().startswith('out ') or ' out ' in ptxt:
                                for q in p.children:
                                    if q.type == 'identifier':
                                        outs.append(text(q))
                elif c.type == 'block':
                    body = c
            if outs and body is not None:
                line = src[:n.start_byte].count(b'\n') + 1
                inspect(name, line, outs, body)
        for c in n.children:
            walk(c, out)

    def assigns(node, var):
        """Does this subtree assign `var` anywhere?"""
        if node.type == 'assignment_expression':
            left = node.children[0] if node.children else None
            if left is not None and text(left).strip() == var:
                return True
        return any(assigns(c, var) for c in node.children)

    hits = []

    def inspect(name, line, outs, body):
        for sw in find_all(body, 'switch_statement'):
            arms = []
            # this grammar nests the sections one level down, inside a
            # switch_body; v1 looked only at sw.children and saw zero arms,
            # so its "0 findings" was a tool that could not see at all
            sections = []
            for c in sw.children:
                if c.type == 'switch_body':
                    sections.extend(x for x in c.children if x.type == 'switch_section')
                elif c.type == 'switch_section':
                    sections.append(c)
            for c in sections:
                if True:
                    labels = []
                    body_nodes = []
                    for k in c.children:
                        # this grammar spells a label as `case` +
                        # constant_pattern + ':' (not case_switch_label);
                        # v1 emitted every arm as "(default)", which hid
                        # which families were the gaps
                        if k.type == 'case':
                            labels.append('case')
                        elif k.type == 'constant_pattern':
                            labels.append(labels.pop() + ' ' + text(k).strip())
                        elif k.type == 'default':
                            labels.append('default')
                        else:
                            # EVERY non-label child belongs to the arm --
                            # v2 kept only the last one (the break_statement)
                            # and so called cases 0 and 2 silent when they
                            # assign on their second line
                            body_nodes.append(k)
                    if body_nodes:
                        arms.append((labels, body_nodes))
            if not arms:
                continue
            for var in outs:
                hit = [any(assigns(e, var) for e in nodes) for _, nodes in arms]
                if any(hit) and not all(hit):
                    gaps = []
                    for (labels, _), ok in zip(arms, hit):
                        if not ok:
                            gaps.append(' / '.join(labels) if labels else '(default)')
                    hits.append((name, line, var, gaps))

    def find_all(node, typ, acc=None):
        if acc is None:
            acc = []
        if node.type == typ:
            acc.append(node)
            return acc
        for c in node.children:
            find_all(c, typ, acc)
        return acc

    walk(tree.root_node, [])

    for name, line, var, gaps in hits:
        print(f"  {name:<42} L{line:<7} out {var}")
        print(f"      arms that never assign it: {', '.join(gaps)}")

    print()
    print(f"partial-report switches: {len(hits)}")
    print("  Each is EITHER a silent report (D-18) OR a fall-through label")
    print("  sharing a neighbour's body. Read the arm before believing it.")
    return 0


if __name__ == '__main__':
    sys.exit(main())
