using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum SegmentPublishResult { Published, InvalidFrame, TooLarge, Pinned, OutOfOrder, Disposed, RetentionHeld }
    public enum SegmentReadResult { Read, NotRetained, Busy, Disposed }

    /// <summary>Visitor must consume the borrowed span synchronously. It cannot
    /// retain it, dispose the store, or recursively call a store operation.</summary>
    public interface IRawSegmentVisitorV2
    {
        void Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> rawPlanes);
    }

    /// <summary>
    /// Bounded native raw-frame segment ring. One publisher, multiple visitors.
    /// Each slot owns a fixed 64-byte-aligned buffer; no per-frame allocation.
    /// The producer never waits for a reader: a pinned target returns Pinned,
    /// and the caller MUST retry, stop, or account loss at its own stage. Slot
    /// retention/eviction is not the acquisition wire or recorder ledger.
    ///
    /// Visitors pin a slot during a synchronous callback, preventing overwrite;
    /// acquire and publication use interlocked operations. A slow visitor can
    /// cause a later publisher refusal. This bounded prototype copies payloads
    /// into its segments and is NOT a DMA/socket zero-copy receiver or reducer.
    /// Dispose only from outside a callback; it waits for in-flight operations.
    /// </summary>
    public sealed unsafe class RawSegmentStoreV2 : IDisposable
    {
        private sealed class Slot
        {
            // -1 writer, >=0 number of active visitors.
            public int State;
            public IntPtr Address;
            public FrameV2 Frame;
            public FrameContinuityResult Continuity;
            public int Length;
            public bool Valid;
        }
        private readonly Slot[] _slots;
        private readonly int _capacity;
        private int _disposed, _active;
        private bool _hasPublished;
        private ulong _latestSequence, _streamId;
        private uint _channelMask;
        private byte _bytesPerSample;
        private long _published, _evicted, _pinned, _oversized, _retentionHeld;
        private Func<ulong,bool> _retentionGuard;

        public int SegmentCount { get { return _slots.Length; } }
        public int SegmentCapacityBytes { get { return _capacity; } }
        public long PublishedSegments { get { return Interlocked.Read(ref _published); } }
        public long EvictedSegments { get { return Interlocked.Read(ref _evicted); } }
        public long PinnedRefusals { get { return Interlocked.Read(ref _pinned); } }
        public long OversizedRefusals { get { return Interlocked.Read(ref _oversized); } }
        public long RetentionRefusals { get { return Interlocked.Read(ref _retentionHeld); } }
        /// <summary>Install once, before the first publish and before starting
        /// the producer. The callback runs under the target-slot exclusive pin;
        /// it must be bounded, never re-enter this store, and return true only
        /// when that exact old sequence is safe to evict. A false result applies
        /// backpressure without touching the old slot or consuming a stream
        /// body. This protects host retention, not an external ADC or link.</summary>
        public void SetRetentionGuard(Func<ulong,bool> canOverwrite)
        {
            if(canOverwrite==null)throw new ArgumentNullException("canOverwrite");
            if(Volatile.Read(ref _disposed)!=0 || _hasPublished || _retentionGuard!=null)
                throw new InvalidOperationException("Retention guard must be installed once before publication.");
            _retentionGuard=canOverwrite;
        }
        private bool CanOverwrite(Slot slot)
        {
            if(!slot.Valid || _retentionGuard==null || _retentionGuard(slot.Frame.Sequence))return true;
            Interlocked.Increment(ref _retentionHeld);return false;
        }

        /// <summary>A hint for best-effort consumers, not a reservation. The
        /// slot may already be busy or evicted when visited. False also covers a
        /// disposed store. Consumers must not use this as a producer witness.</summary>
        public bool TryGetLatestSequence(out ulong sequence)
        {
            sequence=0;
            if(Volatile.Read(ref _disposed)!=0 || !Volatile.Read(ref _hasPublished)) return false;
            sequence=Volatile.Read(ref _latestSequence);
            return true;
        }

        /// <summary>Find the oldest currently retained sequence >= minimum.
        /// The result is a hint, not a reservation: it can be evicted before
        /// TryVisit. A concurrent writer in any slot returns Busy rather than
        /// silently skipping a potentially earlier frame. Scanning the slots,
        /// rather than a numerical sequence window, also handles sparse frame
        /// sequences. Never called from a store visitor.</summary>
        public SegmentReadResult TryFindOldestSequence(ulong minimum,out ulong sequence)
        {
            sequence=0;if(!Enter())return SegmentReadResult.Disposed;
            try
            {
                bool found=false;
                foreach(Slot slot in _slots)
                {
                    while(true)
                    {
                        int state=Volatile.Read(ref slot.State);
                        if(state<0 || state==int.MaxValue)return SegmentReadResult.Busy;
                        if(Interlocked.CompareExchange(ref slot.State,state+1,state)==state)break;
                    }
                    try
                    {
                        if(slot.Valid && slot.Frame.Sequence>=minimum && (!found || slot.Frame.Sequence<sequence))
                        {sequence=slot.Frame.Sequence;found=true;}
                    }
                    finally {Interlocked.Decrement(ref slot.State);}
                }
                return found?SegmentReadResult.Read:SegmentReadResult.NotRetained;
            }
            finally {Exit();}
        }

        public RawSegmentStoreV2(int segmentCount, int capacityBytes)
        {
            if (segmentCount < 2) throw new ArgumentOutOfRangeException("segmentCount");
            if (capacityBytes <= 0 || capacityBytes > int.MaxValue - 63) throw new ArgumentOutOfRangeException("capacityBytes");
            _capacity = capacityBytes;
            _slots = new Slot[segmentCount];
            uint rounded = (uint)((capacityBytes + 63) & ~63);
            try
            {
                for (int i = 0; i < segmentCount; i++)
                {
                    var slot = new Slot();
                    _slots[i] = slot;
                    slot.Address = (IntPtr)NativeMemory.AlignedAlloc(new UIntPtr(rounded), new UIntPtr(64u));
                    if (slot.Address == IntPtr.Zero) throw new OutOfMemoryException();
                }
            }
            catch
            {
                foreach (Slot slot in _slots) if (slot != null && slot.Address != IntPtr.Zero)
                    NativeMemory.AlignedFree((void*)slot.Address);
                throw;
            }
        }

        private bool Enter()
        {
            if (Volatile.Read(ref _disposed) != 0) return false;
            Interlocked.Increment(ref _active);
            if (Volatile.Read(ref _disposed) == 0) return true;
            Interlocked.Decrement(ref _active);
            return false;
        }
        private void Exit() { Interlocked.Decrement(ref _active); }

        /// <summary>The source must supply an already validated frame. The
        /// payload is copied as raw bytes without per-sample parsing. One
        /// publisher must own this method; failure never advances its position.</summary>
        public SegmentPublishResult TryPublish(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
        {
            if (!Enter()) return SegmentPublishResult.Disposed;
            try
            {
                if (frame.StreamId == 0 || frame.Count == 0 || payload.Length != (int)frame.PayloadBytes ||
                    (_hasPublished && (frame.StreamId != _streamId || frame.ChannelMask != _channelMask ||
                                      frame.BytesPerSample != _bytesPerSample)))
                    return SegmentPublishResult.InvalidFrame;
                if (payload.Length > _capacity) { Interlocked.Increment(ref _oversized); return SegmentPublishResult.TooLarge; }
                if (_hasPublished && frame.Sequence <= _latestSequence) return SegmentPublishResult.OutOfOrder;
                Slot slot = _slots[(int)(frame.Sequence % (ulong)_slots.Length)];
                if (Interlocked.CompareExchange(ref slot.State, -1, 0) != 0)
                { Interlocked.Increment(ref _pinned); return SegmentPublishResult.Pinned; }
                try
                {
                    if (!CanOverwrite(slot)) return SegmentPublishResult.RetentionHeld;
                    if (slot.Valid) Interlocked.Increment(ref _evicted);
                    slot.Valid = false;
                    payload.CopyTo(new Span<byte>((void*)slot.Address, payload.Length));
                    slot.Frame = frame;
                    slot.Continuity = continuity;
                    slot.Length = payload.Length;
                    slot.Valid = true;
                    _streamId = frame.StreamId;
                    _channelMask = frame.ChannelMask;
                    _bytesPerSample = frame.BytesPerSample;
                    Volatile.Write(ref _latestSequence,frame.Sequence);
                    Volatile.Write(ref _hasPublished,true);
                    Interlocked.Increment(ref _published);
                }
                finally { Volatile.Write(ref slot.State, 0); }
                return SegmentPublishResult.Published;
            }
            finally { Exit(); }
        }

        /// <summary>Read a validated frame body directly into a writable native
        /// segment. The header has already been consumed. A Pinned result does
        /// not consume body bytes or alter the ledger. Short reads, I/O faults
        /// and invalid continuity throw; the caller must fault the session. An
        /// overwritten previous segment is invalidated even on a failed read.
        /// This uses Stream.Read(Span); a particular stream implementation may
        /// still copy or allocate internally. Only one producer may call it.</summary>
        public SegmentPublishResult TryReadAndPublish(FrameV2 frame, Stream stream,
            FrameContinuityV2 ledger, out FrameContinuityResult continuity)
        {
            continuity=default(FrameContinuityResult);
            if(stream==null) throw new ArgumentNullException("stream");
            if(ledger==null) throw new ArgumentNullException("ledger");
            if(!Enter()) return SegmentPublishResult.Disposed;
            try
            {
                if(frame.StreamId==0 || frame.Count==0 ||
                    (_hasPublished && (frame.StreamId!=_streamId || frame.ChannelMask!=_channelMask || frame.BytesPerSample!=_bytesPerSample)))
                    return SegmentPublishResult.InvalidFrame;
                if(frame.PayloadBytes > (uint)_capacity) { Interlocked.Increment(ref _oversized); return SegmentPublishResult.TooLarge; }
                if(_hasPublished && frame.Sequence<=_latestSequence) return SegmentPublishResult.OutOfOrder;
                Slot slot=_slots[(int)(frame.Sequence%(ulong)_slots.Length)];
                if(Interlocked.CompareExchange(ref slot.State,-1,0)!=0)
                { Interlocked.Increment(ref _pinned); return SegmentPublishResult.Pinned; }
                try
                {
                    if(!CanOverwrite(slot)) return SegmentPublishResult.RetentionHeld;
                    if(slot.Valid) Interlocked.Increment(ref _evicted);
                    slot.Valid=false;
                    int length=(int)frame.PayloadBytes, received=0;
                    Span<byte> target=new Span<byte>((void*)slot.Address,length);
                    while(received<length)
                    {
                        int n=stream.Read(target.Slice(received));
                        if(n<=0) throw new EndOfStreamException("ENF2 frame body truncated; acquisition incomplete.");
                        received+=n;
                    }
                    if(!ledger.TryAccept(frame,out continuity))
                        throw new InvalidDataException("ENF2 frame violates negotiated continuity; acquisition incomplete.");
                    slot.Frame=frame; slot.Continuity=continuity; slot.Length=length; slot.Valid=true;
                    _streamId=frame.StreamId; _channelMask=frame.ChannelMask; _bytesPerSample=frame.BytesPerSample;
                    Volatile.Write(ref _latestSequence,frame.Sequence); Volatile.Write(ref _hasPublished,true);
                    Interlocked.Increment(ref _published);
                }
                finally { Volatile.Write(ref slot.State,0); }
                return SegmentPublishResult.Published;
            }
            finally { Exit(); }
        }

        /// <summary>Visit exactly one sequence, or report Busy/NotRetained.
        /// Visit executes synchronously while pinned and is not called on failure.</summary>
        public SegmentReadResult TryVisit(ulong sequence, IRawSegmentVisitorV2 visitor)
        {
            if (visitor == null) throw new ArgumentNullException("visitor");
            if (!Enter()) return SegmentReadResult.Disposed;
            try
            {
                Slot slot = _slots[(int)(sequence % (ulong)_slots.Length)];
                while (true)
                {
                    int state = Volatile.Read(ref slot.State);
                    if (state < 0 || state == int.MaxValue) return SegmentReadResult.Busy;
                    if (Interlocked.CompareExchange(ref slot.State, state + 1, state) == state) break;
                }
                try
                {
                    if (!slot.Valid || slot.Frame.Sequence != sequence) return SegmentReadResult.NotRetained;
                    visitor.Visit(slot.Frame, slot.Continuity, new ReadOnlySpan<byte>((void*)slot.Address, slot.Length));
                    return SegmentReadResult.Read;
                }
                finally { Interlocked.Decrement(ref slot.State); }
            }
            finally { Exit(); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            var spin = new SpinWait();
            while (Volatile.Read(ref _active) != 0) spin.SpinOnce();
            foreach (Slot slot in _slots) NativeMemory.AlignedFree((void*)slot.Address);
        }
    }
}
