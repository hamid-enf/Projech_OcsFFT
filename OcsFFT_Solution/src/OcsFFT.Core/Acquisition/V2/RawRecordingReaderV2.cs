using System;
using System.Buffers.Binary;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawRecordingMissingV2
    {
        public readonly ulong Start,End,DroppedData,DroppedGap,Unavailable;
        public RawRecordingMissingV2(ulong start,ulong end,ulong data,ulong gaps,ulong unavailable)
        { Start=start; End=end; DroppedData=data; DroppedGap=gaps; Unavailable=unavailable; }
    }
    /// <summary>Sequential reader for the experimental opt-in ENFRAW3 stream.
    /// A footer proves only that this writer closed this stream, not source
    /// completeness or durable media. No checksum/authentication is provided.
    /// Output aliases a fixed buffer and expires on the next ReadNext. One owner.</summary>
    public sealed class RawRecordingReaderV2
    {
        private readonly Stream _input;
        private readonly byte[] _prefix=new byte[56], _frame;
        private readonly FrameContinuityV2 _ledger;
        private ulong _next;
        private bool _ended,_faulted;
        public FrameSessionDescriptorV2 Descriptor { get; private set; }
        public RawRecordingMissingV2 Tail { get; private set; }
        public bool Ended { get { return _ended; } }
        public bool Faulted { get { return _faulted; } }
        public RawRecordingReaderV2(Stream input, int maxFrameBytes)
        {
            if(input==null) throw new ArgumentNullException("input");
            if(!input.CanRead) throw new ArgumentException("Input is not readable.","input");
            if(maxFrameBytes<FrameV2.HeaderSize) throw new ArgumentOutOfRangeException("maxFrameBytes");
            byte[] h=new byte[80]; ReadExact(input,h,0,h.Length);
            if(h[0]!='E' || h[1]!='N' || h[2]!='F' || h[3]!='R' || h[4]!='A' || h[5]!='W' || h[6]!='3' || h[7]!=0)
                throw new InvalidDataException("Not an ENFRAW3 recording.");
            ReadOnlySpan<byte> r=h.AsSpan(8,72);
            var request=new FrameRequestV2(BinaryPrimitives.ReadUInt32LittleEndian(r.Slice(8)),r[7],
                BinaryPrimitives.ReadUInt32LittleEndian(r.Slice(12)),BinaryPrimitives.ReadUInt64LittleEndian(r.Slice(16)),
                BinaryPrimitives.ReadUInt64LittleEndian(r.Slice(24)));
            FrameSessionDescriptorV2 descriptor;
            if(request.MaxFrameBytes>(uint)maxFrameBytes || !FrameNegotiationV2.TryReadResponse(r,request,out descriptor))
                throw new InvalidDataException("Invalid or oversized ENFRAW3 session descriptor.");
            _input=input; Descriptor=descriptor; _ledger=descriptor.CreateLedger(); _next=descriptor.FirstSample;
            _frame=new byte[(int)request.MaxFrameBytes];
        }
        private static void ReadExact(Stream stream,byte[] buffer,int offset,int count)
        {
            while(count>0) { int n=stream.Read(buffer,offset,count); if(n<=0) throw new EndOfStreamException("Truncated ENFRAW3 recording."); offset+=n; count-=n; }
        }
        public bool ReadNext(out FrameV2 frame,out ReadOnlyMemory<byte> payload,out RawRecordingMissingV2 missing)
        {
            frame=default(FrameV2); payload=default(ReadOnlyMemory<byte>); missing=default(RawRecordingMissingV2);
            if(_faulted) throw new InvalidOperationException("Recording reader is faulted.");
            if(_ended) return false;
            try
            {
                ReadExact(_input,_prefix,0,_prefix.Length);
                bool footer=_prefix[0]=='R' && _prefix[1]=='3' && _prefix[2]=='E' && _prefix[3]=='N';
                bool data=_prefix[0]=='R' && _prefix[1]=='3' && _prefix[2]=='F' && _prefix[3]=='R';
                uint length=BinaryPrimitives.ReadUInt32LittleEndian(_prefix.AsSpan(4));
                ulong start=BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(8)),end=BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(16));
                ulong lostData=BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(24)),lostGap=BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(32));
                ulong unknown=BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(40));
                if((!data && !footer) || BinaryPrimitives.ReadUInt64LittleEndian(_prefix.AsSpan(48))!=0 || start!=_next || end<start ||
                    lostData>ulong.MaxValue-lostGap || lostData+lostGap>ulong.MaxValue-unknown || lostData+lostGap+unknown!=end-start)
                    throw new InvalidDataException("ENFRAW3 missing-range accounting is invalid.");
                missing=new RawRecordingMissingV2(start,end,lostData,lostGap,unknown);
                if(footer)
                {
                    if(length!=0 || _input.ReadByte()!=-1) throw new InvalidDataException("Invalid ENFRAW3 footer or trailing bytes.");
                    Tail=missing; _ended=true; _next=end; return false;
                }
                if(length<FrameV2.HeaderSize || length>(uint)_frame.Length) throw new InvalidDataException("Invalid ENFRAW3 frame size.");
                ReadExact(_input,_frame,0,(int)length);
                FrameContinuityResult continuity;
                if(!FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(_frame,0,(int)length),_frame.Length,out frame,out payload) ||
                    frame.FirstSample!=end || frame.RateNumerator!=Descriptor.Request.RateNumerator ||
                    frame.RateDenominator!=Descriptor.Request.RateDenominator || frame.RateEpoch!=Descriptor.RateEpoch || !_ledger.TryAccept(frame,out continuity))
                    throw new InvalidDataException("Invalid ENFRAW3 frame or sequence.");
                _next=frame.FirstSample+frame.Count; return true;
            }
            catch { _faulted=true; frame=default(FrameV2); payload=default(ReadOnlyMemory<byte>); missing=default(RawRecordingMissingV2); throw; }
        }
    }
}
