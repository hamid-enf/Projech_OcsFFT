#!/usr/bin/env python3
"""Structural regression guard; runtime exchange tests live in NativeChartingTests."""
from pathlib import Path

root = Path(__file__).resolve().parents[2]
app = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text()
exchange = (root / 'OcsFFT_Solution/src/OcsFFT.App/Views/PlanarFrameExchange.cs').read_text()

def check(a, e):
    return all(s in a for s in (
        'new PlanarFrameExchange<PreparedPlanarFrame>(',
        'PlanarFrameWorkerLoop(myGen, exchange)',
        'writeIdx = exchange.SelectWrite(out slot);',
        'exchange.Publish(writeIdx);', 'exchange.Acquire(out slot, out revision);',
        'exchange.Release(slotIdx);', 'Volatile.Write(ref _preparedPlanarExchange, null);',
        'readyRevision != _lastConsumedPlanarRevision',
        'lastKnobSeq = observedKnobSeq;', 'WaitMilliseconds(')) and all(s in e for s in (
        'i != _ready && i != _reading', 'if (index >= 0) _reading = index;',
        'lock (_gate)', '_revision++'))

assert check(app, exchange)
assert not check(app.replace('exchange.Release(slotIdx);', ''), exchange)
assert not check(app, exchange.replace('i != _ready && i != _reading', 'true'))
assert not check(app.replace('PlanarFrameWorkerLoop(myGen, exchange)', 'old()'), exchange)
print('PASS planar display exchange wiring; mutation controls bite (structural only)')
