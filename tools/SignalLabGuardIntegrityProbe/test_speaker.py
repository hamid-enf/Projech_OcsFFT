#!/usr/bin/env python3
"""Exercise real speaker wiring guard on source overlays, not audio hardware."""
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2];sys.path.insert(0,str(ROOT/'tools'))
import static_checks as sc
LAB=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs'

def check(source):
 original=sc.read_text
 def overlay(path):
  if Path(path).resolve()==LAB.resolve():return source.encode('utf-8')
  return original(path)
 sc.read_text=overlay
 try:return sc.check_speaker_playback_wiring()
 finally:sc.read_text=original

def once(text,old,new):
 if text.count(old)!=1:raise ValueError('ambiguous/missing anchor '+old)
 return text.replace(old,new,1)

def main():
 s=LAB.read_text(encoding='utf-8-sig');base=check(s)
 if base:
  print('BASELINE FAIL:',*base,sep='\n');return 1
 signature='private void OnPlayTick(object sender, EventArgs e)'
 padded=once(s,signature,signature+'\n'+(' // valid padding with { braces } and \"quotes\"\n'*400))
 if check(padded):raise RuntimeError('unrelated method growth falsely trips speaker guard')
 a='_speakerEngine.WriteChunk(both[0], both[1])';b='_speakerEngine.WriteChunk(chunk, null)'
 cases=[
  (a,'_speakerEngine.WriteChunk(null, null)','BOTH paths'),
  (b,'_speakerEngine.WriteChunk(chunk, chunk)','BOTH paths'),
  (a,'/* '+a+' */ _speakerEngine.DoNothing()','BOTH paths'),
  (b,'/* '+b+' */ _speakerEngine.DoNothing()','BOTH paths'),
  ('if (_speaker != null) _speaker.Dispose()','if (_speaker != null) _speaker.DoNothing()','StopPlay'),
  ('long played = _speakerEngine.FramesPlayed','long played = 0','StopPlay'),
  ('long underruns = _speakerEngine.Underruns','long underruns = 0','StopPlay'),
  ('_speakerEngine = new SpeakerEngine(','_speakerEngine = MissingSpeakerEngine(','StartPlay'),
  ('_speaker = new WaveOutSpeaker(','_speaker = MissingWaveOutSpeaker(','StartPlay'),
 ]
 for old,new,want in cases:
  changed=once(s,old,new)
  # A token outside the guarded method and in a string/comment is not wiring.
  changed+='\n// '+old+'\nprivate void Unrelated(){ '+old+'; }\n'
  issues=check(changed)
  if not any(want in x for x in issues):raise RuntimeError('negative control escaped '+old+': '+repr(issues))
  print('CAUGHT:',old)
 print('SIGNAL SPEAKER GUARD: baseline + long-method control and %d/%d negative overlays (not audio/WPF)'%(len(cases),len(cases)))
 return 0
if __name__=='__main__':raise SystemExit(main())
