#!/usr/bin/env python3
"""Static RF Lab UI contract checks; parses XAML but does not execute WPF."""
from collections import Counter
from pathlib import Path
import re
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
XAML_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.xaml"
CODE_PATHS = (
    ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.xaml.cs",
    ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfLabWindow.Advanced.cs",
)
WORKBENCH_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs"
MAIN_XAML_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml"
VNA_XAML_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfVnaWindow.xaml"
VNA_CODE_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views/RfVnaWindow.xaml.cs"
MAIN_CODE_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs"
PALETTE_CODE_PATH = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Dialogs/CommandPaletteDialog.xaml.cs"
P = "{http://schemas.microsoft.com/winfx/2006/xaml/presentation}"
X = "{http://schemas.microsoft.com/winfx/2006/xaml}"


def require(condition, message):
    if not condition:
        raise AssertionError(message)


def main():
    tree = ET.parse(XAML_PATH)
    root = tree.getroot()
    code = "\n".join(path.read_text(encoding="utf-8-sig") for path in CODE_PATHS)
    workbench = WORKBENCH_PATH.read_text(encoding="utf-8-sig")
    main_code = MAIN_CODE_PATH.read_text(encoding="utf-8-sig")
    palette_code = PALETTE_CODE_PATH.read_text(encoding="utf-8-sig")
    main_root = ET.parse(MAIN_XAML_PATH).getroot()
    vna_root = ET.parse(VNA_XAML_PATH).getroot()
    vna_code = VNA_CODE_PATH.read_text(encoding="utf-8-sig")

    require('public const string RfLab = "rf-lab";' in workbench,
            "the existing RF Lab instrument ID must remain stable")
    require('public const string RfVna = "rf-vna";' in workbench,
            "the VNA must have its own stable instrument ID")
    require('public const string RfLabAlias = "rf";' in workbench
            and 'public const string RfVnaAlias = "vna";' in workbench
            and "if (id == RfLabAlias) return RfLab;" in workbench
            and "if (id == RfVnaAlias) return RfVna;" in workbench,
            "short RF/VNA aliases must resolve to their independent instruments")
    rail = workbench.split("public static readonly Instrument[] All =", 1)[1].split("};", 1)[0]
    require(rail.count("new Instrument(RfLab,") == 1
            and rail.count("new Instrument(RfVna,") == 1,
            "both RF destinations must have exactly one workbench rail entry")
    require("case RfVna:" in workbench and "return WorkbenchInstrumentTier.HardwareBoard;" in workbench,
            "the board-backed VNA must retain honest hardware provenance")

    menu_routes = {node.attrib.get("Click"): node.attrib.get("Header", "")
                   for node in main_root.iter(f"{P}MenuItem")}
    require("RF Lab" in menu_routes.get("OnRfLab", "")
            and "VNA Bench" in menu_routes.get("OnRfVna", ""),
            "the main menu must expose RF Lab and VNA Bench as separate destinations")
    require("case WorkbenchInstruments.RfLab:" in main_code
            and "lab.OpenRfVnaRequested += delegate" in main_code
            and "case WorkbenchInstruments.RfVna:" in main_code
            and "return new Enf.OcsFFT.App.Views.RfVnaWindow();" in main_code,
            "both instrument IDs must create their own window, and the old RF Lab button must route to the VNA singleton")
    require("private void OnRfVna(" in main_code,
            "the independent VNA menu action must have a handler")
    require('ActionKey = "rf-vna"' in palette_code
            and "k == WorkbenchInstruments.RfVnaAlias" in main_code,
            "the command palette must expose the VNA route and its short alias")
    require('else if (k == "rf" || k.StartsWith("rf:", StringComparison.Ordinal))' in main_code
            and "SelectLabTabByQuery(k.Substring(3));" in main_code
            and 'ActionKey = "rf:SOLT"' in palette_code,
            "existing rf / rf:* educational module deep-links must stay in RF Lab")
    require("public event EventHandler OpenRfVnaRequested" in code
            and "request(this, EventArgs.Empty);" in code,
            "RF Lab's existing VNA entry point must request the independent workbench destination")
    rf_clicks = {node.attrib.get("Click") for node in root.iter(f"{P}Button")}
    require({"OnLoadTouchstone", "OnSaveTouchstone", "OnOpenRfVnaWindow"} <= rf_clicks,
            "RF Lab's existing Touchstone load/save and VNA shortcut inputs must remain available")
    vna_clicks = {node.attrib.get("Click") for node in vna_root.iter(f"{P}Button")}
    require({"OnMeasureDut", "OnMeasureS21", "OnMeasureS12", "OnMeasureS22",
             "OnTwoPortStandard", "OnSolveTwoPort", "OnLoadModel", "OnSaveS1p", "OnSaveS2p"} <= vna_clicks,
            "VNA forward/reverse measurement, 12-term calibration, model-import and Touchstone-save inputs must remain available")
    required_vna_handlers = {"OnMeasureS12", "OnMeasureS22", "OnTwoPortStandard", "OnSolveTwoPort"}
    missing_vna_handlers = [name for name in required_vna_handlers
                            if not re.search(r"\b(?:private|public|protected|internal)\s+(?:async\s+)?void\s+"
                                             + re.escape(name) + r"\s*\(", vna_code)]
    require(not missing_vna_handlers,
            "VNA XAML actions must resolve to code-behind handlers: " + ", ".join(missing_vna_handlers))
    two_port_combo = vna_root.find(f".//{P}ComboBox[@{X}Name='TwoPortStepCombo']")
    two_port_steps = list(two_port_combo) if two_port_combo is not None else []
    expected_two_port_steps = [
        "1/12  OPEN at port 1", "2/12  SHORT at port 1", "3/12  LOAD at port 1",
        "4/12  OPEN at port 2", "5/12  SHORT at port 2", "6/12  LOAD at port 2",
        "7/12  THRU reflection at port 1", "8/12  THRU reflection at port 2",
        "9/12  THRU S21 (port 1 to 2)", "10/12 THRU S12 (port 2 to 1)",
        "11/12 ISOLATION S21", "12/12 ISOLATION S12",
    ]
    require([item.attrib.get("Content") for item in two_port_steps] == expected_two_port_steps,
            "the 12-term workflow must expose all six OSL, two thru reflection, two thru transmission and two isolation directions")
    require("RF VNA Bench" in vna_root.attrib.get("Title", ""),
            "the second destination should identify itself as the independent RF VNA Bench")

    tabs = root.findall(f".//{P}TabControl[@{X}Name='RfTabs']/{P}TabItem")
    require(len(tabs) == 8, f"expected 8 workspaces, found {len(tabs)}")
    expected_workspace_tags = ["D", "D,B", "B,M", "B,M", "M,P", "M,P", "P", "D,B,M,P"]
    require([tab.attrib.get("Tag") for tab in tabs] == expected_workspace_tags,
            "learning-path workspace taxonomy is missing or inconsistent")
    require(all(tab.attrib.get("HorizontalContentAlignment") == "Stretch"
                and tab.attrib.get("VerticalContentAlignment") == "Stretch" for tab in tabs),
            "every selected workspace must explicitly stretch across the tab host")

    item_style = next((style for style in root.findall(f".//{P}Style")
                       if style.attrib.get(X + "Key") == "RfTabItemStyle"), None)
    require(item_style is not None, "RF tab item style is missing")
    alignments = {setter.attrib.get("Property"): setter.attrib.get("Value")
                  for setter in item_style.findall(f"{P}Setter")}
    require(alignments.get("HorizontalContentAlignment") == "Stretch"
            and alignments.get("VerticalContentAlignment") == "Stretch",
            "TabItem content must stretch to fill the selected workspace page")
    host = root.find(f".//{P}ContentPresenter[@{X}Name='PART_SelectedContentHost']")
    require(host is not None
            and host.attrib.get("HorizontalAlignment") == "{TemplateBinding HorizontalContentAlignment}"
            and host.attrib.get("VerticalAlignment") == "{TemplateBinding VerticalContentAlignment}",
            "selected workspace content presenter must stretch in both dimensions")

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
    valid_codes = {"D", "B", "M", "P"}
    module_tags = [set(item.attrib.get("Tag", "").split(",")) for item in options]
    require(all(tags and tags <= valid_codes for tags in module_tags),
            "every module needs explicit, valid curriculum tags")
    tier_counts = Counter(code for tags in module_tags for code in tags)
    require(tier_counts["D"] >= 8 and tier_counts["B"] >= 20
            and tier_counts["M"] >= 20 and tier_counts["P"] >= 15,
            "each academic path must expose a meaningful curated module selection")
    require("B.Sc." in " ".join(item.attrib.get("Content", "") for item in options)
            and "M.Sc." in " ".join(item.attrib.get("Content", "") for item in options)
            and "Ph.D." in " ".join(item.attrib.get("Content", "") for item in options),
            "tiered catalog labels should be visible and understandable")
    summary = root.find(f".//{P}TextBlock[@{X}Name='RfTierSummaryText']")
    route = root.find(f".//{P}TextBlock[@{X}Name='RfTierRouteText']")
    require(summary is not None and route is not None
            and route.attrib.get("TextWrapping") == "Wrap",
            "the active learning path needs a persistent visible, non-truncated route summary")
    require("GetRfTierRoute" in code and "CountRfTierModules(code)" in code
            and "CountRfTierWorkspaces(code)" in code,
            "path labels must report curated route and counts from the explicit taxonomy")
    for route_marker in ("Foundations (Γ, VSWR)", "SOLT calibration", "Stability & noise",
                         "radar / DOA question", "independent validation"):
        require(route_marker in code, f"learning route is missing tier-specific guidance: {route_marker}")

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
    require("GetRfTierBadgeText(ci.Tag)" in code and "Text = tierLabels" in code
            and "Recommended for: " in code,
            "module cards need visible recommended-tier badges and accessible explanations")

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
    require("tab.Visibility = HasRfTierCode(tab.Tag, code)" in code
            and "RfAdvTierCombo.SelectedIndex != tier" in code
            and "GetRfPrimaryTabForTier(tier)" in code,
            "the learning path must curate workspaces, synchronize catalog tier, and choose a starting workspace")
    require("matchesTier = HasRfTierCode(item.Tag, tierCode)" in code,
            "catalog levels must use explicit taxonomy tags, not title substring guesses")
    require("RfTierCombo.SelectedIndex != 0" in code,
            "module deep-links must escape a restricted path when needed")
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

    print("RF UI: independent RF Lab/VNA routes, legacy aliases/deep-links, responsive workspaces, 4 paths, 72 modules OK")


if __name__ == "__main__":
    main()
