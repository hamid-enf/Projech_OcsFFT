using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawRecorderSnapshotV2
    {
        public readonly ulong First,Next,WrittenData,WrittenGap,QueuedData,QueuedGap,DroppedData,DroppedGap,Unavailable,WrittenFrames,OwnedEnqueued,CopiedEnqueued,QueueWaits;
        public readonly int QueueFrames;
        public readonly bool Closing,Failed;
        public RawRecorderSnapshotV2(ulong first,ulong next,ulong writtenData,ulong writtenGap,ulong queuedData,ulong queuedGap,
            ulong droppedData,ulong droppedGap,ulong unavailable,ulong writtenFrames,ulong ownedEnqueued,ulong copiedEnqueued,ulong queueWaits,int queueFrames,bool closing,bool failed)
        {First=first;Next=next;WrittenData=writtenData;WrittenGap=writtenGap;QueuedData=queuedData;QueuedGap=queuedGap;
         DroppedData=droppedData;DroppedGap=droppedGap;Unavailable=unavailable;WrittenFrames=writtenFrames;OwnedEnqueued=ownedEnqueued;CopiedEnqueued=copiedEnqueued;QueueWaits=queueWaits;QueueFrames=queueFrames;Closing=closing;Failed=failed;}
        private static bool Add(ref ulong total,ulong n) {if(total>ulong.MaxValue-n)return false;total+=n;return true;}
        public bool GridConserved
        {
            get {
                if(Next<First)return false;
                ulong total=WrittenData;
                if(!Add(ref total,WrittenGap) || !Add(ref total,QueuedData) || !Add(ref total,QueuedGap) ||
                    !Add(ref total,DroppedData) || !Add(ref total,DroppedGap) || !Add(ref total,Unavailable))return false;
                return total==Next-First;
            }
        }
    }
    /// <summary>
    /// Explicitly opted-in, bounded, independent raw recorder consumer. The
    /// caller supplies an already-open writable stream; this class never chooses
    /// a path or creates a file. It writes raw ENF2 frames and separately
    /// accounts unavailable input, dropped data and dropped explicit-gap frames.
    /// A compatible detached worker exchanges a preallocated payload buffer
    /// with each queue slot; other callers copy into the bounded queue. The raw
    /// store-to-worker copy remains. This is not a zero-copy ingest, disk
    /// throughput or crash-durability claim.
    ///
    /// One cursor thread calls Consume, one private writer owns the stream.
    /// By default full buffers drop *recording only* and record exact loss.
    /// Optional waiting must be paired with a raw-store retention guard;
    /// it backpressures ingest and cannot protect an unstoppable physical ADC.
    /// Writer faults make the output incomplete. Finish waits for I/O and must run off the UI/ingest threads.
    /// No footer asserts physical source completeness. Dispose does not close the
    /// caller's stream. Format and recovery limitations: FRAME_V2_CONTRACT.md.
    /// </summary>
    public sealed class RawRecorderV2 : IRawCursorConsumerV2, IRawDetachedBufferConsumerV2, IDisposable
    {
        private sealed class Slot
        {
            // Prefix and header are contiguous on disk; payload remains a
            // separately owned buffer so the worker can exchange it with us.
            public readonly byte[] Control=new byte[56+FrameV2.HeaderSize];
            public byte[] Payload;
            public int PayloadLength;
            public uint Samples;
            public bool Gap;
            public Slot(int capacity) { Payload=new byte[capacity]; }
        }
        private readonly object _gate=new object();
        private readonly Slot[] _slots;
        // Full-queue exchanges still must return a distinct owned buffer to the
        // detached worker, even though the incoming frame is counted as lost.
        private byte[] _discardBuffer;
        private readonly int _payloadCapacity;
        private readonly bool _waitWhenFull;
        private readonly AutoResetEvent _signal;
        private readonly Thread _writer;
        private readonly Stream _stream;
        private readonly FrameSessionDescriptorV2 _session;
        private readonly FrameContinuityV2 _inputLedger;
        private readonly byte[] _archiveHeader=new byte[80], _footer=new byte[56];
        private int _head, _count;
        private bool _closing, _joined;
        private Exception _failure;
        private ulong _nextInput, _pendingFrom, _pendingDroppedData, _pendingDroppedGap, _pendingUnavailable;
        private ulong _droppedData, _droppedGap, _unavailable, _writtenData, _writtenGap, _writtenFrames, _queuedData, _queuedGap, _ownedEnqueued, _copiedEnqueued, _queueWaits;

        public RawRecorderV2(Stream output, FrameSessionDescriptorV2 session, int queueSlots, int payloadCapacity=0, bool waitWhenFull=false)
        {
            if(output==null) throw new ArgumentNullException("output");
            if(!output.CanWrite) throw new ArgumentException("Output must be writable.","output");
            if(queueSlots<2 || queueSlots>1024) throw new ArgumentOutOfRangeException("queueSlots");
            if(session.Request.MaxFrameBytes>int.MaxValue || session.Request.MaxFrameBytes<FrameV2.HeaderSize)
                throw new ArgumentException("Invalid descriptor.","session");
            _archiveHeader[0]=(byte)'E'; _archiveHeader[1]=(byte)'N'; _archiveHeader[2]=(byte)'F';
            _archiveHeader[3]=(byte)'R'; _archiveHeader[4]=(byte)'A'; _archiveHeader[5]=(byte)'W'; _archiveHeader[6]=(byte)'3';
            if(!FrameNegotiationV2.TryWriteResponse(_archiveHeader.AsSpan(8,72),session.Request,session.StreamId,session.FirstSequence,session.FirstSample,session.RateEpoch))
                throw new ArgumentException("Invalid descriptor.","session");
            _stream=output; _session=session; _inputLedger=session.CreateLedger(); _nextInput=session.FirstSample; _pendingFrom=session.FirstSample;
            int minimum=(int)session.Request.MaxFrameBytes-FrameV2.HeaderSize;
            if(payloadCapacity==0)payloadCapacity=minimum;
            if(payloadCapacity<minimum)throw new ArgumentOutOfRangeException("payloadCapacity");
            _payloadCapacity=payloadCapacity;_waitWhenFull=waitWhenFull;
            _slots=new Slot[queueSlots]; for(int i=0;i<queueSlots;i++) _slots[i]=new Slot(payloadCapacity);
            _discardBuffer=new byte[payloadCapacity];
            _signal=new AutoResetEvent(false);
            _writer=new Thread(WriterLoop) { IsBackground=true, Name="ENF2 raw recorder" };
            try { _writer.Start(); } catch { _signal.Dispose(); throw; }
        }
        public ulong DroppedDataSamples { get { lock(_gate) return _droppedData; } }
        public ulong DroppedGapSamples { get { lock(_gate) return _droppedGap; } }
        public ulong UnavailableSamples { get { lock(_gate) return _unavailable; } }
        public ulong WrittenDataSamples { get { lock(_gate) return _writtenData; } }
        public ulong WrittenGapSamples { get { lock(_gate) return _writtenGap; } }
        public ulong WrittenFrames { get { lock(_gate) return _writtenFrames; } }
        public Exception Failure { get { return Volatile.Read(ref _failure); } }
        /// <summary>One coherent view of accepted grid, completed stream writes,
        /// queue (including active I/O), and drops. Completed writes are not a
        /// durability guarantee and the source tail remains unverified.</summary>
        public RawRecorderSnapshotV2 GetSnapshot()
        {
            lock(_gate) return new RawRecorderSnapshotV2(_session.FirstSample,_nextInput,_writtenData,_writtenGap,_queuedData,_queuedGap,
                _droppedData,_droppedGap,_unavailable,_writtenFrames,_ownedEnqueued,_copiedEnqueued,_queueWaits,_count,_closing,_failure!=null);
        }
        private static void Prefix(byte[] target, bool footer, int frameBytes, ulong start, ulong end, ulong data, ulong gaps, ulong unavailable)
        {
            Array.Clear(target,0,56);
            target[0]=(byte)'R'; target[1]=(byte)'3'; target[2]=(byte)(footer?'E':'F'); target[3]=(byte)(footer?'N':'R');
            BinaryPrimitives.WriteUInt32LittleEndian(target.AsSpan(4), (uint)frameBytes);
            BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(8),start);
            BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(16),end);
            BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(24),data);
            BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(32),gaps);
            BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(40),unavailable);
        }
        public bool AcceptsBufferCapacity(int capacity) {return capacity==_payloadCapacity;}
        public void ConsumeOwned(FrameV2 frame,FrameContinuityResult continuity,ulong unavailableStart,ulong unavailableCount,ref byte[] buffer,int payloadLength)
        {
            try
            {
                if(buffer==null || !AcceptsBufferCapacity(buffer.Length) || payloadLength<0 || payloadLength>buffer.Length)
                    throw new ArgumentException("Invalid owned recorder buffer.");
                ConsumeCore(frame,unavailableStart,unavailableCount,new ReadOnlySpan<byte>(buffer,0,payloadLength),ref buffer);
            }
            catch(Exception ex) {Fail(ex);throw;}
        }
        public void Consume(FrameV2 frame, FrameContinuityResult continuity, ulong unavailableStart, ulong unavailableCount, ReadOnlySpan<byte> payload)
        {
            try {byte[] noTransfer=null;ConsumeCore(frame,unavailableStart,unavailableCount,payload,ref noTransfer);}
            catch(Exception ex) {Fail(ex);throw;}
        }
        private void Fail(Exception ex)
        {lock(_gate) {if(!_closing) {Volatile.Write(ref _failure,ex);_closing=true;_signal.Set();Monitor.PulseAll(_gate);}}}
        private void ConsumeCore(FrameV2 frame, ulong unavailableStart, ulong unavailableCount, ReadOnlySpan<byte> payload,ref byte[] owned)
        {
            lock(_gate)
            {
                while(_waitWhenFull && _count==_slots.Length && !_closing && _failure==null)
                {
                    _queueWaits=checked(_queueWaits+1);
                    Monitor.Wait(_gate);
                }
                if(_failure!=null) throw new IOException("Recorder writer failed; recording is incomplete.",_failure);
                if(_closing) throw new InvalidOperationException("Recorder is closing.");
                if(frame.StreamId!=_session.StreamId || frame.ChannelMask!=_session.Request.ChannelMask ||
                    frame.BytesPerSample!=_session.Request.BytesPerSample || frame.Count==0 ||
                    frame.RateNumerator!=_session.Request.RateNumerator || frame.RateDenominator!=_session.Request.RateDenominator || frame.RateEpoch!=_session.RateEpoch ||
                    unavailableStart!=_nextInput || unavailableStart>ulong.MaxValue-unavailableCount ||
                    unavailableStart+unavailableCount!=frame.FirstSample || frame.FirstSample>ulong.MaxValue-frame.Count ||
                    payload.Length!=(int)frame.PayloadBytes || frame.FrameBytes>(int)_session.Request.MaxFrameBytes)
                    throw new InvalidDataException("Invalid or regressing recorder input.");
                FrameContinuityResult observed;
                if(!_inputLedger.TryAccept(frame,out observed)) throw new InvalidDataException("Invalid recorder sequence or rate epoch.");
                ulong newUnavailable=checked(_unavailable+unavailableCount);
                ulong pendingUnavailable=checked(_pendingUnavailable+unavailableCount);
                ulong end=frame.FirstSample+frame.Count;
                if(_count==_slots.Length)
                {
                    if(frame.IsGap) { _droppedGap=checked(_droppedGap+frame.Count); _pendingDroppedGap=checked(_pendingDroppedGap+frame.Count); }
                    else { _droppedData=checked(_droppedData+frame.Count); _pendingDroppedData=checked(_pendingDroppedData+frame.Count); }
                    _pendingUnavailable=pendingUnavailable; _unavailable=newUnavailable; _nextInput=end;
                    if(owned!=null) {byte[] previous=_discardBuffer;_discardBuffer=owned;owned=previous;}
                    return;
                }
                Slot slot=_slots[(_head+_count)%_slots.Length];
                if(!frame.TryWriteHeader(slot.Control.AsSpan(56,FrameV2.HeaderSize))) throw new InvalidDataException("Invalid frame header.");
                if(owned!=null) { _ownedEnqueued=checked(_ownedEnqueued+1);byte[] previous=slot.Payload;slot.Payload=owned;owned=previous;}
                else { _copiedEnqueued=checked(_copiedEnqueued+1);payload.CopyTo(slot.Payload); }
                Prefix(slot.Control,false,frame.FrameBytes,_pendingFrom,frame.FirstSample,_pendingDroppedData,_pendingDroppedGap,pendingUnavailable);
                slot.PayloadLength=payload.Length; slot.Samples=frame.Count; slot.Gap=frame.IsGap;
                if(frame.IsGap)_queuedGap=checked(_queuedGap+frame.Count);else _queuedData=checked(_queuedData+frame.Count);
                _pendingFrom=end; _pendingDroppedData=0; _pendingDroppedGap=0; _pendingUnavailable=0;
                _unavailable=newUnavailable; _nextInput=end; _count++;
                _signal.Set();
            }
        }
        private void Write(byte[] bytes, int length)
        { _stream.WriteAsync(bytes,0,length).GetAwaiter().GetResult(); }
        private void WriterLoop()
        {
            try
            {
                Write(_archiveHeader,_archiveHeader.Length);
                while(true)
                {
                    Slot slot=null; bool finish=false;
                    lock(_gate) {
                        if(_failure!=null) return;
                        if(_count!=0) slot=_slots[_head];
                        else if(_closing) {
                            Prefix(_footer,true,0,_pendingFrom,_nextInput,_pendingDroppedData,_pendingDroppedGap,_pendingUnavailable);
                            finish=true;
                        }
                    }
                    if(slot!=null)
                    {
                        Write(slot.Control,slot.Control.Length);
                        if(slot.PayloadLength!=0)Write(slot.Payload,slot.PayloadLength);
                        lock(_gate) {
                            if(slot.Gap) {_writtenGap=checked(_writtenGap+slot.Samples);_queuedGap-=slot.Samples;}
                            else {_writtenData=checked(_writtenData+slot.Samples);_queuedData-=slot.Samples;}
                            _writtenFrames=checked(_writtenFrames+1); _head=(_head+1)%_slots.Length; _count--;Monitor.PulseAll(_gate);
                        }
                    }
                    else if(finish) { Write(_footer,_footer.Length); _stream.Flush(); return; }
                    else _signal.WaitOne();
                }
            }
            catch(Exception ex) { lock(_gate) { Volatile.Write(ref _failure,ex); _closing=true; Monitor.PulseAll(_gate); } }
        }
        /// <summary>Mark the recording incomplete and prevent a footer from
        /// being written. Must be called before Finish; an already-blocked I/O
        /// may still require the caller to interrupt its stream.</summary>
        public void Abort(Exception reason)
        {
            if(reason==null) throw new ArgumentNullException("reason");
            lock(_gate) {
                if(_failure!=null)return;
                if(_closing) throw new InvalidOperationException("Recorder is already closing.");
                Volatile.Write(ref _failure,reason);_closing=true;_signal.Set();Monitor.PulseAll(_gate);
            }
        }
        /// <summary>Finalizes a recording without claiming a trusted source tail.
        /// Waits for all queued writes and flush, and throws on any writer fault.
        /// Calling this while the producer is still active rejects later frames.</summary>
        public void Finish()
        {
            lock(_gate) { if(!_closing) { _closing=true; _signal.Set();Monitor.PulseAll(_gate); } }
            _writer.Join();
            lock(_gate) { _joined=true; if(_failure!=null) throw new IOException("Recorder failed; file is incomplete.",_failure); }
        }
        /// <summary>Wait for a previously aborted writer without closing its
        /// caller-owned stream. False means I/O is still active; do not dispose
        /// recorder or buffers until the writer actually exits.</summary>
        public bool WaitForWriter(int timeoutMilliseconds)
        {
            if(timeoutMilliseconds< -1)throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            if(Thread.CurrentThread==_writer)throw new InvalidOperationException("Writer cannot join itself.");
            return _writer.Join(timeoutMilliseconds);
        }
        public void Dispose()
        {
            try { if(!_joined) Finish(); } finally { _signal.Dispose(); }
        }
    }
}
