#!/usr/bin/env python3
"""Source-only wiring and negative controls; runtime tests are separate."""
import importlib.util
from pathlib import Path
import re
import sys
ROOT=Path(__file__).resolve().parents[2]
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE))
from run_ui import method
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
DEV=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs'
MIRROR=ROOT/'tools/mirrors/mirror_r187_la_integrity_and_maxperf.py'
spec=importlib.util.spec_from_file_location('r187mirror',MIRROR); mirror=importlib.util.module_from_spec(spec); spec.loader.exec_module(mirror)

def wiring(source):
    try:
        sync=method(source,'        private uint[] CaptureFromBoard(')
        async_=method(source,'        private void StartAsyncBoardCapture(')
        live=method(source,'        private void StartLive(')
        connect=method(source,'        private void OnConnectBoard(')
        closed=method(source,'        private void OnAnalyzerClosed(')
        blocks=[]
        for part,cond,ret,after in [(sync,'mpOk','return null;','board.Capture'),
                                    (async_,'mpOk','return;','_boardCaptureBusy = true;'),
                                    (live,'mpLiveOk','return;','_liveRunning = true;')]:
            match=re.search(r'if \(!'+cond+r'\)\s*\{([^{}]*)\}',part)
            if not match or ret not in match.group(1) or 'not confirmed' not in match.group(1):return False
            if part.find(after,match.end())<0:return False
            blocks.append(match.group(1))
        if '_liveRecord = null;' not in blocks[-1] or '_liveClock.Stop();' not in blocks[-1]:return False
        conn=re.findall(r'if \(!hwMaxPerf\)\s*\{([^{}]*)\}',connect)
        if len(conn)!=2 or any('return;' not in x or '_liveStartPending = false;' not in x
                               or '_captureAfterOpen = false;' not in x or 'not confirmed' not in x for x in conn):return False
        return 'if (MayReleaseMaxPerfOnClose(closingDev)) ReleaseAllHeld();' in closed
    except (ValueError,RuntimeError):return False

def replace_once(src,old,new):
    if src.count(old)!=1:raise RuntimeError('missing/ambiguous mutation anchor: '+old)
    return src.replace(old,new,1)

def main():
    source=UI.read_text(encoding='utf-8-sig'); dev=DEV.read_text(encoding='utf-8-sig')
    if not wiring(source) or not mirror.maxperf_host_contract(dev):raise RuntimeError('actual source wiring failed')
    mutants=[
        ('sync ignores failed enable','HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;\n                    return null;',
         'HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;'),
        ('async ignores failed enable','HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;\n                    return;',
         'HintText.Text = "Board capture refused: MAXPERF not confirmed." + mpSyncNote;'),
        ('live ignores failed enable','HintText.Text = "Live refused: MAXPERF not confirmed." + mpLiveNote;\n                    return;',
         'HintText.Text = "Live refused: MAXPERF not confirmed." + mpLiveNote;'),
        ('live retains aborted record','                    _liveRecord = null;\n                    _liveClock.Stop();\n                    HintText.Text = "Live refused: MAXPERF not confirmed."',
         '                    _liveClock.Stop();\n                    HintText.Text = "Live refused: MAXPERF not confirmed."'),
        ('connect runs pending action after refusal','HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpReadyNote;\n                        return;',
         'HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpReadyNote;'),
        ('async connect runs pending action after refusal','HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpNote;\n                                return;',
         'HintText.Text = "Board connected; MAXPERF not confirmed. Capture not started." + mpNote;'),
        ('close releases while unknown','if (MayReleaseMaxPerfOnClose(closingDev)) ReleaseAllHeld();','ReleaseAllHeld();'),
    ]
    for name,old,new in mutants:
        if wiring(replace_once(source,old,new)):raise RuntimeError('uncaught wiring mutant: '+name)
        print('CAUGHT',name)
    dm=[('drop explicit mask','preSamples, groups, requestedMaxPerf, laneMask);','preSamples, groups, requestedMaxPerf, 0xFFFF);'),
        ('fake maxperf snapshot','requestedMaxPerf = _logicMaxPerfActive;','requestedMaxPerf = false;'),
        ('skip STOP','try { Stop(); }','try { /* skipped */ }'),
        ('no configuring lease','_logicConfiguring = true;','_logicConfiguring = false;')]
    for name,old,new in dm:
        if mirror.maxperf_host_contract(replace_once(dev,old,new)):raise RuntimeError('uncaught mirror mutant: '+name)
        print('CAUGHT',name)
    print('MAXPERF SOURCE WIRING: 2 controls / %d negatives; no WPF or hardware'%(len(mutants)+len(dm)))
if __name__=='__main__':main()
