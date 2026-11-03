#!/usr/bin/env python3
"""Structural Scope reporting guard for withheld axis frames; no hardware/UI claim."""
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
SCOPE=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'

def check(s):
    try:
        body=s.split('long enfAxisWithheldFrames = 0, enfAxisWithheldPoints = 0;',1)[1].split('chain.RequestStop();',1)[0]
        return (body.index('enfAxisWithheldFrames = enfBoard.UnpositionableAxisFrames;')
                    < body.index('if (enfAxisWithheldFrames > 0)')
                and 'enfAxisWithheldPoints = enfBoard.UnpositionableAxisSamples;' in body
                and body.count('enfAxisWithheldFrames == long.MaxValue ? "at least " : ""') == 2
                and 'enfAxisWithheldPoints == long.MaxValue ? "at least " : ""' in body
                and 'axis point(s) per channel, not raw ADC conversions; subsequent tail is unknown.' in body
                and 'scopeTailUnverified || enfWireGaps > 0 || enfAxisWithheldFrames > 0' in body
                and 'Axis exhaustion withheld ' in body and 'frame(s); later tail unknown.' in body
                and body.count('if (!CanApplyTeardownHint(teardownGeneration)) return;') == 2
                and 'generation == Volatile.Read(ref _boardFaultGeneration) && !_running' in s
                and 'Scope acquisition tail is unverified: taps detached before STOP.' in body)
    except (IndexError,ValueError): return False

s=SCOPE.read_text(encoding='utf-8-sig'); assert check(s),'missing axis-exhaustion report'
controls=[
 ('enfAxisWithheldFrames = enfBoard.UnpositionableAxisFrames;','enfAxisWithheldFrames = 0;'),
 ('enfAxisWithheldPoints = enfBoard.UnpositionableAxisSamples;','enfAxisWithheldPoints = 0;'),
 ('enfAxisWithheldFrames == long.MaxValue ? "at least " : ""','enfAxisWithheldFrames == 0 ? "at least " : ""'),
 ('enfAxisWithheldPoints == long.MaxValue ? "at least " : ""','enfAxisWithheldPoints == 0 ? "at least " : ""'),
 ('axis point(s) per channel, not raw ADC conversions; subsequent tail is unknown.','raw ADC conversions are all known.'),
 ('scopeTailUnverified || enfWireGaps > 0 || enfAxisWithheldFrames > 0','scopeTailUnverified || enfWireGaps > 0'),
 ('Axis exhaustion withheld ','No axis frames lost '),
 ('Scope acquisition tail is unverified: taps detached before STOP.','Scope tail was delivered.'),
 ('if (!CanApplyTeardownHint(teardownGeneration)) return;','if (false) return;'),
 ('generation == Volatile.Read(ref _boardFaultGeneration) && !_running','generation == Volatile.Read(ref _boardFaultGeneration)')]
# R539: the teardown-hint snippet now also appears EARLIER in the file (the
# stream-accounting hint, ~line 7388), so replacing its first occurrence left
# the two hints inside this guarded region untouched and the control went
# inert (stage 209 of the R539 battery). Every control is applied inside the
# region the guard actually reads; the region is named once, above.
START='long enfAxisWithheldFrames = 0, enfAxisWithheldPoints = 0;'
def mutate_in_region(text,old,new):
    at=text.index(START)+len(START); i=text.index(old,at)
    return text[:i]+new+text[i+len(old):]

for old,new in controls:
    assert old in s and not check(mutate_in_region(s,old,new)), 'inert control '+old
print('SCOPE AXIS EXHAUSTION WIRING: 1/1 and 10/10 negative controls (source only; no WPF/board)')
