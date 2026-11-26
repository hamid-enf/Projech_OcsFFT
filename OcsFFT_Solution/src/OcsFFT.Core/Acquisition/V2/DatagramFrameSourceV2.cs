using System;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum DatagramReadStatusV2 { Received, Timeout, Ended, Truncated }
    /// <summary>Single-reader bounded datagram interface. Implementations must
    /// enforce peer identity and report truncation rather than returning a
    /// silently shortened datagram. Timeout is required for reorder expiry.</summary>
    public interface IDatagramReceiverV2
    {
        DatagramReadStatusV2 Receive(byte[] buffer, out int length);
    }
    /// <summary>One complete ENF2 frame per datagram with a bounded reorder
    /// window and maximum wait. Older/duplicate/malformed packets are counted;
    /// skipped sequences/G are accounted by the downstream continuity ledger.
    /// A repair callback can request a missing sequence, but this class does
    /// not guarantee a remote NACK protocol or retransmission. Ending a receiver
    /// never proves the physical source tail. One reader thread owns the source;
    /// returned payload aliases reusable storage until the next ReadNext call.</summary>
    public sealed class DatagramFrameSourceV2 : IFrameSourceV2
    {
        private sealed class Slot
        {
            public readonly byte[] Data;
            public int Length;
            public FrameV2 Frame;
            public bool Used;
            public Slot(int capacity) { Data=new byte[capacity]; }
        }
        private readonly IDatagramReceiverV2 _receiver;
        private readonly Slot[] _slots;
        private readonly byte[] _input,_output;
        private readonly ulong _stream;
        private readonly uint _mask;
        private readonly byte _width;
        private readonly long _holdTicks;
        private readonly Action<ulong> _requestRepair;
        private ulong _next, _requested;
        private bool _requestedSet,_ended,_exhausted,_faulted;
        private int _count;
        private long _oldestTicks, _invalid,_duplicate,_truncated,_repairRequests;
        public long InvalidDatagrams { get { return Interlocked.Read(ref _invalid); } }
        public long DuplicateOrLateDatagrams { get { return Interlocked.Read(ref _duplicate); } }
        public long TruncatedDatagrams { get { return Interlocked.Read(ref _truncated); } }
        public long RepairRequests { get { return Interlocked.Read(ref _repairRequests); } }
        public DatagramFrameSourceV2(IDatagramReceiverV2 receiver, int maxFrameBytes, int reorderFrames, int holdMilliseconds,
            ulong streamId, uint mask, byte width, ulong firstSequence, Action<ulong> requestRepair=null)
        {
            if(receiver==null) throw new ArgumentNullException("receiver");
            if(maxFrameBytes<FrameV2.HeaderSize || reorderFrames<1 || reorderFrames>1024 || holdMilliseconds<0 ||
                streamId==0 || mask==0 || (width!=1 && width!=2)) throw new ArgumentException("Invalid datagram stream configuration.");
            _receiver=receiver;_stream=streamId;_mask=mask;_width=width;_next=firstSequence;_requestRepair=requestRepair;
            _holdTicks=(long)((double)Stopwatch.Frequency*holdMilliseconds/1000.0);
            _input=new byte[maxFrameBytes];_output=new byte[maxFrameBytes];_slots=new Slot[reorderFrames];
            for(int i=0;i<reorderFrames;i++) _slots[i]=new Slot(maxFrameBytes);
        }
        private int Find(ulong sequence)
        { for(int i=0;i<_slots.Length;i++) if(_slots[i].Used && _slots[i].Frame.Sequence==sequence) return i; return -1; }
        private int Earliest()
        {
            int found=-1; for(int i=0;i<_slots.Length;i++) if(_slots[i].Used && (found<0 || _slots[i].Frame.Sequence<_slots[found].Frame.Sequence)) found=i;
            return found;
        }
        private bool Deliver(int index, out FrameV2 frame, out ReadOnlyMemory<byte> payload)
        {
            Slot slot=_slots[index]; slot.Data.AsSpan(0,slot.Length).CopyTo(_output);
            if(!FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(_output,0,slot.Length),_output.Length,out frame,out payload))
                throw new InvalidDataException("Buffered datagram became invalid.");
            slot.Used=false;_count--;_next=frame.Sequence==ulong.MaxValue ? ulong.MaxValue : frame.Sequence+1;
            _exhausted=frame.Sequence==ulong.MaxValue;_requestedSet=false;
            return true;
        }
        public bool ReadNext(out FrameV2 frame, out ReadOnlyMemory<byte> payload)
        {
            frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);
            if(_faulted) throw new InvalidOperationException("Datagram frame source is faulted.");
            if(_exhausted) return false;
            try
            {
                while(true)
                {
                    int index=Find(_next);
                    if(index>=0) return Deliver(index,out frame,out payload);
                    if(_count>0 && (_ended || _count==_slots.Length || Stopwatch.GetTimestamp()-_oldestTicks>=_holdTicks))
                        return Deliver(Earliest(),out frame,out payload);
                    if(_ended) return false;
                    int length; DatagramReadStatusV2 result=_receiver.Receive(_input,out length);
                    if(result==DatagramReadStatusV2.Ended) { _ended=true; continue; }
                    if(result==DatagramReadStatusV2.Timeout) continue;
                    if(result==DatagramReadStatusV2.Truncated) { Interlocked.Increment(ref _truncated); continue; }
                    if(result!=DatagramReadStatusV2.Received || length<0 || length>_input.Length) throw new InvalidDataException("Invalid datagram receiver result.");
                    FrameV2 received;ReadOnlyMemory<byte> data;
                    if(!FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(_input,0,length),_input.Length,out received,out data) ||
                        received.StreamId!=_stream || received.ChannelMask!=_mask || received.BytesPerSample!=_width)
                    { Interlocked.Increment(ref _invalid);continue; }
                    if(received.Sequence<_next || Find(received.Sequence)>=0) { Interlocked.Increment(ref _duplicate);continue; }
                    if(received.Sequence>_next && _requestRepair!=null && (!_requestedSet || _requested!=_next))
                    { _requestRepair(_next);_requested=_next;_requestedSet=true;Interlocked.Increment(ref _repairRequests); }
                    int free=-1;for(int i=0;i<_slots.Length;i++)if(!_slots[i].Used){free=i;break;}
                    if(free<0) throw new InvalidOperationException("Reorder slot accounting failed.");
                    _input.AsSpan(0,length).CopyTo(_slots[free].Data);
                    _slots[free].Frame=received;_slots[free].Length=length;_slots[free].Used=true;
                    if(_count++==0)_oldestTicks=Stopwatch.GetTimestamp();
                }
            }
            catch { _faulted=true;frame=default(FrameV2);payload=default(ReadOnlyMemory<byte>);throw; }
        }
    }
}
