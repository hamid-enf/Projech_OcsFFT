using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Consumer must finish synchronously and may not retain the
    /// payload. It executes on its own worker after the store pin is released.</summary>
    public interface IRawDetachedConsumerV2
    {
        void Consume(FrameV2 frame, FrameContinuityResult continuity,
            ulong unavailableStart, ulong unavailableCount, ReadOnlySpan<byte> payload);
    }

    /// <summary>Optional ownership-transfer optimization. The worker owns one
    /// full-capacity byte array copied from the raw store. On return the
    /// consumer must replace it with a distinct, exclusively-owned array of
    /// equal capacity; it owns the old array and the worker owns the new one.
    /// Neither party may retain aliases across the handoff. On a thrown
    /// exception the worker is faulted and never reuses the array. Never pass
    /// pooled, shared or externally visible memory to this interface.</summary>
    public interface IRawDetachedBufferConsumerV2 : IRawDetachedConsumerV2
    {
        bool AcceptsBufferCapacity(int capacity);
        void ConsumeOwned(FrameV2 frame,FrameContinuityResult continuity,ulong unavailableStart,ulong unavailableCount,ref byte[] buffer,int payloadLength);
    }

    public enum RawConsumerModeV2 { Latest, Sequential }

    /// <summary>Bounded independent consumer. The segment pin lasts only for
    /// one block copy into this worker's preallocated buffer. Slow user work
    /// cannot hold a store slot and does not prevent the publisher or other
    /// workers advancing. The raw-store copy is deliberate; a compatible
    /// reducer can exchange its owned buffer rather than copying a second time.
    /// Unavailable includes eviction and source gaps and is not attributed to
    /// display alone. Explicit wire gaps are delivered separately as frames.
    /// Sequential mode recovers the oldest still-retained frame after eviction;
    /// Latest mode deliberately skips to the newest. NotifyPublished may be
    /// called by the single publisher; notifications
    /// coalesce. This worker alone does not provide recorder retention; a
    /// session may install a separate protected-recorder store barrier.</summary>
    public sealed class RawDetachedConsumerV2 : IRawCursorConsumerV2, IDisposable
    {
        private readonly RawSegmentStoreV2 _store;
        private readonly RawConsumerCursorV2 _cursor;
        private readonly IRawDetachedConsumerV2 _consumer;
        private readonly RawConsumerModeV2 _mode;
        private byte[] _buffer;
        private readonly IRawDetachedBufferConsumerV2 _bufferConsumer;
        private readonly AutoResetEvent _signal;
        private readonly Thread _thread;
        private FrameV2 _frame;
        private FrameContinuityResult _continuity;
        private ulong _missingStart,_missingCount;
        private int _payloadLength,_stopping,_finished,_disposed;
        private Exception _failure;
        private long _delivered,_unavailable;
        private ulong _lastDeliveredSequence;
        private bool _hasDelivered;
        public bool TryGetLastDeliveredSequence(out ulong sequence)
        { bool has=Volatile.Read(ref _hasDelivered); sequence=has ? Volatile.Read(ref _lastDeliveredSequence) : 0; return has; }
        /// <summary>Coherent post-callback progress and bounded unavailable-range journal.</summary>
        public RawConsumerProgressV2 Progress { get; private set; }
        public bool UsesOwnedBufferTransfer { get {return _bufferConsumer!=null;} }
        public RawConsumerModeV2 Mode { get {return _mode;} }
        public long DeliveredFrames { get { return Interlocked.Read(ref _delivered); } }
        public long UnavailableSamples { get { return Interlocked.Read(ref _unavailable); } }
        public Exception Failure { get { return Volatile.Read(ref _failure); } }
        public bool IsFinished { get { return Volatile.Read(ref _finished)!=0; } }
        public RawDetachedConsumerV2(RawSegmentStoreV2 store, ulong streamId, uint mask, byte width,
            ulong firstSequence, ulong firstSample, IRawDetachedConsumerV2 consumer, RawConsumerModeV2 mode=RawConsumerModeV2.Latest)
        {
            if(store==null) throw new ArgumentNullException("store");
            if(consumer==null) throw new ArgumentNullException("consumer");
            if(mode!=RawConsumerModeV2.Latest && mode!=RawConsumerModeV2.Sequential) throw new ArgumentOutOfRangeException("mode");
            _store=store; _consumer=consumer; _mode=mode; _buffer=new byte[store.SegmentCapacityBytes];
            var transfer=consumer as IRawDetachedBufferConsumerV2;
            _bufferConsumer=transfer!=null && transfer.AcceptsBufferCapacity(_buffer.Length) ? transfer : null;
            Progress=new RawConsumerProgressV2(firstSequence,firstSample);
            _cursor=new RawConsumerCursorV2(streamId,mask,width,firstSequence,firstSample,this);
            _signal=new AutoResetEvent(false);
            _thread=new Thread(Run) { IsBackground=true, Name="ENF2 detached consumer", Priority=ThreadPriority.BelowNormal };
            try { _thread.Start(); } catch { _signal.Dispose(); throw; }
        }
        /// <summary>Call after publishing a segment. Safe from the publisher
        /// thread. Do not call after a successful Stop/Dispose.</summary>
        public void NotifyPublished()
        {
            if(Volatile.Read(ref _stopping)!=0 || Volatile.Read(ref _disposed)!=0) return;
            try { _signal.Set(); }
            catch(ObjectDisposedException) { if(Volatile.Read(ref _disposed)==0) throw; }
        }
        void IRawCursorConsumerV2.Consume(FrameV2 frame, FrameContinuityResult continuity,
            ulong unavailableStart, ulong unavailableCount, ReadOnlySpan<byte> payload)
        {
            // Called under the store pin; do not invoke user code here.
            payload.CopyTo(_buffer); _payloadLength=payload.Length; _frame=frame; _continuity=continuity;
            _missingStart=unavailableStart; _missingCount=unavailableCount;
        }
        private void Run()
        {
            try
            {
                while(Volatile.Read(ref _stopping)==0)
                {
                    SegmentReadResult result;
                    if(_mode==RawConsumerModeV2.Latest) result=_cursor.TryAdvanceLatest(_store);
                    else
                    {
                        result=_cursor.TryAdvanceTo(_store,_cursor.NextSequence);
                        if(result==SegmentReadResult.NotRetained)
                            result=_cursor.TryAdvanceEarliestRetained(_store);
                    }
                    if(result==SegmentReadResult.Read)
                    {
                        if(_bufferConsumer!=null)
                        {
                            byte[] previous=_buffer;
                            _bufferConsumer.ConsumeOwned(_frame,_continuity,_missingStart,_missingCount,ref _buffer,_payloadLength);
                            if(_buffer==null || ReferenceEquals(previous,_buffer) || _buffer.Length!=_store.SegmentCapacityBytes)
                                throw new InvalidOperationException("Invalid detached buffer ownership transfer.");
                        }
                        else _consumer.Consume(_frame,_continuity,_missingStart,_missingCount,new ReadOnlySpan<byte>(_buffer,0,_payloadLength));
                        Progress.Publish(_frame,_missingStart,_missingCount);
                        if(_missingCount>(ulong)long.MaxValue || Interlocked.Read(ref _unavailable)>long.MaxValue-(long)_missingCount)
                            throw new OverflowException("Consumer unavailable count overflow.");
                        Interlocked.Add(ref _unavailable,(long)_missingCount);
                        if(Interlocked.Read(ref _delivered)==long.MaxValue) throw new OverflowException("Consumer frame count overflow.");
                        Volatile.Write(ref _lastDeliveredSequence,_frame.Sequence); Volatile.Write(ref _hasDelivered,true);
                        Interlocked.Increment(ref _delivered);
                        if(_cursor.Exhausted) return;
                    }
                    else if(result==SegmentReadResult.Disposed) throw new ObjectDisposedException("RawSegmentStoreV2");
                    else if(result==SegmentReadResult.Busy) Thread.Yield();
                    else _signal.WaitOne(100);
                }
            }
            catch(Exception ex) { Volatile.Write(ref _failure,ex); }
            finally { Volatile.Write(ref _finished,1); }
        }
        /// <summary>Request stop and wait up to timeoutMilliseconds; false means
        /// a consumer callback is still running. Never dispose the store or
        /// worker's signal until it returns true. timeout=-1 waits indefinitely.</summary>
        public bool Stop(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1) throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(Thread.CurrentThread==_thread) throw new InvalidOperationException("A worker cannot join itself.");
            if(Volatile.Read(ref _disposed)!=0) return true;
            Volatile.Write(ref _stopping,1); _signal.Set();
            return _thread.Join(timeoutMilliseconds);
        }
        public void Dispose()
        {
            if(Volatile.Read(ref _disposed)!=0) return;
            if(!Stop(-1)) throw new InvalidOperationException("Worker did not stop.");
            if(Interlocked.Exchange(ref _disposed,1)==0) _signal.Dispose();
        }
    }
}
