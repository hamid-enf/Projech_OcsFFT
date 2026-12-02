#!/usr/bin/env python3
"""Supervise the console Core.Tests runner in a disposable child process.

A timeout aborts the *whole* run: no later case is claimed to have run. This
is not per-case isolation or an in-app WPF watchdog. Build before starting.
"""
import argparse
import os
import queue
import signal
import subprocess
import sys
import threading
import time


def stop_child(proc):
    if os.name == 'nt':
        # taskkill /T targets the child tree while the root still exists.
        subprocess.run(['taskkill', '/PID', str(proc.pid), '/T', '/F'],
                       stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
        if proc.poll() is None:
            proc.kill()
    else:
        try:
            os.killpg(proc.pid, signal.SIGKILL)
        except ProcessLookupError:
            pass
    try:
        proc.wait(timeout=5)
    except subprocess.TimeoutExpired:
        print('WATCHDOG ERROR: child did not exit after kill', file=sys.stderr, flush=True)


def run(command, startup_timeout, case_timeout):
    kw = {'stdout': subprocess.PIPE, 'stderr': subprocess.STDOUT,
          'text': True, 'encoding': 'utf-8', 'errors': 'replace', 'bufsize': 1}
    if os.name != 'nt':
        kw['start_new_session'] = True
    proc = subprocess.Popen(command, **kw)
    q = queue.Queue()

    def read_output():
        try:
            for line in proc.stdout:
                q.put(line)
        finally:
            q.put(None)

    threading.Thread(target=read_output, daemon=True).start()
    current = 'startup (before first [RUN])'
    deadline = time.monotonic() + startup_timeout
    saw_run = False
    saw_total = False
    try:
        while True:
            remaining = deadline - time.monotonic()
            if remaining <= 0:
                print('WATCHDOG TIMEOUT: ' + current + '; suite aborted, later cases NOT RUN',
                      file=sys.stderr, flush=True)
                stop_child(proc)
                return 124
            try:
                line = q.get(timeout=remaining)
            except queue.Empty:
                continue
            if line is None:
                try:
                    rc = proc.wait(timeout=5)
                except subprocess.TimeoutExpired:
                    print('WATCHDOG ERROR: output closed but child did not exit', file=sys.stderr, flush=True)
                    stop_child(proc)
                    return 125
                if rc == 0 and (not saw_run or not saw_total):
                    print('WATCHDOG ERROR: missing [RUN] or Runner total; no passing verdict',
                          file=sys.stderr, flush=True)
                    return 125
                return rc if rc >= 0 else 128 + min(127, -rc)
            print(line, end='', flush=True)
            if line.startswith('  [RUN] '):
                current = line.strip()
                saw_run = True
                deadline = time.monotonic() + case_timeout
            if line.startswith('Runner total'):
                saw_total = True
    except KeyboardInterrupt:
        stop_child(proc)
        return 130
    finally:
        if proc.poll() is None:
            stop_child(proc)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--startup-timeout', type=float, default=180.0)
    parser.add_argument('--case-timeout', type=float, default=120.0)
    parser.add_argument('command', nargs=argparse.REMAINDER)
    args = parser.parse_args()
    command = args.command[1:] if args.command[:1] == ['--'] else args.command
    if not command or args.startup_timeout <= 0 or args.case_timeout <= 0:
        parser.error('positive timeouts and a child command after -- are required')
    return run(command, args.startup_timeout, args.case_timeout)


if __name__ == '__main__':
    sys.exit(main())
