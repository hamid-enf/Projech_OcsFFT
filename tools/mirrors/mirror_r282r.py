#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282r — the twin of the brand round (his «با امضای برند ENF
باشه ... گرافیک و جزئیاتش هم جالب‌تر بکن حرفه‌ای‌ترش کن» + «اسم برنامه
و اسم تب‌ها رو هم استاندارد بروز و زیبا بکن»).

  A. THE ICON v2 — his chosen design (option 2 of 2, the ENF-signed
     one): the same structural laws as R282o (a real multi-size ICO,
     16..256, 32-bit RGBA) on the NEW artwork — and the richer detail
     he ordered shows in the bytes (the 256 px PNG entry grew).
  B. THE TITLE SCHEME — one standard across the app: every worked-in
     window rides «ENF Instrument Studio — <Module>»; the internal round-tags
     (R33/R223) left the titles (a title is product surface, not an
     archaeology note).
  C. THE BRAND LINE — the exe, the About dialog and the product name
     all say the same name.
"""
import os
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


def law_a_icon_v2():
    path = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App",
                        "Resources", "app.ico")
    check("A0: the ENF-signed icon exists", os.path.exists(path))
    if not os.path.exists(path):
        return
    data = open(path, "rb").read()
    reserved, ico_type, count = struct.unpack("<HHH", data[:6])
    widths, bpps, sizes = set(), set(), []
    for i in range(count):
        off = 6 + i * 16
        pw, ph, _c, _r, _p, bpp, size, _o = struct.unpack(
            "<BBBBHHII", data[off:off + 16])
        widths.add(256 if pw == 0 else pw)
        bpps.add(bpp)
        sizes.append(size)
    check("A1: a real ICO directory, 7 images, the full 16..256 ladder, "
          "32-bit RGBA (the new design's transparency rides through)",
          reserved == 0 and ico_type == 1 and count == 7
          and widths == {16, 24, 32, 48, 64, 128, 256} and bpps == {32})
    check("A2: the richer artwork he ordered is IN the file — the biggest "
          "entry grew with the detail (v1 was 50 156 B at 256 px)",
          max(sizes) > 50156,
          "largest image entry %d B (of %d total)" % (max(sizes), len(data)))


def law_b_titles():
    scheme = {
        "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml":
            'Title="ENF Instrument Studio \u2014 Console"',
        "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml":
            'Title="ENF Instrument Studio \u2014 Oscilloscope"',
        "OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml":
            'Title="ENF Instrument Studio \u2014 FFT Analyzer"',
        "OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml":
            'Title="ENF Instrument Studio \u2014 STFT Spectrogram"',
        "OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml":
            'Title="ENF Instrument Studio \u2014 Waveform Editor"',
    }
    bad = []
    for rel, want in scheme.items():
        if want not in src(rel):
            bad.append(rel.split("/")[-1])
    check("B1: every worked-in window rides the one title scheme "
          "«ENF Instrument Studio — <Module>» (Console · Oscilloscope · FFT Analyzer · "
          "STFT Spectrogram · Waveform Editor)", not bad,
          "missing: %s" % bad if bad else "")
    stale = []
    for rel in scheme:
        t = src(rel)
        m = None
        for part in t.split('Title="')[1:]:
            cand = part.split('"')[0]
            if cand:
                m = cand
                break
        if m and ("(" in m or "R33" in m or "R223" in m):
            stale.append(rel.split("/")[-1])
    check("B2: the internal round-tags left the TITLES (a title is product "
          "surface, not an archaeology note; the XAML's own comments keep "
          "their history)", not stale,
          "stale: %s" % stale if stale else "")


def law_c_brand():
    about = src("OcsFFT_Solution/src/OcsFFT.App/Dialogs/AboutDialog.xaml")
    csproj = src("OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj")
    check("C1: the About dialog + the product name say the same brand",
          'Title="About ENF Instrument Studio"' in about
          and "<Product>ENF Instrument Studio</Product>" in csproj)


def main():
    law_a_icon_v2()
    law_b_titles()
    law_c_brand()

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
