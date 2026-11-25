#!/usr/bin/env python3
"""XML structural guards with explicit negative controls; not WPF execution."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
X='{http://schemas.microsoft.com/winfx/2006/xaml}'
def validate(editor,scope):
 e=ET.fromstring(editor);s=ET.fromstring(scope)
 named=lambda tree,name: [x for x in tree.iter() if x.attrib.get(X+'Name')==name]
 combos=named(e,'BoundaryModeCombo')
 if len(combos)!=1 or combos[0].attrib.get('SelectedIndex')!='0':raise ValueError('boundary default')
 items=[c.attrib.get('Content') for c in combos[0]]
 if items!=['Periodic (loop)','Endpoints (one-shot)']:raise ValueError('boundary labels')
 buttons=[x for x in e.iter() if x.attrib.get('Click') in ('OnOpResample','OnSmooth')]
 if len(buttons)!=2:raise ValueError('handler routing')
 if not any('anti-alias' in x.attrib.get('ToolTip','') and 'period' in x.attrib.get('ToolTip','') for x in buttons):raise ValueError('resample tooltip')
 if not any('partial edges' in x.attrib.get('ToolTip','') and 'wrap' in x.attrib.get('ToolTip','') for x in buttons):raise ValueError('smooth tooltip')
 filters=named(s,'FilterPresetCombo')
 if len(filters)!=1 or not all(t in filters[0].attrib.get('ToolTip','') for t in ('causal','phase shift','6 dB/octave','not zero-phase')):raise ValueError('filter tooltip')
def main():
 editor=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml').read_text(encoding='utf-8-sig')
 scope=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')
 validate(editor,scope)
 cases=[(editor.replace('x:Name="BoundaryModeCombo"','x:Name="wrong"',1),scope),
 (editor.replace('MinWidth="170" SelectedIndex="0"','MinWidth="170" SelectedIndex="1"',1),scope),
 (editor.replace('Content="Periodic (loop)"','Content="broken"',1),scope),
 (editor.replace('Click="OnOpResample"','Click="BadHandler"',1),scope),
 (editor.replace('no anti-alias filter. At fixed sample rate, a new length changes the output period.','no note.',1),scope),
 (editor.replace('Smooth with wrap for a loop, or partial edges','Smooth missing edges',1),scope),
 (editor,scope.replace('6 dB/octave per side','unknown shape',1))]
 caught=0
 for i,(e,s) in enumerate(cases):
  try: validate(e,s)
  except ValueError: caught+=1
  else: raise RuntimeError('negative control %d was not rejected'%i)
 print('ARB XAML: 1/1 valid, %d/%d negative controls caught (XML only; not WPF)'%(caught,len(cases)))
if __name__=='__main__':main()
