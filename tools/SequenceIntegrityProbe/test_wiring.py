#!/usr/bin/env python3
"""Check the sequence panel explains real repeat/reset/hold behavior."""
from pathlib import Path
import xml.etree.ElementTree as ET
ROOT=Path(__file__).resolve().parents[2];X='{http://schemas.microsoft.com/winfx/2006/xaml}'
PATH=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml'
CODE=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'
def check(text):
 root=ET.fromstring(text);items=[e for e in root.iter() if e.attrib.get(X+'Name')=='SeqStepsBox']
 if len(items)!=1:raise ValueError('step panel missing')
 tip=items[0].attrib.get('ToolTip','')
 for token in ('truncating duration times sample rate','Repeats within a step continue the source phase',
               'a new step, jump or Reset restarts its source','A short source ends that step early',
               'Trigger hold repeats the last output and counts those samples'):
  if token not in tip:raise ValueError('missing '+token)
def check_handler(code):
 # R666 (SL-13): generation left the UI thread. The law is unchanged --
 # the single-source tick must consult ONE helper, bail on a refusal and
 # never append after one -- but the helper is now the pump's drain, so
 # the needles follow it. Two laws are ADDED because the move created
 # them: a refused drain must not hand back stale samples, and the old
 # UI-thread generator must not come back.
 try:
  if 'private bool TryDrainPumpSingle(' not in code:raise ValueError('missing handler')
  if 'private bool TryGenerateSingleChunk(' in code:raise ValueError('the UI-thread generator came back')
  tick=code.split('private void OnPlayTick(',1)[1].split('private bool TryDrainPumpPair(',1)[0]
  if 'if (!TryDrainPumpSingle(pointsPerTick, out chunk)) return;' not in tick:raise ValueError('error handler not wired')
  if tick.index('TryDrainPumpSingle(') > tick.index('AppendRetainedPlayChunks(chunk, null)'):raise ValueError('handler after output')
  body=code.split('private bool TryDrainPumpSingle(',1)[1].split('\n        }',1)[0]
  if body.split('{',1)[1].lstrip().splitlines()[0].strip()!='chunk = null;':raise ValueError('a refused drain may return stale samples')
 except IndexError:raise ValueError('missing tick/handler')
def main():
 s=PATH.read_text(encoding='utf-8-sig');code=CODE.read_text(encoding='utf-8-sig');check(s);check_handler(code)
 cases=[('truncating duration times sample rate','rounding duration'),('Repeats within a step continue the source phase','repeats always reset'),
        ('a new step, jump or Reset restarts its source','a jump never resets'),('A short source ends that step early','a short source is padded'),
        ('Trigger hold repeats the last output and counts those samples','trigger hold is not counted')]
 for a,b in cases:
  try:check(s.replace(a,b))
  except ValueError:continue
  raise RuntimeError('mutation escaped '+a)
 variants=[code.replace('if (!TryDrainPumpSingle(pointsPerTick, out chunk)) return;','/* handler bypassed */',1),
           code.replace('private bool TryDrainPumpSingle(','private bool RenamedHandler(',1),
           code.replace('private bool TryDrainPumpSingle(int requested, out double[] chunk)\n        {\n            chunk = null;',
                        'private bool TryDrainPumpSingle(int requested, out double[] chunk)\n        {\n            chunk = _lastChunk;',1),
           code.replace('private bool TryDrainPumpPair(','private bool TryGenerateSingleChunk(',1)]
 for mutant in variants:
  try:check_handler(mutant)
  except ValueError:continue
  raise RuntimeError('UI wiring mutation escaped')
 print('SEQUENCE UI CONTRACT: 2/2 XML/wiring, 9/9 negative controls (not WPF/DAC)')
if __name__=='__main__':main()
