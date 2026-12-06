#!/usr/bin/env python3
"""Negative controls for the narrow report-archive and XAML handler policies.

Uses temporary fixture trees; does not modify the checkout or prove a WPF build.
"""
import importlib.util
from pathlib import Path
import shutil
import tempfile
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location('ocsfft_static_checks', ROOT / 'tools/static_checks.py')
CHECKS = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(CHECKS)
VERIFY_SPEC = importlib.util.spec_from_file_location('ocsfft_verify_checkout', ROOT / 'tools/verify_checkout.py')
VERIFY = importlib.util.module_from_spec(VERIFY_SPEC)
VERIFY_SPEC.loader.exec_module(VERIFY)


class StaticPolicy(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='ocsfft-policy-')
        self.tree = Path(self.temp.name)
        self.old_root = CHECKS.ROOT
        CHECKS.ROOT = str(self.tree)

    def tearDown(self):
        CHECKS.ROOT = self.old_root
        self.temp.cleanup()

    def test_exact_report_archives_are_accepted_together(self):
        for name in ('Debugs_v0.1.zip', 'Debugs_v0.11.zip'):
            shutil.copyfile(ROOT / name, self.tree / name)
        self.assertEqual([], CHECKS.check_no_archives())

    def test_report_archive_tampering_is_rejected(self):
        for name in ('Debugs_v0.1.zip', 'Debugs_v0.11.zip'):
            with self.subTest(name=name):
                target = self.tree / name
                shutil.copyfile(ROOT / name, target)
                with target.open('ab') as stream:
                    stream.write(b'changed')
                self.assertTrue(any('digest mismatch' in x and name in x
                                    for x in CHECKS.check_no_archives()))
                target.unlink()

    def test_same_name_nested_is_not_exempt(self):
        sub = self.tree / 'nested'
        sub.mkdir()
        for name in ('Debugs_v0.1.zip', 'Debugs_v0.11.zip'):
            with self.subTest(name=name):
                target = sub / name
                shutil.copyfile(ROOT / name, target)
                self.assertTrue(any('nested' in x and name in x for x in CHECKS.check_no_archives()))
                target.unlink()

    def test_report_versions_cannot_swap_payloads(self):
        for source, name in (('Debugs_v0.1.zip', 'Debugs_v0.11.zip'),
                             ('Debugs_v0.11.zip', 'Debugs_v0.1.zip')):
            with self.subTest(name=name):
                target = self.tree / name
                shutil.copyfile(ROOT / source, target)
                self.assertTrue(any('digest mismatch' in x and name in x
                                    for x in CHECKS.check_no_archives()))
                target.unlink()

    def test_report_lookalike_is_not_exempt(self):
        target = self.tree / 'Debugs_v0.11_copy.zip'
        shutil.copyfile(ROOT / 'Debugs_v0.11.zip', target)
        self.assertTrue(any(target.name in x for x in CHECKS.check_no_archives()))

    def test_unknown_archive_is_rejected_but_delivery_remains_allowed(self):
        (self.tree / 'helper_v0.2.zip').write_bytes(b'legacy delivery')
        self.assertEqual([], CHECKS.check_no_archives())
        (self.tree / 'unexpected.zip').write_bytes(b'not allowed')
        self.assertTrue(any('unexpected.zip' in x for x in CHECKS.check_no_archives()))

    def test_report_project_only_compiles_its_own_host_files(self):
        project = ET.parse(ROOT / 'tools/ReportRegressionProbe/ReportRegressionProbe.csproj').getroot()
        self.assertEqual('false', project.findtext('./PropertyGroup/EnableDefaultCompileItems'))
        files = [item.get('Include') for item in project.findall('./ItemGroup/Compile')]
        self.assertEqual(1, files.count('Program.cs'))
        self.assertEqual(1, files.count('SequenceSupport.cs'))
        self.assertNotIn('EditorHistoryUiProbe.cs', files)
        self.assertTrue(any('ArbEditStack.cs' in name for name in files))

    def test_checkout_requires_metadata_on_each_handoff(self):
        entries = [m for m in VERIFY.MARKERS if m[0] == 'R184a' and 'snapshots' in m[1]]
        self.assertEqual(3, len(entries))
        project = self.tree / 'OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj'
        project.parent.mkdir(parents=True)
        project.write_text('<Version>0.1.432</Version>')
        old_markers = VERIFY.MARKERS
        try:
            for marker in entries:
                with self.subTest(marker=marker[1]):
                    VERIFY.MARKERS = [marker]
                    path = self.tree / marker[2]
                    path.parent.mkdir(parents=True, exist_ok=True)
                    path.write_text(marker[3])
                    self.assertEqual([], VERIFY.check(str(self.tree))['problems'])
                    channel = '_chA' if '_chA.Table' in marker[3] else '_chB'
                    stripped = marker[3].replace(', ' + channel + '.Fs, ' + channel + '.SourceNote', '')
                    self.assertNotEqual(stripped, marker[3])
                    path.write_text(stripped)
                    self.assertTrue(VERIFY.check(str(self.tree))['problems'])
        finally:
            VERIFY.MARKERS = old_markers

    def write_handler_fixture(self, method):
        directory = self.tree / 'OcsFFT_Solution' / 'src'
        directory.mkdir(parents=True)
        (directory / 'Preview.xaml').write_text(
            '<Window x:Class="Example.Preview" xmlns:x="urn:x"><Button Click="OnClick"/></Window>')
        (directory / 'Preview.xaml.cs').write_text('partial class Preview { ' + method + ' }')

    def test_wired_handler_is_accepted_by_both_scanners(self):
        self.write_handler_fixture('private void OnClick(object sender, EventArgs e) { }')
        self.assertEqual([], CHECKS.check_handlers())
        self.assertEqual([], CHECKS.check_xaml_handlers_resolve())

    def test_missing_handler_is_still_rejected_by_both_scanners(self):
        self.write_handler_fixture('private void SomethingElse(object sender, EventArgs e) { }')
        self.assertTrue(CHECKS.check_handlers())
        self.assertTrue(CHECKS.check_xaml_handlers_resolve())

    def test_handler_in_wpf_partial_is_accepted(self):
        self.write_handler_fixture('private void SomethingElse(object sender, EventArgs e) { }')
        partial = self.tree / 'OcsFFT_Solution' / 'src' / 'Preview.Handlers.cs'
        partial.write_text('partial class Preview { private void OnClick(object sender, EventArgs e) { } }')
        self.assertEqual([], CHECKS.check_handlers())
        self.assertEqual([], CHECKS.check_xaml_handlers_resolve())

    def test_xaml_names_are_checked_across_partials(self):
        directory = self.tree / 'OcsFFT_Solution' / 'src'
        directory.mkdir(parents=True)
        (directory / 'Preview.xaml').write_text(
            '<Window x:Class="Example.Preview" xmlns:x="urn:x">'
            '<TextBlock x:Name="StatusText"/></Window>')
        (directory / 'Preview.xaml.cs').write_text('partial class Preview { }')
        (directory / 'Preview.Status.cs').write_text(
            'partial class Preview { void UpdateStatus() { StatusText.Text = "ready"; } }')
        self.assertEqual([], CHECKS.check_xaml_codebehind_names())

    def test_static_bridge_events_are_not_treated_as_xaml_names(self):
        directory = self.tree / 'OcsFFT_Solution' / 'src'
        directory.mkdir(parents=True)
        (directory / 'Preview.xaml').write_text(
            '<Window x:Class="Example.Preview" xmlns:x="urn:x"/>')
        (directory / 'Preview.xaml.cs').write_text(
            'partial class Preview { void Subscribe() { DspLabBridge.StimulusPublished += OnChanged; } }')
        self.assertEqual([], CHECKS.check_xaml_codebehind_names())


if __name__ == '__main__':
    unittest.main(verbosity=2)
