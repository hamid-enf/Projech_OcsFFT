#!/usr/bin/env python3
"""Negative controls for the v0.11 read-only audit; no product or board run."""
import contextlib
import io
import stat
import unittest
import warnings
import zipfile
from pathlib import Path

import verify as audit


class AuditControls(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.doc = audit.DOC.read_text(encoding='utf-8')
        cls.history = (audit.ROOT / 'docs/REPORTS_REVIEW_2026-11-01.md').read_text(encoding='utf-8')
        with contextlib.redirect_stdout(io.StringIO()):
            cls.digital = audit.package_audit()

    def check_doc(self, value):
        with contextlib.redirect_stdout(io.StringIO()):
            return audit.document_audit(value)

    def check_history(self, value):
        with contextlib.redirect_stdout(io.StringIO()):
            return audit.historical_audit(value)

    def test_original_documents(self):
        self.check_doc(self.doc)
        self.check_history(self.history)

    def test_packing_proposal_remains_open_with_current_integration_limits(self):
        with contextlib.redirect_stdout(io.StringIO()):
            audit.packing_proposal_audit(self.digital, self.doc)
        for old, new in (
            ('**وضعیت: باز', '**وضعیت: انجام‌شده'),
            ('پیش‌فرض legacy است', 'پیش‌فرض packed است'),
            ('فقط با گزینهٔ آزمایشی Scope', 'به صورت پیش‌فرض'),
            ('فقط سه بیت', 'چهار بیت'),
            ('فقط رد صریح', 'تمام خطاها'),
            ('۱۴۷۲ بایت RAM اضافی', 'بدون RAM اضافی'),
            ('Windows و برد واقعی باقی‌اند', 'Windows و برد واقعی پاس شده‌اند'),
        ):
            with self.subTest(mutation=old):
                self.assertIn(old, self.doc)
                with self.assertRaisesRegex(ValueError, 'packing proposal'):
                    audit.packing_proposal_audit(self.digital, self.doc.replace(old, new, 1))
        changed = dict(self.digital)
        key = 'OcsFFT_Debug_Package/LA_Round3_HW_Decode_ADC_Guide_fa.md'
        changed[key] = changed[key].replace(b'FMT_P12=8', b'FMT_P12=6')
        with self.assertRaisesRegex(ValueError, 'proposal provenance'):
            audit.packing_proposal_audit(changed, self.doc)

    def test_missing_id(self):
        line = next(line for line in self.doc.splitlines() if '<code dir="ltr">MS-03</code>' in line)
        with self.assertRaisesRegex(ValueError, 'Mixed'):
            self.check_doc(self.doc.replace(line + '\n', '', 1))

    def test_duplicate_id_in_same_session(self):
        line = next(line for line in self.doc.splitlines() if '<code dir="ltr">MS-03</code>' in line)
        with self.assertRaisesRegex(ValueError, 'Mixed'):
            self.check_doc(self.doc.replace(line, line + '\n' + line, 1))

    def test_bad_status_and_malformed_row(self):
        line = next(line for line in self.doc.splitlines() if '<code dir="ltr">SL-09</code>' in line)
        with self.assertRaisesRegex(ValueError, 'bad status'):
            self.check_doc(self.doc.replace(line, line.replace('**باز**', '**نامعلوم**'), 1))
        with self.assertRaisesRegex(ValueError, 'malformed status row'):
            self.check_doc(self.doc.replace(line, line.replace(' | خرابی |', ' ||'), 1))

    def test_stale_summary_and_broken_link(self):
        row = next(line for line in self.doc.splitlines() if line.startswith('| ۱: Scope |'))
        parts = row.split('|')
        current = int(parts[2].strip().translate(str.maketrans('۰۱۲۳۴۵۶۷۸۹', '0123456789')))
        parts[2] = ' ' + str(current + 1).translate(str.maketrans('0123456789', '۰۱۲۳۴۵۶۷۸۹')) + ' '
        changed = '|'.join(parts)
        self.assertNotEqual(row, changed)
        with self.assertRaisesRegex(ValueError, 'stale summary'):
            self.check_doc(self.doc.replace(row, changed, 1))
        with self.assertRaisesRegex(ValueError, 'broken local document link'):
            self.check_doc(self.doc.replace('../Debugs_v0.11.zip', '../nonexistent-v011-input.zip', 1))

    def test_old_findings_must_not_regress(self):
        line = next(line for line in self.history.splitlines() if line.startswith('| MM-11 |'))
        with self.assertRaisesRegex(ValueError, 'MM-11'):
            self.check_history(self.history.replace(line, '| MM-11 | stride remains. |', 1))
        line = next(line for line in self.history.splitlines() if line.startswith('| B24 |'))
        with self.assertRaisesRegex(ValueError, 'B24'):
            self.check_history(self.history.replace(line, line + '\n' + line, 1))

    def test_report_vector_digest(self):
        with self.assertRaisesRegex(ValueError, 'vector JSON SHA changed'):
            audit.vector_audit({'OcsFFT_Debug_Package/golden/vectors_all.json': b'[]'})

    def test_selftest_windows_checkout_and_utf8_bom(self):
        original = (audit.ROOT / 'selftest.txt').read_bytes()
        if original.startswith(b'\xef\xbb\xbf'):
            original = original[3:]
        lf = original.replace(b'\r\n', b'\n')
        for data in (lf, lf.replace(b'\n', b'\r\n'), b'\xef\xbb\xbf' + lf,
                     b'\xef\xbb\xbf' + lf.replace(b'\n', b'\r\n')):
            with self.subTest(bom=data.startswith(b'\xef\xbb\xbf'), crlf=b'\r\n' in data):
                with contextlib.redirect_stdout(io.StringIO()):
                    audit.selftest_audit(data)

    def test_selftest_real_content_change_is_not_ignored(self):
        original = (audit.ROOT / 'selftest.txt').read_bytes()
        if original.startswith(b'\xef\xbb\xbf'):
            original = original[3:]
        original = original.replace(b'\r\n', b'\n')
        changed = original.replace(b'Passed: 5127   Failed: 0', b'Passed: 5128   Failed: 0', 1)
        self.assertNotEqual(original, changed)
        with self.assertRaisesRegex(ValueError, 'CONTENT changed after CRLF/BOM normalization'):
            audit.selftest_audit(b'\xef\xbb\xbf' + changed.replace(b'\n', b'\r\n'))

    def test_reject_traversal(self):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, 'w') as archive:
            archive.writestr('../outside.txt', b'not extracted')
        with zipfile.ZipFile(io.BytesIO(stream.getvalue())) as archive:
            with self.assertRaisesRegex(ValueError, 'unsafe member name'):
                audit.checked_members(archive, 'fixture')

    def test_reject_symlink_and_duplicate(self):
        stream = io.BytesIO()
        with zipfile.ZipFile(stream, 'w') as archive:
            link = zipfile.ZipInfo('link')
            link.create_system = 3
            link.external_attr = (stat.S_IFLNK | 0o777) << 16
            archive.writestr(link, '../outside')
        with zipfile.ZipFile(io.BytesIO(stream.getvalue())) as archive:
            with self.assertRaisesRegex(ValueError, 'symlink'):
                audit.checked_members(archive, 'fixture')
        stream = io.BytesIO()
        with warnings.catch_warnings():
            warnings.simplefilter('ignore', UserWarning)
            with zipfile.ZipFile(stream, 'w') as archive:
                archive.writestr('same', b'one')
                archive.writestr('same', b'two')
        with zipfile.ZipFile(io.BytesIO(stream.getvalue())) as archive:
            with self.assertRaisesRegex(ValueError, 'duplicate member'):
                audit.checked_members(archive, 'fixture')


if __name__ == '__main__':
    unittest.main(verbosity=2)
