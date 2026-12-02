#!/usr/bin/env python3
"""Structural guards for throughput telemetry, not WPF/runtime tests."""
from pathlib import Path

scope = Path('OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs').read_text(encoding='utf-8-sig')


def check(text):
    try:
        direct = text.split('long curIngest = planarSession.IngestedSamplesTotal;', 1)[1].split(
            '// R282at part B (law 2): the math gate', 1)[0]
        publish = text.split('private double[] PublishProcessedAcquisition(', 1)[1].split(
            'private bool NotePlanarDirectBlock(', 1)[0]
        status = text.split('double processedPerChannel = ', 1)[1].split(
            'if (_running && HasDeviceIndexIntegrityAnomaly())', 1)[0]
        return all((
            'RawSamplesPerOutputSample(pAcq, pDecim)' in direct,
            '_planarOutputRateEstimate.Add(deltaIngest, pCount, rawPerOut)' in direct,
            'if (estimatedPoints > 0) _fps.AddPoints(estimatedPoints);' in direct,
            direct.index('_planarOutputRateEstimate.Add(') < direct.index('if (outPerPlane > 0)'),
            'long outPerPlane = estimatedPoints / pCount;' in direct,
            '_fps.AddPoints(chunk.Length);' in publish,
            '_fps.AddPoints(generated);' not in publish,
            'processed throughput' in status and 'pts/s per channel' in status,
            '_planarOutputRateEstimate.Reset();' in text,
        ))
    except (ValueError, IndexError):
        return False


assert check(scope)
assert not check(scope.replace('_fps.AddPoints(chunk.Length);', '_fps.AddPoints(generated);'))
assert not check(scope.replace('RawSamplesPerOutputSample(pAcq, pDecim)', 'pDecim'))
assert not check(scope.replace('_planarOutputRateEstimate.Reset();', ''))
assert not check(scope.replace('long outPerPlane = estimatedPoints / pCount;', 'long outPerPlane = deltaIngest / (pCount * rawPerOut);'))
print('PASS planar throughput telemetry structural guards; mutation controls bite')
