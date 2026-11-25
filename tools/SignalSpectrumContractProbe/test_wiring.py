#!/usr/bin/env python3
"""Check UI plans all requested routes before sending and describes contracts."""
from pathlib import Path
import re,sys
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
CS=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
XAML=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml'

def checks(cs,xaml):
    start=cs.index('private void UploadBoardDac(');end=cs.index('private void StopBoardDacPin(',start)
    upload=cs[start:end]
    # Ignore comments before checking that this method does not mutate B.
    product=re.sub(r'//[^\n]*','',upload)
    first=product.index('SignalLabDacPlanner.PlanWithMath(recipe, r1')
    second=product.index('SignalLabDacPlanner.PlanWithMath(recipe, r2')
    queue=product.index('ThreadPool.QueueUserWorkItem')
    return [
        ('route planning does not set channel B or rebuild recipe', 'ChanBEnable.IsChecked' not in product and product.count('BuildRecipe(')==1),
        ('both routes checked before worker', first<second<queue and 'if (!plan1.Ok)' in product[:queue] and 'if (!plan2.Ok)' in product[:queue]),
        ('failure status for each route', 'AO1 (PA4) refused' in product and 'AO2 (PA5) refused' in product),
        ('spectrum text describes seam and non-bin frequency', 'phase-coherent only' in xaml and 'not snapped to FFT bins' in xaml and 'loop seam' in xaml),
        ('PWM and Pulse describe distinct levels', 'PWM samples are unipolar digital 0 or 1' in xaml and 'Pulse high and low are adjustable' in xaml),
        ('XML parses', bool(ET.fromstring(xaml).tag))]

def main():
    cs=CS.read_text(encoding='utf-8-sig');xaml=XAML.read_text(encoding='utf-8-sig')
    found=checks(cs,xaml)
    for name,ok in found:print(('PASS ' if ok else 'FAIL ')+name)
    if not all(ok for _,ok in found):return 1
    mutations=[
      (cs.replace('SignalLabDacPlan plan1 = null;', 'ChanBEnable.IsChecked = true;\n            SignalLabDacPlan plan1 = null;',1),xaml,0),
      (cs.replace('if (!plan2.Ok)', 'if (false)',1),xaml,1),
      (cs.replace('AO1 (PA4) refused', 'AO1 failed',1),xaml,2),
      (cs,xaml.replace('phase-coherent only','always coherent',1),3),
      (cs,xaml.replace('Pulse high and low are adjustable','Pulse fixed levels',1),4)]
    for i,(c,x,target) in enumerate(mutations):
        if checks(c,x)[target][1]:print('SURVIVED negative control',i);return 1
    print('SPECTRUM UI WIRING: 6/6 checks; 5/5 negative controls (source/XML, not WPF)')
    return 0
if __name__=='__main__':sys.exit(main())
