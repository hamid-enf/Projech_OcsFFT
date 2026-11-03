#!/usr/bin/env python3
"""Check editor options/wording and exercise explicit XML negative controls."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
X='{http://schemas.microsoft.com/winfx/2006/xaml}'
def validate(text):
 root=ET.fromstring(text)
 def get(name):
  found=[e for e in root.iter() if e.attrib.get(X+'Name')==name]
  if len(found)!=1:raise ValueError(name)
  return found[0]
 combo=get('InterpolationCombo')
 if combo.attrib.get('SelectedIndex')!='0' or [e.attrib.get('Content') for e in combo]!=['Linear','Step','Smooth','Monotone cubic']:raise ValueError('option/default')
 tip=combo.attrib.get('ToolTip','')
 if not all(x in tip for x in ('raised-cosine','zero slope','not a periodic spline','Outside anchors')):raise ValueError('interpolation description')
 shift=get('DcShiftBox');tip=shift.attrib.get('ToolTip','')
 if shift.attrib.get('IsChecked')!='True' or not all(x in tip for x in ('after DAC calibration','not the waveform mean','not changed','not a measured pin','OFF')):raise ValueError('shift semantics')
def main():
 src=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml').read_text(encoding='utf-8-sig');validate(src)
 changes=[('Content="Monotone cubic"','Content="other"'),('raised-cosine','smooth'),('not a periodic spline','periodic'),('not the waveform mean','the mean'),('after DAC calibration','before calibration'),('not a measured pin','pin measured'),('x:Name="DcShiftBox" IsChecked="True"','x:Name="DcShiftBox" IsChecked="False"')]
 for old,new in changes:
  assert src.count(old)==1
  try:validate(src.replace(old,new,1))
  except ValueError:continue
  raise RuntimeError('missing negative control: '+old)
 print('POINT/PLAN XAML: 1/1 valid, %d/%d negative controls caught (XML only)'%(len(changes),len(changes)))
if __name__=='__main__':main()
