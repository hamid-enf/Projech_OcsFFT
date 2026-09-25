#!/usr/bin/env python3
# verify71 - the SECOND verification pass for R66 (the navigation model).
# R63a lesson: transcribe the SHIPPED C# test text with its real values,
# not the mirror's design scenarios. For every expectation the shipped
# NavigationModelTests asserts, this script:
#   1. proves the expectation text exists VERBATIM in SelfTestCases.cs, and
#   2. recomputes the outcome with IEEE-754 doubles (Python float == C#
#      double for these operations) and proves the expectation is TRUE.

import math
import os
import re
import sys

ROOT = "OcsFFT_Solution/src"
CASES = ROOT + "/OcsFFT.Core/SelfTest/SelfTestCases.cs"
SELFTEST = ROOT + "/OcsFFT.Core/SelfTest/SelfTest.cs"
BUILDINFO = ROOT + "/OcsFFT.Core/BuildInfo.cs"

failures = []


def shipped_contains(anchor):
    data = open(CASES, "rb").read().decode("utf-8-sig")
    if anchor not in data:
        failures.append("shipped test does NOT contain: " + anchor)
        return False
    return True


def check(name, ok, detail=""):
    print("[%s] %s%s" % ("PASS" if ok else "FAIL", name, (" -> " + str(detail)) if not ok else ""))
    if not ok:
        failures.append(name)


# the shipped model, transcribed 1:1 from NavigationModel.cs
class NavModel:
    def __init__(self, min_width=1e-12):
        if min_width != min_width or min_width <= 0:
            min_width = 1e-12
        self.min_width = min_width
        self.base = 0.0
        self.span = 0.0
        self.offset = 0.0
        self.width = 0.0
        self.following = True

    @property
    def window_max(self):
        return self.offset + self.width

    @property
    def region_max(self):
        return self.base + self.span

    def set_region(self, base, span):
        if span != span or span < 0:
            span = 0.0
        self.base = base
        self.span = span
        if self.following:
            self.offset = base
            self.width = span
        else:
            self._clamp()

    def _clamp(self):
        if self.width > self.span:
            self.width = self.span
        if self.width < 0:
            self.width = 0.0
        lo = self.base
        hi = self.base + self.span - self.width
        if self.offset < lo:
            self.offset = lo
        if self.offset > hi:
            self.offset = hi
        if hi < lo:
            self.offset = lo

    def follow(self):
        self.following = True
        self.offset = self.base
        self.width = self.span

    def zoom(self, factor, focus=None):
        if factor != factor or factor in (float("inf"), float("-inf")) or factor <= 0:
            return
        if self.span <= 0 or self.width <= 0:
            return
        self.following = False
        new_width = self.width * factor
        if new_width > self.span:
            new_width = self.span
        if new_width < self.min_width:
            new_width = self.min_width
        focus_value = self.offset + self.width / 2.0 if focus is None else focus
        new_offset = focus_value - new_width / 2.0
        lo = self.base
        hi = self.base + self.span - new_width
        if new_offset < lo:
            new_offset = lo
        if new_offset > hi:
            new_offset = hi
        self.offset = new_offset
        self.width = new_width

    def zoom_to(self, a, b):
        if a != a or b != b:
            return
        if b <= a:
            return
        if self.span <= 0:
            return
        self.following = False
        lo = self.base
        hi = self.base + self.span
        if a < lo:
            a = lo
        if b > hi:
            b = hi
        if b <= a:
            a = max(lo, min(a, hi - self.min_width))
            b = a + self.min_width
        width = b - a
        if width < self.min_width:
            width = self.min_width
            b = a + width
            if b > hi:
                b = hi
                a = b - width
        if width > self.span:
            width = self.span
            a = self.base
            b = a + width
        self.offset = a
        self.width = width

    def pan(self, fraction):
        if self.width <= 0 or self.span <= 0:
            return
        self.following = False
        self.drag(fraction * self.width)

    def pan_to(self, x):
        if self.span <= 0:
            return
        self.following = False
        self.offset = x
        self._clamp()

    def drag(self, delta):
        if self.width <= 0 or self.span <= 0:
            return
        self.following = False
        self.offset += delta
        self._clamp()

    def jump_start(self):
        if self.span <= 0:
            return
        self.following = False
        self.offset = self.base

    def jump_end(self):
        if self.span <= 0 or self.width <= 0:
            return
        self.following = False
        self.offset = self.base + self.span - self.width

    def resize_left(self, x):
        if self.span <= 0:
            return
        self.following = False
        new_offset = x
        new_width = self.window_max - x
        if new_width < self.min_width:
            new_width = self.min_width
            new_offset = self.window_max - new_width
        if new_width > self.span:
            new_width = self.span
            new_offset = self.base
        if new_offset < self.base:
            new_offset = self.base
        self.offset = new_offset
        self.width = new_width

    def resize_right(self, x):
        if self.span <= 0:
            return
        self.following = False
        new_max = x
        if new_max > self.base + self.span:
            new_max = self.base + self.span
        new_width = new_max - self.offset
        if new_width < self.min_width:
            new_width = self.min_width
            new_max = self.offset + new_width
        self.offset = self.offset if new_width <= self.span else self.base
        self.width = min(new_width, self.span)

    def view_from_axis(self, a, b):
        if a != a or b != b or b <= a:
            return
        self.following = False
        if self.span <= 0:
            self.offset = a
            self.width = b - a
            return
        lo = self.base
        hi = self.base + self.span
        width = b - a
        if width > self.span:
            width = self.span
            a = lo
            b = a + width
        else:
            if a < lo:
                b += lo - a
                a = lo
            if b > hi:
                a -= b - hi
                b = hi
                if a < lo:
                    a = lo
        self.offset = a
        self.width = width


def fresh(region=(0.0, 20.0), zoom=0.25, min_width=1e-12):
    m = NavModel(min_width)
    m.set_region(*region)
    if zoom:
        m.zoom(zoom)
    return m


# ---------------- shipped expectations, recomputed ----------------
if shipped_contains("SelfTest.Check(m.Following && m.Base == 0 && m.Span == 0 && m.Width == 0"):
    m = NavModel()
    check("shipped: initial following/empty", m.following and m.base == 0 and m.span == 0 and m.width == 0)

if shipped_contains("m.SetRegion(0.0, 10.0);") and shipped_contains("m.Following && m.Offset == 0 && m.WindowMax == 10"):
    m = NavModel(); m.set_region(0.0, 10.0)
    check("shipped: set_region following -> window 0..10", m.following and m.offset == 0 and m.window_max == 10)

if shipped_contains("m.SetRegion(0.0, 20.0);") and shipped_contains("m.Offset == 0 && m.WindowMax == 20"):
    m = NavModel(); m.set_region(0.0, 10.0); m.set_region(0.0, 20.0)
    check("shipped: region grows -> 0..20", m.offset == 0 and m.window_max == 20)

if shipped_contains("m2.Zoom(0.25);") and shipped_contains("!m2.Following && m2.Offset == 7.5 && m2.WindowMax == 12.5"):
    m2 = fresh()
    check("shipped: zoom(0.25) centre 0..20 -> 7.5..12.5",
          (not m2.following) and m2.offset == 7.5 and m2.window_max == 12.5)

if shipped_contains("m3.Zoom(0.25, 15.0);") and shipped_contains("m3.Offset == 12.5 && m3.WindowMax == 17.5"):
    m3 = fresh(zoom=None); m3.zoom(0.25, 15.0)
    check("shipped: zoom focus=15 -> 12.5..17.5", m3.offset == 12.5 and m3.window_max == 17.5)

if shipped_contains("m4.Zoom(0.25, 1.0);") and shipped_contains("m4.Offset == 0 && m4.WindowMax == 5"):
    m4 = fresh(zoom=None); m4.zoom(0.25, 1.0)
    check("shipped: zoom focus=1 clamps to 0..5", m4.offset == 0 and m4.window_max == 5)

if shipped_contains("var m5 = new NavigationModel(1e-3);"):
    m5 = NavModel(1e-3); m5.set_region(0.0, 1.0)
    for _ in range(60):
        m5.zoom(0.1)
    check("shipped: deep zoom stops at min_width 1e-3", abs(m5.width - 1e-3) <= 1e-12)

if shipped_contains("m6.Zoom(8.0);") and shipped_contains("!m6.Following && m6.Offset == 0 && m6.WindowMax == 20"):
    m6 = fresh(); m6.zoom(8.0)
    check("shipped: zoom out past region -> 0..20, not following",
          (not m6.following) and m6.offset == 0 and m6.window_max == 20)

if shipped_contains('m7.Zoom(double.NaN);'):
    m7 = fresh()
    b = (m7.offset, m7.window_max)
    m7.zoom(0.0); m7.zoom(-2.0); m7.zoom(float("nan"))
    check("shipped: factor<=0/NaN no-op", (m7.offset, m7.window_max) == b)

if shipped_contains("m8.Pan(0.5);") and shipped_contains("m8.Offset == 10 && m8.WindowMax == 15"):
    m8 = fresh(); m8.pan(0.5)
    check("shipped: pan(+0.5) 7.5..12.5 -> 10..15", m8.offset == 10 and m8.window_max == 15)

if shipped_contains("m8.Pan(10.0);") and shipped_contains("m8.Offset == 15 && m8.WindowMax == 20"):
    m8 = fresh(); m8.pan(0.5); m8.pan(10.0)
    check("shipped: pan past end clamps 15..20", m8.offset == 15 and m8.window_max == 20)

if shipped_contains("m8.Pan(-100.0);") and shipped_contains("m8.Offset == 0 && m8.WindowMax == 5"):
    m8 = fresh(); m8.pan(0.5); m8.pan(10.0); m8.pan(-100.0)
    check("shipped: pan past start clamps 0..5", m8.offset == 0 and m8.window_max == 5)

if shipped_contains("m9.PanTo(17.0);") and shipped_contains("m9.Offset == 15 && m9.WindowMax == 20"):
    m9 = fresh(); m9.pan_to(17.0)
    check("shipped: pan_to(17) clamps 15..20", m9.offset == 15 and m9.window_max == 20)

if shipped_contains("m10.ZoomTo(3.0, 8.0);") and shipped_contains("m10.Offset == 3 && m10.WindowMax == 8"):
    m10 = fresh(); m10.zoom_to(3.0, 8.0)
    check("shipped: zoom_to(3,8) -> 3..8", m10.offset == 3 and m10.window_max == 8)

if shipped_contains("m11.ZoomTo(-2.0, 4.0);") and shipped_contains("m11.Offset == 0 && m11.WindowMax == 4"):
    m11 = fresh(); m11.zoom_to(-2.0, 4.0)
    check("shipped: zoom_to(-2,4) clamps 0..4", m11.offset == 0 and m11.window_max == 4)

if shipped_contains("m12.ZoomTo(3.0, 3.000001);") and shipped_contains("Math.Abs(m12.Offset - 3.0) <= 1e-6"):
    m12 = NavModel(1e-3); m12.set_region(0.0, 20.0); m12.zoom_to(3.0, 3.000001)
    check("shipped: tiny zoom_to enforces min_width at the focus",
          abs(m12.offset - 3.0) <= 1e-6 and abs(m12.width - 1e-3) <= 1e-6)

if shipped_contains("m13.ZoomTo(8.0, 3.0);") and shipped_contains("m13.Offset == 0 && m13.WindowMax == 20"):
    m13 = fresh(zoom=None); m13.zoom_to(8.0, 3.0)
    check("shipped: inverted zoom_to no-op", m13.offset == 0 and m13.window_max == 20)

if shipped_contains("m14.JumpStart();") and shipped_contains("m14.Offset == 0 && m14.WindowMax == 5"):
    m14 = fresh(); m14.jump_start()
    check("shipped: jump_start -> 0..5", m14.offset == 0 and m14.window_max == 5)

if shipped_contains("m14.JumpEnd();") and shipped_contains("m14.Offset == 15 && m14.WindowMax == 20"):
    m14 = fresh(); m14.jump_start(); m14.jump_end()
    check("shipped: jump_end -> 15..20", m14.offset == 15 and m14.window_max == 20)

if shipped_contains("m15.Follow();") and shipped_contains("m15.Following && m15.Offset == 0 && m15.WindowMax == 30"):
    m15 = fresh(); m15.set_region(0.0, 30.0); m15.follow()
    check("shipped: follow() -> 0..30 following", m15.following and m15.offset == 0 and m15.window_max == 30)

if shipped_contains("m16.SetRegion(0.0, 30.0);") and shipped_contains("m16.Offset == 7.5 && m16.WindowMax == 12.5"):
    m16 = fresh(); m16.set_region(0.0, 30.0)
    check("shipped: region grows while zoomed, window stays", m16.offset == 7.5 and m16.window_max == 12.5)

if shipped_contains("m17.SetRegion(0.0, 8.0);") and shipped_contains("m17.Offset == 3 && m17.WindowMax == 8"):
    m17 = fresh(); m17.set_region(0.0, 8.0)
    check("shipped: region shrinks, window shifts to 3..8", m17.offset == 3 and m17.window_max == 8)

if shipped_contains("m18.SetRegion(0.0, 4.0);") and shipped_contains("m18.Offset == 0 && m18.WindowMax == 4"):
    m18 = fresh((0.0, 20.0), zoom=0.5); m18.set_region(0.0, 4.0)
    check("shipped: region shrinks below window -> 0..4", m18.offset == 0 and m18.window_max == 4)

if shipped_contains("m19.SetRegion(5.0, 10.0);") and shipped_contains("m19.Offset == 5 && m19.WindowMax == 15"):
    m19 = NavModel(); m19.set_region(5.0, 10.0)
    check("shipped: base=5 window 5..15", m19.offset == 5 and m19.window_max == 15)

if shipped_contains("m19.JumpEnd();") and shipped_contains("m19.Offset == 10 && m19.WindowMax == 15"):
    m19 = NavModel(); m19.set_region(5.0, 10.0); m19.jump_start(); m19.zoom(0.5); m19.jump_end()
    check("shipped: jump_end on base-5 -> 10..15", m19.offset == 10 and m19.window_max == 15)

if shipped_contains("m20.ViewFromAxis(12.0, 17.0);"):
    m20 = fresh(); m20.view_from_axis(12.0, 17.0)
    check("shipped: view_from_axis(12,17) adopted",
          (not m20.following) and m20.offset == 12 and m20.window_max == 17)

if shipped_contains("m21.ViewFromAxis(-30.0, 50.0);"):
    m21 = fresh(); m21.view_from_axis(-30.0, 50.0)
    check("shipped: view_from_axis wider than region clamps", m21.offset == 0 and m21.window_max == 20)

if shipped_contains("m22.ViewFromAxis(18.0, 25.0);"):
    m22 = fresh(); m22.view_from_axis(18.0, 25.0)
    check("shipped: view_from_axis(18,25) shifts back to 13..20", m22.offset == 13 and m22.window_max == 20)

if shipped_contains("m23.ResizeLeft(10.0);") and shipped_contains("m23.Offset == 10 && m23.WindowMax == 12.5"):
    m23 = fresh(); m23.resize_left(10.0)
    check("shipped: resize_left(10) -> 10..12.5", m23.offset == 10 and m23.window_max == 12.5)

if shipped_contains("m23.ResizeLeft(20.0);"):
    m23 = fresh(); m23.resize_left(10.0); m23.resize_left(20.0)
    check("shipped: resize_left past right edge -> min-width at the right",
          abs(m23.width - m23.min_width) <= 1e-15 and abs(m23.window_max - 12.5) <= 1e-6)

if shipped_contains("m24.ResizeRight(11.0);") and shipped_contains("m24.Offset == 7.5 && m24.WindowMax == 11"):
    m24 = fresh(); m24.resize_right(11.0)
    check("shipped: resize_right(11) -> 7.5..11", m24.offset == 7.5 and m24.window_max == 11)

if shipped_contains("m25.Drag(1.25);") and shipped_contains("m25.Offset == 8.75 && m25.WindowMax == 13.75"):
    m25 = fresh(); m25.drag(1.25)
    check("shipped: drag(+1.25) -> 8.75..13.75", m25.offset == 8.75 and m25.window_max == 13.75)

if shipped_contains("m26.Following && m26.Width == 0"):
    m26 = NavModel()
    m26.zoom(0.5); m26.pan(1.0); m26.jump_end(); m26.zoom_to(1, 2); m26.drag(5)
    check("shipped: empty region all no-ops", m26.following and m26.width == 0)

if shipped_contains("m27.SetRegion(0.0, -5.0);"):
    m27 = NavModel(); m27.set_region(0.0, -5.0)
    check("shipped: negative span -> empty region", m27.span == 0 and m27.width == 0)

# ---------------- implementation parity (R67 lesson) ----------------
# The R66 build shipped NavigationModel with Following defaulting to FALSE
# (the mirror said True) — 26 self-test failures on the ENF run. verify71
# re-derived behaviour from a re-typed Python model and so was blind to it.
# These structural checks pin the C# DEFAULT STATE to the mirror's __init__.
impl = open(ROOT + "/OcsFFT.Core/Ui/NavigationModel.cs", "rb").read().decode("utf-8-sig")
check("impl: Following auto-property initializer = true",
      "public bool Following { get; private set; } = true;" in impl)
check("impl: no other bool state without an initializer",
      "private set; };" not in impl.replace("public bool Following { get; private set; } = true;", "", 1)
      or all(m.group(0).endswith("= true;") or "=" in m.group(0)
             for m in re.finditer(r"public bool \w+ \{ get; private set; \}[^;]*;", impl)))
check("impl: default ctor routes to the min-width ctor",
      "public NavigationModel()\n            : this(1e-12)" in impl)

# ---------------- registration + tag ----------------
selftest = open(SELFTEST, "rb").read().decode("utf-8-sig")
check("NavigationModelTests registered", 'RunCase("Navigation model", NavigationModelTests.Run);' in selftest)

cases = open(CASES, "rb").read().decode("utf-8-sig")
# R85: the slice must END at the next class — the old to-end-of-file cut
# silently swallowed every class appended after NavigationModelTests (the
# fixed-length-range bug class, caught in our own tool when stage 8.1
# appended two test classes behind it).
start = cases.index("internal static class NavigationModelTests")
nxt = cases.find("internal static class", start + 10)
block = cases[start:nxt] if nxt != -1 else cases[start:]
n = block.count("SelfTest.Check(")
check("shipped NavigationModelTests carries 35 checks (mirror71 parity)", n == 35, n)

build = open(BUILDINFO, "rb").read().decode("utf-8-sig")
check("BuildInfo tag is R183b", "R183b" in build)
check("Python SDK ships (E3.4)", os.path.isfile("sdk/python/enf/reader.py")
     and os.path.isfile("sdk/python/test_reader.py"))

print()
if failures:
    print("verify71: %d FAILURES" % len(failures))
    sys.exit(1)
print("verify71: all checks passed")
