#!/usr/bin/env python3
"""Exercise watchdog against synthetic subprocesses; no Core/WPF claim."""
import subprocess
import sys

watch = 'tools/run_core_suite_watchdog.py'

def run(code, startup='2', case='0.3'):
    cmd = [sys.executable, watch, '--startup-timeout', startup,
           '--case-timeout', case, '--', sys.executable, '-u', '-c', code]
    return subprocess.run(cmd, text=True, capture_output=True, timeout=10)

ok = run('print("  [RUN] mock/case"); print("Runner total — Passed 1 Failed 0")')
assert ok.returncode == 0, (ok.returncode, ok.stdout, ok.stderr)
hang = run('import time; print("  [RUN] mock/hang"); time.sleep(5)')
assert hang.returncode == 124 and 'mock/hang' in hang.stderr and 'later cases NOT RUN' in hang.stderr
# PASS chatter is not a fresh case and must not reset its deadline.
chatter = run('import time; print("  [RUN] mock/chatter");\nwhile True:\n print("  [PASS] still running"); time.sleep(.04)')
assert chatter.returncode == 124 and 'mock/chatter' in chatter.stderr
startup = run('import time; time.sleep(5)', startup='0.3')
assert startup.returncode == 124 and 'startup' in startup.stderr
missing = run('print("looks green")')
assert missing.returncode == 125 and 'missing [RUN]' in missing.stderr
failed = run('import sys; print("  [RUN] mock/fail"); print("Runner total — Failed 1"); sys.exit(1)')
assert failed.returncode == 1
print('PASS watchdog success, timed-out case/chatter/startup, missing summary and failed child')
