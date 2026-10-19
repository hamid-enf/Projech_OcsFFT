#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""The R123 mirror — his correction of my R117 reading.

His words: the separate window per decoder "is not what I meant".
What he wants is what the OSCILLOSCOPE's right dock does (the
CH 1-4 / TRIGGER / MEASURE / HISTORY underline tabs): every added
decoder gets its OWN PAGE in the analyzer's right panel, its own
title in the strip; its settings are made ONCE on that page and
STAY SET there — clicking its tab shows them again AS THEY ARE.
Never "Edit" from scratch, never a Done ritual, never a window.

THE LAWS:
1. ONE DECODER, ONE PAGE — a tab + page per instance, in the
   scope's underline-tab idiom (bold + accent underline).
2. CLICK = VIEW THE SET VALUES — switching pages harvests the
   outgoing page into its instance, then paints the incoming
   instance's stored settings verbatim (type, pins, options).
3. SET ONCE, STAYS SET — every change on a page writes its
   instance immediately (live; the paint guard blocks load-time
   writes); there is no Done.
4. TITLES FOLLOW THE INSTANCE — type/pin edits retitle the tab;
   the instance's palette color chips the tab.
5. ADD MAKES A PAGE, REMOVE KILLS IT — add clones the selected
   decoder (the standing law) and selects its new page; remove
   selects the neighbor; the stack never empties.
6. NO SEPARATE WINDOWS — DecoderWindow is gone; its summary
   (pins, status, edge ledger) lives at the bottom of the
   selected page; the combined results table is untouched.
"""
import io
import os
import sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
LA_CS = os.path.join(REPO, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml.cs")
LA_XAML = os.path.join(REPO, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "LogicAnalyzerWindow.xaml")
DW_CS = os.path.join(REPO, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "DecoderWindow.xaml.cs")
DW_XAML = os.path.join(REPO, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "DecoderWindow.xaml")

PASS = 0
FAIL = 0


def law(title, ok, note):
    global PASS, FAIL
    if ok:
        PASS += 1
        print("PASS %s" % title)
    else:
        FAIL += 1
        print("FAIL %s\n     (%s)" % (title, note))


def read(path):
    with io.open(path, encoding="utf-8-sig") as f:
        return f.read()


# ---- the state machine his spec describes -------------------------------
class Page:
    """the editor surface: ONE painter, bound to the selected instance."""

    def __init__(self):
        self.controls = None          # what the controls show right now
        self.loading = False


class Dock:
    def __init__(self):
        self.instances = [{"type": "I2C", "pins": {"SDA": 2, "SCL": 3}, "opts": {}}]
        self.selected = 0
        self.page = Page()
        self.load(0)

    def load(self, idx):
        self.page.loading = True
        src = self.instances[idx]
        self.page.controls = {"type": src["type"], "pins": dict(src["pins"]),
                              "opts": dict(src["opts"])}
        self.page.loading = False

    def harvest(self):
        if self.page.loading:
            return                     # paint never writes (the guard)
        cur = self.instances[self.selected]
        cur["type"] = self.page.controls["type"]
        cur["pins"] = dict(self.page.controls["pins"])
        cur["opts"] = dict(self.page.controls["opts"])

    def select(self, idx):
        if idx == self.selected:
            return
        self.harvest()                 # the outgoing page keeps its edits
        self.selected = idx
        self.load(idx)                 # paint the stored values verbatim

    def edit(self, **kw):
        """a live control change on the open page."""
        for k, v in kw.items():
            if k == "type":
                self.page.controls["type"] = v
            elif k.startswith("pin:"):
                self.page.controls["pins"][k[4:]] = v
            else:
                self.page.controls["opts"][k] = v
        self.harvest()                 # set once — written at once

    def add(self):
        self.harvest()
        src = self.instances[self.selected]
        self.instances.append({"type": src["type"], "pins": dict(src["pins"]),
                               "opts": dict(src["opts"])})
        self.selected = len(self.instances) - 1
        self.load(self.selected)

    def remove(self):
        del self.instances[self.selected]
        if not self.instances:
            self.instances.append({"type": "Activity", "pins": {}, "opts": {}})
        self.selected = min(self.selected, len(self.instances) - 1)
        self.load(self.selected)


# LAW 1+2 — set once on the page; switching away and back shows them AS THEY ARE
d = Dock()
d.edit(**{"pin:SDA": 5, "pin:SCL": 6, "baud": "19200"})
d.add()
d.edit(**{"type": "SPI", "pin:MOSI": 1})
d.select(0)
law("SET ONCE, STAYS SET: decoder 1 keeps SDA=D5 SCL=D6 baud=19200 "
    "across adding + configuring decoder 2; clicking back PAINTS "
    "them verbatim — nothing asks from scratch (his sentence)",
    d.page.controls == {"type": "I2C", "pins": {"SDA": 5, "SCL": 6}, "opts": {"baud": "19200"}}
    and d.instances[1]["type"] == "SPI",
    "controls=%r instances=%r" % (d.page.controls, d.instances))

# LAW 3 — paint never writes: a half-painted page can never corrupt an instance
d = Dock()
d.edit(**{"pin:SDA": 7})
d.page.loading = True
d.page.controls["pins"]["SDA"] = 99      # a control flapping mid-load
d.harvest()
law("LOAD NEVER HARVESTS (the _loadingEditor guard): a control "
    "flapping while a page paints cannot write into the instance "
    "— SDA stays D7, never 99",
    d.instances[0]["pins"]["SDA"] == 7, "pins=%r" % (d.instances[0]["pins"],))

# LAW 4 — add clones + selects its own page; remove hands the page to a neighbor
d = Dock()
d.edit(**{"type": "UART", "baud": "115200"})
d.add()
clone_ok = (d.selected == 1 and d.page.controls["type"] == "UART"
            and d.page.controls["opts"].get("baud") == "115200")
d.remove()
d.remove()
law("ADD MAKES A PAGE (cloned from the selected, selected at once); "
    "REMOVE KILLS IT and the neighbor takes the page; the stack "
    "never empties (the standing laws, now in page clothes)",
    clone_ok and len(d.instances) == 1 and d.selected == 0
    and d.instances[0]["type"] == "Activity",
    "clone=%r instances=%r sel=%d" % (clone_ok, d.instances, d.selected))

# ---- source pins ---------------------------------------------------------
cs = read(LA_CS)
xaml = read(LA_XAML)
_et = xaml.index('x:Name="DecoderEditor"')
editor_tag = xaml[_et:xaml.index(">", _et)]

law("ONE DECODER, ONE PAGE — the scope's underline-tab idiom: a "
    "DecoderTabs strip in the XAML, tabs built per instance with "
    "the bold+accent-underline paint (FontWeights.Bold + the "
    "orange TabAccentBrush twin) and the instance palette chip",
 'x:Name="DecoderTabs"' in xaml
and "RebuildDecoderTabs" in cs and "PaintDecoderTabs" in cs
and "FontWeights.Bold" in cs and "TabAccentBrush" in cs
and "InstancePalette" in cs,
    "the tab machinery is incomplete")

law("NO DONE, NO EDIT RITUAL: the Done button + handler are gone; "
    "page controls harvest LIVE (the PageSettingChanged wiring) "
    "and the editor/panel is the selected page — always bound, "
    "never opened as a task",
    "DoneDecoderButton" not in xaml and "OnDecoderDone" not in cs
    and "OnPageSettingChanged" in cs
    and 'Visibility="Collapsed"' not in editor_tag,
    "the Done ritual or the open-the-editor state survived")

law("NO SEPARATE WINDOWS (his verdict on R117): DecoderWindow's "
    "files are deleted, zero code references remain, and its "
    "summary (pins, status, edge ledger) lives INSIDE the "
    "selected page (PageSummaryText) — the combined table and "
    "chart lanes untouched",
    not os.path.exists(DW_CS) and not os.path.exists(DW_XAML)
    and "DecoderWindow" not in cs and "DecoderWindow" not in xaml
    and 'x:Name="PageSummaryText"' in xaml and "RefreshPageSummary" in cs
    and "DecodeList" in cs,
    "window remnants or the summary is missing")

law("THE PAGE BINDS THROUGH THE PROVEN PAIR: LoadEditor paints "
    "(under the loading guard), HarvestEditor writes; selection "
    "harvests the outgoing instance before loading the incoming — "
    "the D-1 machine, regrouped under tabs with no second state",
    "_loadingEditor" in cs and "HarvestEditor();" in cs
    and "SelectDecoderPage" in cs
    and "InstanceList" not in cs and "InstanceList" not in xaml,
    "the binding pair or the selection path drifted")

print("")
print("RESULT: %s (%d laws)" % ("PASS" if FAIL == 0 else "FAIL", PASS + FAIL))
sys.exit(0 if FAIL == 0 else 1)
