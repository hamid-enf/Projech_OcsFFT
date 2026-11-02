#!/usr/bin/env python3
"""Read-only integrity and ID-coverage audit for Debugs_v0.11.

Checks archive/entry hashes, CRCs, path safety, two master copies, the prior
archive comparison, probe-vector membership/equality, the user's self-test
census and the 162 status rows. It does NOT execute product code, decoders,
Windows, WPF, firmware or hardware and cannot prove standards compliance.
"""
import ast
import collections
import hashlib
import io
import json
import re
import stat
import sys
import zipfile
from pathlib import Path, PurePosixPath
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[2]
HERE = Path(__file__).resolve().parent
DOC = ROOT / 'docs/DEBUGS_V011_REFERENCE_2026-11-02.md'
OUTER_SHA = '270a8bc307bb9b6b3579fc3c8814c5f507bcb03410757deb4f1806b495306cd3'
SELFTEST_SHA = '29fcfba30685f5b041b2e30684cfc63d96cf742d902b50d319e6244cb4d458a0'
VECTOR_SHA = '2d2458b2244fff3ba55b49765349940e2fec0d627b9ee28c2fcf77e47149ffc5'

# label, new nested path, old nested path, exact nested SHA, member count,
# exact changed/new member names versus v0.1.
PACKAGES = (
    ('analog', 'Debugs_v0.11/session_1_analog/OcsFFT_Debug_Package.zip',
     'Debugs_v0.1/session_1/OcsFFT_Debug_Package.zip',
     'cba4fadedff06006dcf7053e9a9a28da62b0933b2eba3351380a8a3d92d40ea3', 38,
     {'OcsFFT_Debug_Package/INDEX.md', 'OcsFFT_Debug_Package/README.txt'},
     {'OcsFFT_Debug_Package/00_MASTER_WORK_ORDER.md'}),
    ('mixed', 'Debugs_v0.11/session_2/ocsfft_review.zip',
     'Debugs_v0.1/session_2/ocsfft_review.zip',
     '4790a7d76999e8aef9b4ceffd089a362df4ccb736f6d30f60dc8213cf79b51ff', 6,
     set(), set()),
    ('digital', 'Debugs_v0.11/session_3_logic/OcsFFT_Debug_Package.zip',
     'Debugs_v0.1/session_3/OcsFFT_Debug_Package.zip',
     '2e2304ca4fd52589a41b4042bfe7d8e2a7d1b28236985c3076364ad6c8211696', 35,
     {'OcsFFT_Debug_Package/00_FINAL_SUMMARY_fa.md'},
     {'OcsFFT_Debug_Package/AGENT_WORK_ORDER.md'}),
)


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def checked_members(archive, label):
    """Read only bounded files with unique, relative, non-symlink names."""
    files, seen, total = {}, set(), 0
    infos = archive.infolist()
    for info in infos:
        name = info.filename
        parts = name.rstrip('/').split('/')
        require(name and '\\' not in name and not PurePosixPath(name).is_absolute()
                and all(part not in ('', '.', '..') for part in parts),
                label + ': unsafe member name ' + repr(name))
        require(name not in seen, label + ': duplicate member ' + name)
        seen.add(name)
        require(not stat.S_ISLNK(info.external_attr >> 16), label + ': symlink ' + name)
        require(info.file_size <= 2_000_000, label + ': oversized member ' + name)
        total += info.file_size
        require(total <= 5_000_000, label + ': oversized archive')
        if not info.is_dir():
            files[name] = archive.read(info)  # ZipFile validates CRC while reading.
    require(archive.testzip() is None, label + ': CRC failure')
    return files


def package_audit():
    raw = (ROOT / 'Debugs_v0.11.zip').read_bytes()
    require(sha(raw) == OUTER_SHA, 'v0.11 outer SHA changed; inspect before updating this audit')
    manifest = json.loads((HERE / 'manifest.json').read_text(encoding='utf-8'))
    expected = {(x['session'], x['path']): (x['bytes'], x['sha256']) for x in manifest}
    require(len(expected) == len(manifest) == 79, 'manifest must contain 79 unique entries')
    actual, nested = {}, {}
    with zipfile.ZipFile(io.BytesIO(raw)) as newer, zipfile.ZipFile(ROOT / 'Debugs_v0.1.zip') as older:
        outer_files = checked_members(newer, 'v0.11 outer')
        old_files = checked_members(older, 'v0.1 outer')
        for label, new_path, old_path, digest, count, changed, added in PACKAGES:
            require(new_path in outer_files and old_path in old_files, label + ': nested archive missing')
            require(sha(outer_files[new_path]) == digest, label + ': nested SHA mismatch')
            with zipfile.ZipFile(io.BytesIO(outer_files[new_path])) as z:
                members = checked_members(z, label + ' v0.11')
            with zipfile.ZipFile(io.BytesIO(old_files[old_path])) as z:
                old_members = checked_members(z, label + ' v0.1')
            require(len(members) == count, label + ': incorrect member count')
            require(not (old_members.keys() - members.keys()), label + ': old members removed')
            require(members.keys() - old_members.keys() == added, label + ': unexpected new members')
            common = members.keys() & old_members.keys()
            difference = {name for name in common if members[name] != old_members[name]}
            require(difference == changed, label + ': unexpected changes: ' + repr(difference))
            for name, data in members.items():
                actual[(label, name)] = (len(data), sha(data))
            nested[label] = members
            print('[PASS] {}: {} files; previous common {}/{} equal; {} added'.format(
                label, count, len(common) - len(difference), len(common), len(added)))
        require(actual == expected, 'per-file size/hash manifest differs from nested ZIPs')
        require(outer_files['Debugs_v0.11/session_1_analog/OcsFFT_MASTER_WORK_ORDER.md']
                == nested['analog']['OcsFFT_Debug_Package/00_MASTER_WORK_ORDER.md'],
                'analog inner/outer master mismatch')
        require(outer_files['Debugs_v0.11/session_3_logic/AGENT_WORK_ORDER.md']
                == nested['digital']['OcsFFT_Debug_Package/AGENT_WORK_ORDER.md'],
                'digital inner/outer master mismatch')
    print('[PASS] 79 per-file SHA256 entries, CRCs, safe names and both master copies')
    return nested['digital']


def literal_assignment(path, name):
    tree = ast.parse(path.read_text(encoding='utf-8'))
    for node in tree.body:
        if isinstance(node, ast.Assign) and any(isinstance(t, ast.Name) and t.id == name for t in node.targets):
            return ast.literal_eval(node.value)
    raise ValueError('missing literal ' + name + ' in ' + str(path))


def vector_audit(members):
    raw = members['OcsFFT_Debug_Package/golden/vectors_all.json']
    require(sha(raw) == VECTOR_SHA, 'vector JSON SHA changed')
    vectors = json.loads(raw)
    indexed = {v['name']: v for v in vectors}
    require(len(indexed) == len(vectors) == 26, '26 unique report vectors required')
    metadata = collections.Counter(v['verification'] for v in vectors)
    require(metadata == {'external-known': 3, 'internal-roundtrip': 22, 'provisional': 1},
            'unexpected report verification labels: ' + repr(metadata))
    used = []
    for label, relative, count in (
        ('UART/I2C', 'tools/DigitalGoldenProbe/vectors_uart_i2c.json', 4),
        ('SPI', 'tools/SpiAuditProbe/report_vectors.json', 4),
        ('Modbus/LIN/1-Wire', 'tools/DigitalExternalProbe/vectors_external.json', 3),
    ):
        selected = json.loads((ROOT / relative).read_text(encoding='utf-8'))
        require(len(selected) == count, label + ': unexpected vector count')
        for item in selected:
            require(item['name'] in indexed and item == indexed[item['name']],
                    label + ': vector data differs from archive: ' + item['name'])
            used.append(item['name'])
        print('[PASS] {}: {} checked-in vector objects equal the archive'.format(label, count))
    others = [('tools/Ps2SeamProbe/run_linux.py', ('ps2_dev_to_host',)),
              ('tools/ParallelEnableProbe/run_linux.py', ('parallel4_clk_rise', 'parallel4_enable_gated'))]
    for relative, names in others:
        script = (ROOT / relative).read_text(encoding='utf-8')
        require(VECTOR_SHA in script and all(repr(name) in script for name in names),
                relative + ': pinned input or selection changed')
        used.extend(names)
    runner = ROOT / 'tools/ReportDecoderVectorsProbe/run_linux.py'
    require(VECTOR_SHA in runner.read_text(encoding='utf-8'), '12-vector input SHA changed')
    additional = literal_assignment(runner, 'NAMES')
    require(len(additional) == 12, '12-vector runner selection changed')
    used.extend(additional)
    require(len(used) == len(set(used)) == 26 and set(used) == set(indexed),
            'probe selections do not cover the 26 archive vectors exactly once')
    print('[PASS] probe input coverage: 26 unique names; 3/22/1 metadata labels (not independent validation)')


def selftest_audit(data=None):
    if data is None:
        data = (ROOT / 'selftest.txt').read_bytes()
    # Git for Windows can check out a text file as CRLF, and some Windows
    # editors prepend a UTF-8 BOM. Those encoding-only differences must not
    # make the dated report appear to have changed. Do NOT normalize other
    # whitespace or silently accept a genuinely different self-test result.
    canonical = data[3:] if data.startswith(b'\xef\xbb\xbf') else data
    canonical = canonical.replace(b'\r\n', b'\n')
    require(sha(canonical) == SELFTEST_SHA,
            'selftest.txt CONTENT changed after CRLF/BOM normalization '
            '(normalized SHA256: ' + sha(canonical) + '); inspect the new report; '
            'this is not a product-test failure')
    text = data.decode('utf-8-sig')
    passed = re.findall(r'^\s*\[PASS\]', text, re.MULTILINE)
    failed = re.findall(r'^\s*\[FAIL\]', text, re.MULTILINE)
    # 'skipped' also appears in many *real* PASS descriptions (invalid
    # inputs, gaps, etc.); count section placeholders, not those tests.
    skips = [line for line in text.splitlines()
             if re.search(r'\[PASS\] (?:SKIPPED on net10\.0|Enf\.Ffta\.dll not loadable .*section SKIPPED\.)', line)]
    require('build R282.484' in text and 'Passed: 5127   Failed: 0' in text,
            'self-test build/summary differs')
    require(len(passed) == 5127 and not failed and len(skips) == 2,
            'self-test PASS/FAIL/skip census differs')
    require(any('Enf.Ffta.dll' in x and 'DllNotFoundException' in x for x in skips)
            and any('net10.0' in x and 'Script Lab' in x for x in skips),
            'self-test skip reasons differ')
    ending = ' (CRLF/UTF-8 BOM normalized)' if canonical != data else ''
    print('[PASS] selftest.txt: 5127 PASS lines, 0 FAIL lines, including two skipped placeholders' + ending)


def sequence(prefix, start, end, width=0):
    return {prefix + str(i).zfill(width) for i in range(start, end + 1)}


def document_audit(text=None):
    if text is None:
        text = DOC.read_text(encoding='utf-8')
    sections = (
        ('Scope features', '## سشن ۱:', '### Scope —', sequence('F', 1, 11)),
        ('Scope bugs', '### Scope —', '## سشن ۲:', sequence('B', 1, 14) | {'X1', 'R1'}),
        ('Mixed', '## سشن ۲:', '### Measurement Suite', sequence('MS-', 1, 14, 2)),
        ('Measurement', '### Measurement Suite', '### Signal Lab و Arb Editor', sequence('MM-', 1, 15, 2)),
        ('Signal Lab', '### Signal Lab و Arb Editor', '## سشن ۳:', sequence('SL-', 1, 31, 2)),
        ('Digital requirements', '### خواسته‌های master دیجیتال', '### ممیزی firmware', sequence('R-', 1, 10, 2)),
        ('Digital firmware', '### ممیزی firmware', '### ممیزی PC', sequence('A-FW-', 1, 14, 2)),
        ('Digital PC', '### ممیزی PC', '### قابلیت‌های پیشنهادی master دیجیتال', sequence('A-PC-', 1, 11, 2)),
        ('Digital features', '### قابلیت‌های پیشنهادی master دیجیتال', '### Backlog دیجیتال', sequence('B-', 1, 10)),
        ('Digital backlog', '### Backlog دیجیتال', '### نتیجهٔ بازآزمایی', sequence('B', 1, 30, 2)),
    )
    pattern = re.compile(r'^\| <code dir="ltr">([^<]+)</code> \| ([^|]+) \| \*\*([^*]+)\*\* \| ([^|]+) \|$', re.MULTILINE)
    totals = collections.Counter()
    per_session = [collections.Counter(), collections.Counter(), collections.Counter()]
    for section_index, (label, begin, end, expected) in enumerate(sections):
        require(text.count(begin) == text.count(end) == 1, label + ': section marker not unique')
        start, stop = text.index(begin), text.index(end)
        require(start < stop, label + ': sections out of order')
        body = text[start:stop]
        rows = pattern.findall(body)
        require(len(re.findall(r'^\| <code dir="ltr">', body, re.MULTILINE)) == len(rows),
                label + ': malformed status row')
        ids = [row[0] for row in rows]
        require(len(ids) == len(set(ids)) and set(ids) == expected,
                label + ': missing/duplicate/extra IDs: ' + repr(expected.symmetric_difference(set(ids))))
        for ident, category, status, detail in rows:
            require(category.strip() and detail.strip(), label + ': missing category/detail for ' + ident)
            require(status in ('انجام‌شده', 'باز', 'در صف'), label + ': bad status on ' + ident)
            totals[status] += 1
            index = 0 if section_index < 2 else 1 if section_index < 5 else 2
            per_session[index][status] += 1
        print('[PASS] {}: {} unique IDs with category, status and detail'.format(label, len(ids)))
    require(sum(totals.values()) == 162, 'incorrect total number of tracked rows')
    # Pin the rendered summary against the actual tables; counts are not independent tasks.
    digit = str.maketrans('۰۱۲۳۴۵۶۷۸۹', '0123456789')
    summary_rows = [
        ('۱: Scope', per_session[0]),
        ('۲: Mixed / Measurement / Signal Lab', per_session[1]),
        ('۳: LA / Digital Output / offload', per_session[2]),
        ('جمع', totals),
    ]
    for label, counts in summary_rows:
        match = re.search(r'^\| ' + re.escape(label) + r' \| ([۰-۹]+) \| ([۰-۹]+) \| ([۰-۹]+) \| ([۰-۹]+) \|$', text, re.MULTILINE)
        require(match is not None, 'missing summary row ' + label)
        got = tuple(int(value.translate(digit)) for value in match.groups())
        expected = (counts['انجام‌شده'], counts['باز'], counts['در صف'], sum(counts.values()))
        require(got == expected, 'stale summary counts for ' + label + ': ' + repr(got) + ' != ' + repr(expected))
    for target in re.findall(r'\]\(([^)]+)\)', text):
        if target.startswith('#'):
            require('id="' + target[1:] + '"' in text, 'missing explicit anchor ' + target)
        elif not re.match(r'^[a-zA-Z][a-zA-Z0-9+.-]*:', target):
            path = unquote(target.split('#', 1)[0])
            require((DOC.parent / path).is_file(), 'broken local document link ' + target)
    print('[PASS] 162 status rows, exact per-session summaries and local links')


def packing_proposal_audit(members, text=None):
    """Track the formerly omitted E.4 proposal separately from 162 IDs.

    This verifies report/document provenance, NOT the experimental codec or
    product integration. The published digital master excludes ADC; a later
    owner request makes it active without changing that historical fact.
    """
    if text is None:
        text = DOC.read_text(encoding='utf-8')
    report = members['OcsFFT_Debug_Package/LA_Round3_HW_Decode_ADC_Guide_fa.md'].decode('utf-8')
    master = members['OcsFFT_Debug_Package/AGENT_WORK_ORDER.md'].decode('utf-8')
    require('### E.۴ بسته‌بندی بیتی ۱۰/۱۲/۱۴ بیت' in report
            and all(x in report for x in ('FMT_P10=7', 'FMT_P12=8', 'FMT_P14=9')),
            'packing proposal provenance or original codes changed')
    require('Out of scope (handled in other sessions): ADC' in master
            and 'ignore ADC part' in master, 'digital master ADC exclusion changed')
    heading = '## مورد تکمیلی که از فهرست اولیه جا مانده بود: بسته‌بندی ADC'
    require(text.count(heading) == 1 and text.index(heading) < text.index('## سشن ۱:'),
            'packing proposal tracking missing or misplaced')
    section = text[text.index(heading):text.index('## سشن ۱:')]
    for token in ('**وضعیت: باز', 'ADC-PACK-E4', '۱۶۲ ردیف تاریخی',
                  'پیش‌فرض legacy است', 'فقط با گزینهٔ آزمایشی Scope',
                  'فقط سه بیت', '۸ و ۹', 'فقط رد صریح', '۱۴۷۲ بایت RAM اضافی',
                  '../tools/AdcHandshakeProbe/README.md', 'build ARM/Cube',
                  'Windows و برد واقعی باقی‌اند'):
        require(token in section, 'packing proposal detail missing: ' + token)
    print('[PASS] omitted E.4 packing proposal tracked OPEN separately; original scope and limits preserved')


def historical_audit(text=None):
    if text is None:
        text = (ROOT / 'docs/REPORTS_REVIEW_2026-11-01.md').read_text(encoding='utf-8')
    for ident, tokens in (
        ('MS-03', ('تمام‌نرخ', 'leakage', 'fallback')),
        ('MM-11', ('تمام‌نرخ', 'AnalyzeBounded', 'ASTM')),
        ('SL-09', ('TryDurationSamples', '2^63', 'truncation')),
        ('B24', ('۲۶ بردار', '12/0', 'CAN-FD', 'Manchester')),
    ):
        rows = re.findall(r'^\| ' + re.escape(ident) + r' \| (.*) \|$', text, re.MULTILINE)
        require(len(rows) == 1 and all(token in rows[0] for token in tokens),
                'historical row ' + ident + ' is missing, duplicated or stale')
    print('[PASS] historical rows MS-03, MM-11, SL-09 and B24 carry current limited findings')


def main():
    try:
        digital = package_audit()
        vector_audit(digital)
        selftest_audit()
        document_audit()
        packing_proposal_audit(digital)
        historical_audit()
    except (ValueError, KeyError, OSError, zipfile.BadZipFile, json.JSONDecodeError) as exc:
        print('[FAIL] ' + str(exc), file=sys.stderr)
        return 1
    print('AUDIT PASS: integrity and documentation coverage only; no product, Windows or board test was run.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
