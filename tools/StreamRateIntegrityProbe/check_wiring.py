#!/usr/bin/env python3
"""Focused wiring guards with negative controls; not a behavioral/board test."""
import sys
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools/CaptureGapProbe'))
from check_scope_stub import extract_method

SCOPE=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CORE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Devices/DeviceStreamSource.cs'

def check(scope,source):
 trim=extract_method(scope,'private bool TryAutoTrimPa4Preconditions(')
 stop=extract_method(scope,'private static string SummarizeStreamAccounting(')
 handoff=extract_method(scope,'private string StopRunDevice(')
 teardown=extract_method(scope,'private void TeardownDevice(')
 frame=extract_method(source,'private void OnFrame(')
 expected_trim=('direct.InvalidRateMetadataFrames > 0', 'direct.ObservedRateChanges > 0',
                'pumped.InvalidRateMetadataFrames > 0', 'pumped.ObservedRateChanges > 0',
                'else if (timingAnomaly)', 'window timing is unverified')
 expected_stop=('invalidRateFrames = AddIndexAccounting(invalidRateFrames, tap.InvalidRateMetadataFrames, ref accountingSaturated);',
                'rateChanges = AddIndexAccounting(rateChanges, tap.ObservedRateChanges, ref accountingSaturated);',
                'invalidRateFrames == 0 && rateChanges == 0',
                'accepted frame(s) with invalid/unknown rate metadata', 'observed rate change(s)')
 return (all(x in trim for x in expected_trim) and all(x in stop for x in expected_stop)
         and 'TeardownDevice(device, previous, stopTask, pump, stages, taps, drainExit, teardownGeneration);' in handoff
         and 'SummarizeStreamAccounting(stages, taps)' in teardown
         and frame.index('_duplicatesSkipped++;') < frame.index('double rate = frame.SampleRateHz;')
         and 'rate > 0.0 && !double.IsInfinity(rate)' in frame)

def main():
 scope=SCOPE.read_text(encoding='utf-8-sig');source=CORE.read_text(encoding='utf-8-sig')
 controls=[('tap invalid guard','direct.InvalidRateMetadataFrames > 0'),
           ('tap change guard','direct.ObservedRateChanges > 0'),
           ('pump invalid guard','pumped.InvalidRateMetadataFrames > 0'),
           ('pump change guard','pumped.ObservedRateChanges > 0'),
           ('stop invalid accounting','invalidRateFrames = AddIndexAccounting(invalidRateFrames, tap.InvalidRateMetadataFrames, ref accountingSaturated);'),
           ('stop transition accounting','rateChanges = AddIndexAccounting(rateChanges, tap.ObservedRateChanges, ref accountingSaturated);'),
           ('stop clean predicate','invalidRateFrames == 0 && rateChanges == 0'),
           ('background summary is live','SummarizeStreamAccounting(stages, taps)'),
           ('stop hands off to teardown','TeardownDevice(device, previous, stopTask, pump, stages, taps, drainExit, teardownGeneration);')]
 if not check(scope,source): raise RuntimeError('current rate wiring incomplete')
 print('PASS: scope rate metadata wiring')
 for label,anchor in controls:
  if scope.count(anchor)!=1 or check(scope.replace(anchor,'/* removed */',1),source):
   raise RuntimeError('negative control missed: '+label)
  print('CAUGHT: '+label)
 if check(scope,source.replace('rate > 0.0 && !double.IsInfinity(rate)','rate > 0.0',1)):
  raise RuntimeError('nonfinite negative control missed')
 print('CAUGHT: nonfinite rate metadata guard')
 print('RATE WIRING: 1/1 current and %d/%d negative controls; lexical only' % (len(controls)+1, len(controls)+1))
 return 0
if __name__=='__main__': raise SystemExit(main())
