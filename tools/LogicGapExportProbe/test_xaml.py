#!/usr/bin/env python3
"""Validate export tooltips and prove the policy catches missing warnings."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
X='{http://schemas.microsoft.com/winfx/2006/xaml}'
def validate(text):
 root=ET.fromstring(text)
 def tip(name):
  found=[x for x in root.iter() if x.attrib.get(X+'Name')==name]
  if len(found)!=1:raise ValueError(name)
  return found[0].attrib.get('ToolTip','')
 c=tip('RecordCsvButton');v=tip('ExportVcdButton')
 if not all(t in c for t in ('displayed capture','Filters may have changed','not saved with real duration','retained-sample indices','downsampled')):raise ValueError('csv')
 if not all(t in v for t in ('displayed capture','Filters may have changed','not saved with real duration','X is an unknown placeholder','compressed retained-sample axis')):raise ValueError('vcd')
def main():
 text=(ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml').read_text(encoding='utf-8-sig');validate(text)
 mutations=[('Filters may have changed samples','Data are raw'),('not saved with real duration','saved with real duration'),('retained-sample indices only','exact durations'),('X is an unknown placeholder','X is a known level'),('compressed retained-sample axis','actual elapsed-time axis')]
 for old,new in mutations:
  changed=text.replace(old,new)
  if changed==text:raise RuntimeError('missing mutation anchor '+old)
  try:validate(changed)
  except ValueError:continue
  raise RuntimeError('missing negative control '+old)
 print('LOGIC EXPORT XAML: 1/1 valid, 5/5 negative controls caught (XML only)')
if __name__=='__main__':main()
