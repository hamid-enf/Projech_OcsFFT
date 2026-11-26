using System;
using System.IO;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Result of a linear pre-scan to a requested sample. Playback
    /// starts at the beginning of the stored frame containing RequestedG, not
    /// at the precise sample; SelectedIsGap identifies an explicit gap frame.
    /// Missing counts refer only to validated prefixes before this frame, not
    /// the subsequent replay and not physical-source loss.</summary>
    public readonly struct RawRecordingSeekInfoV2
    {
        public readonly ulong RequestedG,FrameFirst,FrameEnd,Sequence,EarlierFrames,EarlierDroppedData,EarlierDroppedGap,EarlierUnavailable;
        public readonly bool SelectedIsGap;
        public RawRecordingSeekInfoV2(ulong requested,FrameV2 frame,ulong earlierFrames,ulong data,ulong gap,ulong unavailable)
        {RequestedG=requested;FrameFirst=frame.FirstSample;FrameEnd=frame.FirstSample+frame.Count;Sequence=frame.Sequence;SelectedIsGap=frame.IsGap;
         EarlierFrames=earlierFrames;EarlierDroppedData=data;EarlierDroppedGap=gap;EarlierUnavailable=unavailable;}
    }
    public readonly struct RawRecordingScanSnapshotV2
    {
        public readonly ulong Frames,LastEnd;
        public readonly bool HasFrame;
        public RawRecordingScanSnapshotV2(ulong frames,ulong lastEnd,bool hasFrame)
        {Frames=frames;LastEnd=lastEnd;HasFrame=hasFrame;}
    }
    /// <summary>Optional bounded scan progress; snapshots are coherent and
    /// updated periodically, so they may lag the actual file read. They do not
    /// prove the rest of the file or physical-source completeness.</summary>
    public sealed class RawRecordingScanProgressV2
    {
        private readonly object _gate=new object();
        private ulong _frames,_lastEnd;private bool _hasFrame;
        internal void Publish(ulong frames,ulong end) {lock(_gate) {_frames=frames;_lastEnd=end;_hasFrame=true;}}
        public RawRecordingScanSnapshotV2 GetSnapshot() {lock(_gate)return new RawRecordingScanSnapshotV2(_frames,_lastEnd,_hasFrame);}
    }
    /// <summary>Ordered source over a caller-opened ENFRAW3 recording. Missing
    /// ranges before a stored frame become discontinuities in the frame ledger;
    /// their recording-specific breakdown remains in LastMissing. A footer's
    /// potentially missing tail is exposed separately and is not emitted as a
    /// fabricated wire gap, nor is it a source-completeness witness. Optional
    /// linear seek validates each prefix/frame traversed, rejects a requested G
    /// in missing data, and starts at the containing frame boundary. Cancellation
    /// is checked between record reads and cannot interrupt a blocked underlying stream.
    /// The caller owns the stream and can dispose it to interrupt blocked I/O.</summary>
    public sealed class RawRecordingFrameSourceV2 : IFrameSourceV2
    {
        private readonly RawRecordingReaderV2 _reader;
        private bool _pending;
        private FrameV2 _pendingFrame;
        private ReadOnlyMemory<byte> _pendingPayload;
        public FrameSessionDescriptorV2 Descriptor { get; private set; }
        public RawRecordingSeekInfoV2? SeekInfo { get; private set; }
        public RawRecordingMissingV2 LastMissing { get; private set; }
        public RawRecordingMissingV2 Tail { get { return _reader.Tail; } }
        public bool Ended { get { return _reader.Ended && !_pending; } }
        public bool Faulted { get { return _reader.Faulted; } }
        public RawRecordingFrameSourceV2(Stream stream,int maxFrameBytes)
        { _reader=new RawRecordingReaderV2(stream,maxFrameBytes);Descriptor=_reader.Descriptor; }
        public RawRecordingFrameSourceV2(Stream stream,int maxFrameBytes,ulong requestedG,CancellationToken cancellation,RawRecordingScanProgressV2 progress=null)
        {
            cancellation.ThrowIfCancellationRequested();
            _reader=new RawRecordingReaderV2(stream,maxFrameBytes);var original=_reader.Descriptor;
            if(requestedG<original.FirstSample)throw new ArgumentOutOfRangeException("requestedG","Requested G is before the recording.");
            ulong earlierFrames=0,data=0,gaps=0,unavailable=0;long lastProgress=Stopwatch.GetTimestamp();
            while(true)
            {
                cancellation.ThrowIfCancellationRequested();
                FrameV2 frame;ReadOnlyMemory<byte> payload;RawRecordingMissingV2 missing;
                bool has=_reader.ReadNext(out frame,out payload,out missing);
                cancellation.ThrowIfCancellationRequested();
                if(requestedG>=missing.Start && requestedG<missing.End)
                    throw new InvalidDataException("Requested G is in an ENFRAW3 missing range, not a stored frame.");
                data=checked(data+missing.DroppedData);gaps=checked(gaps+missing.DroppedGap);unavailable=checked(unavailable+missing.Unavailable);
                if(!has)throw new ArgumentOutOfRangeException("requestedG","Requested G is at or beyond the recorded tail.");
                ulong end=frame.FirstSample+frame.Count;
                if(progress!=null && ((earlierFrames & 63)==0 || requestedG<end)) {
                    long now=Stopwatch.GetTimestamp();
                    if(requestedG<end || now-lastProgress>=Stopwatch.Frequency/4) {progress.Publish(checked(earlierFrames+1),end);lastProgress=now;}
                }
                if(requestedG>=frame.FirstSample && requestedG<end)
                {
                    Descriptor=new FrameSessionDescriptorV2(original.Request,original.StreamId,frame.Sequence,frame.FirstSample,original.RateEpoch);
                    SeekInfo=new RawRecordingSeekInfoV2(requestedG,frame,earlierFrames,data,gaps,unavailable);
                    _pending=true;_pendingFrame=frame;_pendingPayload=payload;return;
                }
                earlierFrames=checked(earlierFrames+1);
            }
        }
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload)
        {
            if(_pending)
            {
                frame=_pendingFrame;payload=_pendingPayload;_pending=false;_pendingFrame=default(FrameV2);_pendingPayload=default(ReadOnlyMemory<byte>);
                // The rebased playback starts at the selected frame boundary;
                // earlier missing categories are available in SeekInfo only.
                LastMissing=new RawRecordingMissingV2(frame.FirstSample,frame.FirstSample,0,0,0);return true;
            }
            RawRecordingMissingV2 missing;bool read=_reader.ReadNext(out frame,out payload,out missing);
            LastMissing=missing;return read;
        }
    }
}
