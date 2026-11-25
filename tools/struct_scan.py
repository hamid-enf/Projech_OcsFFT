#!/usr/bin/env python3
"""Structural balance scanner (catch #33): every .cs under the solution
must be bracket-balanced with strings/comments/char-literals correctly
stripped. A net-zero count is NOT enough — this catches EARLY mismatch
(a stray ')' closing a call early), which is exactly the class of bug a
textual splice-repair can introduce. Exit 1 on any broken file."""
import glob, sys, os

def scan(path):
    s = open(path, encoding="utf-8-sig").read()
    i, n, line = 0, len(s), 1
    stack = []
    pairs = {')': '(', ']': '[', '}': '{'}
    while i < n:
        c = s[i]
        if c == '\n': line += 1; i += 1; continue
        if c == '/' and i+1 < n and s[i+1] == '/':
            while i < n and s[i] != '\n': i += 1
            continue
        if c == '/' and i+1 < n and s[i+1] == '*':
            i += 2
            while i+1 < n and not (s[i] == '*' and s[i+1] == '/'):
                if s[i] == '\n': line += 1
                i += 1
            i += 2; continue
        if c == '@' and i+1 < n and s[i+1] == '"':
            i += 2
            while i < n:
                if s[i] == '\n': line += 1
                if s[i] == '"':
                    if i+1 < n and s[i+1] == '"': i += 2; continue
                    break
                i += 1
            i += 1; continue
        if c == '"':
            i += 1
            while i < n and s[i] != '"':
                if s[i] == '\\': i += 1
                if s[i] == '\n': line += 1
                i += 1
            i += 1; continue
        if c == "'":
            i += 1
            while i < n and s[i] != "'":
                if s[i] == '\\': i += 1
                i += 1
            i += 1; continue
        if c in '([{': stack.append((c, line))
        elif c in ')]}':
            if not stack or stack[-1][0] != pairs[c]:
                return "MISMATCH %r at line %d" % (c, line)
            stack.pop()
        i += 1
    if stack:
        return "UNCLOSED %s" % (stack[-3:],)
    return None

root = os.path.join(os.path.dirname(__file__), "..", "OcsFFT_Solution", "src")
files = sorted(glob.glob(os.path.join(root, "**", "*.cs"), recursive=True))
broken = 0
for path in files:
    problem = scan(path)
    if problem:
        broken += 1
        print("FAIL", os.path.relpath(path, root), "->", problem)
print("struct_scan: %d files, %s" % (len(files),
      "ALL BALANCED" if broken == 0 else "%d BROKEN" % broken))
sys.exit(1 if broken else 0)
