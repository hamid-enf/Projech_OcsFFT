using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawPlaybackSnapshotV2
    {
        public readonly ulong DroppedData,DroppedGap,Unavailable;
        public readonly bool FooterRead;
        public readonly RawRecordingMissingV2 Tail;
        public RawPlaybackSnapshotV2(ulong data,ulong gap,ulong unavailable,bool footer,RawRecordingMissingV2 tail)
        {DroppedData=data;DroppedGap=gap;Unavailable=unavailable;FooterRead=footer;Tail=tail;}
    }
    /// <summary>Bounded, read-only ENFRAW3 playback source. One producer thread
    /// reads and emits; BindConsumer happens before Start. A frame is not read
    /// until the previous frame's sequential reducer callback has succeeded,
    /// preventing file playback from overrunning this consumer's raw ring.
    /// Playback is paced on the recorded sample grid, never accelerates to catch
    /// up after a slow frame, and can be interrupted. It does not repair missing
    /// ranges, prove physical production, verify payload integrity, or promise
    /// that every frame is presented on screen. Stream belongs to caller.
    /// Call Stop, join the producer, then Dispose.</summary>
    public sealed class RawRecordingPlaybackV2 : IFrameSourceV2, IDisposable
    {
        private readonly RawRecordingFrameSourceV2 _source;
        private readonly ManualResetEvent _stop=new ManualResetEvent(false);
        private readonly object _gate=new object();
        private RawDetachedConsumerV2 _consumer;
        private ulong _lastSequence,_lastGrid,_data,_gap,_unavailable;
        private bool _hasLast,_footer;
        private RawRecordingMissingV2 _tail;
        private long _clockTicks;
        private int _disposed,_started;
        public FrameSessionDescriptorV2 Descriptor {get{return _source.Descriptor;}}
        public RawRecordingSeekInfoV2? SeekInfo {get{return _source.SeekInfo;}}
        public RawRecordingPlaybackV2(Stream stream,int maxFrameBytes)
            : this(stream,maxFrameBytes,null,CancellationToken.None) { }
        public RawRecordingPlaybackV2(Stream stream,int maxFrameBytes,ulong? requestedG,CancellationToken cancellation,RawRecordingScanProgressV2 progress=null)
        {
            try {
                _source=requestedG.HasValue ? new RawRecordingFrameSourceV2(stream,maxFrameBytes,requestedG.Value,cancellation,progress) : new RawRecordingFrameSourceV2(stream,maxFrameBytes);
                cancellation.ThrowIfCancellationRequested();_lastGrid=_source.Descriptor.FirstSample;
            } catch { _stop.Dispose();throw; }
        }
        public void BindConsumer(RawDetachedConsumerV2 consumer)
        {
            if(consumer==null)throw new ArgumentNullException("consumer");
            if(consumer.Mode!=RawConsumerModeV2.Sequential)throw new ArgumentException("Playback requires a sequential consumer.","consumer");
            if(_started!=0 || _consumer!=null)throw new InvalidOperationException("Bind exactly one reducer before reading.");
            _consumer=consumer;
        }
        public RawPlaybackSnapshotV2 GetSnapshot()
        {lock(_gate)return new RawPlaybackSnapshotV2(_data,_gap,_unavailable,_footer,_tail);}
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload)
        {
            frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);
            if(Volatile.Read(ref _disposed)!=0)throw new ObjectDisposedException("RawRecordingPlaybackV2");
            if(_consumer==null)throw new InvalidOperationException("A sequential reducer must be bound before playback.");
            if(_started==0) {_clockTicks=Stopwatch.GetTimestamp();_started=1;}
            lock(_gate)if(_footer)return false;
            if(_hasLast)
            {
                while(true)
                {
                    if(_stop.WaitOne(0))return false;
                    Exception failure=_consumer.Failure;
                    if(failure!=null)throw new IOException("Playback reducer failed.",failure);
                    ulong delivered;
                    if(_consumer.TryGetLastDeliveredSequence(out delivered) && delivered>=_lastSequence)break;
                    if(_consumer.IsFinished)throw new IOException("Playback reducer stopped before consuming the frame.");
                    if(_stop.WaitOne(2))return false;
                }
            }
            if(_stop.WaitOne(0))return false;
            bool has=_source.ReadNext(out frame,out payload);
            var m=has?_source.LastMissing:_source.Tail;
            lock(_gate)
            {
                _data=checked(_data+m.DroppedData);_gap=checked(_gap+m.DroppedGap);_unavailable=checked(_unavailable+m.Unavailable);
                if(!has){_footer=true;_tail=m;}
            }
            if(!has)return false;
            // Inter-frame gaps retain their recorded duration. Pace relative to
            // the previous accepted frame's start (or descriptor's initial G);
            // late decoding never causes a burst to catch up.
            ulong advance=frame.FirstSample-_lastGrid;
            double seconds=(double)advance*frame.RateDenominator/frame.RateNumerator;
            if(!WaitElapsed(seconds)) {frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);return false;}
            _clockTicks=Stopwatch.GetTimestamp();_lastGrid=frame.FirstSample;_lastSequence=frame.Sequence;_hasLast=true;
            return true;
        }
        private bool WaitElapsed(double seconds)
        {
            while(true)
            {
                double elapsed=(Stopwatch.GetTimestamp()-_clockTicks)/(double)Stopwatch.Frequency;
                double left=seconds-elapsed;
                if(left<=0)return !_stop.WaitOne(0);
                int wait=(int)Math.Min(1000,Math.Max(1,Math.Ceiling(left*1000)));
                if(_stop.WaitOne(wait))return false;
            }
        }
        public void Stop(){if(Volatile.Read(ref _disposed)==0)_stop.Set();}
        public void Dispose(){if(Interlocked.Exchange(ref _disposed,1)==0)_stop.Dispose();}
    }
}
