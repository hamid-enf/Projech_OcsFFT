#!/usr/bin/env python3
"""Inventory Circuit Laboratory's declared WPF controls; never certify execution.

No .NET dependency. Regenerate the JSON/Markdown evidence in docs/lab/stabilization.
A resolved handler proves a source declaration, not that the handler succeeds,
its preconditions are achievable, or its control fits in a rendered viewport.
"""
import argparse
import json
import pathlib
import re
import xml.etree.ElementTree as ET

ROOT = pathlib.Path(__file__).resolve().parents[1]
VIEWS = ROOT / "OcsFFT_Solution/src/OcsFFT.App/Views"
XAML = VIEWS / "CircuitLabWindow.xaml"
X = "{http://schemas.microsoft.com/winfx/2006/xaml}"
INTERACTIVE = {"Button", "ToggleButton", "CheckBox", "RadioButton", "TextBox", "ComboBox", "Slider", "ListBox", "DataGrid"}
EVENTS = {"Click", "Checked", "Unchecked", "SelectionChanged", "TextChanged", "ValueChanged", "KeyDown", "MouseDown", "MouseUp", "MouseMove", "MouseWheel", "LostMouseCapture", "LostKeyboardFocus", "SizeChanged", "Loaded", "Closed", "PreviewKeyDown"}


def local(tag):
    return tag.rsplit("}", 1)[-1]


def inventory():
    root = ET.parse(XAML).getroot()
    parents = {child: parent for parent in root.iter() for child in parent}
    sources = {}
    for p in sorted(VIEWS.glob("*.cs")):
        text = p.read_text(encoding="utf-8-sig")
        if re.search(r"partial\s+class\s+CircuitLabWindow\b", text):
            # Some partial declarations share a file with another window.
            # Extract only this class's balanced body, not unrelated handlers.
            match = re.search(r"partial\s+class\s+CircuitLabWindow\b[^\{]*\{", text)
            start = match.end()
            depth, end = 1, start
            # These files have normal balanced source; method scanning below
            # is evidence collection, not a replacement C# compiler.
            while end < len(text) and depth:
                depth += (text[end] == "{") - (text[end] == "}")
                end += 1
            sources[p.name] = "\n" * text.count("\n", 0, start) + text[start:end-1]
    methods = {}
    for name, text in sources.items():
        for match in re.finditer(r"\b(?:private|public|internal|protected)\s+(?:(?:static|async|override|virtual|sealed)\s+)*[\w<>?\[\],.]+\s+(\w+)\s*\(", text):
            methods.setdefault(match[1], []).append({"file": name, "line": text.count("\n", 0, match.start()) + 1})
    names, errors, controls, bindings = set(), [], [], []
    for node in root.iter():
        name = node.get(X + "Name", "")
        if name:
            if name in names:
                errors.append("Duplicate x:Name: " + name)
            names.add(name)
        events = []
        for attr, value in node.attrib.items():
            if local(attr) in EVENTS:
                entry = {"event": local(attr), "handler": value, "declarations": methods.get(value, [])}
                bindings.append(entry)
                events.append(entry)
                if value not in methods:
                    errors.append("Unresolved event handler: " + value)
        if local(node.tag) not in INTERACTIVE:
            continue
        ancestors = []
        current = node
        while current is not None:
            ancestors.append(current)
            current = parents.get(current)
        ancestors.reverse()
        context = []
        for ancestor in ancestors:
            if local(ancestor.tag) in {"Expander", "TabItem"}:
                context.append(ancestor.get("Header", local(ancestor.tag)))
            elif local(ancestor.tag) == "StackPanel":
                heading = next((c.get("Text") for c in ancestor if local(c.tag) == "TextBlock" and c.get("Text")), None)
                if heading:
                    context.append(heading)
        hidden = [a.get(X + "Name", local(a.tag)) for a in ancestors if a.get("Visibility") in {"Hidden", "Collapsed"}]
        label = node.get("Content") or node.get("ToolTip") or name
        controls.append({
            "type": local(node.tag), "name": name, "label": label,
            "context": context, "declared_hidden_ancestors": hidden,
            "declared_enabled": node.get("IsEnabled", "inherited / dynamic"),
            "handlers": events,
            "evidence": "source wiring only; runtime layout and behavior NOT VERIFIED",
        })
    return {
        "scope": "CircuitLabWindow.xaml and its partial-class event declarations; not the entire application or child dialogs",
        "verdict": "NOT CERTIFIED — Windows layout and functional operation have not been executed",
        "controls": controls, "control_count": len(controls), "event_binding_count": len(bindings),
        "distinct_handler_count": len({b["handler"] for b in bindings}), "source_errors": sorted(set(errors)),
        "core_only_surfaces": [
            {"api": "WirePathSelectionDraft", "status": "No group-route selection UI; low-level API, not a delivered user command"},
            {"api": "WireControlDragSession / WirePathPicking", "status": "No authored-control drag handles; exact numeric editing is exposed instead"},
        ],
        "runtime_checks_required": [
            "Build Release on Windows; open laboratory at 100%, 150%, 200% DPI and available laptop work area",
            "Use F1 to locate controls in every inspector section, expander and instrument tab; verify scroll and focus",
            "Use compatible native, retained, diode, potentiometer and reference selections to reveal conditional controls",
            "Exercise create/open/save, placement/movement/rotation, wiring/seating, protection, runtime and analysis/export",
            "Exercise exact wire editor: preview/apply/cancel/close/refusal/local Undo/Redo and document Undo/Redo",
            "Verify no active preview or invalid input can bypass document, runtime or shunt-confirmation guards",
            "Run Circuit Laboratory core AND App external tests; a core-only pass is not GUI acceptance",
        ],
    }


def markdown(report):
    lines = ["# Circuit Laboratory user-access source inventory", "", "**" + report["verdict"] + "**", "", report["scope"], "",
             f"Declared interactive controls: {report['control_count']}; event bindings: {report['event_binding_count']}; distinct handlers: {report['distinct_handler_count']}.",
             f"Source wiring errors: {len(report['source_errors'])}.", "", "## Runtime acceptance still required", ""]
    lines += ["- " + item for item in report["runtime_checks_required"]]
    lines += ["", "## Core APIs not presented as delivered interactive commands", ""]
    lines += ["- `" + item["api"] + "`: " + item["status"] for item in report["core_only_surfaces"]]
    lines += ["", "## Declared actions and inputs", "", "The table is an inventory, not a claim that each action was executed. Hidden ancestors may be legitimate dock or contextual containers.", "", "| Control | Label / name | Hidden ancestors | Handler declaration |", "|---|---|---|---|"]
    def clean(value):
        return str(value).replace("|", " / ").replace("\n", " ").replace("\r", " ")
    for item in report["controls"]:
        lines.append("| " + " | ".join(map(clean, [item["type"], item["label"] or "(unlabelled)", ", ".join(item["declared_hidden_ancestors"]), ", ".join(h["handler"] + (" ✓" if h["declarations"] else " MISSING") for h in item["handlers"])])) + " |")
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="Regenerate source evidence (not runtime acceptance)")
    args = parser.parse_args()
    report = inventory()
    if args.write:
        target = ROOT / "docs/lab/stabilization"
        target.mkdir(parents=True, exist_ok=True)
        (target / "USER_ACCESS_INVENTORY.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        (target / "USER_ACCESS_INVENTORY.md").write_text(markdown(report), encoding="utf-8")
    print(json.dumps({k: v for k, v in report.items() if k not in {"controls", "runtime_checks_required"}}, ensure_ascii=False, indent=2))
    return bool(report["source_errors"])


if __name__ == "__main__":
    raise SystemExit(main())
