#!/usr/bin/env python3
"""Compile the real V2 test against intentionally broken temporary copies.
The source tree is never edited. An undetected mutant exits nonzero.
Usage: python3 tools/FrameV2Probe/check_mutations.py --dotnet ... --csc ... --runtime-dir ...
"""
import argparse
import json
import subprocess
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parents[2]
src = root / 'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/V2'
probe = root / 'tools/FrameV2Probe/Program.cs'
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('--dotnet', required=True, type=Path)
p.add_argument('--csc', required=True, type=Path)
p.add_argument('--runtime-dir', required=True, type=Path)
a = p.parse_args()
refs = sorted(a.runtime_dir.glob('*.dll'))
if not refs: p.error('no runtime references')
mutants = [
    ('accept unknown flag', 'FrameV2.cs', '(flags != 0 && flags != GapFlag)', 'false'),
    ('accept bad payload size', 'FrameV2.cs', 'expected != payload || ', ''),
    ('accept nonzero reserved', 'FrameV2.cs', 'BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(68, 4)) != 0 ||', 'false ||'),
    ('accept G overflow', 'FrameV2.cs', 'first > ulong.MaxValue - count', 'false'),
    ('ignore overlapping G', 'FrameContinuityV2.cs', 'frame.FirstSample < _nextSample ||', 'false ||'),
    ('ignore rate change', 'FrameContinuityV2.cs', 'frame.RateNumerator != _rateNum || frame.RateDenominator != _rateDen', 'false'),
    ('EOF falsely means finished', 'FrameContinuityV2.cs', 'public bool Finished { get { return _finished; } }', 'public bool Finished { get { return true; } }'),
    ('reuse a pinned slot', 'RawSegmentStoreV2.cs', 'Interlocked.CompareExchange(ref slot.State, -1, 0) != 0', 'false'),
    ('return wrong retained sequence', 'RawSegmentStoreV2.cs', '!slot.Valid || slot.Frame.Sequence != sequence', '!slot.Valid'),
    ('lose partial-block squares', 'RawBlockReducerV2.cs', 'squares+=(ulong)((long)value*value)', 'squares+=0'),
    ('lose cursor unavailable accounting', 'RawConsumerCursorV2.cs', 'UnavailableGridSamples+=unavailable;', 'UnavailableGridSamples+=0;'),
    ('pretend pinned frame published', 'RawFramePipelineV2.cs', 'if (result == SegmentPublishResult.Pinned) return RawPipelineStepV2.Backpressured;', 'if (result == SegmentPublishResult.Pinned) return RawPipelineStepV2.Published;'),
]
with tempfile.TemporaryDirectory(prefix='enf-v2-mutants-') as d:
    temp=Path(d)
    for name, filename, old, new in [('control', None, None, None)] + mutants:
        files=[]
        for original in sorted(src.glob('*.cs')):
            text=original.read_text()
            if original.name == filename:
                if text.count(old) != 1: raise RuntimeError('mutation anchor not unique: '+name)
                text=text.replace(old,new,1)
            file=temp/original.name; file.write_text(text); files.append(str(file))
        exe=temp/'probe.dll'
        command=[str(a.dotnet),str(a.csc),'-nologo','-nostdlib+','-unsafe','-langversion:7.3','-target:exe','-out:'+str(exe)]
        command += ['-r:'+str(r) for r in refs if r.name != 'mscorlib.dll']
        command += files+[str(probe),str(root/'tools/FrameV2Probe/NativeMemoryNet31Shim.cs.txt'),str(root/'tools/FrameV2Probe/PyramidDependenciesNet31Shim.cs.txt'),str(root/'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/SimdEnvelopePyramid.cs')]
        subprocess.run(command,check=True,cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (temp/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
            'framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
        result=subprocess.run([str(a.dotnet),str(exe)],cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=30)
        if (result.returncode == 0) != (filename is None):
            raise RuntimeError('unexpected result for '+name+'\n'+result.stdout)
        print('PASS '+name+(' (control)' if filename is None else ' (mutant detected)'))
