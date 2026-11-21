#!/usr/bin/env python3
"""Guard both WPF DAC upload paths without pretending to run WPF on Linux."""
from pathlib import Path
from xml.etree import ElementTree as ET

src = Path(__file__).resolve().parents[2] / 'OcsFFT_Solution/src'
editor = (src / 'OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs').read_text()
lab = (src / 'OcsFFT.App/Views/SignalLabWindow.xaml.cs').read_text()
core = (src / 'OcsFFT.Core/Signals/DacClock.cs').read_text()
for name in ('ArbWaveEditorWindow', 'SignalLabWindow'):
    ET.parse(src / f'OcsFFT.App/Views/{name}.xaml')
assert editor.count('ResolvePlannedHardwareLoop(table, target, timclk,') == 2
assert 'DacClock.SelectQualityLoop(timclk, target, fr.Cycles, 4096, maxFs)' in editor
assert 'DacClock.BufferedPlanningCeiling(target)' in editor
assert 'DacClock.BufferedHighFrequencyFs' in lab
assert 'above the buffer\'s characterised 1 MS/s settling rate' in editor
assert editor.count('DacClock.HasContinuousCodeSeam(codes)') == 2
assert editor.count('byte bufferMode = DacBufferMode();') == 1
assert 'dacRateCeiling, true, bufferMode == 0' in lab
assert lab.count('byte bufferMode = BoardDacBufferMode();') == 1
assert 'clock.Fs > maxOutputFs' in (src / 'OcsFFT.Core/Signals/SignalLabDacPlanner.cs').read_text()
assert 'HasContinuousCodeSeam(ushort[] codes)' in core
print('PASS: common editor compute/send plan, actual-code seam and DAC buffer rate snapshots in both upload paths')
