using System;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// A skipped range is unavailable to this consumer, not necessarily a
    /// display-only skip: it may include wire gaps and evicted data. Consumers
    /// needing attribution must consult a sufficiently retained stage ledger.
    /// The borrowed payload remains valid only during this synchronous call.
    /// </summary>
    public interface IRawCursorConsumerV2
    {
        void Consume(FrameV2 frame, FrameContinuityResult continuity,
            ulong unavailableStart, ulong unavailableCount, ReadOnlySpan<byte> payload);
    }

    /// <summary>
    /// One consumer, one owner thread. It visits a selected retained frame on
    /// the common channel grid and advances all channels together. Missing or
    /// busy segments do not change its cursor. A callback failure permanently
    /// faults it to avoid silently repeating side effects. It does not schedule
    /// or pin a queue of old segments and does not claim data was recorded.
    /// </summary>
    public sealed class RawConsumerCursorV2 : IRawSegmentVisitorV2
    {
        private readonly IRawCursorConsumerV2 _consumer;
        private readonly ulong _streamId;
        private readonly uint _channelMask;
        private readonly byte _bytesPerSample;
        private ulong _nextSequence, _nextSample;
        private bool _exhausted, _faulted, _inVisit;
        public ulong NextSequence { get { return _nextSequence; } }
        public ulong NextSample { get { return _nextSample; } }
        public ulong UnavailableGridSamples { get; private set; }
        public bool Faulted { get { return _faulted; } }
        public bool Exhausted { get { return _exhausted; } }
        public RawConsumerCursorV2(ulong streamId, uint channelMask, byte bytesPerSample,
            ulong initialSequence, ulong initialSample, IRawCursorConsumerV2 consumer)
        {
            if (consumer == null) throw new ArgumentNullException("consumer");
            if (streamId == 0 || channelMask == 0 || (bytesPerSample != 1 && bytesPerSample != 2))
                throw new ArgumentException("Invalid negotiated stream format.");
            _streamId=streamId; _channelMask=channelMask; _bytesPerSample=bytesPerSample;
            _nextSequence=initialSequence; _nextSample=initialSample; _consumer=consumer;
        }
        /// <summary>Best-effort latest-frame catch-up for display-like consumers.
        /// All channel planes move together; skipped grid is counted as
        /// unavailable, not classified as display-only or recorder loss. This
        /// never waits for a producer/reader and the hint can be stale/busy.</summary>
        public SegmentReadResult TryAdvanceLatest(RawSegmentStoreV2 store)
        {
            if(store==null) throw new ArgumentNullException("store");
            if(_faulted || _exhausted || _inVisit) throw new InvalidOperationException("Cursor is faulted, exhausted or already in use.");
            ulong sequence;
            if(!store.TryGetLatestSequence(out sequence) || sequence<_nextSequence) return SegmentReadResult.NotRetained;
            return TryAdvanceTo(store,sequence);
        }
        /// <summary>Best-effort sequential recovery: visit the earliest
        /// currently retained frame at or after the cursor, not the latest.
        /// The scan is bounded by the store slot count. Busy/eviction races
        /// leave the cursor unchanged; skipped grid remains explicit.</summary>
        public SegmentReadResult TryAdvanceEarliestRetained(RawSegmentStoreV2 store)
        {
            if(store==null)throw new ArgumentNullException("store");
            if(_faulted || _exhausted || _inVisit)throw new InvalidOperationException("Cursor is faulted, exhausted or already in use.");
            ulong sequence;var result=store.TryFindOldestSequence(_nextSequence,out sequence);
            return result==SegmentReadResult.Read ? TryAdvanceTo(store,sequence) : result;
        }
        public SegmentReadResult TryAdvanceTo(RawSegmentStoreV2 store, ulong sequence)
        {
            if (store == null) throw new ArgumentNullException("store");
            if (_faulted || _exhausted || _inVisit) throw new InvalidOperationException("Cursor is faulted, exhausted or already in use.");
            if (sequence < _nextSequence) throw new ArgumentOutOfRangeException("sequence");
            _inVisit=true;
            try { return store.TryVisit(sequence, this); }
            catch { _faulted=true; throw; }
            finally { _inVisit=false; }
        }
        void IRawSegmentVisitorV2.Visit(FrameV2 frame, FrameContinuityResult continuity, ReadOnlySpan<byte> payload)
        {
            if (!_inVisit || frame.StreamId != _streamId || frame.ChannelMask != _channelMask ||
                frame.BytesPerSample != _bytesPerSample || frame.Sequence < _nextSequence ||
                frame.FirstSample < _nextSample || frame.FirstSample > ulong.MaxValue - frame.Count)
                throw new InvalidDataException("Cursor received an invalid or regressing segment.");
            ulong unavailable=frame.FirstSample-_nextSample;
            if (UnavailableGridSamples > ulong.MaxValue-unavailable) throw new InvalidDataException("Cursor accounting overflow.");
            _consumer.Consume(frame,continuity,_nextSample,unavailable,payload);
            UnavailableGridSamples+=unavailable;
            _nextSample=frame.FirstSample+frame.Count;
            _exhausted=frame.Sequence==ulong.MaxValue;
            _nextSequence=_exhausted ? ulong.MaxValue : frame.Sequence+1;
        }
    }
}
