#!/usr/bin/env python3
"""Compile real UI-handler mutants; setup errors do not count as catches."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
from pathlib import Path
import subprocess
import sys
ROOT=Path(__file__).resolve().parents[2]; HERE=Path(__file__).resolve().parent
UI=ROOT/'OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs'
CASES=(
 ('offline-claims-hardware','hardware state is not yet confirmed (no board).','quiesced in hardware.','offline selection does not claim hardware quiescence'),
 ('ack-claims-measurement','the board acknowledged the quiesce request, physical state is not measured.','the board acknowledged the quiesce request, physical state is measured.','ACK is distinguished from physical measurement'),
 ('busy-enable-mislabel','Max-performance request not enabled.','Max-performance unsupported; selection was not enabled.','busy enable is not misreported as unsupported'),
 ('busy-off-mislabel','no ON is acknowledged; the OFF request was not confirmed.','the board reports MAXPERF unsupported.','busy OFF is not misreported as unsupported'),
 ('unknown-unchecks','if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = uncertain;','if (MaxPerfCheck != null) MaxPerfCheck.IsChecked = false;','unknown enable keeps requested toggle and holds competitors'),
 ('unknown-no-hold','''                if (uncertain)
                {
                    HoldMaxPerfInstruments();''','''                if (uncertain)
                {
                    /* omitted hold */''','unknown enable keeps requested toggle and holds competitors'),
 ('unsupported-falls-through','''                    HintText.Text = "Max-performance request not enabled." + hwNote;
                return;''','''                    HintText.Text = "Max-performance request not enabled." + hwNote;''','known unsupported enable reverts without hold or false ON'),
 ('disable-forgets-unknown','''            if (board != null && (board.IsLogicMaxPerfStateUnknown
                || (!offAcknowledged && board.IsLogicMaxPerfActive)))''','''            if (board != null && (!offAcknowledged && board.IsLogicMaxPerfActive))''','unknown disable retains holds and invites retry'),
 ('off-ack-forgets-adc-stop','''            if (board != null && (board.IsLogicMaxPerfStateUnknown
                || (!offAcknowledged && board.IsLogicMaxPerfActive)))''','''            if (board != null && !offAcknowledged && (board.IsLogicMaxPerfStateUnknown || board.IsLogicMaxPerfActive))''','OFF ACK does not clear unresolved ADC STOP'),
 ('close-forgets-adc-stop','if (closingDev != null && closingDev.IsLogicMaxPerfStateUnknown) off = false;','if (closingDev != null && closingDev.IsLogicMaxPerfStateUnknown) off = true;','close keeps holds when ADC STOP remains unknown'),
 ('close-forgets-hold','''                HoldMaxPerfInstruments();
                Enf.OcsFFT.Core.Log.Info("LA closed with MAXPERF OFF unconfirmed''','''                /* omitted hold */
                Enf.OcsFFT.Core.Log.Info("LA closed with MAXPERF OFF unconfirmed''','close establishes holds when board was already unknown'),
 ('offline-off-claims-known','hardware state remains unknown (no board).','hardware is confirmed OFF.','offline disable labels hardware state unknown'),
)

def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','out'):p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();out=a.out.resolve();text=UI.read_text(encoding='utf-8-sig')
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 files=[UI,HERE/'UiFixture.cs',HERE/'run_ui.py',HERE/'run_ui_mutations.py']
 before={str(f):hashlib.sha256(f.read_bytes()).hexdigest() for f in files};out.mkdir(parents=True)
 def run(case):
  name,old,new,expected=case
  if text.count(old)!=1:raise RuntimeError(name+': missing/ambiguous anchor')
  sub=out/name;sub.mkdir();src=sub/UI.name;src.write_text(text.replace(old,new,1))
  cmd=[sys.executable,str(HERE/'run_ui.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--runtime-dir',str(a.runtime_dir),'--out',str(sub/'test'),'--ui-source',str(src)]
  proc=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=90)
  (sub/'result.log').write_text(proc.stdout+proc.stderr)
  if proc.returncode!=1 or '[FAIL] '+expected not in proc.stdout:raise RuntimeError(name+': expected assertion absent; setup/compiler error is not a catch')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 if before!={str(f):hashlib.sha256(f.read_bytes()).hexdigest() for f in files}:raise RuntimeError('sources changed')
 for name in found:print('CAUGHT: '+name,flush=True)
 print('MAXPERF UI MUTANTS: %d/%d caught (fake controls)'%(len(found),len(CASES)))
if __name__=='__main__':main()
