#!/usr/bin/env python3
"""Structural tripwires only: WPF and device behavior require Windows tests."""
from pathlib import Path

base = Path('OcsFFT_Solution/src/OcsFFT.App/Views')
scope = (base / 'OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')
xaml = (base / 'OscilloscopeWindow.xaml').read_text(encoding='utf-8-sig')


def check(s, x):
    try:
        p = s.split('private void RenderPersistenceRolling()', 1)[1].split(
            '// Stage 4.6: DeepMeasure', 1)[0]
        append = s.split('private void AppendPersistCarry(', 1)[1].split('private void EnsurePersistRings()', 1)[0]
        observe = s.split('private void UpdatePlanarIngressProgress()', 1)[1].split('private void UpdatePlanarChartProgress()', 1)[0]
        chart = s.split('private void UpdatePlanarChartProgress()', 1)[1].split('private void OnStatusTick(', 1)[0]
        tick = s.split('private void OnStatusTick(', 1)[1].split('private void OnFooterStatusToggled(', 1)[0]
        return all((
            'PlanarPersistenceBudget.OutputBudget(' in p and 'rate, _sources.Length' in p,
            'PlanarPersistenceBudget.RawReadLimit(' in p and 'outScratch, readLimit' not in p,
            'plane, ref _planarPersistCursorsG[ch], _planarPersistRawScratch, readLimit' in p,
            'MustDrainBeforeDiscontinuity(' in p,
            p.index('_planarPersistCursorsG[ch] = cursorBeforeRead;') < p.index('if (got <= 0 || !(rawRate > 0.0)) break;'),
            p.index('if (gapRaw > 0 || overflowed)') < p.index('if (got <= 0 || !(rawRate > 0.0)) break;'),
            'if (oldWindowsRemain) continue;' in p,
            '(int.MaxValue / _displayWindowSamples) * _displayWindowSamples' in p,
            'ring.DroppedSamples - before' in append and 'Interlocked.Add(ref _persistCarryOverwrittenSamples' in append,
            'Interlocked.Read(ref _persistCarryOverwrittenSamples)' in p,
            'ShowPersistenceIncomplete();' in p and 'x:Name="PersistenceLossWarning"' in x,
            'cell.Text = "\\u2014";' in observe and 'if (_uiReady)' in observe,
            '_planarLastAppliedPublishedG = slot.PublishedG;' in s,
            'session.IngestedFrames' in chart and '_planarLastAppliedPublishedG' in chart,
            '_planarDirectActive && !_triggerMode && DisplayMode == 0 && !_displayHold && !IsChartRenderMuted' in chart,
            'UpdatePlanarChartProgress();' in tick and 'x:Name="PlanarChartStallWarning"' in x,
        ))
    except (ValueError, IndexError):
        return False


assert check(scope, xaml)
for old, new in [
    ('PlanarPersistenceBudget.RawReadLimit(', 'WrongReadLimit('),
    ('_planarPersistCursorsG[ch] = cursorBeforeRead;', '// no rewind'),
    ('ring.DroppedSamples - before', '0'),
    ('cell.Text = "\\u2014";', '// no stale suppression'),
    ('_planarLastAppliedPublishedG = slot.PublishedG;', '// no chart frontier'),
    ('UpdatePlanarChartProgress();', '// no chart monitor'),
]:
    assert old in scope
    assert not check(scope.replace(old, new, 1), xaml), old
assert not check(scope, xaml.replace('x:Name="PersistenceLossWarning"', ''))
print('PASS bounded persistence and stale warning UI structural guards; mutation controls bite')
