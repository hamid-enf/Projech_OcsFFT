#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282o — the twin of the icon round (his «برنامه آیکون نداره ...
هر پنجری هم که باز میشه آیکونی نداره» verdict).

The laws:
  A. THE ICON FILE ITSELF — a real multi-size Windows .ico built from
     his chosen design (option 2 of 2): 7 images, 16..256 px, 32-bit
     RGBA (the design's own transparent corners ride through), the
     ICONDIR header well-formed (reserved 0, type 1).
  B. THE EXE — <ApplicationIcon> points at it (Explorer, taskbar,
     Alt-Tab — the default-icon complaint dies at the root) and the
     file rides the project as a <Resource> (pack-URI addressable).
  C. EVERY WINDOW — all 40 Window-rooted XAMLs carry
     Icon="/Resources/app.ico"; the one window living in another
     assembly (the Charting demo) rides the component URI
     /OcsFFT.App;component/Resources/app.ico (a leading-slash URI
     would look in the WRONG assembly).
"""
import os
import re
import struct
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def src(rel):
    path = os.path.join(ROOT, rel)
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8", errors="replace")


def law_a_the_file():
    path = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                        "Resources", "app.ico")
    check("A0: the icon file exists at Resources/app.ico", os.path.exists(path))
    if not os.path.exists(path):
        return
    data = open(path, "rb").read()
    reserved, ico_type, count = struct.unpack("<HHH", data[:6])
    check("A1: a real ICO directory (reserved 0, type 1)",
          reserved == 0 and ico_type == 1,
          "reserved=%d type=%d images=%d" % (reserved, ico_type, count))
    widths = set()
    bpp_ok = True
    for i in range(count):
        off = 6 + i * 16
        pw, ph, _colors, _r, _planes, bpp, size, _offset = struct.unpack(
            "<BBBBHHII", data[off:off + 16])
        widths.add(256 if pw == 0 else pw)
        if bpp != 32:
            bpp_ok = False
    want = {16, 24, 32, 48, 64, 128, 256}
    check("A2: the full Windows size ladder 16..256 (7 images)",
          widths == want, "found %s" % sorted(widths))
    check("A3: 32-bit images (the design's transparent corners ride through)",
          bpp_ok)
    check("A4: the 256 px image is the big one (the Explorer large view)",
          256 in widths and len(data) > 40000,
          "file %d bytes" % len(data))


def law_b_the_exe():
    csproj = src("OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj")
    check("B1: <ApplicationIcon>Resources\\app.ico</ApplicationIcon> is set",
          "<ApplicationIcon>Resources\\app.ico</ApplicationIcon>" in csproj,
          "the exe itself carries the icon — Explorer, taskbar, Alt-Tab")
    check("B2: the .ico rides the project as a <Resource>",
          '<Resource Include="Resources\\app.ico" />' in csproj,
          "pack-URI addressable from the XAML")


def law_c_the_windows():
    import glob
    files = sorted(glob.glob(os.path.join(
        ROOT, "OcsFFT_Solution", "src", "**", "*.xaml"), recursive=True))
    windows = []
    for f in files:
        head = open(f, "rb").read(8000).decode("utf-8-sig", errors="replace")
        m = re.search(r"<(\w+)[ >\r\n]", head)
        if m and m.group(1) == "Window":
            windows.append((f, head))
    # R675: 41 -> 40, Static I/O retired root and branch.
    check("C0: the tree holds its 40 Window-rooted XAMLs",
          len(windows) == 40, "found %d" % len(windows))
    plain = comp = 0
    missing = []
    for f, head in windows:
        if 'Icon="/OcsFFT.App;component/Resources/app.ico"' in head:
            comp += 1
        elif 'Icon="/Resources/app.ico"' in head:
            plain += 1
        else:
            missing.append(os.path.relpath(f, ROOT))
    check("C1: every window carries the icon (none left on the default)",
          not missing, "missing: %s" % missing)
    # R675: 40 -> 39 plain. Static I/O was retired root and branch and its
    # window used the App's plain URI. Measured, not assumed: the mirror
    # was run and asked which bucket actually lost the entry.
    check("C2: the counts read 39 plain + 1 component (the Charting demo "
          "lives in another assembly — a bare /Resources URI would look "
          "in the WRONG one)",
          plain == 39 and comp == 1,
          "plain=%d component=%d" % (plain, comp))


def main():
    law_a_the_file()
    law_b_the_exe()
    law_c_the_windows()

    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
