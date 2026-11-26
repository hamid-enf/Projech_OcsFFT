using System;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Client-side experimental ENF2-over-TCP session. Network address
    /// is explicit; no legacy protocol fallback. One thread owns Step and its
    /// ledger/store. The caller owns the store and should dispose this object to
    /// interrupt I/O. EOF is not a source-completeness or STOP witness. No board
    /// currently implements this negotiation, and no automatic restart occurs.</summary>
    public sealed class TcpFrameSessionV2 : IDisposable
    {
        private readonly TcpClient _client;
        private readonly DirectFrameStreamPipelineV2 _pipeline;
        public FrameSessionDescriptorV2 Descriptor { get; private set; }
        public FrameContinuityV2 Ledger { get; private set; }
        public bool HasPendingHeader { get { return _pipeline.HasPendingHeader; } }
        private TcpFrameSessionV2(TcpClient client, RawSegmentStoreV2 store, FrameSessionDescriptorV2 descriptor)
        {
            _client=client; Descriptor=descriptor; Ledger=descriptor.CreateLedger();
            _pipeline=new DirectFrameStreamPipelineV2(client.GetStream(),store,Ledger,(int)descriptor.Request.MaxFrameBytes);
        }
        /// <summary>Timeout applies to connect and each blocking network read or
        /// write, not the total session. A timeout, mismatch or disconnect fails
        /// closed and disposes the socket. Use only with a trusted ENF2 peer.</summary>
        public static TcpFrameSessionV2 Connect(IPAddress address, int port, FrameRequestV2 request,
            RawSegmentStoreV2 store, int timeoutMilliseconds)
        {
            if(address==null) throw new ArgumentNullException("address");
            if(store==null) throw new ArgumentNullException("store");
            if(port<1 || port>65535) throw new ArgumentOutOfRangeException("port");
            if(timeoutMilliseconds<1) throw new ArgumentOutOfRangeException("timeoutMilliseconds");
            // Reject a request that cannot fit any frame in this store before connecting.
            byte[] check=new byte[FrameNegotiationV2.RequestSize];
            if(!FrameNegotiationV2.TryWriteRequest(check,request.ChannelMask,request.BytesPerSample,request.MaxFrameBytes,request.RateNumerator,request.RateDenominator)
                || (ulong)request.MaxFrameBytes>(ulong)store.SegmentCapacityBytes+FrameV2.HeaderSize)
                throw new ArgumentException("Invalid request or store too small for negotiated maximum.","request");
            var client=new TcpClient(address.AddressFamily);
            try
            {
                var pending=client.ConnectAsync(address,port);
                bool completed = pending.Wait(timeoutMilliseconds);
                if (!completed)
                {
                    // Observe the pending task to prevent UnobservedTaskException (Report2.txt: 7× AggregateException)
                    pending.ContinueWith(t => { try { t.Wait(); } catch { } }, System.Threading.Tasks.TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException("ENF2 TCP connection timed out.");
                }
                // Propagate ConnectAsync faults as SocketException/InvalidOperation, not AggregateException
                pending.GetAwaiter().GetResult();
                client.ReceiveTimeout=timeoutMilliseconds; client.SendTimeout=timeoutMilliseconds;
                FrameSessionDescriptorV2 descriptor=FrameNegotiationV2.Negotiate(client.GetStream(),request);
                return new TcpFrameSessionV2(client,store,descriptor);
            }
            catch
            {
                try { client.Dispose(); } catch { }
                throw;
            }
        }
        public RawPipelineStepV2 Step(out FrameContinuityResult continuity)
        { return _pipeline.Step(out continuity); }
        public void Dispose() { _client.Dispose(); }
    }
}
