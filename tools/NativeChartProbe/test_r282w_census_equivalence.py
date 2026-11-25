#!/usr/bin/env python3
"""Compare R282w's short-circuit census with its original counting law.

Synthetic in-memory corpora exercise same-file, other-file, XAML, raw-string,
and absent references. No product files are changed or WPF executed.
"""
import importlib.util
import os
import random
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('r282w_census', ROOT / 'tools/mirrors/mirror_r282w.py')
mirror = importlib.util.module_from_spec(spec)
spec.loader.exec_module(mirror)


def original_enums():
    findings = []
    enum_re = re.compile(r'\benum\s+(\w+)\s*(?::[^{]+)?\{', re.S)
    for path, text in mirror.CS_STRIPPED.items():
        for match in enum_re.finditer(text):
            depth, end = 1, match.end()
            while end < len(text) and depth > 0:
                if text[end] == '{':
                    depth += 1
                elif text[end] == '}':
                    depth -= 1
                end += 1
            for line in text[match.end():end - 1].split(','):
                token = line.strip().split('\n')[-1].strip()
                found = re.match(r'([A-Za-z_]\w*)\s*(?:=|$)', token)
                if not found:
                    continue
                member = found.group(1)
                if member in ('None', 'value__'):
                    continue
                outside = mirror.occ(member, text[:match.start()]) + mirror.occ(member, text[end:])
                others = sum(mirror.occ(member, t) for q, t in mirror.CS_STRIPPED.items() if q != path)
                xaml = mirror.occ(member, mirror.ALL_XAML)
                raw = len(re.findall(r'["\'(<]\s*%s\b' % re.escape(member), mirror.ALL_CS_RAW))
                if outside == 0 and others == 0 and xaml == 0 and raw == 0:
                    findings.append((os.path.relpath(path, mirror.ROOT), match.group(1), member))
    return findings


def original_properties():
    findings = []
    for path, text in mirror.CS_STRIPPED.items():
        for match in mirror.PROP_RE.finditer(text):
            name = match.group(1)
            if name in ('Count', 'Length', 'Name', 'Value', 'Item', 'IsEnabled'):
                continue
            outside = mirror.occ(name, text[:match.start()]) + mirror.occ(name, text[match.end():])
            others = sum(mirror.occ(name, t) for q, t in mirror.CS_STRIPPED.items() if q != path)
            xaml = mirror.occ(name, mirror.ALL_XAML)
            raw = len(re.findall(r'["\'{(<]\s*%s\b' % re.escape(name), mirror.ALL_CS_RAW))
            if outside == 0 and others == 0 and xaml == 0 and raw == 0:
                findings.append((os.path.relpath(path, mirror.ROOT), name))
    return findings


def fixture(modes):
    props = ['Property{}'.format(i) for i in range(len(modes))]
    members = ['Member{}'.format(i) for i in range(len(modes))]
    same, other, raw, xaml = [], [], [], []
    dead_props, dead_members = set(), set()
    for i, mode in enumerate(modes):
        prop, member = props[i], members[i]
        if mode == 'same':
            same.extend(['var p{} = this.{};'.format(i, prop), 'var e{} = E.{};'.format(i, member)])
        elif mode == 'other':
            other.extend(['var p{} = a.{};'.format(i, prop), 'var e{} = E.{};'.format(i, member)])
        elif mode == 'xaml':
            xaml.extend([prop, member])
        elif mode == 'raw':
            raw.extend(['var p{} = "{}";'.format(i, prop), 'var e{} = "{}";'.format(i, member)])
        elif mode == 'dead':
            dead_props.add(prop); dead_members.add(member)
        else:
            raise ValueError(mode)
    source_a = ('enum E { None, ' + ', '.join(members) + ' }\nclass A {\n'
                + '\n'.join('public int {} {{ get; }}'.format(p) for p in props)
                + '\nvoid Use() { ' + ' '.join(same + raw) + ' }\n}')
    source_b = 'class B { void Use(A a) { ' + ' '.join(other) + ' } }'
    return source_a, source_b, ' '.join(xaml), dead_props, dead_members


def run_case(modes):
    source_a, source_b, xaml, dead_props, dead_members = fixture(modes)
    sources = {str(ROOT / 'fake/A.cs'): source_a, str(ROOT / 'fake/B.cs'): source_b}
    mirror.CS_STRIPPED = {p: mirror.strip_cs(text) for p, text in sources.items()}
    mirror.ALL_CS_RAW = '\n'.join(sources.values())
    mirror.ALL_XAML = xaml
    old_props, new_props = original_properties(), mirror.census_properties()
    old_enums, new_enums = original_enums(), mirror.census_enums()
    if old_props != new_props or old_enums != new_enums:
        raise AssertionError('short-circuit findings differ from original count-based census: {}'.format(modes))
    if {p[1] for p in new_props} != dead_props or {e[2] for e in new_enums} != dead_members:
        raise AssertionError('census does not match expected dead fixture names: {}'.format(modes))


def main():
    previous = mirror.CS_STRIPPED, mirror.ALL_CS_RAW, mirror.ALL_XAML
    try:
        run_case(['same', 'other', 'xaml', 'raw', 'dead'])
        rng = random.Random(351282)
        choices = ('same', 'other', 'xaml', 'raw', 'dead')
        for _ in range(200):
            run_case([rng.choice(choices) for _ in range(8)])
    finally:
        mirror.CS_STRIPPED, mirror.ALL_CS_RAW, mirror.ALL_XAML = previous
    print('R282W CENSUS EQUIVALENCE: 2/2; 200 generated fixtures')


if __name__ == '__main__':
    main()
