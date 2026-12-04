#!/usr/bin/env python3
"""Check appended firmware/host diagnostic IDs; not a C# runtime test."""
from pathlib import Path
import re

root = Path(__file__).resolve().parents[2]
h = (root / 'firmware/enf/enf.h').read_text(encoding='utf-8')
cs = (root / 'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs').read_text(encoding='utf-8-sig')
for ch, site in enumerate(range(53, 56), 1):
    assert re.search(rf'^#define\s+ENF_PROF_ADC_OVR_CH{ch}_MS\s+{site}u\b', h, re.M)
match = re.search(r'string\[\] profileNames = new string\[\]\s*\{(.*?)\};', cs, re.S)
assert match
names = re.findall(r'"([A-Z0-9_]+)"', match.group(1))
assert names[48:56] == [
    'ADC_TIME_EXTRA_CH1_MS', 'ADC_TIME_EXTRA_CH2_MS', 'ADC_TIME_EXTRA_CH3_MS',
    'DAC_UNDERRUN_CH1_MS', 'DAC_UNDERRUN_CH2_MS',
    'ADC_OVR_CH1_MS', 'ADC_OVR_CH2_MS', 'ADC_OVR_CH3_MS',
]
assert 'if (site >= 48 && site <= 55)' in cs
assert 'min_elapsed_ms=' in cs and 'max_elapsed_ms=' in cs
assert 'ENF_PROF_CAP_ADC_OVR_TIME' in h
print('PASS ADC OVR profile labels and IDs (structural only)')
