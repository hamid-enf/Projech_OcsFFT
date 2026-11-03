#!/usr/bin/env python3
"""Compile product mutants; only named behavioral failures count, never setup errors."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
HERE=Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/'AdcWireProbe'))
from run_firmware import ROOT,hashes
LOGIC=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs'
DEVICE=ROOT/'OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs'
CASES=(
 ('swallow-stop-and-remove-recheck',LOGIC,'''                    try { Stop(); }
                    catch
                    {
                        lock (_gate) { _logicAdcStopUnconfirmed = true; }
                        throw; // refusal is not a successful quiesce
                    }
                    // Another STOP can finish between the state snapshot and
                    // this call; a no-op Stop must not erase its refusal.
                    lock (_gate)
                    {
                        if (_logicAdcStopUnconfirmed)
                            throw new InvalidOperationException("LOGIC_MAXPERF: ADC STOP remains unconfirmed.");
                    }''','''                    try { Stop(); } catch { }''','failed ADC STOP refuses MAXPERF before any command'),
 ('forget-earlier-stop',DEVICE,'                        _logicAdcStopUnconfirmed = true;','                        _logicAdcStopUnconfirmed = false;','earlier refused STOP blocks later MAXPERF until recovery'),
 ('off-erases-adc-fault',LOGIC,'_logicMaxPerfStateUnknown = _logicAdcStopUnconfirmed;','_logicMaxPerfStateUnknown = false;','failed ADC STOP refuses MAXPERF before any command'),
 ('enable-after-bad-stop',LOGIC,'if (enable && _logicAdcStopUnconfirmed)','if (enable && _logicAdcStopUnconfirmed && _state == DeviceState.Disconnected)','earlier refused STOP blocks later MAXPERF until recovery'),
 ('active-allows-adc',DEVICE,'if (_logicMaxPerfTransition || _logicMaxPerfStateUnknown || _logicMaxPerfActive)','if (_logicMaxPerfTransition || _logicMaxPerfStateUnknown)','ACKed enable blocks ADC START until ACKed disable'),
 ('unknown-allows-adc',DEVICE,'if (_logicMaxPerfTransition || _logicMaxPerfStateUnknown || _logicMaxPerfActive)','if (_logicMaxPerfTransition || _logicMaxPerfActive)','lost enable response stays unknown until explicit disable ACK'),
 ('transition-allows-adc',DEVICE,'if (_logicMaxPerfTransition || _logicMaxPerfStateUnknown || _logicMaxPerfActive)','if ((_logicMaxPerfStateUnknown && !_logicMaxPerfTransition) || _logicMaxPerfActive)','in-flight MAXPERF excludes START and another toggle'),
 ('duplicate-toggle',LOGIC,'if (_logicMaxPerfTransition || _logicConfiguring || _starting || _configuring || _stopping || _closing)','if (_logicConfiguring || _starting || _configuring || _stopping || _closing)','in-flight MAXPERF excludes START and another toggle'),
 ('logic-overtaken',LOGIC,'if (_logicMaxPerfTransition || _logicConfiguring || _starting || _configuring || _stopping || _closing)','if (_logicMaxPerfTransition || _starting || _configuring || _stopping || _closing)','in-flight SET_LOGIC excludes MAXPERF transition'),
 ('config-overtaken',LOGIC,'if (_logicMaxPerfTransition || _logicConfiguring || _starting || _configuring || _stopping || _closing)','if (_logicMaxPerfTransition || _logicConfiguring || _starting || _stopping || _closing)','in-flight acquisition Configure excludes MAXPERF transition'),
 ('unknown-allows-setlogic',LOGIC,'if (_logicMaxPerfStateUnknown || _logicMaxPerfTransition || _logicConfiguring)','if (_logicMaxPerfTransition || _logicConfiguring)','refused disable marks unknown and blocks ADC and SET_LOGIC until recovery'),
 ('failure-erases-unknown',LOGIC,'                RequireOk(response, "LOGIC_MAXPERF");','                lock (_gate) { _logicMaxPerfStateUnknown = false; }\n                RequireOk(response, "LOGIC_MAXPERF");','refused disable marks unknown and blocks ADC and SET_LOGIC until recovery'),
 ('unsupported-erases-on',LOGIC,'if (!priorUnknown && !priorActive && !_logicAdcStopUnconfirmed\n                            && !_closing && _state != DeviceState.Disconnected)',
  'if ((!priorUnknown || priorActive) && !_logicAdcStopUnconfirmed\n                            && !_closing && _state != DeviceState.Disconnected)','unsupported disable after acknowledged ON stays unknown'),
 ('unsupported-erases-bad-stop',LOGIC,'if (!priorUnknown && !priorActive && !_logicAdcStopUnconfirmed\n                            && !_closing && _state != DeviceState.Disconnected)',
  'if (!priorUnknown && !priorActive\n                            && !_closing && _state != DeviceState.Disconnected)','unsupported OFF cannot erase an earlier failed ADC STOP'),
 ('active-hides-unknown',LOGIC,'return _logicMaxPerfActive && !_logicMaxPerfStateUnknown && !_logicMaxPerfTransition;','return _logicMaxPerfActive && !_logicMaxPerfTransition;','refused disable marks unknown and blocks ADC and SET_LOGIC until recovery'),
 ('no-pending-uncertainty',LOGIC,'                _logicMaxPerfStateUnknown = true;\n            }\n            try','                _logicMaxPerfStateUnknown = false;\n            }\n            try','lost enable response stays unknown until explicit disable ACK'),
 ('restore-dac-despite-stop-failure',LOGIC,'if (!enable && allowDacRestore)','if (!enable && (allowDacRestore || !allowDacRestore))','failed ADC STOP suppresses host DAC auto-restore on OFF'),
 ('closed-ack-becomes-current',LOGIC,'if (_closing || _state == DeviceState.Disconnected)\n                            throw new InvalidOperationException(\"LOGIC_MAXPERF: device closed during the transition; state is unconfirmed.\");','if (_closing && _state == DeviceState.Disconnected)\n                            throw new InvalidOperationException(\"LOGIC_MAXPERF: device closed during the transition; state is unconfirmed.\");','concurrent Close cannot publish an old MAXPERF ACK as current'),
 ('omit-faulted-stop',LOGIC,'wasStreaming = _state == DeviceState.Streaming\n                    || (_state == DeviceState.Faulted && _sid != 0);','wasStreaming = _state == DeviceState.Streaming;','faulted live SID still requires a confirmed STOP'),
 ('no-logic-lease',LOGIC,'                _logicConfiguring = true;','                _logicConfiguring = false;','in-flight SET_LOGIC excludes MAXPERF transition'),
)

def main():
 p=argparse.ArgumentParser(description=__doc__)
 for flag in ('dotnet','csc','runtime-dir','control','out'):p.add_argument('--'+flag,type=Path,required=True)
 a=p.parse_args();control=a.control.resolve();out=a.out.resolve();product=control/'product'
 if out.exists() or out==ROOT or ROOT in out.parents:p.error('out must be new and outside checkout')
 if json.loads((control/'source-sha256.json').read_text())!=hashes():p.error('control is not same-source')
 dll=product/'Enf.OcsFFT.Transport.dll';response=(product/'OcsFFT.Transport.rsp').read_text();oldout='-out:"'+str(dll)+'"'
 if response.count(oldout)!=1:p.error('unexpected product response file')
 paths=[HERE/'Program.cs',HERE/'run_host.py',HERE/'run_host_mutations.py',ROOT/'tools/AdcHandshakeProbe/Board.cs']
 before={str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}
 out.mkdir(parents=True)
 cmd=[sys.executable,str(HERE/'run_host.py'),'--dotnet',str(a.dotnet),'--csc',str(a.csc),'--runtime-dir',str(a.runtime_dir),'--core-dir',str(product),'--out',str(out/'control')]
 controlrun=subprocess.run(cmd,cwd=ROOT,capture_output=True,text=True,timeout=60)
 (out/'control.log').write_text(controlrun.stdout+controlrun.stderr)
 if controlrun.returncode or 'MAXPERF HOST: 15 passed / 0 failed' not in controlrun.stdout:raise RuntimeError('control failed')
 def run(case):
  name,source,old,new,witness=case;text=source.read_text(encoding='utf-8-sig')
  if text.count(old)!=1:raise RuntimeError(name+': missing/ambiguous anchor')
  oldsrc='"'+str(source)+'"'
  if response.count(oldsrc)!=1:raise RuntimeError(name+': source absent in response file')
  folder=out/name;folder.mkdir();changed=folder/source.name;changed.write_text(text.replace(old,new,1),encoding='utf-8-sig')
  mutant=folder/dll.name;rsp=folder/'mutant.rsp';rsp.write_text(response.replace(oldsrc,'"'+str(changed)+'"',1).replace(oldout,'-out:"'+str(mutant)+'"',1))
  build=subprocess.run([str(a.dotnet),str(a.csc),'-noconfig','@'+str(rsp)],cwd=ROOT,capture_output=True,text=True,timeout=90)
  (folder/'build.log').write_text(build.stdout+build.stderr)
  if build.returncode or not mutant.is_file():raise RuntimeError(name+': compiler failure is not a catch')
  for n in ('MaxPerfHost.dll','MaxPerfHost.runtimeconfig.json','Enf.OcsFFT.Core.dll'):shutil.copyfile(out/'control'/n,folder/n)
  tested=subprocess.run([str(a.dotnet),str(folder/'MaxPerfHost.dll')],cwd=folder,capture_output=True,text=True,timeout=40)
  (folder/'result.log').write_text(tested.stdout+tested.stderr)
  if tested.returncode!=1 or '[FAIL] '+witness not in tested.stdout:raise RuntimeError(name+': named behavioral failure missing')
  return name
 with ThreadPoolExecutor(max_workers=2) as pool:found=list(pool.map(run,CASES))
 if before!={str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in paths} or json.loads((control/'source-sha256.json').read_text())!=hashes():raise RuntimeError('sources changed')
 (out/'probe-sha256.json').write_text(json.dumps(before,indent=2,sort_keys=True)+'\n')
 for name in found:print('CAUGHT: '+name,flush=True)
 print('MAXPERF HOST MUTANTS: %d/%d caught (synthetic)'%(len(found),len(CASES)))
if __name__=='__main__':main()
