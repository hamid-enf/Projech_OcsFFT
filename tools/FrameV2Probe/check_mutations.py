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
    ('accept missing seek target', 'RawRecordingFrameSourceV2.cs', 'if(requestedG>=missing.Start && requestedG<missing.End)', 'if(false)'),
    ('seek rebases to requested G instead of frame boundary', 'RawRecordingFrameSourceV2.cs', 'original.StreamId,frame.Sequence,frame.FirstSample,original.RateEpoch', 'original.StreamId,frame.Sequence,requestedG,original.RateEpoch'),
    ('omit seek scan progress', 'RawRecordingFrameSourceV2.cs', 'progress.Publish(checked(earlierFrames+1),end);', '/* no progress */'),
    ('seek misreports explicit gap', 'RawRecordingFrameSourceV2.cs', 'SelectedIsGap=frame.IsGap;', 'SelectedIsGap=false;'),
    ('stream trigger bridges explicit gap', 'RawStreamingTriggerV2.cs', '_gap=checked(_gap+frame.Count);ResetEdge();return;', '_gap=checked(_gap+frame.Count);return;'),
    ('stream trigger bridges unavailable and discontinuity', 'RawStreamingTriggerV2.cs', 'if(unavailableCount!=0 || (_hasFrame && (_sequence==ulong.MaxValue || frame.Sequence!=_sequence+1 || frame.RateEpoch!=_epoch)))ResetEdge();', 'if(false)ResetEdge();'),
    ('stream trigger bridges skipped budget', 'RawStreamingTriggerV2.cs', 'if(skipped!=0)ResetEdge();', 'if(false)ResetEdge();'),
    ('stream trigger ignores holdoff', 'RawStreamingTriggerV2.cs', 'if(!_hasEvent || _candidate-_lastEvent>=_holdoff)', 'if(true)'),
    ('stream trigger overwrites incorrect history counter', 'RawStreamingTriggerV2.cs', '_overwritten=checked(_overwritten+1);', '_overwritten=0;'),
    ('stream trigger chooses wrong channel plane', 'RawStreamingTriggerV2.cs', '_planeIndex=index;', '_planeIndex=0;'),
    ('stream trigger keeps unconfirmed glitch', 'RawStreamingTriggerV2.cs', 'else if(_pending && arm)_pending=false;', 'else if(false)_pending=false;'),
    ('stream trigger reports confirmation not crossing', 'RawStreamingTriggerV2.cs', '_candidate=frame.FirstSample+(ulong)i;_pending=true;', '_candidate=frame.FirstSample+(ulong)i+1;_pending=true;'),
    ('FFT bridges explicit gaps', 'RawStreamingFftV2.cs', 'if(frame.IsGap) {_gap=checked(_gap+frame.Count);_count=0;_write=0;_ready=false;return;}', 'if(frame.IsGap) {_gap=checked(_gap+frame.Count);return;}'),
    ('FFT bridges unavailable and epoch boundaries', 'RawStreamingFftV2.cs', '{_count=0;_write=0;_ready=false;}', '{/* no reset */}'),
    ('FFT chooses frame prefix instead of suffix', 'RawStreamingFftV2.cs', 'int start=checked((int)((ulong)frame.Count-(ulong)n));', 'int start=0;'),
    ('FFT ignores throttle', 'RawStreamingFftV2.cs', 'if(_hasComputed && now-_lastCompute<_periodTicks)', 'if(false)'),
    ('FFT miscounts skipped prefix', 'RawStreamingFftV2.cs', '_skipped=checked(_skipped+(ulong)start);', '_skipped=0;'),
    ('FFT rolling ring fails to advance', 'RawStreamingFftV2.cs', '_write=(_write+n)%_length;', '_write=0;'),
    ('FFT assigns incorrect window origin', 'RawStreamingFftV2.cs', '_resultFirst=_end-(ulong)_length;', '_resultFirst=_end;'),
    ('FFT selects wrong channel plane', 'RawStreamingFftV2.cs', '_planeIndex*planeBytes+start*_width', '0*planeBytes+start*_width'),
    ('accept unknown flag', 'FrameV2.cs', '(flags != 0 && flags != GapFlag)', 'false'),
    ('accept bad payload size', 'FrameV2.cs', 'expected != payload || ', ''),
    ('accept nonzero reserved', 'FrameV2.cs', 'BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(68, 4)) != 0 ||', 'false ||'),
    ('accept G overflow', 'FrameV2.cs', 'first > ulong.MaxValue - count', 'false'),
    ('ignore overlapping G', 'FrameContinuityV2.cs', 'frame.FirstSample < _nextSample ||', 'false ||'),
    ('ignore rate change', 'FrameContinuityV2.cs', 'if (frame.RateNumerator != _rateNum || frame.RateDenominator != _rateDen) return false;', 'if (false) return false;'),
    ('ignore negotiated initial rate', 'FrameContinuityV2.cs', 'if (_firstMustMatchRate && (frame.RateEpoch != _rateEpoch || frame.RateNumerator != _rateNum || frame.RateDenominator != _rateDen)) return false;', 'if (false) return false;'),
    ('accept mismatched negotiated frame size', 'FrameNegotiationV2.cs', 'BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(12))!=request.MaxFrameBytes ||', 'false ||'),
    ('accept negotiation reserved fields', 'FrameNegotiationV2.cs', 'BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(64))!=0 ||', 'false ||'),
    ('ignore negotiated maximum on ingest', 'DirectFrameStreamPipelineV2.cs', 'max=Math.Min(max,_maxFrameBytes);', 'max=max;'),
    ('EOF falsely means finished', 'FrameContinuityV2.cs', 'public bool Finished { get { return _finished; } }', 'public bool Finished { get { return true; } }'),
    ('reuse a pinned slot', 'RawSegmentStoreV2.cs', 'Interlocked.CompareExchange(ref slot.State, -1, 0) != 0', 'false'),
    ('return wrong retained sequence', 'RawSegmentStoreV2.cs', '!slot.Valid || slot.Frame.Sequence != sequence', '!slot.Valid'),
    ('lose partial-block squares', 'RawBlockReducerV2.cs', 'squares+=(ulong)((long)value*value)', 'squares+=0'),
    ('lose cursor unavailable accounting', 'RawConsumerCursorV2.cs', 'UnavailableGridSamples+=unavailable;', 'UnavailableGridSamples+=0;'),
    ('pretend pinned frame published', 'RawFramePipelineV2.cs', 'if ((result == SegmentPublishResult.Pinned || result == SegmentPublishResult.RetentionHeld)) return RawPipelineStepV2.Backpressured;', 'if ((result == SegmentPublishResult.Pinned || result == SegmentPublishResult.RetentionHeld)) return RawPipelineStepV2.Published;'),
    ('overwrite protected direct stream slot', 'RawSegmentStoreV2.cs', 'if(!CanOverwrite(slot)) return SegmentPublishResult.RetentionHeld;', 'if(false) return SegmentPublishResult.RetentionHeld;'),
    ('protected recorder drops instead of waiting', 'RawRecorderV2.cs', 'while(_waitWhenFull && _count==_slots.Length && !_closing && _failure==null)', 'while(false)'),
    ('ignore direct stream ledger', 'RawSegmentStoreV2.cs', 'if(!ledger.TryAccept(frame,out continuity))', 'if(false && !ledger.TryAccept(frame,out continuity))'),
    ('omit parent sum of squares', 'RawEnvelopeIndexV2.cs', 'a.SumSquares=checked(a.SumSquares+b.SumSquares);', 'a.SumSquares=0;'),
    ('reverse negative-scale envelope incorrectly', 'RawPixelEnvelopeV2.cs', 'if(lo>hi) { double tmp=lo;lo=hi;hi=tmp; }', 'if(false) { double tmp=lo;lo=hi;hi=tmp; }'),
    ('corrupt synthetic counter', 'SyntheticFrameSourceV2.cs', '0x9e3779b97f4a7c15UL', '0x9e3779b97f4a7c14UL'),
    ('omit recorded data loss', 'RawRecorderV2.cs', '_pendingDroppedData=checked(_pendingDroppedData+frame.Count)', '_pendingDroppedData=checked(_pendingDroppedData+0)'),
    ('omit recorded gap loss', 'RawRecorderV2.cs', '_pendingDroppedGap=checked(_pendingDroppedGap+frame.Count)', '_pendingDroppedGap=checked(_pendingDroppedGap+0)'),
    ('ignore recording missing-range integrity', 'RawRecordingReaderV2.cs', 'lostData+lostGap+unknown!=end-start', 'false'),
    ('accept truncated recorder footer', 'RawRecordingReaderV2.cs', 'if(n<=0) throw new EndOfStreamException("Truncated ENFRAW3 recording.");', 'if(n<=0) return;'),
    ('reuse cross-segment cache for another channel', 'RawWindowQueryV2.cs', ' || entry.Channel!=_channel', ''),
    ('omit cross-segment sum', 'RawWindowQueryV2.cs', '_aggregate.Sum=checked(_aggregate.Sum+block.Sum);', '_aggregate.Sum=0;'),
    ('draw missing as complete', 'RawDisplayFrameV2.cs', 'return (ulong)Count<End-First;', 'return false;'),
    ('ignore malformed datagrams', 'DatagramFrameSourceV2.cs', 'Interlocked.Increment(ref _invalid);continue;', 'continue;'),
    ('skip datagram reorder', 'DatagramFrameSourceV2.cs', 'int index=Find(_next);', 'int index=Earliest();'),
    ('hide truncated datagrams', 'DatagramFrameSourceV2.cs', 'Interlocked.Increment(ref _truncated); continue;', 'continue;'),
    ('ignore source negotiated frame limit', 'OrderedFrameIngressV2.cs', 'frame.FrameBytes > _maxFrameBytes || ', ''),
    ('omit reduced sum of squares', 'RawReducedStoreV2.cs', 'b.SumSquares=checked(b.SumSquares+s.SumSquares);', 'b.SumSquares=0;'),
    ('omit live data accounting', 'RawLiveLedgerV2.cs', 'Volatile.Write(ref _data,ledger.DataSamples);', 'Volatile.Write(ref _data,0UL);'),
    ('omit visible missing coverage', 'RawDisplayMeasurementsV2.cs', 'missing+=absent;', 'missing+=0;'),
    ('allow raw gaps as sample data', 'RawSampleWindowV2.cs', 'frame.FirstSample>_next || frame.IsGap', 'frame.FirstSample>_next'),
    ('reuse failed raw window', 'RawSampleWindowV2.cs', '_count=0;', '_count=_count;'),
    ('decode int16 as int8', 'RawFftAnalyzerV2.cs', 'width==1 ?', 'true ?'),
    ('omit FFT amplitude scaling', 'RawFftAnalyzerV2.cs', 'double scale=(k==0 || k==n/2)?1.0/n:2.0/n;', 'double scale=1.0;'),
    ('omit parallel channel partitions', 'RawReducedStoreV2.cs', 'ch+=_workerCount)', 'ch+=_workerCount*2)'),
    ('ignore history offset', 'RawHistoryWindowV2.cs', 'end=liveEnd-offsetSamples;', 'end=liveEnd;'),
    ('periodic source corrupts channel tails', 'PacedPeriodicFrameSourceV2.cs', '_payload.AsSpan(checked(ch*(int)_frameSamples*_width),planeBytes).CopyTo(_payload.AsSpan(ch*planeBytes,planeBytes));', '_payload.AsSpan(checked(ch*(int)_frameSamples*_width),planeBytes).CopyTo(_payload.AsSpan((ch-1)*planeBytes,planeBytes));'),
    ('hide periodic pacing debt', 'PacedPeriodicFrameSourceV2.cs', 'return Math.Max(0,expected-Volatile.Read(ref _completed));', 'return 0;'),
    ('sequential skip to latest', 'RawDetachedConsumerV2.cs', 'result=_cursor.TryAdvanceEarliestRetained(_store);', 'result=_cursor.TryAdvanceLatest(_store);'),
    ('select newest on oldest scan', 'RawSegmentStoreV2.cs', 'slot.Frame.Sequence<sequence', 'slot.Frame.Sequence>sequence'),
    ('misreport frequency', 'RawSignalAnalysisV2.cs', 'cycles*rate/span,100.0*allHigh/span', 'cycles*rate,100.0*allHigh/span'),
    ('misreport duty', 'RawSignalAnalysisV2.cs', '100.0*allHigh/span', '0.0'),
    ('swap synchronized XY channels', 'RawXyProjectionV2.cs', 'xs[i]=xv/xDivisor+xOffset;ys[i]=yv/yDivisor+yOffset;', 'xs[i]=yv/xDivisor+xOffset;ys[i]=xv/yDivisor+yOffset;'),
    ('hide in-progress slot from oldest scan', 'RawSegmentStoreV2.cs', 'if(state<0 || state==int.MaxValue)return SegmentReadResult.Busy;', 'if(state<0 || state==int.MaxValue)return SegmentReadResult.NotRetained;'),
    ('do not recover irrelevant evicted prefix', 'RawSampleWindowV2.cs', 'if(_store.TryFindOldestSequence(firstSequence,out retained)!=SegmentReadResult.Read || retained>lastSequence)return false;', 'retained=firstSequence;'),
    ('reverse phase sign', 'RawPhaseAnalysisV2.cs', '(b.First-a.First)/period', '(a.First-b.First)/period'),
    ('accept mismatched phase periods', 'RawPhaseAnalysisV2.cs', 'Math.Abs(pa-pb)>0.02*Math.Max(pa,pb)', 'false'),
    ('accept unstable phase periods', 'RawPhaseAnalysisV2.cs', 'a.MaxPeriod-a.MinPeriod>0.05*pa || b.MaxPeriod-b.MinPeriod>0.05*pb', 'false'),
    ('trigger finds earliest instead of latest', 'RawEdgeTriggerV2.cs', 'for(int i=window.Count-1;i>=1;i--)', 'for(int i=1;i<window.Count;i++)'),
    ('numeric cursor reads wrong second channel', 'RawCursorReadoutV2.cs', 'Value(w,0),Value(w,1),', 'Value(w,0),Value(w,0),'),
    ('raw addition becomes subtraction', 'RawMathProjectionV2.cs', 'av+bv:av-bv', 'av-bv:av-bv'),
    ('omit detached consumer progress', 'RawDetachedConsumerV2.cs', 'Progress.Publish(_frame,_missingStart,_missingCount);', ';'),
    ('erase consumer unavailable count', 'RawConsumerProgressV2.cs', 'Volatile.Write(ref _unavailable,_unavailable+unavailableCount);', 'Volatile.Write(ref _unavailable,_unavailable);'),
    ('hide overwritten skip records', 'RawConsumerProgressV2.cs', 'ulong lost=start!=0 && start<oldest ? oldest-start : 0;', 'ulong lost=0;'),
    ('omit recorder queue accounting', 'RawRecorderV2.cs', 'else _queuedData=checked(_queuedData+frame.Count);', 'else _queuedData=_queuedData;'),
    ('retain completed recorder data in queue', 'RawRecorderV2.cs', '_queuedData-=slot.Samples;', '_queuedData-=0;'),
    ('omit recorder written gap accounting', 'RawRecorderV2.cs', '_writtenGap=checked(_writtenGap+slot.Samples);', '_writtenGap=_writtenGap;'),
    ('keep stale reduced slot on buffer transfer', 'RawReducedStoreV2.cs', 'slot.Payload=owned;owned=previous;', 'slot.Payload=previous;owned=previous;'),
    ('disable reducer buffer exchange', 'RawDetachedConsumerV2.cs', '_bufferConsumer=transfer!=null && transfer.AcceptsBufferCapacity(_buffer.Length) ? transfer : null;', '_bufferConsumer=null;'),
    ('return transferred buffer back to worker', 'RawReducedStoreV2.cs', 'slot.Payload=owned;owned=previous;', 'slot.Payload=owned;owned=owned;'),
    ('lose all-channel mask at 32 planes', 'PacedPeriodicFrameSourceV2.cs', 'channels==32 ? uint.MaxValue : (1u<<channels)-1u', '(1u<<channels)-1u'),
    ('omit last short-frame plane', 'PacedPeriodicFrameSourceV2.cs', 'for(int ch=0;ch<_channels;ch++)', 'for(int ch=0;ch<_channels-1;ch++)'),
    ('falsely certify pyramid microbenchmark', 'RawPyramidCapacityBenchmarkV2.cs', 'other_threads=unmeasured end_to_end=unverified', 'other_threads=unmeasured end_to_end=verified'),
    ('benchmark feeds zero data', 'RawPyramidCapacityBenchmarkV2.cs', 'input.AsSpan(0,length).CopyTo(buffer);', 'buffer.AsSpan().Clear();'),
    ('omit superseded render handoffs', 'RawRenderTimingV2.cs', 'if(_pending)_superseded++;', 'if(_pending){}'),
    ('omit cancellation accounting', 'RawRenderTimingV2.cs', '_pending=false;_cancelled++;', '_pending=false;'),
    ('accept reversed render clock', 'RawRenderTimingV2.cs', 'timestamp<_acceptedAt || _acceptedAt<0', 'false'),
    ('retain dropped recorder buffer', 'RawRecorderV2.cs', 'byte[] previous=_discardBuffer;_discardBuffer=owned;owned=previous;', 'byte[] previous=_discardBuffer;_discardBuffer=owned;owned=owned;'),
    ('record wrong payload after transfer', 'RawRecorderV2.cs', 'slot.Payload=owned;owned=previous;', 'slot.Payload=previous;owned=previous;'),
    ('clear recorder frame header', 'RawRecorderV2.cs', 'Array.Clear(target,0,56);', 'Array.Clear(target,0,target.Length);'),
    ('skip playback reducer backpressure', 'RawRecordingPlaybackV2.cs', 'if(_hasLast)\n            {\n                while(true)', 'if(false)\n            {\n                while(true)'),
    ('shadow ignores sum squares', 'RawShadowVerifierV2.cs', ' || bucket.SumSquares!=squares', ''),
    ('shadow treats partial bucket as matching', 'RawShadowVerifierV2.cs', 'if(bucket.Count!=b-a) return new RawShadowComparisonV2(RawShadowResultV2.Unavailable,raw.GetChannel(c),p);', 'if(false) return new RawShadowComparisonV2(RawShadowResultV2.Unavailable,raw.GetChannel(c),p);'),
    ('shadow skips wide aggregate', 'RawShadowVerifierV2.cs', 'if(result.Result==RawShadowResultV2.Match)\n                        {\n                            // A single wider bucket', 'if(false)\n                        {\n                            // A single wider bucket'),
    ('shadow ignores channel ordering', 'RawShadowVerifierV2.cs', 'display.Channels[c]!=raw.GetChannel(c) || ', ''),
    ('frozen history silently slides after eviction', 'RawHistoryWindowV2.cs', '|| first<currentFirst)', '|| false)'),
    ('omit XY channel display offset', 'RawXyProjectionV2.cs', 'xs[i]=xv/xDivisor+xOffset;ys[i]=yv/yDivisor+yOffset;', 'xs[i]=xv/xDivisor;ys[i]=yv/yDivisor+yOffset;'),
    ('use same XY divisor for both channels', 'RawXyProjectionV2.cs', 'ys[i]=yv/yDivisor+yOffset;', 'ys[i]=yv/xDivisor+yOffset;'),
    ('trigger ignores high hysteresis confirmation', 'RawEdgeTriggerV2.cs', 'value>=high : value<=low', 'value>=threshold : value<=threshold'),
    ('trigger retains unconfirmed glitch after rearming', 'RawEdgeTriggerV2.cs', 'else if(pending && arm)pending=false;', 'else if(false)pending=false;'),
    ('trigger uses wrong crossing sample', 'RawEdgeTriggerV2.cs', 'candidate=window.First+(ulong)i;pending=true;', 'candidate=window.First+(ulong)i-1;pending=true;'),
    ('trigger arming ignores rising low threshold', 'RawEdgeTriggerV2.cs', 'value<=low) : (hysteresis==0', 'value>=low) : (hysteresis==0'),
    ('hide valid playback footer', 'RawRecordingPlaybackV2.cs', 'if(!has){_footer=true;_tail=m;}', 'if(!has){_footer=false;_tail=m;}'),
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
        command += files+[str(probe),str(root/'tools/FrameV2Probe/NativeMemoryNet31Shim.cs.txt'),str(root/'tools/FrameV2Probe/PyramidDependenciesNet31Shim.cs.txt'),str(root/'OcsFFT_Solution/src/OcsFFT.Core/Acquisition/SimdEnvelopePyramid.cs'),str(root/'OcsFFT_Solution/src/OcsFFT.Core/Fft/FftEngine.cs')]
        subprocess.run(command,check=True,cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        (temp/'probe.runtimeconfig.json').write_text(json.dumps({'runtimeOptions':{'tfm':'netcoreapp3.1',
            'framework':{'name':'Microsoft.NETCore.App','version':'3.1.2'}}}))
        try:
            result=subprocess.run([str(a.dotnet),str(exe)],cwd=root,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,timeout=75)
        except subprocess.TimeoutExpired as ex:
            raise RuntimeError('probe timed out for '+name+'; this is not a detected mutant') from ex
        if (result.returncode == 0) != (filename is None):
            raise RuntimeError('unexpected result for '+name+'\n'+result.stdout)
        print('PASS '+name+(' (control)' if filename is None else ' (mutant detected)'))
