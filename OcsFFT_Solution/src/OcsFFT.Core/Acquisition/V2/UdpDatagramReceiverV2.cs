using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>UDP datagram reader for ENF2; one caller owns Receive. Binds
    /// only when explicitly constructed, filters the exact configured peer,
    /// and reports datagram truncation. UDP has no authenticated peer identity;
    /// source address/port filtering is not authentication. Dispose interrupts
    /// receive; normal UDP has no verified end-of-stream or terminal witness.</summary>
    public sealed class UdpDatagramReceiverV2 : IDatagramReceiverV2, IDisposable
    {
        private readonly Socket _socket;
        private readonly IPEndPoint _peer;
        private EndPoint _sender;
        private int _disposed;
        private long _foreign;
        public IPEndPoint LocalEndpoint { get { return (IPEndPoint)_socket.LocalEndPoint; } }
        public long ForeignDatagrams { get { return Interlocked.Read(ref _foreign); } }
        public UdpDatagramReceiverV2(IPEndPoint local, IPEndPoint peer, int timeoutMilliseconds, int receiveBufferBytes)
        {
            if(local==null) throw new ArgumentNullException("local");
            if(peer==null) throw new ArgumentNullException("peer");
            if(local.AddressFamily!=peer.AddressFamily || peer.Port==0 || timeoutMilliseconds<1 || receiveBufferBytes<1)
                throw new ArgumentException("Invalid UDP endpoint or buffer configuration.");
            _peer=new IPEndPoint(peer.Address,peer.Port);
            _sender=local.AddressFamily==AddressFamily.InterNetwork ? (EndPoint)new IPEndPoint(IPAddress.Any,0) : new IPEndPoint(IPAddress.IPv6Any,0);
            _socket=new Socket(local.AddressFamily,SocketType.Dgram,ProtocolType.Udp);
            try { _socket.ReceiveBufferSize=receiveBufferBytes;_socket.ReceiveTimeout=timeoutMilliseconds;_socket.Bind(local); }
            catch { _socket.Dispose();throw; }
        }
        public DatagramReadStatusV2 Receive(byte[] buffer, out int length)
        {
            if(buffer==null) throw new ArgumentNullException("buffer");
            if(buffer.Length<FrameV2.HeaderSize || buffer.Length>65507) throw new ArgumentOutOfRangeException("buffer");
            length=0;if(Volatile.Read(ref _disposed)!=0)return DatagramReadStatusV2.Ended;
            try
            {
                SocketFlags flags=SocketFlags.None;IPPacketInformation info;
                int received=_socket.ReceiveMessageFrom(buffer,0,buffer.Length,ref flags,ref _sender,out info);
                var sender=_sender as IPEndPoint;
                if(sender==null || !sender.Address.Equals(_peer.Address) || sender.Port!=_peer.Port)
                { Interlocked.Increment(ref _foreign);return DatagramReadStatusV2.Timeout; }
                if((flags & SocketFlags.Truncated)!=0) return DatagramReadStatusV2.Truncated;
                length=received;return DatagramReadStatusV2.Received;
            }
            catch(ObjectDisposedException) { if(Volatile.Read(ref _disposed)!=0)return DatagramReadStatusV2.Ended;throw; }
            catch(SocketException ex)
            {
                if(Volatile.Read(ref _disposed)!=0)return DatagramReadStatusV2.Ended;
                if(ex.SocketErrorCode==SocketError.TimedOut || ex.SocketErrorCode==SocketError.WouldBlock) return DatagramReadStatusV2.Timeout;
                if(ex.SocketErrorCode==SocketError.MessageSize) return DatagramReadStatusV2.Truncated;
                throw;
            }
        }
        public void Dispose() { if(Interlocked.Exchange(ref _disposed,1)==0) _socket.Dispose(); }
    }
}
