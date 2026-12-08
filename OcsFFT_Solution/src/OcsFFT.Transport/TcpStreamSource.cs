// =====================================================================
// ENF OcsFFT — Transport / TcpStreamSource.cs
// ---------------------------------------------------------------------------
// TCP peer for the ENF data plane. The board is the TCP server on port
// 50001 and the PC connects outbound to the configured board address. TCP
// is a byte stream, so each ENFS message is carried in a record prefixed by
// a two-byte little-endian payload length. Reads are reassembled before a
// complete ENFS packet is delivered to EnfDevice; one Read is never treated
// as one packet. A bounded dispatch FIFO applies TCP receive-window
// backpressure rather than dropping valid records when the parser is busy.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Length-prefix framing for TCP records that contain one ENFS
    /// payload. The prefix is not passed to EnfStreamParser.</summary>
    internal static class EnfTcpRecordFraming
    {
        internal const int PrefixBytes = 2;
        internal const int MaxRecordBytes = EnfProtocol.MaxEnfPacketBytes;

        internal static byte[] Encode(byte[] payload, int length)
        {
            if (payload == null) throw new ArgumentNullException("payload");
            if (length < 12 || length > MaxRecordBytes || length > payload.Length)
                throw new ArgumentOutOfRangeException("length", "TCP ENF record must contain 12..1472 ENFS bytes.");
            var record = new byte[PrefixBytes + length];
            record[0] = (byte)(length & 0xFF);
            record[1] = (byte)((length >> 8) & 0xFF);
            Buffer.BlockCopy(payload, 0, record, PrefixBytes, length);
            return record;
        }
    }

    /// <summary>Incremental TCP record decoder. Handles a split prefix, a
    /// split payload, and any number of coalesced records. The emitted buffer
    /// is reused after the callback returns.</summary>
    internal sealed class EnfTcpRecordDecoder
    {
        private readonly byte[] _prefix = new byte[EnfTcpRecordFraming.PrefixBytes];
        private readonly byte[] _payload = new byte[EnfTcpRecordFraming.MaxRecordBytes];
        private int _prefixCount;
        private int _payloadLength = -1;
        private int _payloadCount;

        internal void Feed(byte[] bytes, int offset, int count, Action<byte[], int> onRecord)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (onRecord == null) throw new ArgumentNullException("onRecord");
            if (offset < 0 || count < 0 || offset > bytes.Length - count)
                throw new ArgumentOutOfRangeException("offset");

            int end = offset + count;
            while (offset < end)
            {
                if (_payloadLength < 0)
                {
                    int take = Math.Min(EnfTcpRecordFraming.PrefixBytes - _prefixCount, end - offset);
                    Buffer.BlockCopy(bytes, offset, _prefix, _prefixCount, take);
                    offset += take;
                    _prefixCount += take;
                    if (_prefixCount != EnfTcpRecordFraming.PrefixBytes) continue;

                    _payloadLength = _prefix[0] | (_prefix[1] << 8);
                    if (_payloadLength < 12 || _payloadLength > EnfTcpRecordFraming.MaxRecordBytes)
                    {
                        Reset();
                        throw new InvalidDataException("TCP ENF record length is outside 12..1472 bytes.");
                    }
                    _payloadCount = 0;
                }

                int payloadTake = Math.Min(_payloadLength - _payloadCount, end - offset);
                Buffer.BlockCopy(bytes, offset, _payload, _payloadCount, payloadTake);
                offset += payloadTake;
                _payloadCount += payloadTake;
                if (_payloadCount == _payloadLength)
                {
                    int length = _payloadLength;
                    onRecord(_payload, length);
                    _prefixCount = 0;
                    _payloadLength = -1;
                    _payloadCount = 0;
                }
            }
        }

        private void Reset()
        {
            _prefixCount = 0;
            _payloadLength = -1;
            _payloadCount = 0;
        }
    }

    /// <summary>Production TCP ingress. It reconnects after a peer reset,
    /// decodes length-prefixed records, and dispatches them in order.</summary>
    public sealed class TcpStreamSource : IEnfDatagramSource, IEnfDatagramDiagnostics, IEnfRunIngressDiagnostics
    {
        private const int DefaultDispatchQueueCapacity = 4096;
        private const int ReceiveBufferSize = 64 * 1024;
        private const int ConnectTimeoutMs = 1000;
        private const int ReconnectDelayMs = 500;

        private readonly IPEndPoint _remote;
        private readonly int _dispatchQueueCapacity;
        private readonly object _lifecycleGate = new object();
        private readonly object _dispatchGate = new object();
        private readonly object _handlerGate = new object();
        private readonly ManualResetEvent _connected = new ManualResetEvent(false);
        private readonly ManualResetEvent _stopWait = new ManualResetEvent(false);

        private byte[][] _dispatchBuffers;
        private int[] _dispatchLengths;
        private int _dispatchHead;
        private int _dispatchTail;
        private int _dispatchCount; // includes the currently-dispatched record
        private bool _dispatchStopRequested;

        private Action<byte[], int> _handlers;
        private volatile Action<byte[], int>[] _handlerSnapshot = new Action<byte[], int>[0];
        // TCP ingress diagnostics (parity with the UDP run-ingress window).
        // TCP does not drop: a full dispatch queue blocks the receive loop
        // (the kernel's receive window closes), so instead of drop counters
        // we measure the queue's high water and the time producers spend
        // waiting for a free slot. Lifetime counters; START..STOP windows
        // are delta'd from them, like the UDP side.
        private long _receivedBytes;
        private long _queuedRecords;
        private long _dispatchedRecords;
        private long _queuedBytesInFlight;
        private int _dispatchQueueHighWatermark;
        private long _dispatchQueueHighWaterBytes;
        private long _enqueueWaitCount;
        private long _enqueueWaitTotalTicks;
        private volatile bool _runDiagnosticsActive;
        private long _runReceivedStart, _runBytesStart, _runMalformedStart;
        private long _runReceiveErrorsStart, _runWaitCountStart;
        private int _runQueueDepthStart;
        private int _runQueueHighWatermark;
        private long _runQueueHighWaterBytes;
        private long _runQueueWaitTotalTicks;
        private long _runQueueWaitMaxMicroseconds;
        private long _runCallbackCount, _runCallbackTicks, _runCallbackMaxTicks;
        private TcpClient _client;
        private Thread _receiveThread;
        private Thread _dispatchThread;
        private volatile bool _stopRequested;
        private bool _started;
        private bool _disposed;
        private int _receiveErrors;
        private int _malformedRecords;
        private long _receivedRecords;
        private long _handlerFaults;

        public event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
        public event Action<Exception> ReceiveFailed;

        public TcpStreamSource(string boardIp)
            : this(boardIp, EnfProtocol.TcpStreamPort, DefaultDispatchQueueCapacity)
        {
        }

        public TcpStreamSource(string boardIp, int port)
            : this(boardIp, port, DefaultDispatchQueueCapacity)
        {
        }

        internal TcpStreamSource(string boardIp, int port, int dispatchQueueCapacity)
        {
            if (string.IsNullOrWhiteSpace(boardIp)) throw new ArgumentException("A board IPv4 address is required.", "boardIp");
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException("port");
            if (dispatchQueueCapacity < 2) throw new ArgumentOutOfRangeException("dispatchQueueCapacity");
            IPAddress address;
            if (!IPAddress.TryParse(boardIp.Trim(), out address)
                || address.AddressFamily != AddressFamily.InterNetwork)
                throw new ArgumentException("TCP ENF stream needs an IPv4 board address.", "boardIp");
            _remote = new IPEndPoint(address, port);
            _dispatchQueueCapacity = dispatchQueueCapacity;
        }

        public event Action<byte[], int> DatagramReceived
        {
            add
            {
                lock (_handlerGate)
                {
                    _handlers += value;
                    RefreshHandlers();
                }
            }
            remove
            {
                lock (_handlerGate)
                {
                    _handlers -= value;
                    RefreshHandlers();
                }
            }
        }

        private void RefreshHandlers()
        {
            Delegate[] list = _handlers == null ? new Delegate[0] : _handlers.GetInvocationList();
            var snapshot = new Action<byte[], int>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (Action<byte[], int>)list[i];
            _handlerSnapshot = snapshot;
        }

        public int ReceiveErrors { get { return Volatile.Read(ref _receiveErrors); } }
        public long ForeignDatagrams { get { return 0; } }
        public int MalformedRecords { get { return Volatile.Read(ref _malformedRecords); } }
        public long ReceivedRecords { get { return Interlocked.Read(ref _receivedRecords); } }
        public long ReceivedBytes { get { return Interlocked.Read(ref _receivedBytes); } }
        public long QueuedRecords { get { return Interlocked.Read(ref _queuedRecords); } }
        public long DispatchedRecords { get { return Interlocked.Read(ref _dispatchedRecords); } }
        /// <summary>Lifetime high water of queued records (including the in-flight one).</summary>
        public int DispatchQueueHighWatermark { get { lock (_dispatchGate) return _dispatchQueueHighWatermark; } }
        /// <summary>Lifetime high water of queued+in-flight payload bytes.</summary>
        public long DispatchQueueHighWaterBytes { get { lock (_dispatchGate) return _dispatchQueueHighWaterBytes; } }
        /// <summary>Lifetime count of times the producer blocked on a full dispatch queue.</summary>
        public long EnqueueWaitCount { get { return Interlocked.Read(ref _enqueueWaitCount); } }
        /// <summary>Lifetime milliseconds the producer spent blocked on a full dispatch queue.</summary>
        public long EnqueueWaitTotalMs { get { return Interlocked.Read(ref _enqueueWaitTotalTicks) * 1000L / System.Diagnostics.Stopwatch.Frequency; } }
        public long HandlerFaults { get { return Interlocked.Read(ref _handlerFaults); } }
        internal int DispatchQueueDepth
        {
            get { lock (_dispatchGate) return _dispatchCount; }
        }
        public bool IsConnected { get { return _connected.WaitOne(0); } }

        /// <summary>Wait for the TCP handshake to complete after the selector
        /// ACK. Selection itself is confirmed on the prior transport, so an
        /// unsupported/legacy board fails before this wait begins.</summary>
        public bool WaitForConnected(int timeoutMs)
        {
            if (timeoutMs < -1) throw new ArgumentOutOfRangeException("timeoutMs");
            return _connected.WaitOne(timeoutMs);
        }

        /// <summary>Captures the per-run ingress baseline (mirrors the UDP run-window diagnostics).</summary>
        public void BeginAcquisitionDiagnostics()
        {
            lock (_dispatchGate)
            {
                if (_runDiagnosticsActive)
                    throw new InvalidOperationException("TCP acquisition diagnostics are already active.");
                _runReceivedStart = Interlocked.Read(ref _receivedRecords);
                _runBytesStart = Interlocked.Read(ref _receivedBytes);
                _runMalformedStart = Volatile.Read(ref _malformedRecords);
                _runReceiveErrorsStart = Volatile.Read(ref _receiveErrors);
                _runWaitCountStart = Interlocked.Read(ref _enqueueWaitCount);
                _runQueueDepthStart = _dispatchCount;
                _runQueueHighWatermark = _dispatchCount;
                _runQueueHighWaterBytes = _queuedBytesInFlight;
                _runQueueWaitTotalTicks = 0L;
                _runQueueWaitMaxMicroseconds = 0L;
                _runCallbackCount = 0L;
                _runCallbackTicks = 0L;
                _runCallbackMaxTicks = 0L;
                _runDiagnosticsActive = true;
            }
        }

        /// <summary>One line per run with the TCP ingress window; never claims drop accounting (TCP applies backpressure instead).</summary>
        public string EndAcquisitionDiagnostics(string phase)
        {
            lock (_dispatchGate)
            {
                if (!_runDiagnosticsActive) return null;
                _runDiagnosticsActive = false;
                long received = Interlocked.Read(ref _receivedRecords) - _runReceivedStart;
                long bytes = Interlocked.Read(ref _receivedBytes) - _runBytesStart;
                long malformed = Volatile.Read(ref _malformedRecords) - _runMalformedStart;
                long receiveErrors = Volatile.Read(ref _receiveErrors) - _runReceiveErrorsStart;
                long waitCount = Interlocked.Read(ref _enqueueWaitCount) - _runWaitCountStart;
                int queueDepthEnd = _dispatchCount;
                int queueHigh = _runQueueHighWatermark;
                long queueHighBytes = _runQueueHighWaterBytes;
                long waitTotalTicks = _runQueueWaitTotalTicks;
                long waitMaxMicros = _runQueueWaitMaxMicroseconds;
                long waitTotalMicros = waitTotalTicks * 1000000L / System.Diagnostics.Stopwatch.Frequency;
                long waitMeanMicros = waitCount > 0
                    ? waitTotalTicks * 1000000L / System.Diagnostics.Stopwatch.Frequency / waitCount
                    : 0L;
                long callbackCount = _runCallbackCount;
                long callbackTicks = _runCallbackTicks;
                long callbackAvgMicros = callbackCount > 0
                    ? callbackTicks / callbackCount * 1000000L / System.Diagnostics.Stopwatch.Frequency
                    : 0L;
                long callbackMaxMicros = _runCallbackMaxTicks * 1000000L / System.Diagnostics.Stopwatch.Frequency;
                string line = "TCP run ingress"
                    + (string.IsNullOrEmpty(phase) ? string.Empty : " (" + phase + ")")
                    + ": records=" + received.ToString(CultureInfo.InvariantCulture)
                    + " receiveBytes=" + bytes.ToString(CultureInfo.InvariantCulture)
                    + " malformed=" + malformed.ToString(CultureInfo.InvariantCulture)
                    + " rxErrors=" + receiveErrors.ToString(CultureInfo.InvariantCulture)
                    + " qdepthStart=" + _runQueueDepthStart.ToString(CultureInfo.InvariantCulture)
                    + " qdepthEnd=" + queueDepthEnd.ToString(CultureInfo.InvariantCulture)
                    + " qhigh=" + queueHigh.ToString(CultureInfo.InvariantCulture)
                    + "dg/" + queueHighBytes.ToString(CultureInfo.InvariantCulture) + "B"
                    + " qwaitCount=" + waitCount.ToString(CultureInfo.InvariantCulture)
                    + " qwaitTotal=" + waitTotalMicros.ToString(CultureInfo.InvariantCulture) + "us"
                    + " qwaitMean=" + waitMeanMicros.ToString(CultureInfo.InvariantCulture) + "us"
                    + " qwaitMax=" + waitMaxMicros.ToString(CultureInfo.InvariantCulture) + "us"
                    + " dispatch_cb_count=" + callbackCount.ToString(CultureInfo.InvariantCulture)
                    + " dispatch_cb_avg=" + callbackAvgMicros.ToString(CultureInfo.InvariantCulture) + "us"
                    + " dispatch_cb_max=" + callbackMaxMicros.ToString(CultureInfo.InvariantCulture) + "us"
                    + " (TCP applies backpressure via the receive window; there are no drop counters on this path)";
                return line;
            }
        }

        public void Start()
        {
            lock (_lifecycleGate)
            {
                if (_disposed) throw new ObjectDisposedException("TcpStreamSource");
                if (_started && !_stopRequested) return;
                if ((_receiveThread != null && _receiveThread.IsAlive)
                    || (_dispatchThread != null && _dispatchThread.IsAlive))
                    throw new InvalidOperationException("The previous TCP receive/dispatch worker has not exited.");

                AllocateDispatchQueue();
                _stopRequested = false;
                _dispatchStopRequested = false;
                _connected.Reset();
                _stopWait.Reset();
                _receiveErrors = 0;
                _malformedRecords = 0;
                _receivedRecords = 0;
                _receivedBytes = 0;
                _queuedRecords = 0;
                _dispatchedRecords = 0;
                _queuedBytesInFlight = 0L;
                _enqueueWaitCount = 0;
                _enqueueWaitTotalTicks = 0;
                _handlerFaults = 0;

                _dispatchThread = new Thread(DispatchLoop);
                _dispatchThread.IsBackground = true;
                _dispatchThread.Priority = ThreadPriority.AboveNormal;
                _dispatchThread.Name = "ENF stream dispatcher (TCP " + _remote.Port + ")";

                _receiveThread = new Thread(ReceiveLoop);
                _receiveThread.IsBackground = true;
                _receiveThread.Priority = ThreadPriority.Highest;
                _receiveThread.Name = "ENF stream receive (TCP " + _remote + ")";

                _started = true;
                _dispatchThread.Start();
                _receiveThread.Start();
            }
        }

        private void AllocateDispatchQueue()
        {
            var buffers = new byte[_dispatchQueueCapacity][];
            for (int i = 0; i < buffers.Length; i++)
                buffers[i] = new byte[EnfTcpRecordFraming.MaxRecordBytes];
            lock (_dispatchGate)
            {
                _dispatchBuffers = buffers;
                _dispatchLengths = new int[_dispatchQueueCapacity];
                _dispatchHead = 0;
                _dispatchTail = 0;
                _dispatchCount = 0;
                _dispatchStopRequested = false;
            }
        }

        private void ReceiveLoop()
        {
            try
            {
                while (!_stopRequested)
                {
                    TcpClient client = null;
                    bool connected = false;
                    try
                    {
                        client = new TcpClient(AddressFamily.InterNetwork);
                        client.NoDelay = true;
                        client.ReceiveBufferSize = 4 * 1024 * 1024;
                        ConnectWithTimeout(client);
                        lock (_lifecycleGate)
                        {
                            if (_stopRequested) break;
                            _client = client;
                        }
                        _connected.Set();
                        connected = true;
                        ReadRecords(client);
                    }
                    catch (OperationCanceledException)
                    {
                        // Shutdown unblocks a full dispatch queue; no wire fault.
                    }
                    catch (InvalidDataException ex)
                    {
                        Interlocked.Increment(ref _malformedRecords);
                        if (!_stopRequested && connected)
                        {
                            Interlocked.Increment(ref _receiveErrors);
                            RaiseReceiveFailed(ex);
                        }
                    }
                    catch (Exception ex)
                    {
                        // Refused connect attempts are normal while UDP is
                        // selected or when talking to a legacy board. Count
                        // only failures on an established TCP data path.
                        if (!_stopRequested && connected)
                        {
                            Interlocked.Increment(ref _receiveErrors);
                            RaiseReceiveFailed(ex);
                        }
                    }
                    finally
                    {
                        _connected.Reset();
                        lock (_lifecycleGate)
                        {
                            if (ReferenceEquals(_client, client)) _client = null;
                        }
                        if (client != null)
                        {
                            try { client.Close(); } catch (Exception) { }
                        }
                    }

                    if (!_stopRequested) _stopWait.WaitOne(ReconnectDelayMs);
                }
            }
            finally
            {
                lock (_dispatchGate)
                {
                    _dispatchStopRequested = true;
                    Monitor.PulseAll(_dispatchGate);
                }
            }
        }

        private void ConnectWithTimeout(TcpClient client)
        {
            IAsyncResult pending = client.BeginConnect(_remote.Address, _remote.Port, null, null);
            using (WaitHandle wait = pending.AsyncWaitHandle)
            {
                if (!wait.WaitOne(ConnectTimeoutMs))
                {
                    try { client.Close(); } catch (Exception) { }
                    throw new TimeoutException("TCP connect to " + _remote + " timed out.");
                }
            }
            client.EndConnect(pending);
        }

        private void ReadRecords(TcpClient client)
        {
            var readBuffer = new byte[ReceiveBufferSize];
            var decoder = new EnfTcpRecordDecoder();
            NetworkStream stream = client.GetStream();
            while (!_stopRequested)
            {
                int n = stream.Read(readBuffer, 0, readBuffer.Length);
                if (n == 0)
                {
                    if (!_stopRequested)
                        throw new EndOfStreamException("The board closed the TCP ENF stream.");
                    return;
                }
                decoder.Feed(readBuffer, 0, n, delegate(byte[] payload, int length)
                {
                    if (!EnqueueRecord(payload, length))
                        throw new OperationCanceledException("TCP stream dispatcher stopped.");
                });
            }
        }

        private bool EnqueueRecord(byte[] payload, int length)
        {
            lock (_dispatchGate)
            {
                long waitStart = 0L;
                bool waited = false;
                while (_dispatchCount >= _dispatchQueueCapacity
                    && !_dispatchStopRequested && !_stopRequested)
                {
                    if (!waited)
                    {
                        waited = true;
                        waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    }
                    Monitor.Wait(_dispatchGate);
                }
                if (waited)
                {
                    long waitTicks = System.Diagnostics.Stopwatch.GetTimestamp() - waitStart;
                    Interlocked.Increment(ref _enqueueWaitCount);
                    Interlocked.Add(ref _enqueueWaitTotalTicks, waitTicks);
                    if (_runDiagnosticsActive)
                    {
                        _runQueueWaitTotalTicks += waitTicks;
                        long waitMicros = waitTicks * 1000000L / System.Diagnostics.Stopwatch.Frequency;
                        if (waitMicros > _runQueueWaitMaxMicroseconds) _runQueueWaitMaxMicroseconds = waitMicros;
                    }
                }
                if (_dispatchStopRequested || _stopRequested) return false;

                int slot = _dispatchTail;
                Buffer.BlockCopy(payload, 0, _dispatchBuffers[slot], 0, length);
                _dispatchLengths[slot] = length;
                _dispatchTail = (_dispatchTail + 1) % _dispatchQueueCapacity;
                _dispatchCount++;
                _queuedBytesInFlight += length;
                Interlocked.Add(ref _receivedBytes, length);
                Interlocked.Increment(ref _receivedRecords);
                Interlocked.Increment(ref _queuedRecords);
                if (_dispatchCount > _dispatchQueueHighWatermark) _dispatchQueueHighWatermark = _dispatchCount;
                if (_queuedBytesInFlight > _dispatchQueueHighWaterBytes) _dispatchQueueHighWaterBytes = _queuedBytesInFlight;
                if (_dispatchCount > _runQueueHighWatermark) _runQueueHighWatermark = _dispatchCount;
                if (_queuedBytesInFlight > _runQueueHighWaterBytes) _runQueueHighWaterBytes = _queuedBytesInFlight;
                Monitor.PulseAll(_dispatchGate);
                return true;
            }
        }

        private void DispatchLoop()
        {
            while (true)
            {
                int slot;
                int length;
                Action<byte[], int>[] handlers;
                lock (_dispatchGate)
                {
                    while (_dispatchCount == 0 && !_dispatchStopRequested)
                        Monitor.Wait(_dispatchGate);
                    if (_dispatchCount == 0 && _dispatchStopRequested) return;
                    slot = _dispatchHead;
                    _dispatchHead = (_dispatchHead + 1) % _dispatchQueueCapacity;
                    length = _dispatchLengths[slot];
                    handlers = _handlerSnapshot;
                    // _dispatchCount includes this in-flight slot, so it
                    // cannot be overwritten until all callbacks return.
                }

                long localCallbackCount = 0L, localCallbackTicks = 0L, localCallbackMaxTicks = 0L;
                try
                {
                    byte[] buffer = _dispatchBuffers[slot];
                    for (int i = 0; i < handlers.Length; i++)
                    {
                        long cbStart = System.Diagnostics.Stopwatch.GetTimestamp();
                        try { handlers[i](buffer, length); }
                        catch (Exception ex)
                        {
                            Interlocked.Increment(ref _handlerFaults);
                            RaiseHandlerFault(ex, handlers[i], buffer, length);
                        }
                        finally
                        {
                            if (_runDiagnosticsActive)
                            {
                                long cbTicks = System.Diagnostics.Stopwatch.GetTimestamp() - cbStart;
                                localCallbackCount++;
                                localCallbackTicks += cbTicks;
                                if (cbTicks > localCallbackMaxTicks) localCallbackMaxTicks = cbTicks;
                            }
                        }
                    }
                }
                finally
                {
                    lock (_dispatchGate)
                    {
                        _dispatchCount--;
                        _queuedBytesInFlight -= length;
                        Interlocked.Increment(ref _dispatchedRecords);
                        if (localCallbackCount > 0)
                        {
                            _runCallbackCount += localCallbackCount;
                            _runCallbackTicks += localCallbackTicks;
                            if (localCallbackMaxTicks > _runCallbackMaxTicks) _runCallbackMaxTicks = localCallbackMaxTicks;
                        }
                        Monitor.PulseAll(_dispatchGate);
                    }
                }
            }
        }

        private void RaiseHandlerFault(Exception ex, Action<byte[], int> handler,
                                       byte[] buffer, int length)
        {
            Action<Exception, Action<byte[], int>, int, uint, long> snapshot = HandlerFault;
            if (snapshot == null) return;
            int sid = length > 5 ? buffer[5] : -1;
            uint dseq = length >= 12 ? EnfProtocol.ReadU32(buffer, 8) : 0u;
            long ticks = System.Diagnostics.Stopwatch.GetTimestamp();
            Delegate[] list = snapshot.GetInvocationList();
            for (int i = 0; i < list.Length; i++)
            {
                try
                {
                    ((Action<Exception, Action<byte[], int>, int, uint, long>)list[i])
                        (ex, handler, sid, dseq, ticks);
                }
                catch (Exception) { }
            }
        }

        private void RaiseReceiveFailed(Exception ex)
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

        public void Stop()
        {
            Thread receive;
            Thread dispatch;
            TcpClient client;
            lock (_lifecycleGate)
            {
                if (!_started && _receiveThread == null && _dispatchThread == null) return;
                _stopRequested = true;
                _stopWait.Set();
                client = _client;
                receive = _receiveThread;
                dispatch = _dispatchThread;
                lock (_dispatchGate)
                {
                    _dispatchStopRequested = true;
                    Monitor.PulseAll(_dispatchGate);
                }
            }
            if (client != null)
            {
                try { client.Close(); } catch (Exception) { }
            }
            _connected.Reset();
            if (receive != null && receive != Thread.CurrentThread && receive.IsAlive)
                receive.Join(2000);
            if (dispatch != null && dispatch != Thread.CurrentThread && dispatch.IsAlive)
                dispatch.Join(2000);

            lock (_lifecycleGate)
            {
                bool receiveAlive = _receiveThread != null && _receiveThread.IsAlive;
                bool dispatchAlive = _dispatchThread != null && _dispatchThread.IsAlive;
                if (!receiveAlive) _receiveThread = null;
                if (!dispatchAlive) _dispatchThread = null;
                _started = receiveAlive || dispatchAlive;
            }
        }

        public void Dispose()
        {
            lock (_lifecycleGate)
            {
                if (_disposed) return;
                _disposed = true;
            }
            Stop();
            _connected.Dispose();
            _stopWait.Dispose();
        }
    }
}
