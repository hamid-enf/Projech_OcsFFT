#!/usr/bin/env python3
"""wrap_audit.py — the responsive small-window audit (R208).

An INFORMATIONAL tool, not a static gate: width estimates are
heuristics (labels are sized by character count, not by measure).
It flags horizontal option rows whose ESTIMATED natural width
exceeds what the window's MinWidth can show - the rows that clip on
a narrow window instead of wrapping.
"""
import os
import re
import sys
import xml.etree.ElementTree as ET

VIEWS = 'OcsFFT_Solution/src/OcsFFT.App/Views'
CHAR = 6.6          # px per label character (11-12 pt, conservative)
BASE = 24.0         # chrome/padding per control
ROW_MARGIN = 48.0   # window margins + groupbox padding per row


def control_width(el):
    tag = el.tag.split('}')[-1]
    mw = el.get('MinWidth')
    w = el.get('Width')
    if mw:
        return float(mw)
    if w:
        return float(w)
    text = el.get('Text') or el.get('Content') or el.get('Header') or ''
    if tag in ('TextBlock', 'Label'):
        return len(text) * CHAR + 4
    if tag == 'Button':
        return len(text) * CHAR + BASE
    if tag == 'CheckBox':
        return len(text) * CHAR + 28
    if tag in ('ComboBox', 'TextBox'):
        return 100.0
    if tag == 'GridSplitter':
        return 10.0
    return 40.0


def child_margin(el):
    m = el.get('Margin')
    if not m:
        return 8.0
    parts = m.split(',')
    try:
        nums = [float(p) for p in parts]
    except ValueError:
        return 8.0
    if len(nums) == 1:
        return nums[0] * 2
    if len(nums) == 2:
        return nums[0] + nums[1]
    if len(nums) >= 4:
        return nums[1] + nums[3]
    return 8.0


def walk(el, min_width, path, hits):
    tag = el.tag.split('}')[-1]
    if tag == 'StackPanel' and el.get('Orientation') == 'Horizontal':
        total = 0.0
        for child in el:
            ctag = child.tag.split('}')[-1]
            if ctag in ('ToolTip',):
                continue
            total += control_width(child) + child_margin(child)
        budget = min_width - ROW_MARGIN
        if total > budget:
            hits.append((path, round(total), round(budget),
                         len(list(el))))
    for child in el:
        walk(child, min_width, path, hits)


def main():
    hits = []
    skipped = []
    for name in sorted(os.listdir(VIEWS)):
        if not name.endswith('.xaml'):
            continue
        path = os.path.join(VIEWS, name)
        text = open(path, encoding='utf-8-sig').read()
        root = ET.fromstring(text)
        # UserControl roots are embedded in hosts that size them -
        # their MinWidth is not a window budget. Windows only.
        if root.tag.split('}')[-1] != 'Window':
            skipped.append(name)
            continue
        mw = re.search(r'MinWidth="(\d+)"', text)
        min_width = float(mw.group(1)) if mw else 1040.0
        walk(root, min_width, name, hits)
    print("windows audited: %d xaml files (%d user controls skipped - "
          "host-sized)" % (len([f for f in os.listdir(VIEWS)
                                if f.endswith('.xaml')]) - len(skipped),
                           len(skipped)))
    print("overflowing option rows (estimated): %d\n" % len(hits))
    for path, total, budget, count in hits:
        print("  %-38s row ~%4d px > budget %4d px  (%d controls)"
              % (path, total, budget, count))
    return 0


if __name__ == '__main__':
    sys.exit(main())
