#!/usr/bin/env python3
"""Structural diagnostic-label guard; does not replace C# runtime tests."""
from pathlib import Path

scope = Path('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
transport = Path('OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs').read_text(encoding='utf-8-sig')
assert 'Direct planar chart active (display path only; other consumers have separate eligibility).' in scope
assert 'unified direct-planar acquisition, math, measurements, and analysis' not in scope
assert 'Host counters only; upstream device and network loss are not excluded.' in scope
assert 'FormatHostTiming("planar_callback"' in transport
assert 'FormatHostTiming("device_stream_source_OnFrame"' not in transport
assert '"DIAGNOSTIC_CAPS"' in transport
assert 'site <= 24 || site == 33 ? "; value=0x"' in transport
print('PASS diagnostic labels (structural only)')
