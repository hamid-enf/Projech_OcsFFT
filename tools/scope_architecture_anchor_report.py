#!/usr/bin/env python3
"""Count a *selected*, static comparison graph, not the whole engine.

Both snapshots and membership are deliberately fixed. Identical function names
are common logical roles, not evidence of identical implementation. Source
search validates anchor presence/locations; it does not prove reachability.
"""
import csv
import hashlib
import io
import re
import subprocess
import sys
from decimal import Decimal, ROUND_HALF_UP

OLD = 'b7ff6f7856aeb7dfef70477a0e1e53320c98b344'
NEW = 'c006371'
ROOT = 'OcsFFT_Solution/src/'
PORT = 'firmware/enf/enf_stm32_port.c'
DEV = 'firmware/enf/enf_device.c'
STREAM = 'firmware/enf/enf_stream.c'
NET = ROOT + 'OcsFFT.Transport/EnfDevice.cs'
APP = ROOT + 'OcsFFT.App/Views/OscilloscopeWindow.xaml.cs'
CHART = ROOT + 'OcsFFT.App/Controls/NativeScopeChart.cs'
CORE = ROOT + 'OcsFFT.Core/'

# category is membership in these two specifically selected branches, not
# ownership of a symbol in all program modes. One row = one selected anchor.
NODES = [
 ('ADC cursor', 'shared', PORT, r'^static uint64_t port_engine_status64\(', -1),
 ('firmware poll', 'shared', DEV, r'^void ENF_Poll\(', 0),
 ('firmware data batching', 'shared', STREAM, r'^void ENF_StreamDataBatch\(', 0),
 ('firmware UDP send', 'shared', PORT, r'^static int port_stream_send\(', 0),
 ('UDP receive', 'shared', NET, r'^\s*private void ReceiveLoop\(', 0),
 ('UDP dispatch', 'shared', NET, r'^\s*private void DispatchLoop\(', 0),
 ('datagram parser', 'shared', NET, r'^\s*private void OnDatagramCore\(', 0),
 ('frame emission', 'shared', NET, r'^\s*private void EmitFrameCore\(', 0),
 ('chart plot', 'shared', CHART, r'^\s*private void RenderPlot\(', 0),
 ('legacy channel callback', 'old', CORE+'Devices/DeviceStreamSource.cs', r'^\s*private void OnFrame\(', 0),
 ('legacy staging source', 'old', CORE+'Devices/StreamPump.cs', r'^\s*public sealed class PumpedSampleSource\b', 0),
 ('legacy pump loop', 'old', CORE+'Devices/StreamPump.cs', r'^\s*private void Run\(', 0),
 ('legacy chunk processing', 'old', APP, r'^\s*private double\[\] ProcessAcquiredChunk\(int ch, double\[\] chunk, DrainTapContext', 0),
 ('planar ingress callback', 'new', CORE+'Acquisition/PlanarLiveSession.cs', r'^\s*private void OnPlanarFrameAvailable\(', 0),
 ('planar append', 'new', CORE+'Acquisition/PlanarAcquisitionStore.cs', r'^\s*private bool AppendFrameGroupCore\(', 0),
 ('planar storage and pyramid write', 'new', CORE+'Acquisition/PlanarAcquisitionStore.cs', r'^\s*private void WritePlanesAndPyramidsLocked\(', 0),
 ('planar display builder', 'new', CORE+'Acquisition/PlanarDisplayFrameBuilder.cs', r'^\s*public bool TryBuildWithProcessing\(', 0),
 ('planar display submission', 'new', APP, r'^\s*private bool TryRenderDirectPlanarWindow\(', 0),
]

def source(revision, path):
    try:
        return subprocess.check_output(['git', 'show', revision + ':' + path])
    except subprocess.CalledProcessError as e:
        raise SystemExit('Missing source: ' + revision + ':' + path) from e

def locate(revision, path, pattern, occurrence):
    raw = source(revision, path)
    text = raw.decode('utf-8-sig')
    hits = [i for i, line in enumerate(text.splitlines(), 1) if re.search(pattern, line)]
    if not hits or (occurrence >= 0 and occurrence >= len(hits)):
        raise SystemExit('Missing anchor: ' + revision + ':' + path + ' ' + pattern)
    return hits[occurrence], hashlib.sha256(raw).hexdigest()

def require(revision, path, needles):
    text = source(revision, path).decode('utf-8-sig')
    for needle in needles:
        if needle not in text:
            raise SystemExit('Missing graph evidence: ' + revision + ':' + path + ': ' + needle)

require(OLD, APP, ['OCSFFT_PLANAR_LIVE', 'new DeviceStreamSource(board,',
                  'livePlanar ? startingPlanar : null', 'new StreamPump(', 'new PumpedSampleSource('])
require(OLD, CORE+'Devices/DeviceStreamSource.cs', ['_device.DataAvailable += OnFrame'])
require(NEW, APP, ['new Enf.OcsFFT.Core.Acquisition.PlanarLiveSession(',
                  'new Enf.OcsFFT.Core.Acquisition.PlanarChannelStreamSource(',
                  'planarDirectDrain && source is', 'builder.TryBuildWithProcessing(',
                  'ScopeChart.TryApplyDirectPlanarStandaloneFrame('])
require(NEW, CORE+'Acquisition/PlanarLiveSession.cs', ['_device.PlanarDataAvailable += OnPlanarFrameAvailable',
                                                       '_store.AppendFrameGroup(grp)'])
require(NEW, CORE+'Acquisition/PlanarAcquisitionStore.cs', ['WritePlanesAndPyramidsLocked(group, startG, n, normalizeByte);'])

out = io.StringIO(newline='')
writer = csv.writer(out, lineterminator='\n')
writer.writerow(['anchor', 'branch_membership', 'path', 'old_line', 'old_sha256', 'new_line', 'new_sha256'])
counts = {'old': 0, 'shared': 0, 'new': 0}
for name, category, path, pattern, occurrence in NODES:
    old = locate(OLD, path, pattern, occurrence) if category in ('old', 'shared') else ('', '')
    new = locate(NEW, path, pattern, occurrence) if category in ('new', 'shared') else ('', '')
    writer.writerow([name, category, path, old[0], old[1], new[0], new[1]])
    counts[category] += 1
assert len({node[0] for node in NODES}) == len(NODES)
if '--csv' in sys.argv:
    sys.stdout.write(out.getvalue())
else:
    for category in ('old', 'shared', 'new'):
        pct = (Decimal(100) * counts[category] / len(NODES)).quantize(Decimal('.01'), rounding=ROUND_HALF_UP)
        print(f'{category}: {counts[category]}/{len(NODES)} = {pct}%')
    print('Static selected-anchor counts only; not execution, code ownership or the complete architecture.')
