#!/usr/bin/env python3
"""Guard the Linux verdict: a producer failure must not be hidden by tee.

This checks the workflow wiring and executes a small shell control; it is not
an execution of the full GitHub Actions workflow or the checks themselves.
"""
from pathlib import Path
import subprocess

workflow = Path('.github/workflows/build-and-selftest.yml').read_text(encoding='utf-8')
job = workflow.split('  linux-static-and-firmware:', 1)[1]
checks = {
    'static': 'python tools/static_checks.py 2>&1 | tee static-log.txt',
    'verify': 'python tools/verify_checkout.py 2>&1 | tee verify-log.txt',
    'ledger': 'python tools/ledger_check.py 2>&1 | tee ledger-log.txt',
    'firmware': 'sh firmware/enf/tests/run.sh 2>&1 | tee firmware-log.txt',
}
for step_id, pipeline in checks.items():
    step = job.split('        id: ' + step_id + '\n', 1)[1].split('\n      - name:', 1)[0]
    assert 'continue-on-error: true' in step
    assert 'shell: bash' in step
    assert 'set -o pipefail\n          ' + pipeline in step
    assert "steps." + step_id + ".outcome != 'success'" in job

# The shell used by the workflow must preserve a failure upstream of tee.
for producer, expected in [('exit 7', 7), ('exit 0', 0)]:
    run = subprocess.run(['bash', '-e', '-o', 'pipefail', '-c',
                          '( ' + producer + ' ) 2>&1 | tee /dev/null'],
                         check=False)
    assert run.returncode == expected, (producer, run.returncode)
print('PASS Linux CI propagates producer failures through tee and checks every outcome')
