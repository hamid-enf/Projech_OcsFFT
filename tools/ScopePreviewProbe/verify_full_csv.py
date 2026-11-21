#!/usr/bin/env python3
"""Stream-check a FULL Scope Logger CSV or CSV.gz in Python (no pandas required).

Usage: python verify_full_csv.py recording.csv[.gz] [--expected-samples 1048576]
The file is not loaded into RAM. Gap rows are not acquired samples; missing
samples were never recorded and are not synthesized by any export.
"""
import argparse
import csv
import gzip
import math
from pathlib import Path

COLUMNS = ['utc_iso', 'channel', 'kind', 'name', 'unit', 'first_index',
           'offset', 'rate_hz', 'value', 'missing']


def verify(path, expected_samples=None):
    opener = gzip.open if str(path).lower().endswith('.gz') else open
    acquired = gaps = nonfinite = 0
    first = last = None
    with opener(path, 'rt', encoding='utf-8-sig', newline='') as stream:
        reader = csv.DictReader(stream)
        if reader.fieldnames != COLUMNS:
            raise ValueError(f'Unexpected columns: {reader.fieldnames!r}')
        for row in reader:
            if None in row or any(value is None for value in row.values()):
                raise ValueError(f'Invalid CSV record at line {reader.line_num}')
            if row['kind'] == 'Gap':
                gaps += int(row['missing'])
                continue
            offset = int(row['offset'])
            if offset < 0:
                raise ValueError(f'Invalid offset on line {reader.line_num}')
            value = float(row['value'])
            if not math.isfinite(value):
                nonfinite += 1
            acquired += 1
            if first is None:
                first = (row['channel'], row['first_index'], offset, value)
            last = (row['channel'], row['first_index'], offset, value)
    if expected_samples is not None and acquired != expected_samples:
        raise ValueError(f'Expected {expected_samples} values, read {acquired}')
    return acquired, gaps, nonfinite, first, last


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('path', type=Path)
    parser.add_argument('--expected-samples', type=int)
    args = parser.parse_args()
    print('acquired rows, missing gap samples, nonfinite values, first, last:',
          *verify(args.path, args.expected_samples))
