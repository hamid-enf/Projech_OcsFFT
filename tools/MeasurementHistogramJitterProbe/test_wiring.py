#!/usr/bin/env python3
"""Policy: honest labels, no unused Measurement deep pass, Scope retained."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
A=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views'
X='{http://schemas.microsoft.com/winfx/2006/xaml}'
def check(xaml,ui,scope):
 root=ET.fromstring(xaml)
 def node(name):
  found=[e for e in root.iter() if e.attrib.get(X+'Name')==name]
  if len(found)!=1:raise ValueError(name)
  return found[0]
 for name in ('VerticalStatsText','HorizontalStatsText'):
  tip=node(name).attrib.get('ToolTip','')
  if not all(k in tip for k in ('population σ','gated displayed','possibly conditioned','bin center')):raise ValueError(name)
 tip=next(e for e in root.iter() if e.attrib.get('Text')=='Jitter (TIE/C2C):').attrib.get('ToolTip','')
 if not all(k in tip for k in ('K-2','N-1','independent, equal-variance residuals','not a measured noise floor','conditioned')):raise ValueError('jitter tooltip')
 if 'JitterText.Text = FormatJitterSummary(r);' not in ui:raise ValueError('jitter UI not wired')
 if 'DeepMeasure.Analyze(' in ui or 'DeepMeasure.AnalyzeWithThresholds(' in ui or 'private DeepMeasureResult _deep' in ui:raise ValueError('unused deep in Measurement')
 if 'DeepMeasure.Analyze(snapshot, rate, epochBreaksR65)' not in scope or 'ShowDeepResult(result' not in scope:raise ValueError('Scope deep removed')
def main():
 x=(A/'MeasurementSuiteWindow.xaml').read_text(encoding='utf-8-sig');u=(A/'MeasurementSuiteWindow.xaml.cs').read_text(encoding='utf-8-sig');s=(A/'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig');check(x,u,s)
 cases=[(x.replace('population σ','sample σ'),u,s),(x.replace('possibly conditioned','always raw'),u,s),(x.replace('independent, equal-variance residuals','any residuals'),u,s),(x.replace('not a measured noise floor','the measured noise floor'),u,s),(x,u.replace('JitterText.Text = FormatJitterSummary(r);','JitterText.Text = "unknown";'),s),(x,u+'\nDeepMeasure.Analyze(',s),(x,u,s.replace('ShowDeepResult(result','IgnoreResult(result'))]
 for i,c in enumerate(cases):
  try:check(*c)
  except ValueError:continue
  raise RuntimeError('negative control escaped '+str(i))
 print('MEASUREMENT WIRING: 1/1 XML/policy, 7/7 negative controls (not WPF/board)')
if __name__=='__main__':main()
