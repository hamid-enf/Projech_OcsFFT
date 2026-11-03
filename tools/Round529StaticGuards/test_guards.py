#!/usr/bin/env python3
"""Targeted negative controls for R529 static guards; no hardware/WPF proof."""
import argparse
import importlib.util
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
PUMP = ROOT / 'OcsFFT_Solution/src/OcsFFT.Core/Devices/StreamPump.cs'
SCOPE = ROOT / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'


def load(path, name):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def change(text, old, new):
    if text.count(old) != 1:
        raise RuntimeError('missing or ambiguous fixture anchor: ' + old)
    return text.replace(old, new, 1)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline-root', type=Path, help='optional immutable R526 snapshot for the 3 old failures')
    args = parser.parse_args()
    guard = load(ROOT / 'tools/static_checks.py', 'r529_guards')
    census = load(ROOT / 'tools/mirrors/mirror_r282v.py', 'r529_census')
    pump = PUMP.read_text(encoding='utf-8-sig')
    scope = SCOPE.read_text(encoding='utf-8-sig')
    ok = bad = 0
    def check(name, verdict):
        nonlocal ok, bad
        print(('PASS ' if verdict else 'FAIL ') + name)
        if verdict: ok += 1
        else: bad += 1

    if args.baseline_root:
        old = load(args.baseline_root.resolve() / 'tools/static_checks.py', 'r526_guards')
        old_findings = [old.check_r251m_pump(), old.check_r282ao_round(), old.check_r32_staging_gate_round()]
        pins = ['dropped += stagingDropped', 'growth fence must fire outside', 'growth protocol must run OUTSIDE']
        for name, findings, pin in zip(('R251m', 'R282ao', 'R32'), old_findings, pins):
            check('R526 ' + name + ' exhibits the named obsolete anchor failure', any(pin in x for x in findings))
    check('current R251m full guard', not guard.check_r251m_pump())
    check('current R282ao full guard', not guard.check_r282ao_round())
    check('current R32 full guard and historical numerical mirror', not guard.check_r32_staging_gate_round())
    check('growth and accounting helpers accept current source',
          not guard.r529_growth_protocol_problems(pump) and not guard.r529_drop_accounting_problems(scope))

    stage = 'stagingDropped = AddIndexAccounting(stagingDropped, stage.OverflowDroppedSamples, ref accountingSaturated);'
    total = 'dropped = AddIndexAccounting(dropped, stagingDropped, ref accountingSaturated);'
    accounting = [
        ('lost staging contribution', change(scope, stage, 'stagingDropped = 0;')),
        ('lost run contribution', change(scope, total, 'dropped = dropped;')),
        ('old unchecked addition is not accepted', change(scope, total, 'dropped += stagingDropped;')),
        ('stage call hidden only in a comment', change(scope, stage, '// ' + stage)),
        ('run call hidden only in a comment', change(scope, total, '// ' + total)),
        ('duplicated contribution is refused', change(scope, total, total + '\n' + total)),
        ('saturation flag is not forwarded', change(scope, total, total.replace('ref accountingSaturated', 'ref unrelated'))),
        ('stage saturation is not propagated', change(scope, 'accountingSaturated |= stage.AccountingSaturated;', 'accountingSaturated |= false;')),
        ('run accounting moved to a dead helper', change(scope, total, 'dropped = dropped;') + '\nvoid NeverCalled() { ' + total + ' }\n'),
        ('background summary call removed', change(scope, 'SummarizeStreamAccounting(stages, taps)', 'string.Empty')),
        ('background summary only in a comment', change(scope, 'streamAccount = SummarizeStreamAccounting(stages, taps);', 'streamAccount = string.Empty; // SummarizeStreamAccounting(stages, taps);')),
        ('pump exit is no longer checked', change(scope, 'TryRetirePump(pump, 2000)', 'true')),
        ('stop no longer hands off to a worker', change(scope, '_deviceTeardown = Task.Run(delegate', '_deviceTeardown = RunInline(delegate')),
    ]
    for name, src in accounting:
        check('accounting rejects ' + name, bool(guard.r529_drop_accounting_problems(src)))

    v = 'growthPending = !AppendCore(_pumpSlice, got);'
    fast = 'if (!growthPending) RebaseLocalIndicesIfNeeded(_pumpSlice.Length);'
    call = 'GrowStagingAndAppend(_pumpSlice, got);'
    after = 'if (_disposed) return moved;\n                        RebaseLocalIndicesIfNeeded(_pumpSlice.Length);'
    fire = 'Log.Info(notice);'
    clear = '_growthNotice = null;'
    growth = [
        ('missing verdict', change(pump, v, 'growthPending = false;')),
        ('missing fast rebase', change(pump, fast, 'if (!growthPending) { }')),
        ('post-growth rebase missing', change(pump, after, 'if (_disposed) return moved;')),
        ('growth under gate', change(pump, call, 'lock (_gate) { ' + call + ' }')),
        ('growth bypasses its conditional', change(pump, 'if (growthPending)\n                {', 'if (true)\n                {')),
        ('duplicate growth', change(pump, call, call + '\n' + call)),
        ('growth only in comment', change(pump, call, '// ' + call)),
        ('log under gate', change(pump, fire, 'lock (_gate) { ' + fire + ' }')),
        ('notice not cleared', change(pump, clear, '_growthNotice = _growthNotice;')),
        ('notice cleared only after firing', change(pump, clear, '/* clear delayed */').replace(fire, fire + ' ' + clear, 1)),
        ('notice never fired', change(pump, fire, '// ' + fire)),
        ('unbalanced method block', change(pump, 'public int PumpOnce()\n        {', 'public int PumpOnce()\n        ;')),
    ]
    for name, src in growth:
        check('growth rejects ' + name, bool(guard.r529_growth_protocol_problems(src)))
    reformatted = change(pump, v, 'growthPending\n = ! AppendCore ( _pumpSlice , got ) ;')
    check('growth accepts equivalent whitespace', not guard.r529_growth_protocol_problems(reformatted))
    check('growth ignores misleading comments', not guard.r529_growth_protocol_problems(
        pump + '\n// lock (_gate) { GrowStagingAndAppend(_pumpSlice, got); }\n'))

    path = 'OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs'
    check('public voltage compatibility exception is exact', census.is_exempt('T', path, 'TryGetVoltageCursors'))
    check('same method on another path is not exempt', not census.is_exempt('T', path + '.other', 'TryGetVoltageCursors'))
    check('different method is not exempt', not census.is_exempt('T', path, 'OtherMethod'))
    check('other census kinds are not exempt', not census.is_exempt('C', path, 'TryGetVoltageCursors'))
    print('R529 STATIC GUARDS: {} passed / {} failed; structural controls only'.format(ok, bad))
    return 1 if bad else 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, RuntimeError) as exc:
        print('SETUP ERROR (not a pass): ' + str(exc), file=sys.stderr)
        sys.exit(2)
