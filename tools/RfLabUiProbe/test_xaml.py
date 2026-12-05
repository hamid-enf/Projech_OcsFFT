#!/usr/bin/env python3
"""Static RF Lab UI contract checks; parses XAML but does not execute WPF."""
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
XAML_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.xaml"
CODE_PATHS = (
    ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.xaml.cs",
    ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.Advanced.cs",
)
P = "{http://schemas.microsoft.com/winfx/2006/xaml/presentation}"
X = "{http://schemas.microsoft.com/winfx/2006/xaml}"


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def main():
    tree = ET.parse(XAML_PATH)
    root = tree.getroot()
    code = "\n".join(path.read_text(encoding="utf-8-sig") for path in CODE_PATHS)
    tabs = root.findall(f".//{P}TabControl[@{X}Name='RfTabs']/{P}TabItem")
    require(len(tabs) == 8, f"expected 8 workspaces, found {len(tabs)}")

    for tab in tabs:
        header = tab.attrib.get("Header", "")
        grid = tab.find(f"{P}Grid")
        require(grid is not None, f"{header}: missing root workspace grid")
        columns = grid.find(f"{P}Grid.ColumnDefinitions")
        defs = list(columns) if columns is not None else []
        require([d.attrib.get("Width") for d in defs] == ["0.9*", "Auto", "3.1*"],
                f"{header}: parameter/chart columns are not responsive 1:3 stars")
        require(defs[0].attrib.get("MinWidth") == "320",
                f"{header}: parameter pane minimum width is missing")
        require(grid.find(f"{P}GridSplitter[@Grid.Column='1']") is not None,
                f"{header}: missing draggable parameter/chart splitter")
        require(grid.find(f"{P}Grid[@Grid.Column='2']") is not None,
                f"{header}: plot area is not assigned to the flexible column")

    options = root.findall(f".//{P}ComboBox[@{X}Name='RfAdvModeCombo']/{P}ComboBoxItem")
    require(len(options) == 72, f"expected 72 RF modules, found {len(options)}")
    option_numbers = [int(re.match(r"(\d+)\.", item.attrib.get("Content", "")).group(1))
                      for item in options]
    require(option_numbers == list(range(1, 73)), "RF module numbering is incomplete or out of order")

    browse = [node for node in root.iter(f"{P}Button")
              if node.attrib.get("Content") == "Browse 72 modules"]
    require(len(browse) == 1 and browse[0].attrib.get("Click") == "OnQuickAllModulesRf",
            "the full catalog must have one visible toolbar entry point")
    require("filter" in browse[0].attrib.get("ToolTip", "").lower(),
            "catalog button should explain that it opens and clears the filters")

    pane = root.find(f".//{P}Grid[@{X}Name='RfAdvParametersPane']")
    require(pane is not None, "advanced workspace must expose a named parameters/catalog pane")
    rows = pane.find(f"{P}Grid.RowDefinitions")
    require(rows is not None and [r.attrib.get("Height") for r in rows] == ["2*", "Auto", "1*"],
            "advanced catalog and controls must share resizable vertical space")
    require(pane.find(f"{P}GridSplitter[@Grid.Row='1']") is not None,
            "advanced catalog/detail splitter is missing")
    catalog = pane.find(f".//{P}ListBox[@{X}Name='RfAdvCatalogList']")
    require(catalog is not None and catalog.attrib.get("Grid.Row") == "3"
            and "Height" not in catalog.attrib,
            "catalog list should fill its responsive star row rather than remain fixed-height")
    require(root.find(f".//{P}TextBlock[@{X}Name='RfAdvCatalogCountText']") is not None,
            "filtered-result count label is missing")

    handlers = set()
    for node in root.iter():
        for event in ("Click", "SelectionChanged", "TextChanged", "ValueChanged"):
            handler = node.attrib.get(event)
            if handler:
                handlers.add(handler)
    for handler in handlers:
        require(re.search(r"\b(?:private|public|protected|internal)\s+(?:static\s+)?void\s+"
                          + re.escape(handler) + r"\s*\(", code) is not None,
                f"unresolved XAML event handler: {handler}")

    require(code.count("ApplyRfAdvCatalogFilters()") >= 3,
            "tier and text search must use the shared combined filter")
    require("JumpToRfAdvModule(m);" in code,
            "module deep-links should route through the catalog-opening path")
    quick_targets = [int(index) for index in re.findall(
        r"private void OnQuick\w+Rf\([^)]*\)\s*\{\s*JumpToRfAdvModule\((\d+)\);", code)]
    require(len(quick_targets) >= 10 and all(0 <= index < len(options) for index in quick_targets),
            "quick-action module deep-links must target valid catalog entries")
    require("ResetRfAdvCatalogFilters();" in code,
            "quick actions and deep-links must clear stale catalog filters")
    require("RfAdvCatalogList.ScrollIntoView(RfAdvCatalogList.Items[0]);" in code,
            "Browse 72 modules should start the visible list at its first item")

    print("RF Lab UI: 8 responsive workspaces, 72 catalog entries, toolbar/deep-link/filter wiring OK")


if __name__ == "__main__":
    main()
