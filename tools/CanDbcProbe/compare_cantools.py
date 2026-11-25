"""Compare the real CanDbcProbe M/mN decoder to cantools (optional).

Usage: python compare_cantools.py dotnet path/to/CanDbcProbe.dll
The runner must be the built CanDbcProbe, not a modified decoder copy.
"""
import os
import random
import subprocess
import sys
import tempfile

try:
    import cantools
except ImportError:
    sys.exit("Install the optional cantools package: python -m pip install cantools")


def main():
    runner = sys.argv[1:]
    if not runner:
        sys.exit("Usage: python compare_cantools.py dotnet path/to/CanDbcProbe.dll")
    rng = random.Random(502618)
    checked = 0
    for selector_endian in (0, 1):
        for selector_signed in (False, True):
            for value_endian in (0, 1):
                for value_signed in (False, True):
                    mode_start = 0 if selector_endian == 1 else 7
                    value_start = 8 if value_endian == 1 else 15
                    dbc = '''VERSION ""
NS_ :
BS_:
BU_: E
BO_ 16 Choice: 4 E
 SG_ V1 m1 : {value_start}|16@{value_endian}{value_sign} (0.5,-5) [0|100] "V" E
 SG_ V0 m0 : {value_start}|16@{value_endian}{value_sign} (1,0) [0|65535] "" E
 SG_ V2 m2 : {value_start}|16@{value_endian}{value_sign} (1,0) [0|65535] "" E
 SG_ Common : 24|8@1+ (1,0) [0|255] "" E
 SG_ Mode M : {mode_start}|4@{selector_endian}{selector_sign} (1,0) [0|7] "" E
'''.format(value_start=value_start, value_endian=value_endian,
           value_sign='-' if value_signed else '+', mode_start=mode_start,
           selector_endian=selector_endian,
           selector_sign='-' if selector_signed else '+')
                    reference = cantools.database.load_string(
                        dbc, database_format='dbc', strict=True).get_message_by_frame_id(16)
                    frames, expected = [], []
                    for index in range(1000):
                        branch = index % 3
                        data = bytearray(rng.randrange(256) for _ in range(4))
                        if selector_endian == 1:
                            data[0] = (data[0] & 0xf0) | branch
                        else:
                            data[0] = (data[0] & 0x0f) | (branch << 4)
                        values = reference.decode(bytes(data), decode_choices=False, scaling=False)
                        expected.append(','.join('{}={}'.format(k, v) for k, v in sorted(values.items())))
                        frames.append(data.hex())
                    with tempfile.NamedTemporaryFile('w', suffix='.dbc', encoding='ascii', delete=False) as handle:
                        handle.write(dbc)
                        path = handle.name
                    try:
                        result = subprocess.run(runner + ['--mux-stdin', path],
                            input='\n'.join(frames) + '\n', text=True, capture_output=True, check=True)
                    finally:
                        os.unlink(path)
                    actual = result.stdout.splitlines()
                    if len(actual) != len(expected):
                        raise AssertionError('row count: got {}, expected {}'.format(len(actual), len(expected)))
                    for index, (got, want) in enumerate(zip(actual, expected)):
                        if got != want:
                            raise AssertionError((selector_endian, selector_signed, value_endian,
                                                  value_signed, frames[index], got, want))
                    checked += len(actual)
    print('CANTOOLS_ORACLE mux frames={} endian/sign combinations=16 cantools={} PASSED'
          .format(checked, cantools.__version__))


if __name__ == '__main__':
    main()
