#!/usr/bin/env python3
"""Coarse phase estimates from paired, sampled SCOPE_TRACE ingress checkpoints.

This is NOT a phase measurement instrument: each fit uses only three 8/16-bit
samples from one frame and assumes a known common sine frequency and rate.
It cannot prove input, parser, firmware, or displayed phase correctness.
"""
import argparse
import math
import re
from collections import defaultdict


def determinant(a):
    return (a[0][0] * (a[1][1] * a[2][2] - a[1][2] * a[2][1])
            - a[0][1] * (a[1][0] * a[2][2] - a[1][2] * a[2][0])
            + a[0][2] * (a[1][0] * a[2][1] - a[1][1] * a[2][0]))


def fit(points, frequency, rate, minimum_amplitude, determinant_minimum):
    if len(points) != 3:
        return None
    indices = sorted(points)
    origin = indices[0]
    matrix = [[1.0, math.sin(2 * math.pi * frequency * (i - origin) / rate),
               math.cos(2 * math.pi * frequency * (i - origin) / rate)] for i in indices]
    d = determinant(matrix)
    if abs(d) < determinant_minimum:
        return None
    values = [points[i] for i in indices]
    if not all(math.isfinite(v) for v in values):
        return None
    components = []
    for column in (1, 2):
        m = [row[:] for row in matrix]
        for row in range(3):
            m[row][column] = values[row]
        components.append(determinant(m) / d)
    amplitude = math.hypot(*components)
    if amplitude < minimum_amplitude:
        return None
    return math.degrees(math.atan2(components[1], components[0])), amplitude


def phase_difference(first, second, frequency, rate, minimum_amplitude=45.0, determinant_minimum=0.8):
    if set(first) != set(second):
        return None
    a = fit(first, frequency, rate, minimum_amplitude, determinant_minimum)
    b = fit(second, frequency, rate, minimum_amplitude, determinant_minimum)
    if a is None or b is None:
        return None
    return (b[0] - a[0] + 180.0) % 360.0 - 180.0


def frames(path, stage):
    wanted_group = 0 if stage == 'IngressCode' else 7
    with open(path, encoding='utf-8-sig', errors='replace') as file:
        for line in file:
            if 'SCOPE_TRACE_EVENTS v=1' not in line:
                continue
            match = re.search(r'\bid=(\d+)', line)
            if not match:
                continue
            run = int(match.group(1))
            active = {}
            completed = []
            for token in line.split():
                if token.startswith('event='):
                    v = token[6:].split(',')
                    if len(v) == 7 and v[2] == 'ProbeContext':
                        try:
                            thread, group = int(v[3]), int(v[4]) & 255
                            if thread in active:
                                completed.append(active.pop(thread))
                            if group == wanted_group:
                                active[thread] = {'run': run, 'ms': int(v[1]),
                                    'anchor': int(v[5]), 'count': int(v[6]),
                                    'estimated': None, 'codes': defaultdict(dict)}
                        except ValueError:
                            continue
                elif token.startswith('probe='):
                    v = token[6:].split(',')
                    if len(v) != 7:
                        continue
                    try:
                        frame = active.get(int(v[2]))
                        ch, index, value = int(v[4]), int(v[5]), float(v[6])
                    except ValueError:
                        continue
                    if frame is None:
                        continue
                    if v[3] == stage and ch in (0, 1):
                        frame['codes'][ch][index] = value
                    elif v[3] == 'FrameEstimated' and ch == 0:
                        frame['estimated'] = value
            completed.extend(active.values())
            for frame in completed:
                if stage == 'IngressCode' and frame['estimated'] != 0:
                    continue
                yield frame


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('log')
    parser.add_argument('--frequency', type=float, default=100000)
    parser.add_argument('--rate', type=float, default=3000000)
    parser.add_argument('--minimum-amplitude', type=float, default=45.0,
                        help='minimum sine amplitude in signed raw code units (default fits this 8-bit report)')
    parser.add_argument('--stage', choices=['IngressCode', 'DecodedCode'], default='IngressCode')
    args = parser.parse_args()
    if not (math.isfinite(args.frequency) and math.isfinite(args.rate)
            and 0 < args.frequency < args.rate / 2 and args.minimum_amplitude >= 0):
        parser.error('require 0 < frequency < rate/2 and nonnegative amplitude')
    print('Three-point estimates only; phase = CH2 minus CH1, wrapped to [-180,180).')
    print('Assumes common sine frequency; 8-bit quantization/noise and sparse checkpoints limit accuracy.')
    print('DecodedCode context anchor/count are dseq/bytes; sample_grid is the first probed sample index.')
    print('DecodedCode lacks a per-frame estimated flag; use only before replay failure.')
    for frame in frames(args.log, args.stage):
        phase = phase_difference(frame['codes'][0], frame['codes'][1], args.frequency, args.rate,
                                 args.minimum_amplitude)
        if phase is not None:
            print('id={} elapsed_s={:.3f} context_anchor={} context_count={} sample_grid={} stage={} phase_deg={:.2f}'.format(
                frame['run'], frame['ms'] / 1000, frame['anchor'], frame['count'],
                min(frame['codes'][0]), args.stage, phase))


if __name__ == '__main__':
    main()
