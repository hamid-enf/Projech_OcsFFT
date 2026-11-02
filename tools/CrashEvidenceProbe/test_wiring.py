#!/usr/bin/env python3
"""Non-Windows source/registry-contract guards with targeted negatives.

These read product files; they do NOT execute PowerShell, write a registry,
run cmd.exe, capture a dump, load SOS, or validate WER behavior on Windows.
"""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
DIAG = ROOT / 'tools/diagnostics'
CSPROJ = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/OcsFFT.App.csproj'


def expected_exe():
    return ET.fromstring(CSPROJ.read_text(encoding='utf-8-sig')).find('.//AssemblyName').text + '.exe'


def ps_problems(text, exe):
    problems = []
    for token in ("[string]$ExeName = '" + exe + "'", "[string]$Kind = 'full'",
                  "[string]$DumpFolder = 'C:\\OcsFFT-Dumps'", "[ValidatePattern(",
                  '[Environment]::Is64BitProcess', '[Security.Principal.WindowsBuiltInRole]::Administrator',
                  'HKLM:\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\$ExeName',
                  "-Name 'DumpFolder' -PropertyType ExpandString -Value $DumpFolder -Force",
                  "-Name 'DumpType' -PropertyType DWord -Value $dumpType -Force",
                  "-Name 'DumpCount' -PropertyType DWord -Value 5 -Force",
                  "if ($Kind -eq 'full') { 2 } else { 1 }", 'Full dumps can be large and contain private data'):
        if token not in text: problems.append('missing PowerShell contract: ' + token)
    if 'HKCU:' in text or 'Remove-Item' in text:
        problems.append('wrong hive or destructive cleanup')
    start = text.find('New-Item -ItemType Directory')
    for check in ('[Environment]::OSVersion.Platform', 'Is64BitProcess', 'IsInRole', '$DumpFolder -notmatch'):
        if start < 0 or text.find(check) < 0 or text.find(check) > start:
            problems.append('preflight must happen before any write: ' + check)
    return problems


def reg_problems(raw, exe):
    problems = []
    if not raw.startswith(b'\xff\xfe'): return ['reg file is not UTF-16LE with BOM']
    try: text = raw.decode('utf-16')
    except UnicodeError: return ['invalid UTF-16']
    key = '[HKEY_LOCAL_MACHINE\\SOFTWARE\\Microsoft\\Windows\\Windows Error Reporting\\LocalDumps\\' + exe + ']'
    if key not in text: problems.append('wrong per-app WER key')
    m = re.search(r'^"DumpFolder"=hex\(2\):([0-9a-fA-F,]+)\r?$', text, re.MULTILINE)
    try: folder = bytes.fromhex(m.group(1).replace(',', ' ')).decode('utf-16le') if m else ''
    except (UnicodeError, ValueError): folder = ''
    if folder != 'C:\\OcsFFT-Dumps\0': problems.append('wrong REG_EXPAND_SZ folder')
    for value in ('"DumpType"=dword:00000002', '"DumpCount"=dword:00000005'):
        if value not in text: problems.append('wrong full dump/count setting')
    return problems


def batch_problems(raw):
    problems = []
    if b'\r\n' not in raw or raw.count(b'\n') != raw.count(b'\r\n'):
        problems.append('batch needs CRLF-only line endings')
    try: text = raw.decode('ascii')
    except UnicodeError: return problems + ['batch must be ASCII']
    for token in ('setlocal DisableDelayedExpansion', 'set "SOSCOMMAND=.loadby sos coreclr"',
                  'if /I "%~2"=="net472" set "SOSCOMMAND=.loadby sos clr"',
                  'dir /b /a:-d /o-d "%DUMPS%\\Enf.OcsFFT.App.exe.*.dmp"',
                  'Check the dump PID and time against the event',
                  'set "CDB_RC=%ERRORLEVEL%"', 'exit /b %CDB_RC%',
                  'Exit code zero does NOT prove symbol, SOS or heap analysis succeeded',
                  'Review for errors and private data before sharing'):
        if token not in text: problems.append('missing batch contract: ' + token)
    command = next((l for l in text.splitlines() if l.startswith('"%CDB%" -z ')), '')
    for token in ('!analyze -v', '.ecxr', 'kv', '%SOSCOMMAND%', '!pe', '!clrstack', '!verifyheap'):
        if token not in command: problems.append('missing debugger command: ' + token)
    if not (0 <= command.find('!analyze -v') < command.find('%SOSCOMMAND%')):
        problems.append('native analysis must precede SOS')
    return problems


class CrashEvidenceWiring(unittest.TestCase):
    def setUp(self):
        self.exe = expected_exe()
        self.ps = (DIAG / 'Enable-CrashDumps.ps1').read_text(encoding='utf-8-sig')
        self.reg = (DIAG / 'Enf.OcsFFT-WER-LocalDumps.reg').read_bytes()
        self.bat = (DIAG / 'analyze-dump.bat').read_bytes()

    def test_current_contract(self):
        self.assertEqual([], ps_problems(self.ps, self.exe))
        self.assertEqual([], reg_problems(self.reg, self.exe))
        self.assertEqual([], batch_problems(self.bat))

    def test_wrong_executable_and_user_hive_are_detected(self):
        for old, new in ((self.exe, 'OcsFFT.App.exe'), ('HKLM:', 'HKCU:')):
            self.assertIn(old, self.ps)
            self.assertTrue(ps_problems(self.ps.replace(old, new, 1), self.exe))
        text = self.reg.decode('utf-16').replace(self.exe, 'OcsFFT.App.exe', 1)
        self.assertTrue(reg_problems(b'\xff\xfe' + text.encode('utf-16le'), self.exe))

    def test_wrong_folder_type_or_dump_count_detected(self):
        for old, new in (("-PropertyType ExpandString", "-PropertyType String"),
                         ("-Value 5 -Force", "-Value 10 -Force"),
                         ("$DumpFolder -notmatch", "$DumpFolder -match")):
            self.assertIn(old, self.ps)
            self.assertTrue(ps_problems(self.ps.replace(old, new, 1), self.exe))
        text = self.reg.decode('utf-16').replace('"DumpFolder"=hex(2):', '"DumpFolder"=hex(1):', 1)
        self.assertTrue(reg_problems(b'\xff\xfe' + text.encode('utf-16le'), self.exe))

    def test_wrong_sos_and_discarded_exit_code_detected(self):
        for old, new in ((b'set "SOSCOMMAND=.loadby sos coreclr"', b'set "SOSCOMMAND=.loadby sos clr"'),
                         (b'exit /b %CDB_RC%', b'exit /b 0'),
                         (b'!analyze -v; .ecxr; kv; %SOSCOMMAND%', b'%SOSCOMMAND%; .ecxr; kv; !analyze -v')):
            self.assertIn(old, self.bat)
            self.assertTrue(batch_problems(self.bat.replace(old, new, 1)))

    def test_optional_powershell_grammar(self):
        # An optional pinned tree-sitter parser tests syntax, not execution.
        try:
            import tree_sitter
            import tree_sitter_powershell
        except ImportError:
            self.skipTest('optional tree-sitter PowerShell parser not installed')
        parser = tree_sitter.Parser(tree_sitter.Language(tree_sitter_powershell.language()))
        tree = parser.parse(self.ps.encode('utf-8'))
        self.assertFalse(tree.root_node.has_error, str(tree.root_node))


if __name__ == '__main__':
    unittest.main(verbosity=2)
