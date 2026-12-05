// =====================================================================
// ENF OcsFFT — Transport / EnfDualDatagramSource.cs
// ---------------------------------------------------------------------------
// Keep both receive paths alive for the shared board session. The host must
// hear the selector ACK on the old path, and a process may have restarted
// while firmware still has TCP selected. UDP remains the legacy ingress;
// TCP is an additional, length-framed byte stream. Only the board chooses
// which path carries records at a given instant.
// =====================================================================

using System;
using System.Threading;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Ordered fan-in for the board's UDP datagrams and TCP records.
    /// The two sources are both started before any control command is sent,
    /// which makes switches and cached ACK retries path-independent.</summary>
    internal sealed class EnfDualDatagramSource : IEnfDatagramSource, IEnfDatagramDiagnostics
    {
        private readonly UdpDatagramSource _udp;
        private readonly TcpStreamSource _tcp;
        private readonly object _handlerGate = new object();
        private volatile byte _selectedTransport = EnfProtocol.StreamTransportUdp;
        private bool _started;
        private bool _disposed;

        internal EnfDualDatagramSource(UdpDatagramSource udp, TcpStreamSource tcp)
        {
            _udp = udp ?? throw new ArgumentNullException("udp");
            _tcp = tcp ?? throw new ArgumentNullException("tcp");
            _udp.HandlerFault += ForwardHandlerFault;
            _tcp.HandlerFault += ForwardTcpHandlerFault;
            _udp.ReceiveFailed += ForwardReceiveFailed;
            _tcp.ReceiveFailed += ForwardTcpReceiveFailed;
        }

        internal UdpDatagramSource Udp { get { return _udp; } }
        internal TcpStreamSource Tcp { get { return _tcp; } }
        internal byte SelectedTransport { get { return _selectedTransport; } }
        internal int DispatchQueueDepth
        {
            get
            {
                long total = (long)_udp.DispatchQueueDepth + _tcp.DispatchQueueDepth;
                return total > int.MaxValue ? int.MaxValue : (int)total;
            }
        }

        public event Action<byte[], int> DatagramReceived
        {
            add
            {
                lock (_handlerGate)
                {
                    _udp.DatagramReceived += value;
                    _tcp.DatagramReceived += value;
                }
            }
            remove
            {
                lock (_handlerGate)
                {
                    _udp.DatagramReceived -= value;
                    _tcp.DatagramReceived -= value;
                }
            }
        }

        public int ReceiveErrors
        {
            get
            {
                long total = (long)_udp.ReceiveErrors + _tcp.ReceiveErrors;
                return total > int.MaxValue ? int.MaxValue : (int)total;
            }
        }

        public long ForeignDatagrams { get { return _udp.ForeignDatagrams; } }
        public long HandlerFaults
        {
            get { return SaturatingAdd(_udp.HandlerFaults, _tcp.HandlerFaults); }
        }

        public event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
        public event Action<Exception> ReceiveFailed;

        internal bool WaitForTcpConnected(int timeoutMs)
        {
            return _tcp.WaitForConnected(timeoutMs);
        }

        internal void SetSelectedTransport(byte mode)
        {
            if (mode != EnfProtocol.StreamTransportUdp
                && mode != EnfProtocol.StreamTransportTcp)
                throw new ArgumentOutOfRangeException("mode");
            _selectedTransport = mode;
        }

        public void Start()
        {
            lock (_handlerGate)
            {
                if (_disposed) throw new ObjectDisposedException("EnfDualDatagramSource");
                if (_started) return;
                _udp.Start();
                try
                {
                    _tcp.Start();
                    _started = true;
                }
                catch
                {
                    // TcpStreamSource may have started one worker before a
                    // later thread-start failure; always retire both sides.
                    try { _tcp.Stop(); } catch (Exception) { }
                    _udp.Stop();
                    throw;
                }
            }
        }

        public void Stop()
        {
            lock (_handlerGate)
            {
                if (!_started) return;
                // Stop TCP first so it cannot reconnect while UDP drains.
                _tcp.Stop();
                _udp.Stop();
                _started = false;
            }
        }

        public void Dispose()
        {
            lock (_handlerGate)
            {
                if (_disposed) return;
                Stop();
                _disposed = true;
            }
            _udp.Dispose();
            _tcp.Dispose();
        }

        private void ForwardTcpHandlerFault(Exception ex, Action<byte[], int> handler,
                                           int sid, uint dseq, long receivedTicks)
        {
            if (_selectedTransport == EnfProtocol.StreamTransportTcp)
                ForwardHandlerFault(ex, handler, sid, dseq, receivedTicks);
        }

        private void ForwardTcpReceiveFailed(Exception ex)
        {
            // TCP reconnect attempts are expected while UDP is selected and
            // while a legacy board has not opened its TCP listener.
            if (_selectedTransport == EnfProtocol.StreamTransportTcp)
                ForwardReceiveFailed(ex);
        }

        private void ForwardHandlerFault(Exception ex, Action<byte[], int> handler,
                                        int sid, uint dseq, long receivedTicks)
        {
            Action<Exception, Action<byte[], int>, int, uint, long> snapshot = HandlerFault;
            if (snapshot == null) return;
            Delegate[] list = snapshot.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    ((Action<Exception, Action<byte[], int>, int, uint, long>)list[i])
                        (ex, handler, sid, dseq, receivedTicks);
                }
                catch (Exception) { }
            }
        }

        private void ForwardReceiveFailed(Exception ex)
        {
            Action<Exception> snapshot = ReceiveFailed;
            if (snapshot == null) return;
            Delegate[] list = snapshot.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try { ((Action<Exception>)list[i])(ex); }
                catch (Exception) { }
            }
        }

        private static long SaturatingAdd(long a, long b)
        {
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }
    }
}
