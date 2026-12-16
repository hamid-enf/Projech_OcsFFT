#!/usr/bin/env python3
"""Portable source-contract tests, deliberately not WPF runtime tests."""
import pathlib
import unittest
import xml.etree.ElementTree as ET
import audit_lab_user_access as audit


class LabAccessSourceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.report = audit.inventory()
        cls.root = ET.parse(audit.XAML).getroot()

    def test_handlers_resolve_across_partial_declarations(self):
        self.assertEqual([], self.report["source_errors"])

    def test_inventory_explicitly_denies_runtime_certification(self):
        self.assertIn("NOT CERTIFIED", self.report["verdict"])
        self.assertTrue(all("NOT VERIFIED" in c["evidence"] for c in self.report["controls"]))

    def test_main_commands_have_direct_buttons(self):
        handlers = {"OnOpen", "OnSave", "OnBrowseSupportedLibrary", "OnUndoPhysicalDocument", "OnRedoPhysicalDocument", "OnFindLabFeature"}
        panels = [n for n in self.root.iter() if audit.local(n.tag) == "WrapPanel"]
        self.assertTrue(any(handlers <= {c.get("Click") for c in p} for p in panels))

    def test_wire_session_has_a_declared_entry_point(self):
        self.assertTrue(any(c.get("Click") == "OnEditExactWirePath" for c in self.root.iter()))
        source = (audit.VIEWS / "WirePathEditorWindow.cs").read_text()
        for instruction in ["Append", "Insert", "Replace", "Remove", "Translate", "ReverseControls", "Clear", "Appearance", "Mode"]:
            with self.subTest(instruction=instruction):
                self.assertIn("WirePathEdit." + instruction + "(", source)

    def test_wire_publication_checks_freshness(self):
        source = (audit.VIEWS / "CircuitLabWindow.WirePathEditing.cs").read_text()
        self.assertIn("plan.MatchesBefore(SnapshotBenchDocument())", source)
        self.assertIn("AdoptPhysicalProjectAtomically(plan.After(),source,plan.Label)", source)
        self.assertIn("finally { _scene.Rebuild(", source)

    def test_reparented_wire_card_returns_to_inspector(self):
        source = (audit.VIEWS / "CircuitLabWindow.WireSelection.cs").read_text()
        self.assertIn("InspectorCards.Children.Add(JumperInspectorCard)", source)
        docking = (audit.VIEWS / "CircuitLabWindow.Docking.cs").read_text()
        self.assertLess(docking.index("RestoreWireInspectorCard();"), docking.index("foreach(UIElement child in InspectorCards.Children)"))

    def test_feature_finder_preserves_contextual_visibility(self):
        source = (audit.VIEWS / "CircuitLabWindow.FeatureAccess.cs").read_text()
        self.assertNotIn(".IsEnabled=true", source)
        self.assertNotIn("feature.Control.Visibility=", source)
        self.assertIn("if(container is Expander", source)
        self.assertIn("if(container is TabItem", source)
        self.assertIn("Keyboard.FocusedElement is TextBoxBase", source)

    def test_control_names_are_unique(self):
        names = [n.get(audit.X + "Name") for n in self.root.iter() if n.get(audit.X + "Name")]
        self.assertEqual(len(names), len(set(names)))


if __name__ == "__main__":
    unittest.main()
