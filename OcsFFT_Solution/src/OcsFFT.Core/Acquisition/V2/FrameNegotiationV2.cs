using System;
using System.Buffers.Binary;
using System.IO;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Experimental ENF2 TCP negotiation, independent from legacy ENFS.
    /// No network peer currently deployed on the board. Fixed-size little-endian
    /// records and strict matching prevent interpreting a legacy stream as ENF2.
    /// Stream ID and initial positions must originate from a truthful source.
    /// Negotiation alone is not a terminal/completeness witness.</summary>
    public static class FrameNegotiationV2
    {
        public const int RequestSize=40, ResponseSize=72;
        private static bool Valid(uint mask, byte width, uint max, ulong num, ulong den)
        {
            if(mask==0 || (width!=1 && width!=2) || num==0 || den==0 || max>int.MaxValue) return false;
            uint n=0, x=mask; while(x!=0) { n++; x&=x-1; }
            return max >= FrameV2.HeaderSize+n*width;
        }
        private static bool Prefix(ReadOnlySpan<byte> p, byte kind, int size)
        {
            return p.Length==size && p[0]=='E' && p[1]=='N' && p[2]=='2' && p[3]=='N' &&
                   p[4]==2 && p[5]==kind && p[6]==size;
        }
        private static void Prefix(Span<byte> p, byte kind, int size, byte width)
        {
            p.Clear(); p[0]=(byte)'E'; p[1]=(byte)'N'; p[2]=(byte)'2'; p[3]=(byte)'N';
            p[4]=2; p[5]=kind; p[6]=(byte)size; p[7]=width;
        }
        public static bool TryWriteRequest(Span<byte> p, uint mask, byte width, uint max, ulong num, ulong den)
        {
            if(p.Length!=RequestSize || !Valid(mask,width,max,num,den)) return false;
            Prefix(p,1,RequestSize,width); BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(8),mask);
            BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(12),max);
            BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(16),num); BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(24),den);
            return true;
        }
        public static bool TryReadRequest(ReadOnlySpan<byte> p, out FrameRequestV2 request)
        {
            request=default(FrameRequestV2);
            if(!Prefix(p,1,RequestSize) || BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(32))!=0) return false;
            uint mask=BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(8)), max=BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(12));
            ulong num=BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(16)),den=BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(24));
            if(!Valid(mask,p[7],max,num,den)) return false;
            request=new FrameRequestV2(mask,p[7],max,num,den); return true;
        }
        public static bool TryWriteResponse(Span<byte> p, FrameRequestV2 request, ulong stream, ulong sequence, ulong first, ulong epoch)
        {
            if(p.Length!=ResponseSize || stream==0 || !Valid(request.ChannelMask,request.BytesPerSample,request.MaxFrameBytes,request.RateNumerator,request.RateDenominator)) return false;
            Prefix(p,2,ResponseSize,request.BytesPerSample); BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(8),request.ChannelMask);
            BinaryPrimitives.WriteUInt32LittleEndian(p.Slice(12),request.MaxFrameBytes);
            BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(16),request.RateNumerator); BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(24),request.RateDenominator);
            BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(32),stream); BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(40),sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(48),first); BinaryPrimitives.WriteUInt64LittleEndian(p.Slice(56),epoch);
            return true;
        }
        public static bool TryReadResponse(ReadOnlySpan<byte> p, FrameRequestV2 request, out FrameSessionDescriptorV2 session)
        {
            session=default(FrameSessionDescriptorV2);
            if(!Prefix(p,2,ResponseSize) || p[7]!=request.BytesPerSample ||
                BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(8))!=request.ChannelMask ||
                BinaryPrimitives.ReadUInt32LittleEndian(p.Slice(12))!=request.MaxFrameBytes ||
                BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(16))!=request.RateNumerator ||
                BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(24))!=request.RateDenominator ||
                BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(64))!=0 ||
                !Valid(request.ChannelMask,request.BytesPerSample,request.MaxFrameBytes,request.RateNumerator,request.RateDenominator)) return false;
            ulong stream=BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(32)); if(stream==0) return false;
            session=new FrameSessionDescriptorV2(request,stream,BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(40)),
                BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(48)),BinaryPrimitives.ReadUInt64LittleEndian(p.Slice(56)));
            return true;
        }
        /// <summary>Host-side handshake over an already connected full-duplex
        /// stream. Caller owns timeout/cancellation and must dispose the stream
        /// on any failure. START may not occur before a successful negotiation.
        /// Response must match the complete requested configuration exactly.</summary>
        public static FrameSessionDescriptorV2 Negotiate(Stream stream, FrameRequestV2 request)
        {
            if(stream==null) throw new ArgumentNullException("stream");
            if(!stream.CanRead || !stream.CanWrite) throw new ArgumentException("Need full-duplex stream.","stream");
            byte[] requestBytes=new byte[RequestSize], response=new byte[ResponseSize];
            if(!TryWriteRequest(requestBytes,request.ChannelMask,request.BytesPerSample,request.MaxFrameBytes,request.RateNumerator,request.RateDenominator))
                throw new ArgumentException("Invalid requested stream.","request");
            stream.Write(requestBytes,0,requestBytes.Length); stream.Flush();
            int off=0;
            while(off<response.Length) { int n=stream.Read(response,off,response.Length-off); if(n<=0) throw new EndOfStreamException("Incomplete ENF2 negotiation."); off+=n; }
            FrameSessionDescriptorV2 descriptor;
            if(!TryReadResponse(response,request,out descriptor)) throw new InvalidDataException("ENF2 negotiation rejected or mismatched.");
            return descriptor;
        }
    }
    public readonly struct FrameRequestV2
    {
        public readonly uint ChannelMask,MaxFrameBytes;
        public readonly byte BytesPerSample;
        public readonly ulong RateNumerator,RateDenominator;
        public FrameRequestV2(uint mask, byte width, uint max, ulong num, ulong den)
        { ChannelMask=mask; BytesPerSample=width; MaxFrameBytes=max; RateNumerator=num; RateDenominator=den; }
    }
    public readonly struct FrameSessionDescriptorV2
    {
        public readonly FrameRequestV2 Request;
        public readonly ulong StreamId,FirstSequence,FirstSample,RateEpoch;
        public FrameSessionDescriptorV2(FrameRequestV2 request,ulong stream,ulong sequence,ulong sample,ulong epoch)
        { Request=request; StreamId=stream; FirstSequence=sequence; FirstSample=sample; RateEpoch=epoch; }
        public FrameContinuityV2 CreateLedger()
        { return new FrameContinuityV2(StreamId,Request.ChannelMask,Request.BytesPerSample,FirstSequence,FirstSample,Request.RateNumerator,Request.RateDenominator,RateEpoch); }
    }
}
