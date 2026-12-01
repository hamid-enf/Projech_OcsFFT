#!/usr/bin/env python3
"""Independent golden crossings for the C# two-channel trigger regression.

This validates the hand-authored expected indices, not the C# implementation.
"""
signal = [-4, -3, -2, -1, -2, -1, 0, 1, 2, 3, 4, 3, 2, 1, 0, -1, -2, -3]
companion = list(range(10, 28))
for mode, expected in (('rising', 7), ('falling', 14), ('both', 7)):
    hits = [i for i in range(3, len(signal) - 4 + 1)
            if ((mode in ('rising', 'both') and signal[i - 1] < 0.5 <= signal[i])
                or (mode in ('falling', 'both') and signal[i - 1] > 0.5 >= signal[i]))]
    assert hits and hits[0] == expected, (mode, hits)
    assert len(signal[expected - 3:expected + 4]) == 7
    assert len(companion[expected - 3:expected + 4]) == 7
    print('PASS', mode, 'index', expected, 'signal', signal[expected - 3:expected + 4],
          'companion', companion[expected - 3:expected + 4])
