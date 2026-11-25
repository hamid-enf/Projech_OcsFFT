#!/usr/bin/env python3
"""Check the probe fixture with the external vcdvcd parser (optional dependency)."""
import argparse
from pathlib import Path
from vcdvcd import VCDVCD
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('fixture',type=Path)
a=p.parse_args()
v=VCDVCD(str(a.fixture),store_tvs=True)
assert v.signals==['enf.D0'],v.signals
assert str(v.timescale['timescale'])=='1.00E-7',v.timescale
expected=[(0,'0'),(20,'1'),(21,'x'),(30,'1'),(51,'x'),(60,'0'),(70,'1')]
assert v['enf.D0'].tv==expected,v['enf.D0'].tv
print('EXTERNAL VCD PARSER: 1/1 fixture and unknown intervals (vcdvcd 2.3.4; not a GUI or device test)')
