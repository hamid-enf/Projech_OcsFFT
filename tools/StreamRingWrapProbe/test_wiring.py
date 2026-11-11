#!/usr/bin/env python3
"""Structural accounting/refusal wiring with negative controls; not WPF."""
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
STAGE=ROOT/'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
def check(stage, ui):
    stop=ui.split('private string StopRunDevice()',1)[1].split('private static long AddIndexAccounting(',1)[0]
    return (stage.count('AddAccounting(ref _totalAppended, n);')==2
        and stage.count('AddAccounting(ref _overflowDropped, drop);')==3
        and 'get { lock (_gate) { return _accountingSaturated; } }' in stage
        and 'moved = moved > int.MaxValue - got ? int.MaxValue : moved + got;' in stage
        and 'accountingSaturated |= stage.AccountingSaturated;' in stop
        and 'AddIndexAccounting(pumpMoved, stage.PumpedSamples, ref accountingSaturated)' in stop
        and 'AddIndexAccounting(dropped, tap.OverflowDroppedSamples, ref accountingSaturated)' in stop
        and 'AddIndexAccounting(dropped, stagingDropped, ref accountingSaturated)' in stop
        # R669 (F9): this used to pin '!accountingSaturated) return "";'.
        # The trailing 'return "";' was the F9 defect -- a clean run
        # returning the empty string the caller refuses to log -- so the
        # law required the silence it was never about. Its subject is
        # that SATURATION disqualifies the clean verdict, which is the
        # clause itself.
        and '&& !accountingSaturated)' in stop
        and stop.count('One or more accounting totals are lower bounds (counter saturation).')==2)
def main():
    stage=STAGE.read_text(encoding='utf-8-sig');ui=UI.read_text(encoding='utf-8-sig')
    assert check(stage,ui),'current wiring failed'
    mutations=[
        (stage.replace('AddAccounting(ref _totalAppended, n);','_totalAppended += n;',1),ui),
        (stage.replace('AddAccounting(ref _overflowDropped, drop);','_overflowDropped += drop;',1),ui),
        (stage.replace('get { lock (_gate) { return _accountingSaturated; } }','get { return false; }',1),ui),
        (stage.replace('moved = moved > int.MaxValue - got ? int.MaxValue : moved + got;','moved += got;',1),ui),
        (stage,ui.replace('accountingSaturated |= stage.AccountingSaturated;','/* not propagated */',1)),
        (stage,ui.replace('AddIndexAccounting(pumpMoved, stage.PumpedSamples, ref accountingSaturated)','pumpMoved + stage.PumpedSamples',1)),
        (stage,ui.replace('AddIndexAccounting(dropped, tap.OverflowDroppedSamples, ref accountingSaturated)','dropped + tap.OverflowDroppedSamples',1)),
        (stage,ui.replace('AddIndexAccounting(dropped, stagingDropped, ref accountingSaturated)','dropped + stagingDropped',1)),
        (stage,ui.replace('&& !accountingSaturated)','&& true)',1)),
        (stage,ui.replace('One or more accounting totals are lower bounds (counter saturation).','All totals are exact.',1)),
    ]
    for i,(a,b) in enumerate(mutations,1):
        assert (a,b)!=(stage,ui),'mutation changed nothing: '+str(i)
        assert not check(a,b),'mutation escaped: '+str(i)
    print('STREAM WRAP WIRING: 1/1 current, 10/10 negative controls (structural; no WPF)')
if __name__=='__main__':main()
