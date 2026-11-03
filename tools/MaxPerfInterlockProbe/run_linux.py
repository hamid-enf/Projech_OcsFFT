#!/usr/bin/env python3
"""Build/run portable MAXPERF interlocks and named C mutants; never a board test."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

ROOT=Path(__file__).resolve().parents[2]
FW=ROOT/'firmware/enf'
SOURCES=('enf_crc.c','enf_config.c','enf_pack.c','enf_stream.c','enf_ctl.c',
         'enf_device.c','enf_fft.c','enf_dac.c','enf_pwm.c','enf_logic.c')
PROBES=('tools/AdcWireProbe/firmware_wire.c','tools/AdcStopDrainProbe/stop_test.c',
        'tools/MaxPerfInterlockProbe/interlock_test.c','tools/MaxPerfInterlockProbe/run_linux.py')

MUTATIONS=[
 ('adc-start-in-mode','enf_ctl.c',
  'if (dev->engine_freeze_fault || dev->output_quiesce_fault || dev->logic.maxperf != 0u)\n            return ENF_ST_BUSY;',
  'if (dev->engine_freeze_fault || dev->output_quiesce_fault)\n            return ENF_ST_BUSY;', 'MAXPERF refuses ADC START before touching the engine'),
 ('adc-start-after-output-fault','enf_ctl.c',
  'if (dev->engine_freeze_fault || dev->output_quiesce_fault || dev->logic.maxperf != 0u)\n            return ENF_ST_BUSY;',
  'if (dev->engine_freeze_fault || dev->logic.maxperf != 0u)\n            return ENF_ST_BUSY;',
  'output fault refuses ADC START without touching the engine'),
 ('finite-la-after-output-fault','enf_logic.c',
  '/* A failed/partial output action may still own a competing DMA stream. */\n    if (dev->output_quiesce_fault) return ENF_ST_BUSY;',
  '/* Deliberately ignore output fault. */\n    if (0u && dev->output_quiesce_fault) return ENF_ST_BUSY;',
  'output fault refuses direct finite LA ARM'),
 ('live-la-after-output-fault','enf_logic.c',
  '    dev->logic_refusal = 0;\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;\n    if (dev->output_quiesce_fault) return ENF_ST_BUSY;',
  '    dev->logic_refusal = 0;\n    if (dev->engine_freeze_fault && dev->logic.maxperf != 0u) return ENF_ST_BUSY;\n    if (0u && dev->output_quiesce_fault) return ENF_ST_BUSY;',
  'output fault refuses direct live LA ARM'),
 ('ignore-dac-stop-result','enf_ctl.c', 'dev->port->dac_stop(dev->port->ctx, c) != 0',
  '(dev->port->dac_stop(dev->port->ctx, c), 0)', 'failed DAC stop returns BUSY and preserves unknown running state'),
 ('ignore-pattern-stop-result','enf_ctl.c', 'dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0',
  '(dev->port->pwm_pattern_stop(dev->port->ctx, m), 0)', 'failed pattern stop returns BUSY and preserves its running state'),
 ('missing-dac-is-success','enf_ctl.c',
  'dev->port == NULL || dev->port->dac_stop == NULL ||\n                    dev->port->dac_stop(dev->port->ctx, c) != 0',
  'dev->port != NULL && dev->port->dac_stop != NULL &&\n                    dev->port->dac_stop(dev->port->ctx, c) != 0',
  'missing DAC stop hook cannot produce MAXPERF success'),
 ('missing-pattern-is-success','enf_ctl.c',
  'dev->port == NULL || dev->port->pwm_pattern_stop == NULL ||\n                    dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0',
  'dev->port != NULL && dev->port->pwm_pattern_stop != NULL &&\n                    dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0',
  'missing pattern stop hook cannot produce MAXPERF success'),
 ('clear-failed-dac-state','enf_ctl.c',
  'dev->port->dac_stop(dev->port->ctx, c) != 0) {\n                    output_fault = 1u;',
  'dev->port->dac_stop(dev->port->ctx, c) != 0) {\n                    dev->dac.ch[c].running = 0u; output_fault = 1u;',
  'failed DAC stop returns BUSY and preserves unknown running state'),
 ('clear-failed-pattern-state','enf_ctl.c',
  'dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0) {\n                    output_fault = 1u;',
  'dev->port->pwm_pattern_stop(dev->port->ctx, m) != 0) {\n                    q->running = 0u; output_fault = 1u;',
  'failed pattern stop returns BUSY and preserves its running state'),
 ('early-return','enf_ctl.c',
  'dev->port->dac_stop(dev->port->ctx, c) != 0) {\n                    output_fault = 1u;',
  'dev->port->dac_stop(dev->port->ctx, c) != 0) {\n                    return ENF_ST_BUSY;',
  'failed output stop still attempts other competing stops'),
 ('no-sticky-output-fault','enf_ctl.c', 'dev->output_quiesce_fault = 1u;', 'dev->output_quiesce_fault = 0u;',
  'failed DAC stop returns BUSY and preserves unknown running state'),
 ('transition-ignores-fault','enf_ctl.c',
  'if (dev->engine_freeze_fault || dev->output_quiesce_fault) return ENF_ST_BUSY;',
  'if (dev->engine_freeze_fault) return ENF_ST_BUSY;', 'output fault sticks across explicit ON and OFF'),
 ('lost-eos-on-output-failure','enf_ctl.c',
  'cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending)', 'cmd == ENF_CMD_SET_LOGIC) && dev->eos_pending && status == ENF_ST_OK)',
  'ADC EOS still follows failed mode response'),
 ('dac-plan-active','enf_dac.c',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&\n        (have_sync || !(have_channel',
  'if ((dev->output_quiesce_fault != 0u) &&\n        (have_sync || !(have_channel', 'direct DAC plan is refused while active'),
 ('dac-sync-active','enf_dac.c',
  '(have_sync || !(have_channel && have_enable && enable == 0u && !have_points)))',
  '(!have_sync && !(have_channel && have_enable && enable == 0u && !have_points)))', 'direct DAC sync is refused'),
 ('dac-plan-after-fault','enf_dac.c',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&\n        (have_sync || !(have_channel',
  'if ((dev->logic.maxperf != 0u) &&\n        (have_sync || !(have_channel', 'output fault refuses direct DAC plan'),
 ('dac-data-active','enf_dac.c',
  'if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    channel = payload[0];',
  'if (dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    channel = payload[0];', 'direct DAC final chunk is refused without consuming data'),
 ('dac-stop-blocked','enf_dac.c',
  '(have_sync || !(have_channel && have_enable && enable == 0u && !have_points)))',
  '(have_sync || have_channel))', 'DAC stop remains allowed'),
 ('dac-stop-clears-fault','enf_dac.c',
  '            c->running = 0;\n        }\n        return ENF_ST_OK;',
  '            c->running = 0;\n            dev->output_quiesce_fault = 0u;\n        }\n        return ENF_ST_OK;',
  'failed output may be stopped but fault stays sticky'),
 ('pattern-plan-active','enf_pwm.c',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&\n        !(have_enable && enable == 0u))',
  'if ((dev->output_quiesce_fault != 0u) &&\n        !(have_enable && enable == 0u))', 'direct PWM pattern plan is refused'),
 ('pattern-plan-after-fault','enf_pwm.c',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&\n        !(have_enable && enable == 0u))',
  'if ((dev->logic.maxperf != 0u) &&\n        !(have_enable && enable == 0u))', 'output fault refuses direct pattern plan'),
 ('pattern-data-active','enf_pwm.c',
  'if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    output = payload[0];',
  'if (dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    output = payload[0];', 'direct PWM pattern final chunk is refused without consuming data'),
 ('pattern-sync-active','enf_pwm.c',
  'if (dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    if (dev->port->pwm_pattern_sync_start == NULL)',
  'if (dev->output_quiesce_fault != 0u)\n        return ENF_ST_BUSY;\n    if (dev->port->pwm_pattern_sync_start == NULL)', 'direct PWM synchronized start is refused'),
 ('pattern-stop-blocked','enf_pwm.c',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) &&\n        !(have_enable && enable == 0u))',
  'if ((dev->logic.maxperf != 0u || dev->output_quiesce_fault != 0u) && have_enable)', 'PWM pattern stop remains allowed'),
 ('static-pwm-after-fault','enf_pwm.c',
  'if (dev->output_quiesce_fault != 0u && !(have_enable && enable == 0u))',
  'if (0u && dev->output_quiesce_fault != 0u && !(have_enable && enable == 0u))', 'output fault also refuses static PWM retune'),
 ('static-pwm-in-maxperf-blocked','enf_pwm.c',
  'if (dev->output_quiesce_fault != 0u && !(have_enable && enable == 0u))',
  'if ((dev->output_quiesce_fault != 0u || dev->logic.maxperf != 0u) && !(have_enable && enable == 0u))',
  'static timer PWM remains available as a non-DMA source'),
 ('ignore-held-ownership','enf_ctl.c', 'if (q->running != 0u || q->hardware_owned != 0u) {',
  'if (q->running != 0u) {', 'MAXPERF stops old held hardware even after a replacement plan'),
 ('erase-pending-hold','enf_ctl.c',
  'if (dev->pwm.pat_staging_output != m || q->received >= q->points)\n                        q->hold_start = 0u;',
  'q->hold_start = 0u;', 'MAXPERF stops old running output but retains new held request'),
 ('keep-stale-other-hold','enf_ctl.c',
  'if (dev->pwm.pat_staging_output != m || q->received >= q->points)\n                        q->hold_start = 0u;',
  'if (q->received >= q->points) q->hold_start = 0u;',
  'staging another output cannot preserve a stale old held state'),
 ('no-held-ownership-on-apply','enf_pwm.c',
  'if (dev->port->pwm_pattern_apply_ex != NULL) {\n            q->hardware_owned = 1u;',
  'if (dev->port->pwm_pattern_apply_ex != NULL) {\n            q->hardware_owned = 0u;',
  'MAXPERF stops old held hardware even after a replacement plan'),
 ('lose-new-hold-after-halt','enf_pwm.c', 'q->hold_start = requested_hold;',
  'q->hold_start = 0u; (void)requested_hold;', 'held pattern fixture arms before replacement'),
 ('sync-erases-new-hold','enf_pwm.c',
  'if (dev->pwm.pat_staging_output != m || q->received >= q->points)\n                q->hold_start = 0u;',
  'q->hold_start = 0u;', 'sync of old hardware preserves a new pending hold'),
 ('halt-misses-held-output','enf_pwm.c', 'if (!q->running && !q->hardware_owned) {',
  'if (!q->running) {', 'static retune halts held hardware without erasing pending hold'),
 ('dac-reconfiguration-ignores-failure','enf_dac.c',
  'dev->port->dac_stop(dev->port->ctx, channel) != 0) {\n                dev->output_quiesce_fault = 1u;\n                return ENF_ST_BUSY;',
  '(dev->port->dac_stop(dev->port->ctx, channel), 0)) {\n                dev->output_quiesce_fault = 1u;\n                return ENF_ST_BUSY;',
  'DAC reconfiguration stop failure is BUSY and remains owned'),
 ('dac-failed-apply-no-fault','enf_dac.c',
  '/* The callback may have started some hardware before failing. */\n            dev->output_quiesce_fault = 1u;',
  '/* Deliberately ignore a failed apply. */\n            dev->output_quiesce_fault = 0u;', 'failed DAC apply leaves a sticky unknown output'),
 ('dac-uncertain-no-stop','enf_dac.c', 'if (c->running || dev->output_quiesce_fault != 0u) {',
  'if (c->running) {', 'DAC stop is attempted even after an uncertain apply'),
 ('dac-stop-failure-not-sticky','enf_dac.c',
  'dev->port->dac_stop(dev->port->ctx, channel) != 0) {\n                dev->output_quiesce_fault = 1u;\n                return ENF_ST_PARAM;',
  'dev->port->dac_stop(dev->port->ctx, channel) != 0) {\n                dev->output_quiesce_fault = 0u;\n                return ENF_ST_PARAM;',
  'failed ordinary DAC STOP preserves unknown ownership'),
 ('pattern-failed-apply-no-fault','enf_pwm.c',
  'q->dtg, q->invert) != 0) {\n                q->running = 0;\n                dev->output_quiesce_fault = 1u;',
  'q->dtg, q->invert) != 0) {\n                q->running = 0;\n                dev->output_quiesce_fault = 0u;',
  'failed pattern apply leaves a sticky unknown output'),
 ('pattern-uncertain-no-stop','enf_pwm.c', 'if (q->running || q->hardware_owned) {',
  'if (q->running) {', 'pattern stop is attempted even after an uncertain apply'),
 ('pattern-stop-failure-not-sticky','enf_pwm.c',
  'dev->port->pwm_pattern_stop(dev->port->ctx, output) != 0) {\n                dev->output_quiesce_fault = 1u;',
  'dev->port->pwm_pattern_stop(dev->port->ctx, output) != 0) {\n                dev->output_quiesce_fault = 0u;',
  'failed ordinary pattern STOP preserves unknown ownership'),
]


def hashes():
    paths=list(FW.glob('*.c'))+list(FW.glob('*.h'))+[ROOT/p for p in PROBES]
    return {str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(paths)}


def run(args,cwd):
    return subprocess.run([str(x) for x in args],cwd=cwd,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=120)


def command(cc,root,exe,sanitized=False):
    fw=root/'firmware/enf'
    flags=['-O1','-g','-fsanitize=address,undefined','-fno-pie','-no-pie'] if sanitized else ['-O2']
    return [cc,'-std=c99','-Wall','-Wextra','-Werror','-DENF_INTERLOCK_PATTERN_BOARD','-DPROBE_HAS_OUTPUT_FAULT'] + flags + [
        '-I'+str(fw)] + [str(fw/f) for f in SOURCES] + [str(root/PROBES[2]),'-Wl,--wrap=ENF_RawAdcPack','-lm','-o',str(exe)]


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--out',required=True,type=Path);p.add_argument('--cc',default='gcc')
    a=p.parse_args();out=a.out.resolve()
    if out.exists() or out==ROOT or ROOT in out.parents: p.error('out must be new and outside checkout')
    before=hashes();out.mkdir(parents=True)
    for label,sanitized in [('normal',False),('asan-ubsan',True)]:
        exe=out/label;b=run(command(a.cc,ROOT,exe,sanitized),ROOT);(out/(label+'-build.log')).write_text(b.stdout)
        if b.returncode or not exe.is_file(): raise RuntimeError(label+' compiler failure, not a pass\n'+b.stdout)
        r=run([exe],ROOT);(out/(label+'.log')).write_text(r.stdout)
        if r.returncode or 'MAXPERF INTERLOCK: 73 passed / 0 failed' not in r.stdout: raise RuntimeError(label+' behavior failed\n'+r.stdout)
        print(label+': '+r.stdout.strip(),flush=True)
    with tempfile.TemporaryDirectory(prefix='interlock-mutants-',dir=out) as tmp:
        for i,(name,file,old,new,witness) in enumerate(MUTATIONS):
            root=Path(tmp)/str(i);shutil.copytree(FW,root/'firmware/enf',ignore=shutil.ignore_patterns('build','__pycache__'))
            for rel in PROBES[:3]:
                dest=root/rel;dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(ROOT/rel,dest)
            path=root/'firmware/enf'/file;text=path.read_text(encoding='utf-8-sig')
            if text.count(old)!=1: raise RuntimeError(name+': missing or ambiguous mutation anchor')
            path.write_text(text.replace(old,new,1),encoding='utf-8');exe=out/('mutant-'+name)
            b=run(command(a.cc,root,exe),root);(out/('mutant-'+name+'-build.log')).write_text(b.stdout)
            if b.returncode or not exe.is_file(): raise RuntimeError(name+': compiler failure is not a kill\n'+b.stdout)
            r=run([exe],root);(out/('mutant-'+name+'.log')).write_text(r.stdout)
            if r.returncode!=1 or 'FAIL '+witness not in r.stdout: raise RuntimeError(name+': missing named behavioral failure\n'+r.stdout)
            print('CAUGHT '+name+' -> '+witness,flush=True)
    if before!=hashes(): raise RuntimeError('sources changed during test')
    (out/'source-sha256.json').write_text(json.dumps(before,indent=2,sort_keys=True)+'\n')
    print('MAXPERF INTERLOCK MUTANTS: %d/%d compiled and caught; synthetic only' % (len(MUTATIONS),len(MUTATIONS)))


if __name__=='__main__':
    try: main()
    except (OSError,RuntimeError,subprocess.TimeoutExpired) as e: print('SETUP/TEST ERROR: '+str(e),file=sys.stderr);sys.exit(2)
