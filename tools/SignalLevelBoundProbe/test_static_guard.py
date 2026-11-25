#!/usr/bin/env python3
"""Negative controls for the narrow level-wiring guard, not a WPF test."""
import importlib.util
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
spec=importlib.util.spec_from_file_location('r538_static',ROOT/'tools/static_checks.py')
module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
src=UI.read_text(encoding='utf-8-sig');check=module.r538_level_wiring_problems
assert not check(src),'current level guard fails'
controls=[
 ('helper removed','SignalLevelBound.TryPanelBound(recipe, out bound)','OtherLevel.TryPanelBound(recipe, out bound)'),
 ('recipe validation removed','if (error == null && recipe != null) error = recipe.Validate();','if (error == null && recipe != null) error = null;'),
 ('measurement label removed','edited panel bound, rounded, not measured','edited panel bound, rounded'),
 ('unknown-power label removed','RMS/dBm unknown','RMS/dBm measured'),
 ('excluded layers label removed','excludes layers, channel B, routing and calibration','all layers and routing included'),
 ('handler renamed','private void UpdateOutputLevelText()','private void RetiredLevelText()'),
 ('computed-RMS branch removed','SignalLevelBound.TryEffectiveRms(recipe, out rms)','SignalLevelBound.TryPanelBound(recipe, out rms)'),
]
for name,old,new in controls:
    assert src.count(old)==1,name+' anchor'
    changed=src.replace(old,new,1)
    # An appended comment is deliberately not accepted as live code or text.
    changed+='\n// '+old+'\n'
    assert check(changed),name+' survived'
    print('PASS '+name)
print('SIGNAL LEVEL STATIC GUARD: 1/1 current, 7/7 negative comment-decoy controls; source only')
