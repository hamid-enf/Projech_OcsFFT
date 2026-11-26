using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>
    /// Finite deterministic counter-coded ENF2 source for correctness tests.
    /// The reusable buffer is borrowed until the next call. Samples encode a
    /// hash of the entire u64 grid index and channel, truncated to their raw
    /// width; collisions are possible and continuity is separately checked via
    /// the frame ledger. Per-sample synthesis is intentionally NOT a proxy for
    /// live zero-copy ingest throughput. No device, network or file is opened.
    /// </summary>
    public sealed class SyntheticFrameSourceV2 : IFrameSourceV2
    {
        private readonly byte[] _buffer;
        private readonly ulong _end, _rateNum, _rateDen, _streamId;
        private readonly uint _mask, _frameSamples;
        private readonly byte _width;
        private ulong _sequence, _next;
        public SyntheticFrameSourceV2(ulong streamId, ulong firstSequence, ulong firstSample, ulong sampleCount,
            uint frameSamples, uint channelMask, byte bytesPerSample, ulong rateNumerator, ulong rateDenominator)
        {
            if(streamId==0 || channelMask==0 || frameSamples==0 || (bytesPerSample!=1 && bytesPerSample!=2) ||
                rateNumerator==0 || rateDenominator==0 || firstSample>ulong.MaxValue-sampleCount)
                throw new ArgumentException("Invalid synthetic source configuration.");
            uint channels=0, x=channelMask; while(x!=0) { x&=x-1;channels++; }
            ulong maxPayload=(ulong)frameSamples*channels*bytesPerSample;
            if(maxPayload > int.MaxValue-FrameV2.HeaderSize) throw new ArgumentOutOfRangeException("frameSamples");
            ulong frames=sampleCount/frameSamples+(sampleCount%frameSamples==0 ? 0UL : 1UL);
            if(firstSequence > ulong.MaxValue-frames) throw new ArgumentOutOfRangeException("firstSequence");
            _buffer=new byte[FrameV2.HeaderSize+(int)maxPayload]; _end=firstSample+sampleCount;
            _next=firstSample; _sequence=firstSequence; _rateNum=rateNumerator; _rateDen=rateDenominator;
            _streamId=streamId; _mask=channelMask; _frameSamples=frameSamples; _width=bytesPerSample;
        }
        public static short ExpectedCode(ulong grid, int channel, byte bytesPerSample)
        {
            if(channel<0 || channel>=32 || (bytesPerSample!=1 && bytesPerSample!=2)) throw new ArgumentOutOfRangeException("channel");
            ulong x=unchecked(grid + 0x9e3779b97f4a7c15UL * ((ulong)channel+1));
            x^=x>>30; x=unchecked(x*0xbf58476d1ce4e5b9UL); x^=x>>27;
            x=unchecked(x*0x94d049bb133111ebUL); x^=x>>31;
            return bytesPerSample==1 ? (short)unchecked((sbyte)x) : unchecked((short)x);
        }
        public bool ReadNext(out FrameV2 frame, out ReadOnlyMemory<byte> payload)
        {
            frame=default(FrameV2); payload=default(ReadOnlyMemory<byte>);
            if(_next==_end) return false;
            uint count=(uint)Math.Min((ulong)_frameSamples,_end-_next);
            _buffer[0]=(byte)'E'; _buffer[1]=(byte)'N'; _buffer[2]=(byte)'F'; _buffer[3]=(byte)'2';
            _buffer[4]=2; _buffer[5]=0; _buffer[6]=_width; _buffer[7]=FrameV2.HeaderSize;
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(8,8),_streamId);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(16,8),_sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(24,8),_next);
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(32,4),count);
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(36,4),_mask);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(40,8),_rateNum);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(48,8),_rateDen);
            BinaryPrimitives.WriteUInt64LittleEndian(_buffer.AsSpan(56,8),0);
            int offset=FrameV2.HeaderSize;
            for(int ch=0;ch<32;ch++) if((_mask & (1u<<ch))!=0)
            {
                for(uint i=0;i<count;i++)
                {
                    short code=ExpectedCode(_next+i,ch,_width);
                    if(_width==1) _buffer[offset++]=unchecked((byte)code);
                    else { BinaryPrimitives.WriteInt16LittleEndian(_buffer.AsSpan(offset,2),code); offset+=2; }
                }
            }
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(64,4),(uint)(offset-FrameV2.HeaderSize));
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(68,4),0);
            if(!FrameV2.TryParseFrame(new ReadOnlyMemory<byte>(_buffer,0,offset),_buffer.Length,out frame,out payload))
                throw new InvalidOperationException("Synthetic frame generation violated its contract.");
            _next+=count; _sequence++;
            return true;
        }
    }
}
