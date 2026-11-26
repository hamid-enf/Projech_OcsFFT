using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Enf.OcsFFT.Core.Acquisition.V2;

namespace Enf.OcsFFT.SyntheticPeer
{
    /// <summary>One local-only EN2N/TCP synthetic session. It is not a board,
    /// hardware simulator, terminal witness, or throughput benchmark. No files
    /// are created. Writes and reads are bounded by TCP socket timeouts.</summary>
    public static class SyntheticTcpPeer
    {
        public const ulong MaxRate=1000000;
        public const int MaxSessionSeconds=300;
        private static void ReadFully(Stream stream,byte[] bytes)
        {
            int off=0;
            while(off<bytes.Length) {int n=stream.Read(bytes,off,bytes.Length-off);if(n==0)throw new EndOfStreamException("Truncated EN2N request.");off+=n;}
        }
        /// <summary>Caller starts/stops the loopback listener and owns its
        /// cancellation; this accepts exactly one client. Negotiation rejects
        /// configurations outside the workbench's explicitly bounded test.
        /// All sent values encode G/channel, not physical ADC readings. Returns
        /// the number of data frames whose bytes were handed to the socket.</summary>
        public static long ServeOne(TcpListener listener,int seconds,Action<string> log)
        {
            if(listener==null)throw new ArgumentNullException("listener");
            if(seconds<1 || seconds>MaxSessionSeconds)throw new ArgumentOutOfRangeException("seconds");
            var endpoint=listener.LocalEndpoint as IPEndPoint;
            if(endpoint==null || !IPAddress.IsLoopback(endpoint.Address))throw new InvalidOperationException("Synthetic peer must listen on a loopback address.");
            using(TcpClient client=listener.AcceptTcpClient())
            {
                client.ReceiveTimeout=5000;client.SendTimeout=5000;
                using(NetworkStream stream=client.GetStream())
                {
                    byte[] requestBytes=new byte[FrameNegotiationV2.RequestSize];ReadFully(stream,requestBytes);
                    FrameRequestV2 request;
                    if(!FrameNegotiationV2.TryReadRequest(requestBytes,out request) || request.ChannelMask!=3 || request.RateDenominator!=1 ||
                        request.RateNumerator>MaxRate || request.MaxFrameBytes>1048576)
                        throw new InvalidDataException("Synthetic peer accepts only CH0+CH1, integer rate <= 1000000, and <= 1 MiB frames.");
                    uint frameSamples=Math.Min(4096u,(request.MaxFrameBytes-FrameV2.HeaderSize)/(2u*request.BytesPerSample));
                    if(frameSamples==0)throw new InvalidDataException("Negotiated frame too small.");
                    byte[] idBytes=new byte[8];RandomNumberGenerator.Fill(idBytes);
                    ulong streamId=System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(idBytes);if(streamId==0)streamId=1;
                    byte[] response=new byte[FrameNegotiationV2.ResponseSize];
                    if(!FrameNegotiationV2.TryWriteResponse(response,request,streamId,0,0,0))throw new InvalidDataException("Invalid synthetic negotiation.");
                    using(var source=new PacedSyntheticFrameSourceV2(streamId,0,0,checked(request.RateNumerator*(ulong)seconds),frameSamples,
                        request.ChannelMask,request.BytesPerSample,request.RateNumerator,request.RateDenominator))
                    {
                        stream.Write(response,0,response.Length);
                        if(log!=null)log("SYNTHETIC ENF2: CH0+CH1, "+request.RateNumerator+" samples/s/ch, int"+(8*request.BytesPerSample)+"; NOT ADC data");
                        byte[] header=new byte[FrameV2.HeaderSize];long sent=0;
                        try
                        {
                            FrameV2 frame;ReadOnlyMemory<byte> payload;
                            while(source.ReadNext(out frame,out payload))
                            {
                                if(!frame.TryWriteHeader(header))throw new InvalidDataException("Synthetic frame header invalid.");
                                stream.Write(header,0,header.Length);stream.Write(payload.Span);sent++;
                            }
                        }
                        catch(IOException) {if(log!=null)log("Socket closed or timed out; synthetic session ended without terminal witness.");}
                        catch(SocketException) {if(log!=null)log("Socket closed; synthetic session ended without terminal witness.");}
                        return sent;
                    }
                }
            }
        }
    }
}
