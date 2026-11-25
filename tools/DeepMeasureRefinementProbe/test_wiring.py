#!/usr/bin/env python3
"""Verify truthful marker explanation and Scope DeepMeasure wiring, not WPF."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2]
APP=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views'
X='{http://schemas.microsoft.com/winfx/2006/xaml}'
def check(xaml,cs):
 root=ET.fromstring(xaml)
 entries=[e for e in root.iter() if e.attrib.get(X+'Name')=='DeepMeasureList']
 if len(entries)!=1:raise ValueError('missing DeepMeasure table')
 bindings=[e.attrib.get('DisplayMemberBinding','') for e in entries[0].iter()]
 if any('{Binding '+name+'}' not in bindings for name in ('Freq','Period','Duty')):raise ValueError('missing columns')
 messages=[e.attrib.get('Text','') for e in root.iter()]
 if not any(all(s in text for s in ('~ means linearly interpolated observed mid-level crossings','* means a legacy stamp/anchor estimate','Values depend on the sampled waveform','no declared seam is crossed')) for text in messages):raise ValueError('missing explanation')
 for token in ('DeepMeasure.Analyze(snapshot, rate, epochBreaksR65)','ShowDeepResult(result',
               'c.RefinedFrequencyHz.HasValue ? "~"','c.RefinedPeriodSeconds.HasValue ? "~"',
               'c.RefinedDuty.HasValue ? "~"',': "*" + FormatFrequency(c.FrequencyHz)',
               'f(stamp)', 'duty(legacy)', 'refinedFrequencyCount', 'refinedDutyCount','const int RowCap = 1000;'):
  if token not in cs:raise ValueError('missing '+token)
def main():
 x=(APP/'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig');c=(APP/'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig');check(x,c)
 cases=[(x.replace('~ means linearly interpolated observed mid-level crossings','~ means exact physical transitions'),c),
        (x.replace('* means a legacy stamp/anchor estimate','* means confirmed crossing'),c),
        (x.replace('Values depend on the sampled waveform','Values are always exact'),c),
        (x.replace('no declared seam is crossed','seams may be crossed'),c),
        (x.replace('{Binding Freq}','{Binding Missing}'),c),
        (x,c.replace('DeepMeasure.Analyze(snapshot, rate, epochBreaksR65)','DeepMeasure.Analyze(snapshot, rate)')),
        (x,c.replace('c.RefinedFrequencyHz.HasValue ? "~"','c.RefinedFrequencyHz.HasValue ? ""')),
        (x,c.replace('c.RefinedPeriodSeconds.HasValue ? "~"','c.RefinedPeriodSeconds.HasValue ? ""')),
        (x,c.replace('c.RefinedDuty.HasValue ? "~"','c.RefinedDuty.HasValue ? ""')),
        (x,c.replace('duty(legacy)','duty')),
        (x,c.replace('const int RowCap = 1000;','const int RowCap = int.MaxValue;'))]
 for i,case in enumerate(cases):
  try:check(*case)
  except ValueError:continue
  raise RuntimeError('negative control escaped '+str(i))
 print('DEEP MEASURE WIRING: 1/1 XML/policy, 11/11 negative controls (not WPF/board)')
if __name__=='__main__':main()
