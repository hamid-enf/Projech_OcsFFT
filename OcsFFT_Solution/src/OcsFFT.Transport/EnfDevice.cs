// =====================================================================
// ENF OcsFFT — Transport / EnfDevice.cs
// ---------------------------------------------------------------------------
// R248 (P1 UI, phase 2): the STM32H7 ENF board as an IAcquisitionDevice.
// R251: the 3-channel mapping — the R250 board (one ADC per channel,
//       CH1/CH2/CH3 = PA3/PA6/PF7) behind the same border. The request
//       selects any subset of the caps' channels; the mask is built from
//       it (the mask law); every data datagram becomes ONE lockstep
//       multi-channel DeviceFrame. The P1 single-channel law is retired.
//
// THE TWO PLANES (HW_PROTOCOLS 1/2, mirrored from the bench):
//   * COMMAND plane: serial (COM, 1 Mbaud), PC -> device ONLY. Commands
//     are ENF-CTL frames (EnfProtocol.BuildFrame); the device never puts
//     protocol bytes back on this wire (its DBG debug TEXT is ignored
//     here — the plane law; ENF's terminal may read it, the app does not).
//   * STREAM plane: UDP by default, or selected TCP (v1.3), device -> PC
//     application payload only. EVERYTHING arrives here: control responses
//     (CTL_RESPONSE chunks), sample data, stats and EOS. TCP records are
//     length-prefixed and decoded before the shared ENFS parser.
//
// So a command is: write the frame on serial, then wait for the matching
// CTL_RESPONSE chunk on the active stream path (cmd|0x80 + seq) — with
// resend retries, safe by the response-cache law (a re-received (CMD,SEQ)
// re-emits the same answer without re-executing). The bench's discipline is baked in:
//   * Open sends a BLIND STOP first (a leftover session from a dead app
//     must not poison this one — cache-safe, capable when idle);
//   * Close ALWAYS sends a blind STOP (the same law, the other edge);
//   * Configure verifies the echo by CHECKSUM AND VALUES (the stale-
//     cached-answer trap);
//   * datagram gaps are COUNTED (dseq accounting), never silent.
//
// Data path: the UDP reader copies pinned datagrams and the TCP reader
// reassembles length-prefixed ENFS records into bounded preallocated FIFOs.
// Each ingress has one ordered consumer feeding EnfStreamParser; parsed
// sample frames then enter the shared bounded output FIFO. One worker does
// conversion and consumer callbacks away from network readers. Frame and
// EOS order is preserved. The START prefix is replayed on the START caller's
// thread before Start returns; the parser never carries samples across ENFS packets.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Text;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Transport
{
    /// <summary>Where ENFS stream packets arrive. Production supports the
    /// selected UDP or TCP ingress; tests can use a direct fake-board source.</summary>
    public interface IEnfDatagramSource : IDisposable
    {
        void Start();
        void Stop();
        /// <summary>Stream receive-pump error count — transient socket errors
        /// the pump survived. 0 on a healthy path; command timeout diagnostics
        /// read it (nonzero with 0 ENFS packets means the pump errored, not
        /// that a malformed packet arrived).</summary>
        int ReceiveErrors { get; }
        /// <summary>UDP-only: packets from a sender other than the pinned
        /// board address, counted and named before drop. TCP has no foreign
        /// datagram counter.</summary>
        long ForeignDatagrams { get; }
        /// <summary>Legacy event name: fires on the source's own thread once
        /// per ENFS packet, in arrival order. R55 (S1-14): the payload is
        /// (buffer, length) — a REUSED receive buffer, valid ONLY during the
        /// handler (copy out anything you keep; the parser does).</summary>
        event Action<byte[], int> DatagramReceived;
    }

    /// <summary>Optional stream-source diagnostics. These counters describe
    /// callback failures, not packet or sample loss. The event's sid is -1
    /// when an ENFS header could not be recognized.</summary>
    public interface IEnfDatagramDiagnostics
    {
        long HandlerFaults { get; }
        event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
        event Action<Exception> ReceiveFailed;
    }

    /// <summary>Run-window ingress diagnostics shared by the UDP and TCP
    /// stream sources (parity: the same START..STOP discipline, each source
    /// prints its own receive-path line). The TCP implementation reports
    /// blocking backpressure, never queue refusals; the UDP implementation
    /// reports drops it was willing to make. A caller must not assume drop
    /// semantics from this interface alone.</summary>
    public interface IEnfRunIngressDiagnostics
    {
        void BeginAcquisitionDiagnostics();
        string EndAcquisitionDiagnostics(string phase);
    }

    internal static class EnfFaultCounters
    {
        internal static long Increment(ref long counter)
        {
            while (true)
            {
                long old = Interlocked.Read(ref counter);
                if (old == long.MaxValue) return old;
                if (Interlocked.CompareExchange(ref counter, old + 1, old) == old) return old + 1;
            }
        }
    }

    /// <summary>The UDP implementation of ENF stream ingress: bind
    /// 0.0.0.0:listenPort, receive-only (there is no application back-channel),
    /// and pin to the board's address (R86/S17d-01: a packet from anyone else
    /// is counted and dropped BEFORE the parser — never surfaced).</summary>
    public sealed class UdpDatagramSource : IEnfDatagramSource, IEnfDatagramDiagnostics, IEnfRunIngressDiagnostics
    {
        // R282-priority: Windows Multimedia Class Scheduler registration
        // for the UDP ReceiveLoop/DispatchLoop threads. "Pro Audio" is the
        // documented class for time-critical capture pipelines; it gives the
        // calling thread priority over ordinary applications in the same base
        // band, without elevated rights. Failure is silent by design —
        // scheduling must never break the transport. Lives HERE (not on
        // EnfDevice) because ReceiveLoop/DispatchLoop are this class's
        // threads, not EnfDevice's.
        [System.Runtime.InteropServices.DllImport("avrt.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, ExactSpelling = true)]
        private static extern uint AvSetMmThreadCharacteristics(string taskName, ref uint taskIndex);

        /// <summary>Best-effort MMCSS registration; call at thread start.
        /// Returns true when the thread was registered as Pro Audio.</summary>
        private static bool TryRegisterProAudioThread()
        {
            try
            {
                uint taskIndex = 0;
                uint handle = AvSetMmThreadCharacteristics("Pro Audio", ref taskIndex);
                return handle != 0;
            }
            catch
            {
                return false;   // avrt.dll unavailable or registration refused — never fatal
            }
        }

        // One producer (the socket reader), one consumer (the dispatcher).
        // The board contract caps every IPv4 UDP payload at 1472 bytes.
        // 4096 fixed slots therefore cost about 5.75 MiB and absorb roughly
        // half a second of the measured ~7.5 kdatagrams/s stream.
        private const int DefaultDispatchQueueCapacity = 4096;

        /// <summary>Report §4.4/A-3: the dispatch ring's explicit BYTE budget.
        /// The slot count remains the operative bound; the byte bound is the
        /// hard backstop (~6 MiB) and is counted separately when it fires.</summary>
        internal const int DefaultDispatchQueueBudgetBytes = 6 * 1024 * 1024;
        // Instance copy so small-budget configurations are testable.
        private int _dispatchQueueBudgetBytes = DefaultDispatchQueueBudgetBytes;

        private readonly int _listenPort;
        private readonly int _dispatchQueueCapacity;
        private UdpClient _client;
        private Thread _thread;
        private Thread _dispatchThread;

        // The receive buffer is owned exclusively by ReceiveLoop. The parser
        // never sees it: each accepted packet is copied into a preallocated
        // queue slot, whose bytes remain stable until every subscriber returns.
        private readonly byte[] _rxBuffer = new byte[65535 - 20 - 8];
        private System.Net.EndPoint _rxRemote =
            new IPEndPoint(IPAddress.Any, 0);
        private volatile bool _stopRequested;
        private readonly object _lifecycleGate = new object();

        private readonly object _dispatchGate = new object();
        private byte[][] _dispatchBuffers;
        private Action<byte[], int>[][] _dispatchHandlers;
        private int[] _dispatchLengths;
        private long[] _dispatchEnqueuedTicks;
        private int _dispatchHead;
        private int _dispatchTail;
        private int _dispatchCount;            // includes the in-flight head slot
        private int _dispatchQueuedBytes;      // includes the in-flight head slot
        private int _dispatchQueueHighWatermark;
        private int _dispatchQueueHighWaterBytes;
        private bool _dispatchStopRequested;

        /// <summary>R613: the UDP receive buffer the OS actually granted, in
        /// bytes, read back after the request. 0 = not started, -1 = the
        /// read-back itself failed.</summary>
        public int ReceiveBufferBytes { get { return _receiveBufferBytes; } }
        private int _receiveBufferBytes;

        private bool _started;
        private int _receiveErrors;
        private int _consecutiveReceiveFaults;
        private long _handlerFaults;
        private long _diagnosticHandlerFaults;
        private long _foreignDatagrams;
        private long _receivedDatagrams;
        private long _receivedBytes;
        private long _pinnedDatagrams;
        private long _queuedDatagrams;
        private long _dispatchedDatagrams;
        private long _queueDroppedDatagrams;
        private long _queueDroppedBytes;
        // Report §4.4/A-3: the two budget-class drops, split out so a full
        // slot ring is never confused with an exhausted byte budget or a
        // head datagram that outlived its time budget (0 = time budget off).
        private long _dispatchByteBudgetDrops;
        private long _dispatchTimeBudgetDrops;
        // 0 = disabled (measured only). Set &gt; 0 to drop stale head datagrams
        // at dispatch instead of delivering them late to the parser.
        private int _maxDispatchWaitMilliseconds;   // guarded by Volatile.Read/Write (Volatile.Read on a volatile field is CS0420)
        private long _oversizeDatagrams;
        private long _queueWaitTotalTicks;
        private long _queueWaitSamples;
        private long _queueWaitMaxMicroseconds;

        // Per-Run ingress diagnostics. All fields below, except the monotonic
        // baselines, are protected by _dispatchGate. Lifetime counters remain
        // intact; these fields bracket one START..STOP epoch.
        private bool _runDiagnosticsActive;
        private long _runReceivedStart, _runBytesStart, _runPinnedStart;
        private long _runQueuedStart, _runDispatchedStart;
        private long _runQueueDroppedStart, _runQueueDroppedBytesStart;
        private long _runOversizeStart, _runForeignStart;
        private int _runReceiveErrorsStart, _runQueueDepthStart;
        private int _runQueueHighWatermark, _runQueueHighWaterBytes;
        private long _runQueueWaitTotalTicks, _runQueueWaitSamples;
        private long _runQueueWaitMaxMicroseconds;
        // Per-run time spent invoking the ordered datagram subscribers.
        private long _runDispatchCallbackCount;
        private long _runDispatchCallbackTicks;
        private long _runDispatchCallbackMaxTicks;

        private readonly object _datagramHandlerGate = new object();
        private Action<byte[], int> _datagramHandlers;
        private volatile Action<byte[], int>[] _datagramHandlerSnapshot = new Action<byte[], int>[0];

        // Build the immutable invocation list only when subscriptions change,
        // never for each packet. Each subscriber receives the slot buffer only
        // for the duration of this callback; the slot is not reused until all
        // subscribers have returned.
        public event Action<byte[], int> DatagramReceived
        {
            add { lock (_datagramHandlerGate) { _datagramHandlers += value; RefreshHandlers(); } }
            remove { lock (_datagramHandlerGate) { _datagramHandlers -= value; RefreshHandlers(); } }
        }

        private void RefreshHandlers()
        {
            Delegate[] list = _datagramHandlers == null ? new Delegate[0] : _datagramHandlers.GetInvocationList();
            var snapshot = new Action<byte[], int>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (Action<byte[], int>)list[i];
            _datagramHandlerSnapshot = snapshot;
        }

        /// <summary>Callback exceptions since this source instance was created;
        /// long.MaxValue is a lower bound. This is not a loss count.</summary>
        public long HandlerFaults { get { return Interlocked.Read(ref _handlerFaults); } }

        public long DiagnosticHandlerFaults { get { return Interlocked.Read(ref _diagnosticHandlerFaults); } }
        public event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
        public event Action<Exception> ReceiveFailed;

        /// <summary>Transient receive errors the pump survived.</summary>
        public int ReceiveErrors { get { return Volatile.Read(ref _receiveErrors); } }

        /// <summary>Datagrams read from the socket, including foreign senders.</summary>
        public long ReceivedDatagrams { get { return Interlocked.Read(ref _receivedDatagrams); } }

        /// <summary>UDP payload bytes read from the socket, including foreign senders.</summary>
        public long ReceivedBytes { get { return Interlocked.Read(ref _receivedBytes); } }

        /// <summary>Datagrams received from the pinned board address.</summary>
        public long PinnedDatagrams { get { return Interlocked.Read(ref _pinnedDatagrams); } }

        /// <summary>Datagrams copied into the dispatch queue.</summary>
        public long QueuedDatagrams { get { return Interlocked.Read(ref _queuedDatagrams); } }

        /// <summary>Datagrams whose callbacks completed on the dispatch worker.</summary>
        public long DispatchedDatagrams { get { return Interlocked.Read(ref _dispatchedDatagrams); } }

        /// <summary>Board datagrams rejected because the bounded dispatch queue was full,
        /// shutdown had begun, or the packet exceeded the ENF MTU contract.</summary>
        public long QueueDroppedDatagrams { get { return Interlocked.Read(ref _queueDroppedDatagrams); } }

        public long QueueDroppedBytes { get { return Interlocked.Read(ref _queueDroppedBytes); } }

        /// <summary>Packets from the pinned address that violated the firmware's
        /// ENF_MTU_PAYLOAD=1472 contract.</summary>
        public long OversizeDatagrams { get { return Interlocked.Read(ref _oversizeDatagrams); } }

        public int DispatchQueueDepth
        {
            get { lock (_dispatchGate) { return _dispatchCount; } }
        }

        public int DispatchQueueHighWatermark
        {
            get { lock (_dispatchGate) { return _dispatchQueueHighWatermark; } }
        }

        public int DispatchQueueHighWaterBytes
        {
            get { lock (_dispatchGate) { return _dispatchQueueHighWaterBytes; } }
        }

        public long DispatchQueueWaitMaxMicroseconds
        {
            get { return Interlocked.Read(ref _queueWaitMaxMicroseconds); }
        }

        public long DispatchQueueWaitMeanMicroseconds
        {
            get
            {
                long samples = Interlocked.Read(ref _queueWaitSamples);
                long ticks = Interlocked.Read(ref _queueWaitTotalTicks);
                if (samples <= 0 || ticks <= 0) return 0;
                return (long)((ticks * 1000000.0 / System.Diagnostics.Stopwatch.Frequency) / samples);
            }
        }

        /// <summary>Report §4.4/A-3: pinned datagrams dropped because the ring's BYTE budget was exhausted (never delivered). A subset of QueueDroppedDatagrams.</summary>
        public long DispatchByteBudgetDrops { get { return Interlocked.Read(ref _dispatchByteBudgetDrops); } }

        /// <summary>Report §4.4/A-3: head datagrams dropped at dispatch because they outlived MaxDispatchWaitMilliseconds. 0 when the time budget is disabled (the default).</summary>
        public long DispatchTimeBudgetDrops { get { return Interlocked.Read(ref _dispatchTimeBudgetDrops); } }

        public int DispatchQueueBudgetBytes { get { return Volatile.Read(ref _dispatchQueueBudgetBytes); } }

        /// <summary>0 (default) = time budget disabled, wait time still measured. When &gt; 0, a head datagram whose queue wait exceeds this is dropped WITHOUT invoking parsers (counted in DispatchTimeBudgetDrops); the run observes the loss as marked gaps.</summary>
        public int MaxDispatchWaitMilliseconds
        {
            get { return Volatile.Read(ref _maxDispatchWaitMilliseconds); }
            set { Volatile.Write(ref _maxDispatchWaitMilliseconds, value < 0 ? 0 : value); }
        }

        /// <summary>Open a fresh START..STOP diagnostic window without
        /// resetting lifetime counters. Call immediately before sending START.</summary>
        public void BeginAcquisitionDiagnostics()
        {
            lock (_dispatchGate)
            {
                if (_runDiagnosticsActive)
                    throw new InvalidOperationException("UDP acquisition diagnostics are already active.");

                _runReceivedStart = Interlocked.Read(ref _receivedDatagrams);
                _runBytesStart = Interlocked.Read(ref _receivedBytes);
                _runPinnedStart = Interlocked.Read(ref _pinnedDatagrams);
                _runQueuedStart = Interlocked.Read(ref _queuedDatagrams);
                _runDispatchedStart = Interlocked.Read(ref _dispatchedDatagrams);
                _runQueueDroppedStart = Interlocked.Read(ref _queueDroppedDatagrams);
                _runQueueDroppedBytesStart = Interlocked.Read(ref _queueDroppedBytes);
                _runOversizeStart = Interlocked.Read(ref _oversizeDatagrams);
                _runForeignStart = Interlocked.Read(ref _foreignDatagrams);
                _runReceiveErrorsStart = Volatile.Read(ref _receiveErrors);

                _runQueueDepthStart = _dispatchCount;
                _runQueueHighWatermark = _dispatchCount;
                _runQueueHighWaterBytes = _dispatchQueuedBytes;
                _runQueueWaitTotalTicks = 0;
                _runQueueWaitSamples = 0;
                _runQueueWaitMaxMicroseconds = 0;
                _runDispatchCallbackCount = 0;
                _runDispatchCallbackTicks = 0;
                _runDispatchCallbackMaxTicks = 0;
                _runDiagnosticsActive = true;
            }
        }

        /// <summary>Close the current START..STOP diagnostic window and return
        /// one immutable line. qdrop means a pinned board packet was read from
        /// the socket but rejected before the parser; qdepth includes the
        /// callback currently in flight.</summary>
        public string EndAcquisitionDiagnostics(string reason)
        {
            lock (_dispatchGate)
            {
                if (!_runDiagnosticsActive) return null;
                _runDiagnosticsActive = false;

                long received = Interlocked.Read(ref _receivedDatagrams);
                long bytes = Interlocked.Read(ref _receivedBytes);
                long pinned = Interlocked.Read(ref _pinnedDatagrams);
                long queued = Interlocked.Read(ref _queuedDatagrams);
                long dispatched = Interlocked.Read(ref _dispatchedDatagrams);
                long dropped = Interlocked.Read(ref _queueDroppedDatagrams);
                long droppedBytes = Interlocked.Read(ref _queueDroppedBytes);
                long oversize = Interlocked.Read(ref _oversizeDatagrams);
                long foreign = Interlocked.Read(ref _foreignDatagrams);
                int receiveErrors = Volatile.Read(ref _receiveErrors);

                long waitMeanUs = _runQueueWaitSamples > 0 && _runQueueWaitTotalTicks > 0
                    ? (long)((_runQueueWaitTotalTicks * 1000000.0
                        / System.Diagnostics.Stopwatch.Frequency) / _runQueueWaitSamples)
                    : 0;

                return "UDP run ingress — " + (reason ?? "end")
                    + " qcap=" + _dispatchQueueCapacity
                    + " rcvbuf=" + ReceiveBufferBytes + " B"
                    + " rx=" + RunCounterDelta(received, _runReceivedStart) + "dg/"
                    + RunCounterDelta(bytes, _runBytesStart) + "B"
                    + " pinned=" + RunCounterDelta(pinned, _runPinnedStart)
                    + " foreign=" + RunCounterDelta(foreign, _runForeignStart)
                    + " queued=" + RunCounterDelta(queued, _runQueuedStart)
                    + " dispatched=" + RunCounterDelta(dispatched, _runDispatchedStart)
                    + " qdrop=" + RunCounterDelta(dropped, _runQueueDroppedStart) + "dg/"
                    + RunCounterDelta(droppedBytes, _runQueueDroppedBytesStart) + "B"
                    + " oversize=" + RunCounterDelta(oversize, _runOversizeStart)
                    + " rxerr=" + Math.Max(0, receiveErrors - _runReceiveErrorsStart)
                    + " qdepth=" + _runQueueDepthStart + "->" + _dispatchCount
                    + " qhigh=" + _runQueueHighWatermark + "dg/"
                    + _runQueueHighWaterBytes + "B"
                    + " qwait=max" + _runQueueWaitMaxMicroseconds
                    + "us/mean" + waitMeanUs + "us"
                    + " byteBudgetDrops=" + Interlocked.Read(ref _dispatchByteBudgetDrops)
                    + " timeBudgetDrops=" + Interlocked.Read(ref _dispatchTimeBudgetDrops)
                    + " dispatch_cb=" + _runDispatchCallbackCount
                    + "/mean" + (_runDispatchCallbackCount > 0
                        ? TicksToMicroseconds(_runDispatchCallbackTicks / _runDispatchCallbackCount) : 0)
                    + "us/max" + TicksToMicroseconds(_runDispatchCallbackMaxTicks)
                    + "us/total" + TicksToMilliseconds(_runDispatchCallbackTicks) + "ms";
            }
        }

        private static long TicksToMicroseconds(long ticks)
        {
            return ticks <= 0 ? 0L : (long)(ticks * 1000000.0
                / System.Diagnostics.Stopwatch.Frequency);
        }

        private static long TicksToMilliseconds(long ticks)
        {
            return ticks <= 0 ? 0L : (long)(ticks * 1000.0
                / System.Diagnostics.Stopwatch.Frequency);
        }

        private static long RunCounterDelta(long value, long baseline)
        {
            return value >= baseline ? value - baseline : 0;
        }

        /// <summary>R86: how many datagrams arrived from a sender that is not
        /// the pinned board. Foreign traffic is counted and never reaches parser.</summary>
        public long ForeignDatagrams { get { return Interlocked.Read(ref _foreignDatagrams); } }

        /// <summary>The board's IPv4 source-address pin.</summary>
        private readonly IPAddress _pinAddress;

        public UdpDatagramSource(int listenPort, string sourceIp)
            : this(listenPort, sourceIp, DefaultDispatchQueueCapacity)
        {
        }

        // Small queue capacities are exposed only to this assembly's tests so
        // queue-full accounting can be exercised without thousands of packets.
        internal UdpDatagramSource(int listenPort, string sourceIp, int dispatchQueueCapacity)
            : this(listenPort, sourceIp, dispatchQueueCapacity, DefaultDispatchQueueBudgetBytes)
        {
        }

        internal UdpDatagramSource(int listenPort, string sourceIp, int dispatchQueueCapacity, int dispatchQueueBudgetBytes)
        {
            if (dispatchQueueCapacity < 2)
                throw new ArgumentOutOfRangeException("dispatchQueueCapacity", "Dispatch queue capacity must be at least two.");
            if (dispatchQueueBudgetBytes < 1)
                throw new ArgumentOutOfRangeException("dispatchQueueBudgetBytes", "The byte budget must be positive.");
            _listenPort = listenPort;
            _dispatchQueueCapacity = dispatchQueueCapacity;
            _dispatchQueueBudgetBytes = dispatchQueueBudgetBytes;
            if (string.IsNullOrEmpty(sourceIp))
            {
                throw new ArgumentNullException("sourceIp",
                    "The stream source needs the board's address — an unpinned listener is an open door (fail-closed).");
            }
            IPAddress pin;
            if (!IPAddress.TryParse(sourceIp.Trim(), out pin)
                || pin.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new ArgumentException("The stream pin must be the board's IPv4 address, got '" + sourceIp + "'.");
            }
            _pinAddress = pin;
        }

        private void AllocateDispatchQueue()
        {
            var buffers = new byte[_dispatchQueueCapacity][];
            for (int i = 0; i < buffers.Length; i++)
                buffers[i] = new byte[EnfProtocol.MaxUdpDatagramBytes];

            lock (_dispatchGate)
            {
                _dispatchBuffers = buffers;
                _dispatchHandlers = new Action<byte[], int>[_dispatchQueueCapacity][];
                _dispatchLengths = new int[_dispatchQueueCapacity];
                _dispatchEnqueuedTicks = new long[_dispatchQueueCapacity];
                _dispatchHead = 0;
                _dispatchTail = 0;
                _dispatchCount = 0;
                _dispatchQueuedBytes = 0;
                _dispatchQueueHighWatermark = 0;
                _dispatchQueueHighWaterBytes = 0;
                _dispatchStopRequested = false;
            }
        }

        public void Start()
        {
            lock (_lifecycleGate)
            {
                if (_started) return;
                // Never overlap an old receive or dispatch worker. A callback
                // may still own a queue slot after a bounded Stop join.
                if ((_thread != null && _thread.IsAlive)
                    || (_dispatchThread != null && _dispatchThread.IsAlive))
                    throw new InvalidOperationException("The previous UDP receive/dispatch worker has not exited; retry after it finishes.");

                _receiveBufferBytes = 0;
                UdpClient client = null;
                bool dispatchStarted = false;
                try
                {
                    AllocateDispatchQueue();
                    client = new UdpClient(new IPEndPoint(IPAddress.Any, _listenPort));
                    try
                    {
                        client.Client.ReceiveBufferSize = 32 * 1024 * 1024;
                    }
                    catch (Exception)
                    {
                        try { client.Client.ReceiveBufferSize = 16 * 1024 * 1024; }
                        catch (Exception) { }
                    }
                    try { _receiveBufferBytes = client.Client.ReceiveBufferSize; }
                    catch (Exception) { _receiveBufferBytes = -1; }
                    try
                    {
                        client.Client.IOControl(unchecked((int)0x9800000C),
                            new byte[] { 0, 0, 0, 0 }, null); // SIO_UDP_CONNRESET = FALSE
                    }
                    catch (Exception) { }

                    _client = client;
                    _stopRequested = false;
                    _consecutiveReceiveFaults = 0;

                    _dispatchThread = new Thread(DispatchLoop);
                    _dispatchThread.IsBackground = true;
                    // Parser stays AboveNormal so transient background/GC activity does
                    // not back up the staging ring, while ReceiveLoop stays Highest.
                    _dispatchThread.Priority = ThreadPriority.AboveNormal;
                    _dispatchThread.Name = "ENF stream dispatcher (UDP " + _listenPort + ")";
                    _dispatchThread.Start();
                    dispatchStarted = true;

                    _thread = new Thread(ReceiveLoop);
                    _thread.IsBackground = true;
                    // Socket ingress stays at Highest priority and performs only
                    // sender validation plus one bounded buffer copy.
                    _thread.Priority = ThreadPriority.Highest;
                    _thread.Name = "ENF stream receive (UDP " + _listenPort + ")";
                    _thread.Start();
                    _started = true;
                }
                catch
                {
                    _stopRequested = true;
                    if (client != null) { try { client.Close(); } catch (Exception) { } }
                    if (dispatchStarted) RequestDispatchStop();
                    if (_dispatchThread != null && _dispatchThread.IsAlive
                        && _dispatchThread != Thread.CurrentThread)
                        _dispatchThread.Join(1000);
                    _client = null;
                    throw;
                }
            }
        }

        public void Stop()
        {
            UdpClient client;
            Thread receiveThread;
            Thread dispatchThread;
            bool wasStarted;
            lock (_lifecycleGate)
            {
                receiveThread = _thread;
                dispatchThread = _dispatchThread;
                wasStarted = _started;
                if (!wasStarted
                    && (receiveThread == null || !receiveThread.IsAlive)
                    && (dispatchThread == null || !dispatchThread.IsAlive))
                    return;
                _stopRequested = true;
                _started = false;
                client = _client;
            }

            if (client != null) { try { client.Close(); } catch (Exception) { } }

            // ReceiveLoop signals the dispatcher only after its final possible
            // enqueue. The dispatcher then drains the retained FIFO before exit.
            bool callerIsReceiveWorker = receiveThread == Thread.CurrentThread;
            bool callerIsDispatchWorker = dispatchThread == Thread.CurrentThread;
            if (receiveThread != null && receiveThread.IsAlive && !callerIsReceiveWorker)
                receiveThread.Join(1500);

            if (receiveThread == null || !receiveThread.IsAlive)
                RequestDispatchStop();

            // A receive-worker callback can request shutdown on a fatal socket
            // error. It must return to its finally block before a dispatcher
            // can be asked to exit; never make the producer wait for consumer.
            if (dispatchThread != null && dispatchThread.IsAlive
                && !callerIsDispatchWorker && !callerIsReceiveWorker)
                dispatchThread.Join(2000);

            if (receiveThread == null || !receiveThread.IsAlive)
            {
                lock (_lifecycleGate)
                {
                    if (object.ReferenceEquals(_thread, receiveThread))
                        _client = null;
                }
            }

            if (wasStarted)
            {
                int depth = DispatchQueueDepth;
                string line = "UDP ingress lifetime — qcap=" + _dispatchQueueCapacity
                    + " dg rcvbuf=" + ReceiveBufferBytes
                    + " B rx=" + ReceivedDatagrams + " dg/" + ReceivedBytes + " B"
                    + " pinned=" + PinnedDatagrams
                    + " queued=" + QueuedDatagrams
                    + " dispatched=" + DispatchedDatagrams
                    + " qdrop=" + QueueDroppedDatagrams + " dg/" + QueueDroppedBytes + " B"
                    + " oversize=" + OversizeDatagrams
                    + " rxerr=" + ReceiveErrors
                    + " qdepth=" + depth
                    + " qhigh=" + DispatchQueueHighWatermark + " dg/"
                    + DispatchQueueHighWaterBytes + " B"
                    + " qwait=max " + DispatchQueueWaitMaxMicroseconds
                    + " us/mean " + DispatchQueueWaitMeanMicroseconds + " us"
                    + " byteBudgetDrops=" + DispatchByteBudgetDrops
                    + " timeBudgetDrops=" + DispatchTimeBudgetDrops;
                if (depth != 0) Enf.OcsFFT.Core.Log.Warn(line + " — dispatcher still has pending data");
                else Enf.OcsFFT.Core.Log.Info(line);
            }
        }

        public void Dispose() { Stop(); }

        private void RequestDispatchStop()
        {
            lock (_dispatchGate)
            {
                _dispatchStopRequested = true;
                Monitor.PulseAll(_dispatchGate);
            }
        }

        private bool HandleReceiveFailure(Exception ex)
        {
            if (_stopRequested) return false;
            int prev = Volatile.Read(ref _receiveErrors);
            if (prev < int.MaxValue) Interlocked.Increment(ref _receiveErrors);
            if (_consecutiveReceiveFaults < 100) _consecutiveReceiveFaults++;
            if (_consecutiveReceiveFaults >= 100)
            {
                Enf.OcsFFT.Core.Log.Error("UDP receive pump stopped after 100 consecutive errors", ex);
                var failed = ReceiveFailed;
                if (failed != null)
                {
                    foreach (Action<Exception> observer in failed.GetInvocationList())
                    {
                        try { observer(ex); }
                        catch (Exception observerError) { NoteDiagnosticObserverFault("receive failure", observerError); }
                    }
                }
                return false;
            }
            Thread.Sleep(10);
            return !_stopRequested;
        }

        private void NoteHandlerFault(Exception ex, Action<byte[], int> handler,
                                      byte[] packet, int length)
        {
            long faults = EnfFaultCounters.Increment(ref _handlerFaults);
            int sid = -1; uint dseq = 0;
            if (packet != null && length >= 12 && length <= packet.Length
                && packet[0] == 0x45 && packet[1] == 0x4e
                && packet[2] == 0x46 && packet[3] == 0x53)
            {
                sid = packet[5];
                dseq = EnfProtocol.ReadU32(packet, 8);
            }
            if (faults == 1 || (faults != long.MaxValue && faults % 1000 == 0))
                Enf.OcsFFT.Core.Log.Error("UDP handler fault #" + faults
                    + (sid < 0 ? "; dseq unavailable" : "; sid=" + sid + " dseq=" + dseq), ex);
            var diagnostic = HandlerFault;
            if (diagnostic != null)
            {
                foreach (Action<Exception, Action<byte[], int>, int, uint, long> observer in diagnostic.GetInvocationList())
                {
                    try { observer(ex, handler, sid, dseq, faults); }
                    catch (Exception observerError) { NoteDiagnosticObserverFault("handler failure", observerError); }
                }
            }
        }

        private void NoteDiagnosticObserverFault(string kind, Exception ex)
        {
            long count = EnfFaultCounters.Increment(ref _diagnosticHandlerFaults);
            if (count == 1 || (count != long.MaxValue && count % 1000 == 0))
                Enf.OcsFFT.Core.Log.Error("UDP " + kind + " diagnostic observer fault #" + count, ex);
        }

        private bool TryEnqueueDatagram(byte[] packet, int length)
        {
            if (length <= 0) return true;
            if (length > EnfProtocol.MaxUdpDatagramBytes)
            {
                Interlocked.Increment(ref _oversizeDatagrams);
                return false;
            }

            lock (_dispatchGate)
            {
                if (_dispatchStopRequested || _dispatchCount >= _dispatchQueueCapacity)
                    return false;
                if (_dispatchQueuedBytes + length > _dispatchQueueBudgetBytes)
                {
                    Interlocked.Increment(ref _dispatchByteBudgetDrops);
                    return false;
                }

                int slot = _dispatchTail;
                Buffer.BlockCopy(packet, 0, _dispatchBuffers[slot], 0, length);
                // Capture the immutable invocation list at ingress, just as
                // the old synchronous event path did. Subscription changes
                // cannot retarget packets already waiting in the FIFO.
                _dispatchHandlers[slot] = _datagramHandlerSnapshot;
                _dispatchLengths[slot] = length;
                _dispatchEnqueuedTicks[slot] = System.Diagnostics.Stopwatch.GetTimestamp();
                _dispatchTail = (slot + 1) % _dispatchQueueCapacity;
                _dispatchCount++;
                _dispatchQueuedBytes += length;
                if (_dispatchCount > _dispatchQueueHighWatermark)
                    _dispatchQueueHighWatermark = _dispatchCount;
                if (_dispatchQueuedBytes > _dispatchQueueHighWaterBytes)
                    _dispatchQueueHighWaterBytes = _dispatchQueuedBytes;
                if (_runDiagnosticsActive)
                {
                    if (_dispatchCount > _runQueueHighWatermark)
                        _runQueueHighWatermark = _dispatchCount;
                    if (_dispatchQueuedBytes > _runQueueHighWaterBytes)
                        _runQueueHighWaterBytes = _dispatchQueuedBytes;
                }
                Interlocked.Increment(ref _queuedDatagrams);
                Monitor.Pulse(_dispatchGate);
                return true;
            }
        }

        private void NoteQueueDrop(int length)
        {
            long dropped = Interlocked.Increment(ref _queueDroppedDatagrams);
            if (length > 0) Interlocked.Add(ref _queueDroppedBytes, length);
            if (dropped == 1 || (dropped != long.MaxValue && dropped % 1000 == 0))
            {
                Enf.OcsFFT.Core.Log.Warn("UDP dispatch ingress rejected packets — dropped "
                    + dropped + " pinned datagram(s); queue depth=" + DispatchQueueDepth
                    + ", this packet=" + length + " B");
            }
        }

        private static void UpdateMaximum(ref long target, long value)
        {
            long old = Interlocked.Read(ref target);
            while (value > old)
            {
                long seen = Interlocked.CompareExchange(ref target, value, old);
                if (seen == old) return;
                old = seen;
            }
        }

        private void DispatchLoop()
        {
            TryRegisterProAudioThread();   // R282-priority: time-critical capture thread
            try
            {
                while (true)
                {
                    int slot;
                    int length;
                    long enqueuedTicks;
                    long waitTicks;
                    long waitUs;
                    bool expired = false;
                    lock (_dispatchGate)
                    {
                        while (_dispatchCount == 0 && !_dispatchStopRequested)
                            Monitor.Wait(_dispatchGate);
                        if (_dispatchCount == 0 && _dispatchStopRequested)
                            break;

                        // Keep the head slot occupied until all callbacks have
                        // returned. The producer cannot wrap and overwrite this
                        // packet while the parser is still reading it.
                        slot = _dispatchHead;
                        length = _dispatchLengths[slot];
                        enqueuedTicks = _dispatchEnqueuedTicks[slot];
                        long now = System.Diagnostics.Stopwatch.GetTimestamp();
                        waitTicks = now >= enqueuedTicks ? now - enqueuedTicks : 0;
                        waitUs = (long)(waitTicks * 1000000.0
                            / System.Diagnostics.Stopwatch.Frequency);
                        if (_runDiagnosticsActive)
                        {
                            _runQueueWaitTotalTicks = _runQueueWaitTotalTicks > long.MaxValue - waitTicks
                                ? long.MaxValue : _runQueueWaitTotalTicks + waitTicks;
                            if (_runQueueWaitSamples < long.MaxValue) _runQueueWaitSamples++;
                            if (waitUs > _runQueueWaitMaxMicroseconds)
                                _runQueueWaitMaxMicroseconds = waitUs;
                        }
                        int maxWaitMs = Volatile.Read(ref _maxDispatchWaitMilliseconds);
                        expired = maxWaitMs > 0 && waitUs > (long)maxWaitMs * 1000L;
                        if (expired) Interlocked.Increment(ref _dispatchTimeBudgetDrops);
                    }

                    Interlocked.Add(ref _queueWaitTotalTicks, waitTicks);
                    EnfFaultCounters.Increment(ref _queueWaitSamples);
                    UpdateMaximum(ref _queueWaitMaxMicroseconds, waitUs);

                    byte[] packet = _dispatchBuffers[slot];
                    Action<byte[], int>[] handlers = _dispatchHandlers[slot];
                    long dispatchCallbackStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                    long dispatchCallbackElapsedTicks = 0L;
                    if (!expired)
                    {
                        for (int i = 0; i < handlers.Length; i++)
                        {
                            try { handlers[i](packet, length); }
                            catch (Exception ex) { NoteHandlerFault(ex, handlers[i], packet, length); }
                        }
                        dispatchCallbackElapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                            - dispatchCallbackStartTicks;
                        Interlocked.Increment(ref _dispatchedDatagrams);
                    }

                    lock (_dispatchGate)
                    {
                        if (_runDiagnosticsActive && !expired)
                        {
                            _runDispatchCallbackCount++;
                            _runDispatchCallbackTicks += dispatchCallbackElapsedTicks;
                            if (dispatchCallbackElapsedTicks > _runDispatchCallbackMaxTicks)
                                _runDispatchCallbackMaxTicks = dispatchCallbackElapsedTicks;
                        }
                        _dispatchLengths[slot] = 0;
                        _dispatchHandlers[slot] = null;
                        _dispatchEnqueuedTicks[slot] = 0;
                        _dispatchQueuedBytes -= length;
                        _dispatchHead = (_dispatchHead + 1) % _dispatchQueueCapacity;
                        _dispatchCount--;
                        Monitor.PulseAll(_dispatchGate);
                    }
                }
            }
            catch (Exception ex)
            {
                Enf.OcsFFT.Core.Log.Error("UDP dispatch worker stopped unexpectedly", ex);
                _stopRequested = true;
                UdpClient client = _client;
                if (client != null) { try { client.Close(); } catch (Exception) { } }
                var failed = ReceiveFailed;
                if (failed != null)
                {
                    foreach (Action<Exception> observer in failed.GetInvocationList())
                    {
                        try { observer(ex); }
                        catch (Exception observerError) { NoteDiagnosticObserverFault("dispatch failure", observerError); }
                    }
                }
            }
        }

        private void ReceiveLoop()
        {
            UdpClient client = _client;
            TryRegisterProAudioThread();   // R282-priority: time-critical capture thread
            try
            {
                while (!_stopRequested)
                {
                    int received;
                    try
                    {
                        received = client.Client.ReceiveFrom(
                            _rxBuffer, 0, _rxBuffer.Length, SocketFlags.None,
                            ref _rxRemote);
                    }
                    catch (Exception ex)
                    {
                        if (!HandleReceiveFailure(ex)) break;
                        continue;
                    }
                    _consecutiveReceiveFaults = 0;
                    if (received <= 0) continue;

                    Interlocked.Increment(ref _receivedDatagrams);
                    Interlocked.Add(ref _receivedBytes, received);

                    var from = _rxRemote as IPEndPoint;
                    if (from == null || !from.Address.Equals(_pinAddress))
                    {
                        Interlocked.Increment(ref _foreignDatagrams);
                        continue;
                    }

                    Interlocked.Increment(ref _pinnedDatagrams);
                    if (!TryEnqueueDatagram(_rxBuffer, received))
                        NoteQueueDrop(received);
                }
            }
            finally
            {
                // This is the final producer action. The consumer exits only
                // after the receive loop can no longer enqueue another packet.
                RequestDispatchStop();
            }
        }
    }

    /// <summary>Tuning knobs (the bench's proven defaults).</summary>
    public sealed class EnfDeviceOptions
    {
        /// <summary>When true, Open sends SET_STREAM_TRANSPORT after PING and
        /// GET_INFO. Direct/test devices can leave this false to retain their
        /// existing handshake; the shared BoardSession enables it.</summary>
        public bool ApplyStreamTransport;
        /// <summary>Requested device-to-host stream mode. UDP is the safe
        /// backward-compatible default.</summary>
        public EnfDataTransport DataTransport = EnfDataTransport.Udp;
        /// <summary>Maximum time to wait for the TCP peer after a successful
        /// TCP selector ACK (milliseconds).</summary>
        public int TcpConnectTimeoutMs = 3000;
        /// <summary>The board's VREF+/VDDA. The volts law:
        /// (raw + 32768) / 65535 * Vref.</summary>
        public double VrefVolts = EnfVolts.DefaultVref;
        /// <summary>Per-try response wait (ms). The device answers in
        /// milliseconds; a flood can delay the scan.</summary>
        public int CommandTimeoutMs = 500;
        /// <summary>STOP gets more patience (the device may be draining its
        /// send backlog — the bench uses tries=5).</summary>
        public int StopRetries = 5;
        /// <summary>Hardware physical ADC ceiling at 36 MHz async kernel + 1.5c
        /// sample time in 8-bit mode (36 MHz / 6 = 6.0 MS/s). The active
        /// configuration's true silicon ceiling is computed dynamically from
        /// AdcSampleTimeTable.MaxRateHz(smpX10, resolutionBits) and the
        /// transport link budget (TagLinkBudgetBps / 10 MB/s on 100 Mbps Ethernet).</summary>
        public const double RateCeilingHz = 6000000.0;
        public const double RateFloorHz = 3663.0;
        /// <summary>UDP-only SET_NET destination — this PC. The firmware's
        /// compiled default is the bench wiring: PC 192.168.137.1, device
        /// 192.168.137.2. Open sends SET_NET anyway (idempotent), so a drifted
        /// UDP destination is repaired on every open.</summary>
        public string DestIp = "192.168.137.1";
        /// <summary>UDP-only destination port (this PC's listen port in
        /// the bench wiring). TCP uses the board's fixed server port.</summary>
        public int DestPort = 50000;
        /// <summary>The board's IPv4 address (192.168.137.2 on the bench).
        /// UDP uses it to pin the allowed sender; TCP uses it as the host's
        /// outbound connection target. DestIp is the separate UDP SET_NET
        /// destination.</summary>
        public string SourceIp = "192.168.137.2";
    }

    /// <summary>The legacy STOP response carries the low 32 bits of each
    /// session counter; Valid means a response arrived, not that wrap or
    /// physical loss can be ruled out.</summary>
    public struct EnfSessionFinals
    {
        public uint Produced, Sent, Dropped, AdcPollGapMaxUs;
        public bool Valid, WideValid, HardwareDiagnosticsValid;
        public ulong Produced64, Sent64, Dropped64, DmaOverruns64;
        public uint[] AdcOvrLatchObservations, AdcDmaErrorCodes;
        public uint[] DacUnderrunRecoveries, DacRearmFailures;
        public uint AdcStageHighWater;
    }

    /// <summary>Conservative comparison with legacy 32-bit STOP finals.
    /// A successful comparison is still only an estimate: a missed full
    /// counter wrap or unobserved physical DMA loss cannot be ruled out.</summary>
    public static class EnfSessionFinalsCheck
    {
        public static bool TryEstimate(EnfSessionFinals finals, long emitted, long observedGap,
                                       byte transferMode, out long unaccounted)
        {
            unaccounted = 0;
            const long modulus = 1L << 32;
            // Transport's emitted/gap counters are display-axis points. In
            // aggregate modes they are NOT the board's raw grid units (and
            // MINMAX emits two points per window). Never subtract unlike units.
            if (transferMode != EnfProtocol.TmRaw || !finals.Valid || emitted < 0 || observedGap < 0 || emitted >= modulus
                || observedGap >= modulus - emitted || emitted > finals.Produced
                || finals.Dropped > finals.Produced || finals.Sent > finals.Produced)
                return false;
            long expected = (long)finals.Produced - finals.Dropped;
            if (finals.Sent != expected || emitted > expected
                || observedGap > (long)finals.Produced - emitted)
                return false; // hot start, wrap, or inconsistent evidence
            unaccounted = expected - emitted;
            return true;
        }
    }

    /// <summary>Accepted packed-v1 payload evidence for this START/SID.
    /// Counts are grid samples per selected channel, not totals across
    /// channels, and do not establish that no packets or samples were lost.</summary>
    public struct EnfPackedWireObservation
    {
        public bool Streaming, Negotiated;
        public int ConfiguredBits;
        public long NarrowSamples, Escape16Samples;
    }

    public sealed partial class EnfDevice : IAcquisitionDevice, IDeviceChannelClockDomains, IPlanarAcquisitionDevice, IScopeDataTraceSource, IScopeDataTraceIngress
    {
        private readonly ITransport _command;
        private readonly IEnfDatagramSource _stream;
        private readonly EnfDeviceOptions _options;
        private readonly object _gate = new object();
        private readonly object _rawBufferPoolGate = new object();
        private readonly Dictionary<int, Stack<short[]>> _rawBufferPool =
            new Dictionary<int, Stack<short[]>>();
        private readonly Dictionary<int, Stack<short[][]>> _rawChannelArrayPool =
            new Dictionary<int, Stack<short[][]>>();
        private long _rawBufferPoolSamples;

        private string[] _emitPlanarChIds;
        private ChannelLinearMap[] _emitPlanarMaps;
        private PlanarFrameGroup _emitPlanarGroup;
        private PlanarFrameEventArgs _emitPlanarArgs;

        // R283: keep ordered parsing off the conversion/callback execution path.
        // Production UDP and TCP dispatchers feed this shared output queue;
        // one consumer preserves frame, fault, FFT and EOS callback ordering.
        private const int FrameOutputQueueCapacity = 32768;
        private const long FrameOutputQueueByteBudget = 64L << 20;
        private readonly bool _useFrameOutputQueue;
        private readonly object _frameOutputGate = new object();
        private readonly Queue<FrameOutputBatch> _frameOutputQueue =
            new Queue<FrameOutputBatch>(FrameOutputQueueCapacity);
        private Thread _frameOutputThread;
        private bool _frameOutputStopRequested;
        private bool _frameOutputInFlight;
        private bool _frameOutputDrainUnconfirmed;
        private long _frameOutputQueueHighWater;
        private long _frameOutputOutstandingBytes;
        private long _frameOutputQueuePeakBytes;
        private long _hostFrameOutputCount, _hostFrameOutputTicks, _hostFrameOutputMaxTicks;
        private long _hostFrameQueueWaitCount, _hostFrameQueueWaitTicks, _hostFrameQueueWaitMaxTicks;
        private const int MaxRawBufferPoolSamples = 1 << 20; // 2 MiB of signed 16-bit codes
        // R282: the command plane's serializer — two threads may now
        // command the same board (the UI's Configure/Stop and the FFT
        // window's best-effort parity disable, which moved OFF the UI
        // thread in R282 so a closing window can never block the UI).
        // Two interleaved writers on the serial would corrupt frames.
        private readonly object _commandLock = new object();
        // R153 (his order: «سریال رو صف‌محور کن — دستورها به ترتیب زمانی
        // اعمال بشن»): the lock above is REENTRANT-MUTUAL-EXCLUSION, not
        // order — a thread that arrived first can lose the monitor to a
        // later caller, and (worse) a multi-frame OPERATION (a 17-chunk
        // pattern upload, a DAC table) yields the wire between frames, so
        // another thread's SET_PWM can land INSIDE it. The command plane
        // is now a strict FIFO: every waiter takes a ticket and the wire
        // admits them in ISSUE order; BeginCommandBatch() leases the wire
        // across many frames so an upload is one atomic unit.
        private readonly object _queueGate = new object();
        private long _queueNextTicket;      // the ticket the wire serves now
        private long _queueLastIssued;      // the last ticket handed out
        private int _queueDepth;            // waiters + holder (the honest gauge)
        private int _batchDepth;            // >0 = the current holder owns the wire across frames
        private System.Threading.Thread _batchOwner;
        // ---- R667 (B20): THE COMMAND PLANE'S FAILURE PATHS -----------
        //
        // The row asks for the fallback and failure audit of ALL paths,
        // after earlier rounds covered "some". The command plane's strict
        // FIFO (R153) is the path every other path runs through, and it
        // had three ways to stop the whole instrument dead, none of them
        // reported:
        //
        //   1. DOUBLE RELEASE. CommandBatch.Dispose called ExitCommandQueue
        //      unconditionally. IDisposable is contractually idempotent -
        //      a `using` plus an explicit Dispose, or a finally that
        //      disposes what a using already did, is ordinary code - and a
        //      second Exit advanced _queueNextTicket PAST a ticket nobody
        //      had finished with. The waiter holding that ticket then
        //      compared `ticket != _queueNextTicket` forever: the whole
        //      device, permanently and silently deadlocked, from one extra
        //      Dispose.
        //
        //   2. AN ABANDONED HOLD. Nothing bounded the wait. A holder that
        //      never released - a leaked BeginCommandBatch, a thread that
        //      died inside the lease - parked every later caller for the
        //      lifetime of the process, on the UI thread included. The
        //      symptom is an application that stops responding with no
        //      error anywhere, which is the worst failure mode this
        //      codebase has a name for.
        //
        //   3. A FOREIGN RELEASE. ExitCommandQueue trusted its caller to
        //      be the holder. A release from a thread that never entered
        //      corrupted the ticket sequence exactly as (1) did.
        //
        // All three are now refused or bounded, and every one of them is
        // COUNTED, because a command plane that recovers silently teaches
        // nobody anything.
        private readonly System.Collections.Generic.HashSet<long> _abandonedTickets =
            new System.Collections.Generic.HashSet<long>();
        private long _abandonedHoldWaits;    // waits that gave up on a stuck holder
        private long _refusedDoubleReleases; // Dispose calls after the first
        private long _refusedForeignReleases;

        /// <summary>R667 (B20): the ceiling on waiting for the wire. No
        /// legitimate operation on this device holds the command plane
        /// for two minutes - the longest real unit is a table upload of a
        /// few hundred chunks, each with its own millisecond-scale
        /// timeout. A wait that reaches this bound is not slow, it is
        /// stuck, and the honest answer is an exception that names the
        /// holder rather than a thread that never comes back.</summary>
        public const int CommandQueueWaitCeilingMs = 120000;

        /// <summary>R667 (B20): waits abandoned because a holder never
        /// released the wire. Non-zero means a lease was leaked.</summary>
        public long AbandonedHoldWaits
        {
            get { lock (_queueGate) { return _abandonedHoldWaits; } }
        }

        /// <summary>R667 (B20): CommandBatch.Dispose calls after the
        /// first, refused instead of corrupting the ticket sequence.</summary>
        public long RefusedDoubleReleases
        {
            get { lock (_queueGate) { return _refusedDoubleReleases; } }
        }

        /// <summary>R667 (B20): releases attempted by a thread that does
        /// not hold the wire.</summary>
        public long RefusedForeignReleases
        {
            get { lock (_queueGate) { return _refusedForeignReleases; } }
        }
        private readonly object _respGate = new object();
        private readonly List<EnfCtlResponse> _pending = new List<EnfCtlResponse>();
        // R62 (S1-17 + S1-16's host half — the straggler laws): the
        // mailbox is owned by ONE in-flight command. _inflightSeq rides
        // _respGate; -1 = nothing in flight. Everything that arrives for
        // anything else is a straggler: dropped at the door (the pump's
        // append) or swept at the command's exit — never parked until the
        // next Start, never served to a wrapped (CMD,SEQ) recurrence.
        private int _inflightSeq = -1;
        private long _staleResponsesDropped;
        private readonly EnfStreamParser _parser = new EnfStreamParser();

        private DeviceCapabilities _caps;
        private byte _packedRawWidths;
        private bool _packedRawActive;
        private bool _lastPreferPackedRaw;
        private byte _lastTransferMode = EnfProtocol.TmRaw;
        private ushort _lastDecimK = 1;
        private long _packedNarrowSamples, _packedEscape16Samples;
        private DeviceState _state = DeviceState.Disconnected;
        private AcquisitionRequest _request;
        private EnfAcqConfig _config;

        /// <summary>R278 (his sample-time order): TRUE after a Configure
        /// whose SET echo did NOT carry TagSampleTime — the flash predates
        /// the control (it skipped the tag by its own forward-compatible
        /// law) and the board samples at its hardcoded 8.5 cycles. The UI
        /// reads this to say so honestly instead of pretending the rung
        /// applied; a fresh flash echoes the tag and this stays false.</summary>
        private bool _sampleTimeNotEchoed;
        private bool? _sampleTimeControlSupported; // null until the first verified H743 SET echo
        public bool? SampleTimeControlSupported
        {
            get { lock (_gate) { return _sampleTimeControlSupported; } }
        }

        /// <summary>R64 (S1-19): the getter takes the gate — the group
        /// (mode, K, rates, summary, this flag) is written under ONE lock
        /// hold, so every read is a state that actually was.</summary>
        public bool SampleTimeNotEchoed { get { lock (_gate) { return _sampleTimeNotEchoed; } } }

        /// <summary>R281 (his doubt: «آیا تنظیمات ADC واقعا اعمال می‌شوند؟»):
        /// the board's OWN word for what it applied — the SET_ACQ_CONFIG
        /// echo (checksum AND values), not our request echoed back
        /// blindly. The parity panel prints this beside its config so the
        /// applied rate/bits/sample-time/channels are VISIBLE, live.</summary>
        private string _echoedAcqSummary;

        /// <summary>R64 (S1-19): same law as the group above.</summary>
        public string EchoedAcqSummary { get { lock (_gate) { return _echoedAcqSummary; } } }
        private byte _seq = 0x21;             // distinct seqs, cache-law safety
        private byte _sid;                    // 0 = none
        // A STOP ACK and the session's stream-plane EOS are different messages.
        // Keep the live SID until the optional archive caller observes the marker
        // (or a bounded timeout); notify only AFTER frame callbacks return.
        private EnfEndOfSession _publishedEndOfSession;
        private EnfEndOfSession _parsedEndOfSession;
        public EnfEndOfSession LastEndOfSession
        {
            get { lock (_gate) return _publishedEndOfSession; }
        }
        // The reorder/recovery plane needs to know that the parser accepted
        // EOS immediately; public LastEndOfSession remains a delivery fence
        // and is published only after all preceding frame callbacks complete.
        internal EnfEndOfSession ParsedEndOfSession
        {
            get { lock (_gate) return _parsedEndOfSession; }
        }
        /// <summary>How long to wait for EOS after STOP before declaring a
        /// freeze fault. The device finishes a normal freeze in well under
        /// this budget; a longer silence means the freeze path failed and
        /// no EOS is coming.</summary>
        public const int StopEosTimeoutMs = 2000;
        /// <summary>True when the device answered the last STOP with any
        /// CTL frame (OK, BUSY or DRN). False means the wire never answered
        /// (timeout / disconnected).</summary>
        public bool LastStopResponseReceived { get { lock (_gate) return _lastStopResponseReceived; } }
        /// <summary>The status byte of the last STOP CTL response (0 when none).</summary>
        public byte LastStopStatus { get { lock (_gate) return _lastStopStatus; } }
        /// <summary>The body of the last STOP CTL response (null when none).</summary>
        public byte[] LastStopBody { get { lock (_gate) return _lastStopBody; } }
        // START has no known SID until its stream control response is parsed.
        // Retain bounded, owned ENFS packet copies until then and during ordered
        // replay. The shadow parser forwards control responses immediately;
        // all other effects occur exactly once on the normal replay path.
        private const int StartupPacketLimit = 4096;
        private const int StartupByteLimit = 4 * 1024 * 1024;
        // Task 5 (B3): the last STOP CTL response, kept so the host can
        // classify how the run ended (a BUSY/DRN answer proves the wire
        // answered; no answer at all is the transport-loss case).
        private bool _lastStopResponseReceived;
        private byte _lastStopStatus;
        private byte[] _lastStopBody;
        private readonly Queue<byte[]> _startupPackets = new Queue<byte[]>();
        private EnfStreamParser _startupControlParser;
        private volatile bool _startupBuffering;
        private bool _startupCancelled, _startupOverflow, _starting;
        private bool _configuring, _configurationCancelled, _closing, _stopping;
        private int _startupBytes, _startupBuffered, _startupReplayed, _startupPeakBytes;
        private long _startupUnbuffered;
        /// <summary>Actual ENFS packets retained during START/replay, including control packets.</summary>
        public int StartupBufferedDatagrams { get { lock (_gate) { return _startupBuffered; } } }
        /// <summary>Retained datagrams processed on the normal parser path, not a sample count.</summary>
        public int StartupReplayedDatagrams { get { lock (_gate) { return _startupReplayed; } } }
        /// <summary>Datagrams not retained after the bounded queue overflowed; sample count is unknown.</summary>
        public long StartupUnbufferedDatagrams { get { lock (_gate) { return _startupUnbuffered; } } }
        /// <summary>Peak payload bytes owned by the START queue, excluding object overhead.</summary>
        public int StartupPeakBytes { get { lock (_gate) { return _startupPeakBytes; } } }
        private int _datagramsReceived;       // EVERY arrival, any content (diagnostics)
        private long _bytesReceived;          // R282: their payload bytes — the ethernet RX meter
        /// <summary>The mask-selected channels of the armed session, in caps
        /// order, with their wire chunk bytes (0/1/2 — the parser indexes
        /// samples sid -> CHANNEL BYTE -> i16 list; the board packs one
        /// chunk per ACTIVE channel into every data datagram, all lockstep
        /// on the sample grid — R250). Set by Configure, consumed by the
        /// data path; null when no session is armed. R251: the mask law —
        /// any subset of CH1/CH2/CH3; the P1 single-channel law is
        /// retired.</summary>
        private DeviceChannel[] _sessionChannels;
        private byte[] _sessionChannelBytes;
        private long _sessionEmitted;         // samples handed to the app this session
        private bool _malformedAnnounced;     // GPT-F02: the once-per-session malformed naming
        private bool _ambiguousSequenceAnnounced;
        private bool _timestampUnusableAnnounced;
        private bool _timestampQuantizedAnnounced;
        private bool _fractionalGapAnnounced;
        // ---- GPT-F01: the continuity ledger (the honest sample axis) ------
        private long _sessionWireIndex;       // the axis frames land on: emitted + wire gaps
        private bool _wireAxisEstimated;       // sticky: a guessed gap/order affects later absolute indices
        private ulong _prevSampleIndex; // exact board sample index of previous data datagram's first sample
        private bool _prevSampleIndexValid; // true after first SampleIndexPresent datagram
        private bool _runIntegrityFaultAnnounced; // one alert per START; no inferred sample count
        private long _wireGapSamples;         // sum of positioned or estimated axis jumps
        private long _unpositionableAxisFrames, _unpositionableAxisSamples;
        private double _boardRateHz;          // the echoed cfg->rate — the firmware's own tstamp grid
        private ulong _prevDataT;             // the previous data datagram's first-sample timestamp
        private bool _prevDataTValid;
        private long _prevGridReal;           // its grid advance in REAL samples
        private bool _errorFired;
        private bool _streamSubscribed;

        public EnfDevice(ITransport commandPlane, IEnfDatagramSource streamPlane,
                         EnfDeviceOptions options)
        {
            if (commandPlane == null) throw new ArgumentNullException("commandPlane");
            if (streamPlane == null) throw new ArgumentNullException("streamPlane");
            _command = commandPlane;
            _stream = streamPlane;
            _useFrameOutputQueue = streamPlane is UdpDatagramSource
                || streamPlane is TcpStreamSource
                || streamPlane is EnfDualDatagramSource
                // R286: a simulated board is a real transport as far as this
                // decision is concerned. Excluding it would quietly run the
                // >10 MS/s architecture test on a DIFFERENT delivery path from
                // the one the hardware uses — which is the one thing a test
                // that stands in for hardware must not do.
                || streamPlane is SimulatedEnfBoard;
            _options = options ?? new EnfDeviceOptions();
        }

        /// <summary>Explicit UDP-only wiring retained for legacy callers:
        /// a COM command port, UDP :listenPort ingress, and the SET_NET
        /// destination (destIp/destPort). Shared app sessions use
        /// CreateSerialSwitchable so they can recover from a prior TCP mode.</summary>
        public static EnfDevice CreateSerialUdp(string portName, int baud,
                                                int listenPort, double vrefVolts,
                                                string destIp, int destPort,
                                                string sourceIp)
        {
            var settings = new Core.SerialSettings
            {
                Port = portName,
                BaudRate = baud,
                ReadTimeoutMs = 50,
                WriteTimeoutMs = 2000
            };
            return new EnfDevice(new SerialPortTransport(settings),
                new UdpDatagramSource(listenPort, sourceIp),
                new EnfDeviceOptions
                {
                    VrefVolts = vrefVolts,
                    DestIp = destIp,
                    DestPort = destPort,
                    SourceIp = sourceIp
                });
        }

        /// <summary>Production shared-session wiring. UDP and TCP are both
        /// receive-ready before the board sees commands, so a startup from a
        /// stale TCP mode and either direction of selector ACK are safe. The
        /// requested mode is applied after PING/GET_INFO via 0x2B.</summary>
        public static EnfDevice CreateSerialSwitchable(string portName, int baud,
                                                       int listenPort, double vrefVolts,
                                                       string destIp, int destPort,
                                                       string boardIp,
                                                       EnfDataTransport dataTransport)
        {
            if (dataTransport != EnfDataTransport.Udp
                && dataTransport != EnfDataTransport.Tcp)
                throw new ArgumentOutOfRangeException("dataTransport");
            var settings = new Core.SerialSettings
            {
                Port = portName,
                BaudRate = baud,
                ReadTimeoutMs = 50,
                WriteTimeoutMs = 2000
            };
            var udp = new UdpDatagramSource(listenPort, boardIp);
            var tcp = new TcpStreamSource(boardIp, EnfProtocol.TcpStreamPort);
            return new EnfDevice(new SerialPortTransport(settings),
                new EnfDualDatagramSource(udp, tcp),
                new EnfDeviceOptions
                {
                    ApplyStreamTransport = true,
                    DataTransport = dataTransport,
                    VrefVolts = vrefVolts,
                    DestIp = destIp,
                    DestPort = destPort,
                    SourceIp = boardIp
                });
        }

        private UdpDatagramSource GetUdpIngressSource()
        {
            UdpDatagramSource direct = _stream as UdpDatagramSource;
            if (direct != null) return direct;
            EnfDualDatagramSource dual = _stream as EnfDualDatagramSource;
            return dual == null ? null : dual.Udp;
        }

        private byte GetSelectedStreamTransport()
        {
            EnfDualDatagramSource dual = _stream as EnfDualDatagramSource;
            if (dual != null) return dual.SelectedTransport;
            return _stream is TcpStreamSource
                ? EnfProtocol.StreamTransportTcp : EnfProtocol.StreamTransportUdp;
        }

        /// <summary>The selected ENF stream carrier. This is independent of
        /// the ADC sample encoding (for example, wire=LEGACY is not UDP).</summary>
        public EnfDataTransport SelectedStreamTransport
        {
            get
            {
                return GetSelectedStreamTransport() == EnfProtocol.StreamTransportTcp
                    ? EnfDataTransport.Tcp : EnfDataTransport.Udp;
            }
        }

        private UdpDatagramSource GetActiveUdpIngressSource()
        {
            return GetSelectedStreamTransport() == EnfProtocol.StreamTransportUdp
                ? GetUdpIngressSource() : null;
        }

        private TcpStreamSource GetTcpIngressSource()
        {
            TcpStreamSource direct = _stream as TcpStreamSource;
            if (direct != null) return direct;
            EnfDualDatagramSource dual = _stream as EnfDualDatagramSource;
            return dual == null ? null : dual.Tcp;
        }

        private TcpStreamSource GetActiveTcpIngressSource()
        {
            return GetSelectedStreamTransport() == EnfProtocol.StreamTransportTcp
                ? GetTcpIngressSource() : null;
        }

        /// <summary>The selected transport's run-window ingress diagnostics,
        /// or null when it has none (direct, non-diagnostic sources).</summary>
        private IEnfRunIngressDiagnostics GetActiveRunIngressDiagnostics()
        {
            if (GetSelectedStreamTransport() == EnfProtocol.StreamTransportUdp)
            {
                UdpDatagramSource udp = GetUdpIngressSource();
                if (udp != null) return udp;
            }
            else
            {
                TcpStreamSource tcp = GetTcpIngressSource();
                if (tcp != null) return tcp;
            }
            // R286: any OTHER stream plane that keeps its own ingress books.
            // The simulated board is the first one — and without this it would
            // be the only Run in the log with no ingress line at all, i.e. the
            // one run a bench could not compare with the hardware ones.
            return _stream as IEnfRunIngressDiagnostics;
        }

        private int GetStreamDispatchQueueDepth()
        {
            EnfDualDatagramSource dual = _stream as EnfDualDatagramSource;
            if (dual != null) return dual.DispatchQueueDepth;
            UdpDatagramSource udp = _stream as UdpDatagramSource;
            if (udp != null) return udp.DispatchQueueDepth;
            TcpStreamSource tcp = _stream as TcpStreamSource;
            return tcp == null ? 0 : tcp.DispatchQueueDepth;
        }

        /// <summary>True only for a still-streaming session whose packed START
        /// received the exact ACK; an error no longer claims an active wire.</summary>
        public bool PackedRawActive { get { lock (_gate) { return _packedRawActive && _state == DeviceState.Streaming; } } }

        /// <summary>Legacy aggregate formats do not declare whether ADC8
        /// source codes were narrow or full-scale. Do not silently assert a
        /// voltage scale until a versioned contract proves it.</summary>
        public bool Aggregate8ScalingUnverified
        {
            get { lock (_gate) { return _config != null && _config.ResolutionBits == 8
                && _transferMode != EnfProtocol.TmRaw; } }
        }

        private static long AddPackedSamples(long current, int samples)
        {
            return samples > 0 && current > long.MaxValue - samples
                ? long.MaxValue : current + Math.Max(0, samples);
        }

        /// <summary>One atomic snapshot: START acknowledgement and actual
        /// accepted packet widths are deliberately separate evidence.</summary>
        public EnfPackedWireObservation PackedWireObservation
        {
            get
            {
                lock (_gate)
                {
                    return new EnfPackedWireObservation
                    {
                        Streaming = _state == DeviceState.Streaming,
                        Negotiated = _packedRawActive && _state == DeviceState.Streaming,
                        ConfiguredBits = _config == null ? 0 : _config.ResolutionBits,
                        NarrowSamples = _packedNarrowSamples,
                        Escape16Samples = _packedEscape16Samples
                    };
                }
            }
        }

        // Called only by the optional background scope diagnostic sampler.
        // Never wait for the parser gate or invoke control commands here.
        // UDP ingress counters are device-instance lifetime values and can
        // straddle START/STOP; parser values can reset between samples.
        private ScopeDataTrace _scopeIngressTrace;
        void IScopeDataTraceIngress.AttachScopeDataTrace(ScopeDataTrace trace)
        {
            Volatile.Write(ref _scopeIngressTrace, trace);
        }
        void IScopeDataTraceIngress.DetachScopeDataTrace(ScopeDataTrace trace)
        {
            Interlocked.CompareExchange(ref _scopeIngressTrace, null, trace);
        }

        void IScopeDataTraceSource.SampleScopeDataTrace(ScopeDataTrace trace)
        {
            if (trace == null) return;
            var udp = GetUdpIngressSource();
            if (udp != null)
            {
                trace.Record(ScopeDataTraceSite.UdpLifetime, udp.ReceivedDatagrams,
                    udp.QueuedDatagrams, udp.DispatchedDatagrams);
                trace.Record(ScopeDataTraceSite.UdpLossLifetime, udp.QueueDroppedDatagrams,
                    udp.ForeignDatagrams, udp.ReceiveErrors);
            }
            var tcp = GetTcpIngressSource();
            if (tcp != null)
            {
                // TCP has no drop concept (blocking backpressure); these sites
                // carry the receive/queue/dispatch truth for the TCP path.
                trace.Record(ScopeDataTraceSite.TcpLifetime, tcp.ReceivedRecords,
                    tcp.QueuedRecords, tcp.DispatchedRecords);
                trace.Record(ScopeDataTraceSite.TcpErrorsLifetime, tcp.MalformedRecords,
                    tcp.ReceiveErrors, tcp.HandlerFaults);
            }
            trace.Record(ScopeDataTraceSite.DeviceFrameLifetime,
                Interlocked.Read(ref _planarFramesEmitted), Interlocked.Read(ref _legacyDoubleChannelConversions),
                Interlocked.Read(ref _planarHandlerFaults));
            if (!Monitor.TryEnter(_gate))
            {
                trace.Record(ScopeDataTraceSite.DeviceGateBusy, 0, 0, 0);
                return;
            }
            int datagrams, gaps, garbage, outOfOrder, duplicates, flags;
            long emitted, gapSamples;
            try
            {
                datagrams = _datagramsReceived;
                emitted = _sessionEmitted;
                gaps = _parser.DseqGaps;
                garbage = _parser.Garbage;
                outOfOrder = _parser.OutOfOrderDatagrams;
                duplicates = _parser.DuplicateDatagrams;
                gapSamples = _wireGapSamples;
                flags = (_wireAxisEstimated ? 1 : 0) | (_parser.DseqGapsSaturated ? 2 : 0);
            }
            finally { Monitor.Exit(_gate); }
            trace.Record(ScopeDataTraceSite.DeviceParser, datagrams, emitted, gaps);
            trace.Record(ScopeDataTraceSite.DeviceParserEvents, garbage, outOfOrder, duplicates);
            trace.Record(ScopeDataTraceSite.DeviceParserGaps, gaps, gapSamples, flags);
            // Never wait on recovery or reverse _repairGate -> _gate ordering.
            if (!Monitor.TryEnter(_repairGate))
            {
                trace.Record(ScopeDataTraceSite.DeviceReplayGateBusy, 0, 0, 0);
                return;
            }
            int requests, recovered, failures, pending;
            bool active, worker;
            try
            {
                requests = _repairRequests; recovered = _repairedPackets; failures = _repairFailures;
                pending = _repairPending.Count; active = _repairActive; worker = _repairWorkerRunning;
            }
            finally { Monitor.Exit(_repairGate); }
            trace.Record(ScopeDataTraceSite.DeviceReplay, requests, recovered, failures);
            trace.Record(ScopeDataTraceSite.DeviceReplayQueue, pending, active ? 1 : 0, worker ? 1 : 0);
        }

        public DeviceCapabilities Capabilities
        {
            get { return _caps; }
        }

        public DeviceState State
        {
            get { lock (_gate) { return _state; } }
        }

        public bool IsCommandPortOpen
        {
            get { return _command != null && _command.IsOpen; }
        }

        // ---- honesty accounting (read after Stop; parser counters) --------
        public int DseqGaps { get { lock (_gate) { return _parser.DseqGaps; } } }
        public bool DseqGapsSaturated { get { lock (_gate) { return _parser.DseqGapsSaturated; } } }
        /// <summary>Whole datagrams rejected behind this run's SID ledger.
        /// A zero gap counter alone cannot license a lossless claim when a
        /// unique out-of-order packet was discarded.</summary>
        public int OutOfOrderDatagrams { get { lock (_gate) { return _parser.OutOfOrderDatagrams; } } }
        public int DuplicateDatagrams { get { lock (_gate) { return _parser.DuplicateDatagrams; } } }
        /// <summary>A presumed gap or ambiguous ordering has made later
        /// absolute indices estimates. False is not proof of continuity.</summary>
        public bool WireAxisEstimated { get { lock (_gate) { return _wireAxisEstimated; } } }
        /// <summary>Rejected half-range dseq comparisons; not a count of
        /// samples lost. A saturated counter is a lower bound.</summary>
        public int AmbiguousSequenceDatagrams { get { lock (_gate) { return _parser.AmbiguousSequenceDatagrams; } } }
        public bool AmbiguousSequenceCountSaturated { get { lock (_gate) { return _parser.AmbiguousSequenceCountSaturated; } } }
        public int GarbageDatagrams { get { lock (_gate) { return _parser.Garbage; } } }
        /// <summary>R62 (S1-17): responses that arrived for no in-flight
        /// command — late resend twins, pre-arrivals, wrapped-seq
        /// leftovers. Dropped at the door or swept at the exit, counted
        /// here; the mailbox holds only the living command's answers.
        /// Cumulative for this device instance, not reset by START; take a
        /// difference if a caller needs a particular run's observed count.
        /// </summary>
        public long StaleResponsesDropped { get { lock (_respGate) { return _staleResponsesDropped; } } }
        /// <summary>GPT-F02: the datagrams that carried a VALID header but
        /// were rejected at the CHUNK level (a broken tail, a wrong-length
        /// special chunk). The parser is transactional now — a reject
        /// commits NOTHING; this counter names the class beside Garbage.</summary>
        public int MalformedDatagrams { get { lock (_gate) { return _parser.MalformedDatagrams; } } }
        /// <summary>R280: the board's overflow EVENTS received (ev 0x01 —
        /// its own loss reports, once silently counted as garbage). Read
        /// after Stop beside the stream diagnostics.</summary>
        public int OverflowEvents { get { lock (_gate) { return _parser.OverflowEvents; } } }
        /// <summary>EVERY ENFS packet that reached this device since Open —
        /// any content, counted before parsing (the TCP record prefix is not
        /// included). The timeout diagnostics' first number: 0 = no board
        /// answers reached either active ingress; &gt;0 with no matched
        /// response = packets arrived but parsed as something else.</summary>
        public int DatagramsReceived { get { lock (_gate) { return _datagramsReceived; } } }

        /// <summary>R282 (his ethernet-meter question — «آیا استاندارد و
        /// به‌اندازه دریافت می‌کنی؟»): total ENFS packet bytes received
        /// since Open (TCP record prefixes excluded) — the rx= census line's
        /// KB/s rides it, the honest answer to "is the plane delivering the demand".</summary>
        public long BytesReceived { get { lock (_gate) { return _bytesReceived; } } }
        public long SamplesEmitted { get { lock (_gate) { return _sessionEmitted; } } }
        /// <summary>Sum of this session's axis jumps; the jumps can include
        /// dseq presumptions or lower bounds from quantized timestamps.
        /// When WireAxisEstimated is true this is not an exact loss count;
        /// even a zero does not prove physical continuity.</summary>
        public long WireGapSamples { get { lock (_gate) { return _wireGapSamples; } } }
        /// <summary>Validated frames withheld because their exclusive axis
        /// endpoint cannot fit in Int64. Axis samples are per-channel points,
        /// not raw ADC conversions or the unobserved tail after this fault.</summary>
        public long UnpositionableAxisFrames { get { lock (_gate) { return _unpositionableAxisFrames; } } }
        public long UnpositionableAxisSamples { get { lock (_gate) { return _unpositionableAxisSamples; } } }
        public EnfStats LastStats { get { lock (_gate) { return LastStatsValue; } } }
        private EnfStats LastStatsValue;

        /// <summary>Read one board-timestamped GET_STATUS observation. The
        /// returned refusal/backlog/send-buffer bucket starts at START or the
        /// previous reset read. With resetIntervalAfterRead=true the reply
        /// contains the completed bucket and the board atomically rebases the
        /// next one; callers choose the sampling cadence.</summary>
        public EnfStatusSnapshot GetStatus(bool resetIntervalAfterRead)
        {
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                    throw new InvalidOperationException("GET_STATUS: open the device first.");
                if (_starting || _stopping || _configuring || _closing)
                    throw new InvalidOperationException("GET_STATUS: a device transition is in progress.");
            }

            byte[] request = resetIntervalAfterRead
                ? new byte[] { EnfProtocol.GetStatusResetInterval } : null;
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdGetStatus, request,
                _options.CommandTimeoutMs, 2);
            // Pre-telemetry firmware accepted only the empty GET_STATUS body.
            // Keep its four counters readable; the returned model marks its
            // timed diagnostics unavailable instead of mistaking zeros for data.
            if (resetIntervalAfterRead && response != null
                && response.Status == EnfProtocol.StBadLen)
                response = SendCommand(EnfProtocol.CmdGetStatus, null,
                    _options.CommandTimeoutMs, 2);
            RequireOk(response, "GET_STATUS");

            EnfStatusSnapshot snapshot;
            if (response.Body == null
                || !EnfProtocol.TryParseStatus(response.Body, out snapshot))
                throw new InvalidOperationException("GET_STATUS returned malformed legacy counters or timed diagnostics.");
            return snapshot;
        }

        public EnfStatusSnapshot GetStatus()
        {
            return GetStatus(false);
        }

        /// <summary>The finals of the last stopped session.</summary>
        public EnfSessionFinals LastFinals;

        // R184: active hardware calibration table (null = uncalibrated nominal Vref).
        private volatile CalTable _calibration;
        public CalTable Calibration { get { return _calibration; } }
        public double EffectiveVrefVolts
        {
            get
            {
                CalTable cal = _calibration;
                return cal != null ? cal.EffectiveVrefVolts : _options.VrefVolts;
            }
        }

        /// <summary>R184: applies or clears the active <see cref="CalTable"/> immediately without dropping the ENF stream session.</summary>
        public void ApplyCalibration(CalTable table)
        {
            if (table == null || !table.IsCalibrated)
            {
                _calibration = null;
                return;
            }
            CalTable copy = table.Clone();
            copy.Validate();
            _calibration = copy;
        }

        /// <summary>R184/R185: queries GET_INFO on demand to refresh silicon VREFINT VDDA (tag 0x48).
        /// On R185 firmware, cached VREFINT is returned without interrupting streaming; on R184 firmware
        /// where ADC3 busy caused 0 uV during streaming, transparently pauses/queries/resumes.</summary>
        public double RefreshSiliconVref()
        {
            using (BeginCommandBatch())
            {
                EnfCtlResponse info = SendCommand(EnfProtocol.CmdGetInfo, null, _options.CommandTimeoutMs, 2);
                RequireOk(info, "GET_INFO");
                string fw;
                bool wasStreaming;
                AcquisitionRequest prevReq;
                byte prevMode;
                ushort prevDecim;
                bool prevPacked;
                lock (_gate)
                {
                    fw = _caps != null ? _caps.Firmware : "";
                    wasStreaming = (_state == DeviceState.Streaming);
                    prevReq = _request;
                    prevMode = _lastTransferMode;
                    prevDecim = _lastDecimK;
                    prevPacked = _lastPreferPackedRaw;
                }
                DeviceCapabilities refreshed = BuildCapabilities(info.Body, fw);
                if (refreshed.MeasuredVrefVolts <= 0.0 && wasStreaming)
                {
                    Stop();
                    try
                    {
                        info = SendCommand(EnfProtocol.CmdGetInfo, null, _options.CommandTimeoutMs, 2);
                        RequireOk(info, "GET_INFO");
                        refreshed = BuildCapabilities(info.Body, fw);
                    }
                    finally
                    {
                        if (prevReq != null)
                        {
                            Configure(prevReq, prevMode, prevDecim);
                            Start(prevPacked);
                        }
                    }
                }
                lock (_gate)
                {
                    if (_caps != null) _caps.MeasuredVrefVolts = refreshed.MeasuredVrefVolts;
                    else _caps = refreshed;
                }
                return refreshed.MeasuredVrefVolts;
            }
        }

        // R185: false = synchronous Shared TIM6_TRGO across ADC1..ADC3 (default); true = Expert Independent TIM6/TIM8/TIM3.
        private volatile bool _independentAdcTimers;
        private volatile bool _lastAdcPacingEchoed;
        public bool IndependentAdcTimers
        {
            get { return _independentAdcTimers; }
            set { _independentAdcTimers = value; }
        }
        public bool LastAdcPacingEchoed { get { return _lastAdcPacingEchoed; } }

        private readonly object[] _independentAdcClockKeys = { new object(), new object(), new object() };
        public object ClockIdentityForChannel(string channelId)
        {
            // One transport object does not imply one physical sampling
            // clock: Expert mode clocks ADC1/2/3 from TIM6/TIM8/TIM3.
            // Shared 0 is the protocol/firmware DEFAULT and deliberately
            // omits TLV 0x52 even on new firmware, so LastAdcPacingEchoed
            // cannot certify shared mode. Expert 1 uses distinct clocks;
            // an old flash that ignores 1 is still treated conservatively.
            // Actual board pacing needs physical validation.
            if (!_independentAdcTimers) return this;
            switch (channelId)
            {
                case "CH1": return _independentAdcClockKeys[0];
                case "CH2": return _independentAdcClockKeys[1];
                case "CH3": return _independentAdcClockKeys[2];
                default: return null; // unknown ADC cannot assert a shared clock
            }
        }

        // Serializes event subscription changes and snapshot publication.
        private readonly object _dataHandlerGate = new object();
        private EventHandler<DeviceDataEventArgs> _dataHandlers;
        private volatile EventHandler<DeviceDataEventArgs>[] _dataHandlerSnapshot = new EventHandler<DeviceDataEventArgs>[0];
        private long _dataHandlerFaults;
        // R760: frames that carried a pin voltage the linear map cannot
        // produce from a legal i16. Zero on a healthy run; the witness in
        // EmitFrame prints the raw code, the pre/post-trim volts, the vref
        // and the trim's own numbers the first time it is non-zero.
        private long _voltRangeOverruns;
        private EventHandler<EnfRawAdcEventArgs> _rawAdcHandlers;
        private volatile EventHandler<EnfRawAdcEventArgs>[] _rawAdcHandlerSnapshot = new EventHandler<EnfRawAdcEventArgs>[0];
        private long _rawAdcHandlerFaults;
        private EventHandler<PlanarFrameEventArgs> _planarHandlers;
        private volatile EventHandler<PlanarFrameEventArgs>[] _planarHandlerSnapshot = new EventHandler<PlanarFrameEventArgs>[0];
        private long _planarHandlerFaults;
        private long _planarFramesEmitted;
        private long _legacyDoubleChannelConversions;
        private long _wireHandlerFaults;
        private long _errorHandlerFaults;

        public bool SupportsPlanarFrames { get { return true; } }

        public event EventHandler<PlanarFrameEventArgs> PlanarDataAvailable
        {
            add { lock (_dataHandlerGate) { _planarHandlers += value; RefreshPlanarHandlers(); } }
            remove { lock (_dataHandlerGate) { _planarHandlers -= value; RefreshPlanarHandlers(); } }
        }
        private void RefreshPlanarHandlers()
        {
            Delegate[] list = _planarHandlers == null ? new Delegate[0] : _planarHandlers.GetInvocationList();
            var snapshot = new EventHandler<PlanarFrameEventArgs>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (EventHandler<PlanarFrameEventArgs>)list[i];
            _planarHandlerSnapshot = snapshot;
        }
        public long PlanarHandlerFaults { get { return Interlocked.Read(ref _planarHandlerFaults); } }
        public long PlanarFramesEmitted { get { return Interlocked.Read(ref _planarFramesEmitted); } }
        public long LegacyDoubleChannelConversions { get { return Interlocked.Read(ref _legacyDoubleChannelConversions); } }
        /// <summary>Decoded sample frames. Production UDP and TCP sources
        /// enqueue callbacks to the ordered frame-output worker, not the
        /// socket receive or parser-dispatch thread. The worker serializes
        /// frames and keeps their sample-index order. Consumers should still
        /// keep callbacks bounded and marshal UI work to the UI thread.
        /// Direct/test sources retain their source-defined callback thread.</summary>
        public event EventHandler<DeviceDataEventArgs> DataAvailable
        {
            add { lock (_dataHandlerGate) { _dataHandlers += value; RefreshDataHandlers(); } }
            remove { lock (_dataHandlerGate) { _dataHandlers -= value; RefreshDataHandlers(); } }
        }
        private void RefreshDataHandlers()
        {
            Delegate[] list = _dataHandlers == null ? new Delegate[0] : _dataHandlers.GetInvocationList();
            var snapshot = new EventHandler<DeviceDataEventArgs>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (EventHandler<DeviceDataEventArgs>)list[i];
            _dataHandlerSnapshot = snapshot;
        }
        /// <summary>Optional RAW-only pre-calibration observer. On production
        /// stream paths it executes on the ordered frame-output worker, not the
        /// socket or parser thread. Consumers must copy codes synchronously to
        /// a bounded nonblocking queue, NEVER write a file or draw here. No
        /// observer is attached by default; this is NOT an acquisition
        /// integrity guarantee until lifecycle/wire accounting is wired.</summary>
        public event EventHandler<EnfRawAdcEventArgs> RawAdcAvailable
        {
            add { lock (_dataHandlerGate) { _rawAdcHandlers += value; RefreshRawAdcHandlers(); } }
            remove { lock (_dataHandlerGate) { _rawAdcHandlers -= value; RefreshRawAdcHandlers(); } }
        }
        private void RefreshRawAdcHandlers()
        {
            Delegate[] list = _rawAdcHandlers == null ? new Delegate[0] : _rawAdcHandlers.GetInvocationList();
            var snapshot = new EventHandler<EnfRawAdcEventArgs>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (EventHandler<EnfRawAdcEventArgs>)list[i];
            _rawAdcHandlerSnapshot = snapshot;
        }
        /// <summary>Optional fail-fast archive notification: a nonzero board
        /// STATS drop or missing ENFS DSEQ for the active SID was observed.
        /// Control-SID overflow events are NOT attributable to a particular
        /// Run and are intentionally not used. One alert per run. A callback
        /// must schedule Stop on another thread, never call Stop here.</summary>
        public event Action<string> RunIntegrityFaultObserved;
        public long RawAdcHandlerFaults { get { return Interlocked.Read(ref _rawAdcHandlerFaults); } }
        /// <summary>Data callback exceptions since this device was created,
        /// not a lost-sample count. long.MaxValue is a lower bound.</summary>
        public long DataHandlerFaults { get { return Interlocked.Read(ref _dataHandlerFaults); } }
        /// <summary>Wire trace callback exceptions since this device was created.
        /// A bad trace consumer cannot interrupt the acquisition or commands.</summary>
        public long WireHandlerFaults { get { return Interlocked.Read(ref _wireHandlerFaults); } }
        /// <summary>Error observer exceptions since device creation, not lost samples.</summary>
        public long ErrorHandlerFaults { get { return Interlocked.Read(ref _errorHandlerFaults); } }
        /// <summary>UDP diagnostic observer exceptions, or zero for other source types.</summary>
        public long DatagramDiagnosticHandlerFaults
        {
            get { var d = GetUdpIngressSource(); return d == null ? 0 : d.DiagnosticHandlerFaults; }
        }

        /// <summary>Board datagrams the host's bounded dispatch queue refused
        /// (queue full / shutdown / oversize). Zero for non-UDP sources.</summary>
        public long DispatchQueueDroppedDatagrams
        {
            get { var d = GetUdpIngressSource(); return d == null ? 0 : d.QueueDroppedDatagrams; }
        }

        /// <summary>Bytes of board datagrams the bounded dispatch queue refused.</summary>
        public long DispatchQueueDroppedBytes
        {
            get { var d = GetUdpIngressSource(); return d == null ? 0 : d.QueueDroppedBytes; }
        }

        /// <summary>Report §4.4/A-3: the dispatch ingress accounting for one run, or false for sources without diagnostics — the caller must print "unknown", never 0. The UDP source reports drops it was willing to make; the TCP source reports blocking backpressure instead, so its drop fields are a structural invariant (zero — the queue never refuses), NOT a measurement of producer health. The TCP high-water fields are measured.</summary>
        public bool TryGetDispatchIngressDrops(out long queueDrops, out long queueBytes,
            out long byteBudgetDrops, out long timeBudgetDrops,
            out long highWater, out long highWaterBytes,
            out long oversizeDatagrams, out long foreignDatagrams)
        {
            if (GetSelectedStreamTransport() == EnfProtocol.StreamTransportTcp)
            {
                var t = GetTcpIngressSource();
                if (t == null)
                {
                    queueDrops = queueBytes = byteBudgetDrops = timeBudgetDrops = 0;
                    highWater = highWaterBytes = 0;
                    oversizeDatagrams = foreignDatagrams = 0;
                    return false;
                }
                // TCP applies receive-window backpressure: a full dispatch
                // queue blocks the receive loop, nothing is refused, so these
                // are structural zeros, not sampling results. The cost shows up
                // as qwait/qhigh/dispatch_cb in the per-run "TCP run ingress" line.
                queueDrops = 0;
                queueBytes = 0;
                byteBudgetDrops = 0;
                timeBudgetDrops = 0;
                highWater = t.DispatchQueueHighWatermark;
                highWaterBytes = t.DispatchQueueHighWaterBytes;
                // Larger-than-1472-byte records die in the framing decoder as
                // malformed; they never reach the queue. The TCP peer is a
                // single connected board address, so no foreign record exists.
                oversizeDatagrams = 0;
                foreignDatagrams = 0;
                return true;
            }
            var d = GetUdpIngressSource();
            if (d == null)
            {
                queueDrops = queueBytes = byteBudgetDrops = timeBudgetDrops = 0;
                highWater = highWaterBytes = 0;
                oversizeDatagrams = foreignDatagrams = 0;
                return false;
            }
            queueDrops = d.QueueDroppedDatagrams;
            queueBytes = d.QueueDroppedBytes;
            byteBudgetDrops = d.DispatchByteBudgetDrops;
            timeBudgetDrops = d.DispatchTimeBudgetDrops;
            highWater = d.DispatchQueueHighWatermark;
            highWaterBytes = d.DispatchQueueHighWaterBytes;
            oversizeDatagrams = d.OversizeDatagrams;
            foreignDatagrams = d.ForeignDatagrams;
            return true;
        }

        /// <summary>R613: the UDP receive buffer the OS actually granted,
        /// in bytes. 0 = not started or not a UDP source, -1 = the read-back
        /// itself failed. We ASK for 16 MiB; Windows caps SO_RCVBUF at the
        /// stack's maximum and reports success either way, so a request that
        /// quietly left the 64 KiB default would hold only ~47 of our
        /// 1412-byte push datagrams -- about 21 ms of a 3 MB/s stream --
        /// and anything lost in the kernel is invisible to every counter we
        /// keep. Never assume a setter took; read it back and publish it.</summary>
        public int ReceiveBufferBytes
        {
            get { var d = GetUdpIngressSource(); return d == null ? 0 : d.ReceiveBufferBytes; }
        }
        /// <summary>Stream-ingress handler callback exceptions since source
        /// creation; direct sources without diagnostics report zero.</summary>
        public long DatagramHandlerFaults
        {
            get { var d = _stream as IEnfDatagramDiagnostics; return d == null ? 0 : d.HandlerFaults; }
        }
        /// <summary>Receive-pump exceptions over the source lifetime.
        /// Int32.MaxValue is a lower bound, not an exact loss count.</summary>
        public int DatagramReceiveErrors { get { return _stream.ReceiveErrors; } }
        public event EventHandler<DeviceErrorEventArgs> Error;

        /// <summary>R280 (the hardware-FFT parity): one event per 0xFC
        /// FFT-results packet the board streams. Production stream transports
        /// raise it from the ordered frame-output worker; the panel marshals
        /// to its own thread.</summary>
        public event EventHandler<EnfFftResultsEventArgs> FftResultsReceived;

        /// <summary>GPT-F03 (the external audit's EOS item): the board's
        /// END_OF_SESSION — its own produced/sent truth for the session,
        /// in the FIRMWARE's shape (chunk len 8; the SID from the ENFS packet
        /// header). Production stream sources raise it from the ordered
        /// frame-output worker after earlier frame callbacks; the wire line beside it reconciles
        /// the board's own count (the old shape never read the chunk at
        /// all — the real device's EOS was counted garbage).</summary>
        public event Action<EnfEndOfSession> EndOfSessionReceived;

        private readonly object _wireHandlerGate = new object();
        private Action<string> _wireHandlers;
        private volatile Action<string>[] _wireHandlerSnapshot = new Action<string>[0];
        /// <summary>R281 (his order: print the board's wire traffic in the
        /// serial console, in its own color — the console's serial link and
        /// the scope's selected stream link are TWO units): one line per ENFS
        /// packet that ARRIVES and one per command that RIDES the wire. On
        /// production stream transports, packet lines are delivered by the
        /// ordered frame-output worker so a slow console cannot block parser.
        /// Raised ONLY while subscribed —
        /// an off tap is one cached empty-array check per datagram. Each
        /// subscribed observer is isolated so a broken trace sink cannot
        /// suppress the next one.</summary>
        public event Action<string> WireLine
        {
            add { lock (_wireHandlerGate) { _wireHandlers += value; RefreshWireHandlers(); } }
            remove { lock (_wireHandlerGate) { _wireHandlers -= value; RefreshWireHandlers(); } }
        }
        private void RefreshWireHandlers()
        {
            Delegate[] list = _wireHandlers == null ? new Delegate[0] : _wireHandlers.GetInvocationList();
            var snapshot = new Action<string>[list.Length];
            for (int i = 0; i < list.Length; i++) snapshot[i] = (Action<string>)list[i];
            _wireHandlerSnapshot = snapshot;
        }

        /// <summary>Never raised — a live ENF session has no completion event
        /// the app consumes (the board's EOS surfaces via
        /// EndOfSessionReceived, GPT-F03 — with the reconcile line).</summary>
        public event EventHandler Completed { add { } remove { } }

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------

        public void Open()
        {
            EnsureFrameOutputEpochReady("Open");
            lock (_gate)
            {
                if (_logicMaxPerfTransition || _logicConfiguring)
                    throw new InvalidOperationException("Open: a logic transition is in progress.");
                if (_state != DeviceState.Disconnected || _closing || _configuring || _starting || _stopping)
                {
                    throw new InvalidOperationException("Open: the device is already open or a close/configure/start/stop is in progress ("
                        + _state + ").");
                }
            }
            _command.Open();
            if (!_streamSubscribed)
            {
                _stream.DatagramReceived += OnDatagram;
                var diagnostics = _stream as IEnfDatagramDiagnostics;
                if (diagnostics != null)
                {
                    diagnostics.HandlerFault += OnDatagramHandlerFault;
                    diagnostics.ReceiveFailed += OnReceiveFailed;
                }
                _streamSubscribed = true;
            }
            lock (_gate) { _datagramsReceived = 0; _bytesReceived = 0; }   // armed before the socket exists
            try
            {
                // R283: the output consumer must be alive before either
                // production stream dispatcher delivers the first sample frame.
                StartFrameOutputWorker();

                // R31/V2 S1-13: Start lives INSIDE the try — a bind
                // failure must reach the catch's cleanup (stream stop +
                // command close). The old shape ran Start before the try:
                // a thrown Start leaked the command port open until app
                // exit. Stop is safe on a half-started source (its own
                // null guards — see UdpDatagramSource.Stop).
                _stream.Start();
                // The bench's opening law: idle any leftover session FIRST
                // (a dead app may have left one streaming; the blind STOP is
                // capable and cache-safe — its answer, or none, is fine).
                try
                {
                    SendCommand(EnfProtocol.CmdStop, null, 150, 1);
                }
                catch (TimeoutException)
                {
                    // idle device answered nothing after the first try — fine
                }

                // SET_NET: aim the board's stream plane at THIS PC. The
                // firmware's compiled default is the bench wiring
                // (192.168.137.1:50000); sending SET_NET anyway is
                // idempotent and repairs a destination that drifted.
                // enf_ctl.c applies the new destination BEFORE answering,
                // so the answer itself arrives at the NEW destination —
                // a timeout here is NOT fatal (the old destination may
                // simply be wrong); PING below is the gate. When an OK
                // answer does arrive, its echo (TLV 0x06) must be our own
                // six bytes (the echo law).
                byte[] netPayload = EnfProtocol.SetNetPayload(_options.DestIp,
                    (ushort)_options.DestPort);
                try
                {
                    EnfCtlResponse net = SendCommand(EnfProtocol.CmdSetNet,
                        netPayload, 150, 1);
                    if (net.Status == EnfProtocol.StOk)
                    {
                        List<KeyValuePair<byte, byte[]>> netTlvs;
                        byte[] echoed;
                        if (!EnfProtocol.TryParseTlvs(net.Body, 0, net.Body.Length,
                                out netTlvs)
                            || !EnfProtocol.TryFindTlv(netTlvs,
                                EnfProtocol.TagNetDest, out echoed)
                            || echoed.Length != netPayload.Length
                            || echoed[0] != netPayload[0]
                            || echoed[1] != netPayload[1]
                            || echoed[2] != netPayload[2]
                            || echoed[3] != netPayload[3]
                            || echoed[4] != netPayload[4]
                            || echoed[5] != netPayload[5])
                        {
                            throw new InvalidOperationException(
                                "SET_NET echo mismatch — the board refused our "
                                + "destination " + _options.DestIp + ":"
                                + _options.DestPort.ToString(
                                    System.Globalization.CultureInfo.InvariantCulture)
                                + ".");
                        }
                    }
                    // a non-OK status (e.g. ST_ORDER if a session somehow
                    // survived the blind STOP) is not fatal here — PING's
                    // RequireOk will surface the device's own verdict.
                }
                catch (TimeoutException)
                {
                    // the answer went nowhere we can hear — PING decides
                }

                EnfCtlResponse ping = SendCommand(EnfProtocol.CmdPing, null,
                    _options.CommandTimeoutMs, 2);
                RequireOk(ping, "PING");
                string fw = DecodeString(ping.Body, 4);

                EnfCtlResponse info = SendCommand(EnfProtocol.CmdGetInfo, null,
                    _options.CommandTimeoutMs, 2);
                RequireOk(info, "GET_INFO");
                _caps = BuildCapabilities(info.Body, fw);
                if (_options.ApplyStreamTransport)
                    ApplyStreamTransportSelection();
                List<KeyValuePair<byte, byte[]>> bootTlvs;
                byte[] stageDiag;
                if (EnfProtocol.TryParseTlvs(info.Body, 0, info.Body.Length, out bootTlvs)
                    && EnfProtocol.TryFindTlv(bootTlvs, EnfProtocol.TagAdcStageDiagnostics, out stageDiag)
                    && stageDiag != null && stageDiag.Length == 10 && stageDiag[0] == 1)
                {
                    byte flags = stageDiag[1];
                    uint address = ReadU32(stageDiag, 2);
                    uint capacity = ReadU32(stageDiag, 6);
                    Enf.OcsFFT.Core.Log.Warn("ENF boot diagnostics: adc_stage=0x"
                        + address.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)
                        + " flags=0x" + flags.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                        + " sdram=" + ((flags & 0x01) != 0 ? "yes" : "no")
                        + " probe=" + ((flags & 0x02) == 0 ? "not-run" : ((flags & 0x04) != 0 ? "pass" : "FAIL"))
                        + " linker_symbol=" + ((flags & 0x08) != 0 ? "present" : "absent")
                        + " capacity_samples_per_channel=" + capacity.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                // R285: state the TCP ceiling out loud, in the one place a bench
                // reads before it starts a Run. The window/RTT bound is what decides
                // whether a TCP Run can carry the configured load at all; before
                // this line the firmware published the two knobs and no host ever
                // printed them, so "the ceiling is provable from the log" was not
                // true. A silent board is said to be silent, never assumed big.
                if (_caps != null)
                {
                    if (_caps.HasTcpWindow)
                    {
                        Enf.OcsFFT.Core.Log.Info("ENF TCP ceiling: SND_BUF="
                            + _caps.TcpSendBufferBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " B WND="
                            + _caps.TcpWindowBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " B (window/RTT: ~49 Mbit/s at 1.34 ms RTT; 3.00 MS/s x 3ch RAW-8 needs ~74 Mbit/s)"
                            + " — raise TCP_SND_BUF/TCP_WND in lwipopts.h, see docs/ETH_BRINGUP.md step 2b");
                    }
                    else
                    {
                        Enf.OcsFFT.Core.Log.Info("ENF TCP ceiling: not reported by this firmware"
                            + " (tag 0x6A absent or zero) — the window is unknown, not assumed");
                    }
                }
                // R286b: the two numbers the host itself will gate every
                // Configure against. Printing them here is the difference
                // between a run that says WHY it was admitted at 30 MS/s and
                // one that just happens to work: the ceiling is the converter
                // the host believes is behind the protocol, the budget is what
                // it will refuse to exceed. Both are the BOARD's claims, and a
                // log that does not restate them cannot be audited later.
                if (_caps != null)
                {
                    Enf.OcsFFT.Core.Log.Info("ENF admission: converter ceiling="
                        + _caps.MaxSampleRateHz.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz, link budget="
                        + _caps.LinkBudgetBytesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " B/s (" + (_caps.LinkBudgetBytesPerSecond * 8 / 1000000.0)
                            .ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                        + " Mbit/s claim) — the device's own numbers, not the host's assumption");
                }
                lock (_gate) _sampleTimeControlSupported = null;
                // The revision cache is process-wide. An earlier board's
                // 36 MHz proof cannot authorize a new board's first Run.
                AdcSampleTimeTable.ResetSiliconRevision();
                if (AdcSampleTimeTable.IsKnownEnfH743(_caps))
                {
                    List<KeyValuePair<byte, byte[]>> infoTlvs;
                    byte[] revisionBytes;
                    if (EnfProtocol.TryParseTlvs(info.Body, 0, info.Body.Length, out infoTlvs)
                        && EnfProtocol.TryFindTlv(infoTlvs, EnfProtocol.TagAdcRevision, out revisionBytes)
                        && revisionBytes.Length == 4)
                    {
                        uint revision = ReadU32(revisionBytes, 0);
                        if (revision != 0) AdcSampleTimeTable.SetSiliconRevision(revision);
                    }
                }
                _packedRawWidths = ReadPackedRawWidths(info.Body);
            }
            catch (Exception)
            {
                _stream.Stop();
                try { _command.Close(); } catch (Exception) { }
                throw;
            }
            lock (_gate) { _state = DeviceState.Idle; }
        }

        public void Configure(AcquisitionRequest request)
        {
            Configure(request, EnfProtocol.TmRaw, 1);
        }

        /// <summary>R282 (his transfer order): Configure with the wire's
        /// transfer mode + decimation ratio — the aggregate modes pack K
        /// input samples per wire value on the BOARD (RAW/SKIP/AVG/MINMAX/
        /// RMS/SUM, the §2.3 family). RAW keeps the payload byte-identical
        /// to the R278 goldens (the K TLV rides only with the aggregates).
        /// After the echo verifies, EffectiveSampleRateHz carries the
        /// sample grid the app actually receives.</summary>
        public void Configure(AcquisitionRequest request, byte transferMode, ushort decimK)
        {
            Configure(request, transferMode, decimK, false);
        }

        public void Configure(AcquisitionRequest request, byte transferMode, ushort decimK, bool preferPackedRaw)
        {
            EnsureFrameOutputEpochReady("Configure");
            if (request == null) throw new ArgumentNullException("request");
            // the mode laws, client-side first (an honest refusal BEFORE
            // the wire beats a refused wire answer)
            if (transferMode > EnfProtocol.TmSum)
            {
                throw new ArgumentException(
                    "The transfer mode must be RAW(0), MINMAX(1), AVG(2), SKIP(3), RMS(4) or SUM(5) — requested "
                    + transferMode.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            }
            if (decimK < 1)
            {
                throw new ArgumentException("The decimation ratio K must be at least 1.");
            }
            if (transferMode != EnfProtocol.TmRaw && decimK < 2)
            {
                throw new ArgumentException(
                    "An aggregate transfer mode needs K >= 2 — K=1 " +
                    "(RAW itself for SKIP/AVG, or MINMAX doubling the bytes) is a misconfiguration.");
            }
            if (transferMode != EnfProtocol.TmRaw && decimK > EnfStreamLimits.MaxAggregateWindowK)
            {
                throw new ArgumentException("An aggregate transfer window must fit the firmware's "
                    + "2048-sample poll budget (K <= 2048); larger windows cannot make live progress.");
            }
            if (transferMode == EnfProtocol.TmRaw && decimK != 1)
            {
                throw new ArgumentException(
                    "RAW carries every sample — the decimation ratio is meaningless (use an aggregate mode).");
            }
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException("Configure: open the device first.");
                }
                if (_logicMaxPerfTransition)
                    throw new InvalidOperationException("Configure: MAXPERF is changing.");
                if (_starting || _configuring || _closing || _stopping)
                {
                    throw new InvalidOperationException("Configure: START, STOP, Configure or Close is in progress.");
                }
                if (_state != DeviceState.Idle && _state != DeviceState.Armed)
                {
                    throw new InvalidOperationException(
                        "Configure: stop the running acquisition or close a faulted device first.");
                }
                _configuring = true;
                _configurationCancelled = false;
                _lastTransferMode = transferMode;
                _lastDecimK = decimK;
            }
            try { ConfigureCore(request, transferMode, decimK, preferPackedRaw); }
            finally { lock (_gate) { _configuring = false; } }
        }

        private void ConfigureCore(AcquisitionRequest request, byte transferMode, ushort decimK, bool preferPackedRaw)
        {
            string problem = request.Validate(_caps);
            if (problem != null) throw new ArgumentException(problem);

            // R264 (the full ADC chain): the request's resolution rides the
            // SET payload's TagResolution (the wire field always existed;
            // the engine now commands the real ADC register with it). The
            // H7's native set only — an honest refusal beats a silent
            // nearest-rung lie. 0 = the board default (16).
            int bits = request.ResolutionBits;
            if (bits == 0) bits = 16;
            if (bits != 8 && bits != 10 && bits != 12 && bits != 14 && bits != 16)
            {
                throw new ArgumentException(
                    "The ENF board's ADCs run the H7's native 8/10/12/14/16 bits — requested "
                    + bits.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            }
            // The H743 ladder is a silicon register, not a generic
            // acquisition option. An identified non-H743 device gets no SMP
            // TLV or H7 rate ceiling even if a stale session requested one.
            bool h743 = AdcSampleTimeTable.IsKnownEnfH743(_caps);
            int smpX10 = h743 ? request.SampleTimeCyclesX10 : 0;
            if (h743 && (SampleTimeControlSupported == false || smpX10 == 0))
                smpX10 = 85; // verified old firmware always uses its fixed 8.5 c
            if (h743 && smpX10 != 15 && smpX10 != 25 && smpX10 != 85 && smpX10 != 165
                && smpX10 != 325 && smpX10 != 645 && smpX10 != 3875 && smpX10 != 8105)
            {
                throw new ArgumentException(
                    "The ENF board's ADC sampling time runs the H7 ladder "
                    + "(1.5/2.5/8.5/16.5/32.5/64.5/387.5/810.5 cycles) — requested "
                    + (smpX10 / 10.0).ToString("0.0",
                        System.Globalization.CultureInfo.InvariantCulture) + " cycles.");
            }
            byte widthFlag = (byte)(bits == 10 ? 1
                : bits == 12 ? 2
                : bits == 14 ? 4 : 0);
            bool usePackedForBudget = preferPackedRaw
                && transferMode == EnfProtocol.TmRaw
                && widthFlag != 0
                && (_packedRawWidths & widthFlag) != 0;
            long linkBudget = _caps != null && _caps.LinkBudgetBytesPerSecond > 0
                ? _caps.LinkBudgetBytesPerSecond
                : EnfStreamLimits.MaxLinkBudgetBytesPerSecond;
            if (!EnfStreamLimits.FitsLinkBudget(
                    request.SampleRateHz, request.Channels.Count, transferMode, decimK,
                    bits, usePackedForBudget, linkBudget))
            {
                long bps = EnfStreamLimits.StreamAggregateBytesPerSecond(
                    request.SampleRateHz, request.Channels.Count, transferMode, decimK,
                    bits, usePackedForBudget);
                double maxStart = EnfStreamLimits.MaxStartSampleRateHz(
                    request.Channels.Count,
                    _caps != null ? _caps.MaxSampleRateHz : EnfDeviceOptions.RateCeilingHz,
                    transferMode, decimK, bits, usePackedForBudget, linkBudget);
                throw new ArgumentException(
                    "Aggregate wire throughput (" + bps.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " B/s across " + request.Channels.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " channel(s) at " + bits.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "-bit) exceeds the transport link budget ("
                    + linkBudget.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " B/s; max " + maxStart.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                    + " S/s). "
                    + EnfStreamLimits.DescribeRateEscape(
                        request.SampleRateHz, request.Channels.Count, transferMode, decimK,
                        bits, usePackedForBudget, linkBudget));
            }
            // R251 (the R250 mask law): the board's START gate accepts any
            // mask subset of 0x07 (bits 0/1/2 = CH1/CH2/CH3, one ADC per
            // channel) — the request may select any non-empty subset of the
            // caps' channels and the mask is built FROM the request, in
            // caps order. Validate() has already refused unknown ids,
            // duplicates and out-of-window rates; this loop only maps ids to bits.
            var sessionChannels = new List<DeviceChannel>();
            var sessionChannelBytes = new List<byte>();
            byte mask = 0;
            for (int i = 0; i < _caps.Channels.Count && i < 3; i++)
            {
                DeviceChannel channel = _caps.Channels[i];
                foreach (ChannelRequest selected in request.Channels)
                {
                    if (selected.ChannelId == channel.Id)
                    {
                        mask |= (byte)(1 << i);
                        sessionChannels.Add(channel);
                        sessionChannelBytes.Add((byte)i);
                        break;
                    }
                }
            }
            if (mask == 0)
            {
                // R286s: name the channels THIS device actually announced, and
                // name the one that was asked for and is missing. The old
                // sentence said "CH1, CH2 and CH3" to every device, including a
                // two-channel one, and never said which request had failed --
                // which is exactly the "channels make no difference" puzzle he
                // hit at 5 MS/s.
                var available = new List<string>();
                for (int i = 0; i < _caps.Channels.Count && i < 3; i++)
                    available.Add(_caps.Channels[i].Id);
                var asked = new List<string>();
                foreach (ChannelRequest selected in request.Channels)
                    if (selected != null) asked.Add(selected.ChannelId);
                throw new ArgumentException(
                    "This ENF device acquires " + string.Join(", ", available.ToArray())
                    + " (it announced " + _caps.Channels.Count.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " channel(s)) — none of the requested ("
                    + string.Join(", ", asked.ToArray())
                    + ") is one of them. Uncheck the missing channel, or open a "
                    + "device that announces it.");
            }

            // R64 (S2-05 — the defense in depth): enforce real silicon SAR
            // conversion time ceiling for the identified STM32H743 only;
            // an FPGA with a coincidentally low advertised rate is not an H7.
            if (h743)
            {
                double sampleTimeCeilingHz = AdcSampleTimeTable.MaxRateHz(smpX10, bits);
                if (request.SampleRateHz > sampleTimeCeilingHz)
                {
                    throw new ArgumentException(
                        "The ADC cannot run " + request.SampleRateHz.ToString("0",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz at " + (smpX10 / 10.0).ToString("0.0",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " cycles sampling time — the silicon ceiling is "
                        + sampleTimeCeilingHz.ToString("0",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz (a shorter sampling rung or a lower rate).");
                }
            }
            CalTable activeCal = _calibration;
            uint calVrefUv = 0;
            if (activeCal != null && activeCal.IsCalibrated && Math.Abs(activeCal.EffectiveVrefVolts - EnfVolts.DefaultVref) > 1e-6)
            {
                calVrefUv = (uint)Math.Round(activeCal.EffectiveVrefVolts * 1000000.0);
            }
            var config = new EnfAcqConfig
            {
                ChannelsMask = mask,
                ResolutionBits = bits,
                RateHz = (uint)Math.Round(request.SampleRateHz),
                Mode = 0,
                Transfer = transferMode,
                K = decimK,   // R282: the wire's decimation ratio (the old K=1 rode below — CS1912, his compiler again)
                VrefUv = calVrefUv,
                SampleTimeX10 = smpX10,
                AdcPacing = _independentAdcTimers ? (byte)1 : (byte)0
            };
            // Once SET can reach the board, the old echo is no longer safe
            // to start from: a timeout or mismatched reply may still mean
            // the board applied the new settings. Only a verified new echo
            // can arm the host again.
            lock (_gate)
            {
                if (_configurationCancelled || _closing
                    || (_state != DeviceState.Idle && _state != DeviceState.Armed))
                    throw new InvalidOperationException("Configure was cancelled before SET_ACQ_CONFIG.");
                _state = DeviceState.Idle;
            }
            // Recover BEFORE SET_ACQ_CONFIG: the board must flush the old
            // session with its original transfer/K, not with the new recipe.
            // A refusal leaves host Idle and keeps the uncertainty latch.
            bool recoverBeforeConfig;
            lock (_gate) { recoverBeforeConfig = _logicAdcStopUnconfirmed; }
            if (recoverBeforeConfig) RecoverUnconfirmedAdcStop();
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetAcqConfig,
                config.BuildSetPayload(), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_ACQ_CONFIG");
            EnfAcqConfig echoed;
            string echoError;
            // R282q (his 110/130 kHz bench): the firmware's echo is the
            // RESOLVED truth (ENF_ResolveRate — enf_config.c resolves the
            // request onto the 240 MHz timer ladder and echoes the ACTUAL),
            // so an off-ladder request echoes one rung off (110 kHz ->
            // 109 991; 130 kHz -> 130 011) and the old echo == request law
            // read the board's honesty as a stale answer and REFUSED TO
            // RUN. The acceptance now verifies the rate against the
            // LADDER'S OWN TWIN (resolve(request)) or the request itself
            // (an older flash echoing verbatim) — a stale cached echo
            // still fails (it carries the PREVIOUS config's values), and
            // every rate below reads the ECHO, never the request.
            // R286u (HIS SELF-TEST CAUGHT IT): THE ECHO IS VERIFIED AGAINST THIS
            // DEVICE'S OWN LADDER CAP, NOT THE STM32'S 24 MS/s TIMER CAP.
            //
            // This line hard-coded AcqMode0CapHz. That is the 240 MHz timer
            // ladder of the STM32 -- a property of a piece of silicon the
            // SIMULATOR IS NOT -- so an 80 MS/s echo was checked against what a
            // 24 MS/s board would have named, and a perfectly correct answer was
            // reported as "a stale cached answer is suspected". The simulator
            // announced 80, echoed 80, and the HOST refused its own device.
            //
            // This is the third time this exact class has appeared in this round
            // (the board's rate ladder, the announced ceiling, and now the echo
            // verifier): a constant borrowed from hardware the instrument is not.
            // The ladder cap here must come from what the connected device
            // announced, and fall back to the STM32 constant only when the device
            // has not said -- which is the conservative answer for a real board.
            double echoCapHz = _caps != null && _caps.MaxSampleRateHz > 0.0
                ? _caps.MaxSampleRateHz
                : EnfStreamLimits.AcqMode0CapHz;
            // R288: AND THE TWIN APPLIES THE SAME TWO-LAW MODEL AS THE DEVICE.
            //
            // The quantiser belongs to the 240 MHz timer. Resolving the echo
            // against it unconditionally is how `dial 800 M - grid 240 M` was
            // accepted as correct for 25 runs in a row: the device quantised,
            // the host expected exactly that quantisation, so the echo matched
            // and NOTHING in the log could ever report the lie.
            //
            // A device that synthesises its samples (the simulated board) echoes
            // the rate it was asked for; a device that digitises pins echoes the
            // rung. Both are checked, because the host cannot always know which
            // it is talking to -- and accepting EITHER is strictly safer than the
            // old rule, which accepted only the quantised one and would have
            // called an honest synthesised echo stale.
            uint ladderRung = EnfStreamLimits.ResolveRateHz(config.RateHz,
                (uint)Math.Min(echoCapHz, uint.MaxValue));
            uint directRate = config.RateHz < 1u ? 1u
                : (config.RateHz > (uint)Math.Min(echoCapHz, uint.MaxValue)
                    ? (uint)Math.Min(echoCapHz, uint.MaxValue)
                    : config.RateHz);
            uint resolvedRate = directRate;
            bool rateEchoAcceptable(EnfAcqConfig e)
            {
                return e.RateHz == config.RateHz
                    || e.RateHz == directRate
                    || e.RateHz == ladderRung;
            }
            if (!EnfAcqConfig.TryVerifyConfigEcho(response.Body, out echoed, out echoError)
                || echoed.ChannelsMask != config.ChannelsMask
                || !rateEchoAcceptable(echoed)
                || echoed.ResolutionBits != config.ResolutionBits
                || echoed.Transfer != config.Transfer
                // R282: K verifies with the aggregate modes (a RAW session
                // sends no K TLV; the board's own default 1 is the truth)
                || (config.Transfer != EnfProtocol.TmRaw && echoed.K != config.K))
            {
                string why = echoError;
                if (why == null && echoed != null && !rateEchoAcceptable(echoed))
                {
                    why = "the rate echoed " + echoed.RateHz.ToString(
                              System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz (asked " + config.RateHz.ToString(
                              System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz, ladder would name " + ladderRung.ToString(
                              System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz at this cap); this device's ladder (cap "
                        + ((long)echoCapHz).ToString(
                              System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz) names " + resolvedRate.ToString(
                              System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz for this request";
                }
                throw new InvalidOperationException(
                    "SET_ACQ_CONFIG echo mismatch (" +
                    (why ?? "values differ from the request") +
                    ") — a stale cached answer is suspected; re-Configure.");
            }
            // R278: the sample time's echo is OPTIONAL — an old flash
            // skips the tag and keeps its 8.5-cycle hardcode (flagged,
            // never fatal: a working board must keep working); a new
            // flash echoes the rung and a REAL mismatch is fatal (the
            // same stale-answer trap the other values close).
            bool sampleTimeNotEchoedR64;
            if (!h743)
            {
                // A non-STM32 board has no SMPR contract to confirm.
                sampleTimeNotEchoedR64 = false;
            }
            else if (echoed.SampleTimeEchoed)
            {
                sampleTimeNotEchoedR64 = false;
                if (echoed.SampleTimeX10 != config.SampleTimeX10)
                {
                    throw new InvalidOperationException(
                        "SET_ACQ_CONFIG echo mismatch (sample time " +
                        (echoed.SampleTimeX10 / 10.0).ToString("0.0",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " c != the requested " +
                        (config.SampleTimeX10 / 10.0).ToString("0.0",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " c) — a stale cached answer is suspected; re-Configure.");
                }
            }
            else
            {
                sampleTimeNotEchoedR64 = config.SampleTimeX10 != 85;
            }
            // R282: the transfer state from the board's OWN echo + the
            // effective rate the app receives
            // R64 (S1-19 — the tearable group): these fields were written
            // OUTSIDE _gate while other threads read them — x64 writes
            // each atomically, but the GROUP tore (a reader could see the
            // new rate beside the old K). The whole group now rides the
            // same gate as the session state (below), and the getters
            // take the gate.
            byte transferModeR64 = echoed.Transfer;
            ushort decimKR64 = (ushort)(echoed.Transfer == EnfProtocol.TmRaw ? 1 : echoed.K);
            // R282q: the board's OWN word is the grid — the meters, the
            // FFT axis and every frequency read from the ECHOED rate (an
            // off-ladder run at 109 991 Hz must never be measured on a
            // 110 000 Hz assumption: a 90 ppm lie on every tone).
            double effectiveRateR64 = EnfStreamLimits.EffectiveSampleRateHz(
                echoed.RateHz, echoed.Transfer, decimKR64);
            // R281: the board's own echoed config — the applied-settings
            // proof (rate/bits/SMP/channels), surfaced on the panel
            string echoedSummaryR64 =
                (echoed.RateHz / 1000.0).ToString("0.###",
                    System.Globalization.CultureInfo.InvariantCulture) + " kS/s"
                + (echoed.RateHz != config.RateHz
                    ? " (req " + (config.RateHz / 1000.0).ToString("0.###",
                          System.Globalization.CultureInfo.InvariantCulture)
                        + " kS/s, " + (echoed.RateHz > config.RateHz ? "+" : "")
                        + ((long)echoed.RateHz - (long)config.RateHz).ToString(
                              System.Globalization.CultureInfo.InvariantCulture) + " Hz)"
                    : "") + " · "
                + echoed.ResolutionBits.ToString(
                    System.Globalization.CultureInfo.InvariantCulture) + "-bit"
                + (h743
                    ? " · " + (echoed.SampleTimeX10 / 10.0).ToString("0.0",
                        System.Globalization.CultureInfo.InvariantCulture) + " c"
                        + (echoed.SampleTimeEchoed
                            ? "" : " (the flash's default — its echo carried no SMP tag)")
                    : "")
                + " · " + ChannelMaskText(echoed.ChannelsMask)
                + (echoed.Transfer == EnfProtocol.TmRaw
                    ? " · XFER RAW" : " · XFER " + TransferModeText(echoed.Transfer)
                        + " ÷" + echoed.K.ToString(
                            System.Globalization.CultureInfo.InvariantCulture));
            lock (_gate)
            {
                if (_configurationCancelled || _closing || _state != DeviceState.Idle)
                    throw new InvalidOperationException("Configure was cancelled before the verified echo could arm the host.");
                _config = config;
                _request = request;
                _sessionChannels = sessionChannels.ToArray();
                _sessionChannelBytes = sessionChannelBytes.ToArray();
                _state = DeviceState.Armed;
                // R64 (S1-19): one gate hold — every view of this group is
                // a state that actually was.
                _sampleTimeNotEchoed = sampleTimeNotEchoedR64;
                _sampleTimeControlSupported = h743 ? (bool?)echoed.SampleTimeEchoed : null;
                _lastAdcPacingEchoed = echoed.AdcPacingEchoed;
                _transferMode = transferModeR64;
                _decimK = decimKR64;
                _effectiveSampleRateHz = effectiveRateR64;
                _requestedRateHz = config.RateHz;
                _echoedAcqSummary = echoedSummaryR64;
                _boardRateHz = echoed.RateHz;   // GPT-F01: the tstamp grid — the firmware's own cfg->rate (enf_stream.c)
                // R295: and the ORDERED rate when the device states a wider one.
                // Absent (0) means the u32 above is the rate -- a real H743.
                _orderedRateHz64 = echoed.OrderedRateHz;
                _generationRateHz64 = echoed.GenerationRateHz;
            }
        }

        /// <summary>R280 (the hardware-FFT parity): apply the software
        /// analyzer's FFT config onto the BOARD'S engine — the one
        /// command that is deliberately LEGAL WHILE STREAMING (the
        /// analyzer's live-change law; SET_ACQ refuses it). The echo is
        /// verified with the same checksum-AND-values parity as the acq
        /// config. An old flash answers ST_BAD_CMD — the caller reports
        /// "flash predates R280" and keeps the software analyzer (the
        /// honest refusal, never an exception swallowed into silence).</summary>
        public void SetFftConfig(EnfFftConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            // the engine's own laws, checked client-side first (an honest
            // refusal BEFORE the wire beats a refused wire answer)
            if (config.Size < 256u || config.Size > 16384u
                || (config.Size & (config.Size - 1u)) != 0u)
            {
                throw new ArgumentException(
                    "The hardware FFT runs powers of two 256..16384 — requested " +
                    config.Size.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            }
            if (config.Channel > 2)
            {
                throw new ArgumentException(
                    "The hardware FFT reads CH1, CH2 or CH3 (channel 0..2) — requested " +
                    config.Channel.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            }
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetFftConfig: open the device first.");
                }
            }
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetFftConfig,
                config.BuildSetPayload(), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_FFT_CONFIG");
            EnfFftConfig echoed;
            string echoError;
            if (!EnfFftConfig.TryVerifyEcho(response.Body, out echoed, out echoError)
                || echoed.Enable != config.Enable
                || echoed.Window != config.Window
                || echoed.Size != config.Size
                || echoed.Channel != config.Channel)
            {
                throw new InvalidOperationException(
                    "SET_FFT_CONFIG echo mismatch (" +
                    (echoError ?? "values differ from the request") +
                    ") — a stale cached answer is suspected.");
            }
            FftConfigEchoedRemoveDc = echoed.RemoveDc;
        }

        /// <summary>R280: what the board's echo actually carried for
        /// remove-dc (an older flash's echo may omit the tag — the parser
        /// then keeps this build's default, false, and the panel's DC law
        /// falls back to the software side's own checkbox state).</summary>
        public bool FftConfigEchoedRemoveDc { get; private set; }

        // ------------------------------------------------------------------
        // R282m: the AWG upload — the DAC waveform plane. The HOST owns the
        // plan (Core's DacClock integers: N, PSC, ARR — the exactness lives
        // in the clock, never in bent samples); the DEVICE obeys, echoes
        // its own state after every frame, and applies the table the
        // moment the last chunk lands. The echo's integers are the truth.
        // ------------------------------------------------------------------

        /// <summary>Upload one cycle of a waveform to a DAC channel
        /// (0 = DAC1_OUT1/PA4, 1 = DAC1_OUT2/PA5) and START it. The plan
        /// (psc/arr) comes from DacClock.Solve — the caller passes the
        /// solved integers; this method never invents them. Every frame's
        /// echo is verified (points/psc/arr/received); the final echo must
        /// show the table complete and running. Returns the final echo
        /// (the device's own state — the panel displays THESE
        /// numbers).</summary>
        public EnfDacEcho SetDacWaveform(int channel, ushort[] codes, int psc, int arr,
            double targetHz)
        {
            return SetDacWaveform(channel, codes, psc, arr, targetHz, -1);
        }

        /// <summary>R700b: the same upload, with the OUTPUT BUFFER state
        /// riding the config frame itself (0 = OFF/MODE=010, 1 = ON/
        /// MODE=000, 2 = Auto, -1 = say nothing). One frame, one program:
        /// a flash that predates the tag ignores it instead of refusing a
        /// separate call and stranding the upload — which is exactly how
        /// the pin got stuck on its 50/100 Hz bring-up tones on his bench.</summary>
        public EnfDacEcho SetDacWaveform(int channel, ushort[] codes, int psc, int arr,
            double targetHz, int bufferMode)
        {
            if (channel < 0 || channel > 1)
            {
                throw new ArgumentOutOfRangeException("channel",
                    "The board carries two DAC channels (0 = PA4, 1 = PA5).");
            }
            if (codes == null) throw new ArgumentNullException("codes");
            if (codes.Length < 16 || codes.Length > 4096)
            {
                throw new ArgumentException(
                    "The DAC table is 16..4096 codes per cycle — got " + codes.Length + ".");
            }
            if (psc < 0 || psc > 65535 || arr < 0 || arr > 65535)
            {
                throw new ArgumentException(
                    "The timer integers are 16-bit (PSC=" + psc + ", ARR=" + arr + ").");
            }
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetDacWaveform: open the device first.");
                }
            }

            var wave = new EnfDacWave
            {
                Channel = channel,
                Points = codes.Length,
                Psc = psc,
                Arr = arr,
                TargetHz = targetHz,
                BufferMode = bufferMode < 0 ? -1 : (bufferMode > 2 ? 2 : bufferMode)
            };

            using (BeginCommandBatch())
            {
                // 1) the config frame: arms the receiver (received = 0)
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetDac,
                    wave.BuildConfigPayload(), _options.CommandTimeoutMs, 2);
                RequireOk(response, "SET_DAC (config)");
                EnfDacEcho echo = VerifyDacEcho(response, codes.Length, psc, arr, 0, false);

                // 2) the chunks: 510 codes per frame (4 + 2x510 = 1024, the
                // payload ceiling exact); the device appends at its own cursor
                // and the echo must confirm the progress
                int sent = 0;
                while (sent < codes.Length)
                {
                    int count = Math.Min(EnfDacWave.CodesPerChunk, codes.Length - sent);
                    response = SendCommand(EnfProtocol.CmdSetDacData,
                        wave.BuildChunkPayload(codes, sent, count),
                        _options.CommandTimeoutMs, 2);
                    RequireOk(response, "SET_DAC_DATA (chunk)");
                    sent += count;
                    echo = VerifyDacEcho(response, codes.Length, psc, arr, sent,
                        sent == codes.Length);
                }
                RecordActiveDacSession(channel, codes, psc, arr, targetHz);
                return echo;
            }
        }

        /// <summary>R700 (his buffer order, default ON): the DAC's internal
        /// output buffer is a SWITCH, not a side effect of the sample rate.
        /// mode 0 = OFF (MODE=010: the raw R_DAC ≈ 13 kΩ path — full 0..Vref
        /// swing, ~1.7 µs full-scale settle, needs a real load), 1 = ON
        /// (MODE=000: the internal buffer, the 1 Msps characterised path),
        /// 2 = Auto (the legacy rate law). A bare channel+mode frame, so a
        /// RUNNING channel changes path without losing its table or phase;
        /// firmware without the tag ignores it forward-compatibly and the
        /// echo then reports the mode it actually kept (§ENF_TAG_DAC_BUFFER
        /// rides SET_DAC, appended last in ENF_Port).</summary>
        public void SetDacBuffer(int channel, byte mode)
        {
            if (channel < 0 || channel > 1)
            {
                throw new ArgumentOutOfRangeException("channel",
                    "The board carries two DAC channels (0 = PA4, 1 = PA5).");
            }
            if (mode > 2)
            {
                throw new ArgumentOutOfRangeException("mode",
                    "The DAC buffer mode is 0 = OFF, 1 = ON, 2 = Auto.");
            }
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetDacBuffer: open the device first.");
                }
            }
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetDac,
                EnfDacWave.BuildBufferPayload(channel, mode), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_DAC (buffer)");
        }

        /// <summary>R700b: the LIVE switch (a running channel changes path
        /// without a reload). Returns false — never throws — when the flash
        /// predates the tag or the wire is busy: a mode toggle must not be
        /// able to abort a caller's upload. The next SetDacWaveform carries
        /// the same state inside its config frame anyway.</summary>
        public bool TrySetDacBuffer(int channel, byte mode)
        {
            try
            {
                SetDacBuffer(channel, mode);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Stop a DAC channel (the pin parks; the table stays).</summary>
        public void SetDacStop(int channel)
        {
            if (channel < 0 || channel > 1)
            {
                throw new ArgumentOutOfRangeException("channel");
            }
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetDacStop: open the device first.");
                }
            }
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetDac,
                EnfDacWave.BuildStopPayload(channel), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_DAC (stop)");
            ClearActiveDacSession(channel);
        }

        /// <summary>R118 (his dual-DAC bench: channels applied seconds
        /// apart ran at an undefined phase — each apply starts its own
        /// timer): restart every RUNNING DAC channel from sample 0 at
        /// one instant — the shared phase origin. Returns the device's
        /// own restarted-mask (bit0 = CH A/PA4, bit1 = CH B/PA5; 0 =
        /// nothing was playing, an honest no-op). A stopped channel is
        /// never started by this. Unequal frequencies share only t=0
        /// (each channel keeps its own period).</summary>
        public int SetDacSync()
        {
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetDacSync: open the device first.");
                }
            }
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetDac,
                EnfDacWave.BuildSyncPayload(), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_DAC (sync)");
            EnfDacEcho echo;
            string echoError;
            if (!EnfDacEcho.TryVerifyEcho(response.Body, out echo, out echoError))
            {
                throw new InvalidOperationException(
                    "SET_DAC (sync) echo mismatch (" + echoError + ").");
            }
            if (echo.SyncedMask < 0)
            {
                throw new InvalidOperationException(
                    "SET_DAC (sync): the board answered OK but its echo "
                    + "carries no SYNC mask — the firmware predates the "
                    + "phase-sync verb; nothing was verifiably synced.");
            }
            return echo.SyncedMask;
        }

        /// <summary>The per-frame echo law: the board's own integers must
        /// match what we planned, and the received cursor must equal the
        /// progress we made (the completing frame must also be
        /// RUNNING).</summary>
        private EnfDacEcho VerifyDacEcho(EnfCtlResponse response, int points, int psc,
            int arr, int expectedReceived, bool expectRunning)
        {
            EnfDacEcho echo;
            string echoError;
            if (!EnfDacEcho.TryVerifyEcho(response.Body, out echo, out echoError))
            {
                throw new InvalidOperationException(
                    "SET_DAC echo mismatch (" + echoError + ") — a stale cached answer is suspected.");
            }
            if (echo.Points != points || echo.Psc != psc || echo.Arr != arr)
            {
                throw new InvalidOperationException(
                    "SET_DAC echo mismatch: the board holds N=" + echo.Points
                    + " PSC=" + echo.Psc + " ARR=" + echo.Arr
                    + " but the plan was N=" + points + " PSC=" + psc + " ARR=" + arr + ".");
            }
            if (echo.Received != expectedReceived)
            {
                throw new InvalidOperationException(
                    "SET_DAC progress mismatch: the board stored " + echo.Received
                    + " of " + points + " codes but " + expectedReceived
                    + " were sent — a frame was lost or duplicated on the wire.");
            }
            if (expectRunning && !echo.Running)
            {
                throw new InvalidOperationException(
                    "SET_DAC completed the table but the engine did not start"
                    + " (the port refused the apply — check the rate spec).");
            }
            return echo;
        }

        // ------------------------------------------------------------------
        // R148: the PWM output plane — the Digital Output rack's wire.
        // The HOST owns the plan (Core's PwmClockSolver integers: PSC,
        // ARR, CCR + the raw DTG byte; the exactness lives in the
        // clock); the DEVICE obeys and echoes its own output state.
        // The echo's integers are the truth the panel displays and the
        // preview renders from.
        // ------------------------------------------------------------------

        private readonly Dictionary<int, EnfPwmEcho> _pwmEchoed =
            new Dictionary<int, EnfPwmEcho>();

        /// <summary>The device's own PWM state for one output as of the
        /// last verified echo (null = never set this session — the
        /// board powers up with every output parked).</summary>
        public EnfPwmEcho PwmEchoed(int output)
        {
            lock (_gate)
            {
                EnfPwmEcho echo;
                return _pwmEchoed.TryGetValue(output, out echo) ? echo : null;
            }
        }

        /// <summary>Capture the current output epoch for a multi-step producer.
        /// A MAXPERF ON attempt invalidates it, even if OFF follows before
        /// the producer wakes. It does not certify physical pin state.</summary>
        public long CapturePwmSafetyEpoch()
        {
            lock (_gate)
            {
                GuardPwmStartLocked();
                return _pwmSafetyEpoch;
            }
        }

        private void GuardPwmStartLocked()
        {
            if (_logicMaxPerfActive || _logicMaxPerfStateUnknown || _logicMaxPerfTransition)
                throw new InvalidOperationException("PWM start refused: MAXPERF is active, changing or unconfirmed; confirm OFF first.");
            if (_state == DeviceState.Disconnected || _closing)
                throw new InvalidOperationException("PWM start refused: the device is closed or closing.");
        }

        /// <summary>Reserve the wire and verify output admission atomically
        /// with respect to MAXPERF's queued command. An operation admitted
        /// before a transition may finish first; it cannot land after the
        /// MAXPERF command. Stop commands intentionally do not use this gate.</summary>
        public IDisposable BeginPwmOperation(long? expectedEpoch = null)
        {
            IDisposable batch = BeginCommandBatch();
            try
            {
                lock (_gate)
                {
                    GuardPwmStartLocked();
                    if (expectedEpoch.HasValue && expectedEpoch.Value != _pwmSafetyEpoch)
                        throw new InvalidOperationException("PWM operation retired by a MAXPERF request; start it again explicitly.");
                }
                return batch;
            }
            catch
            {
                batch.Dispose();
                throw;
            }
        }

        /// <summary>Run one PWM output with the solved integers (the
        /// caller passes PwmClockSolver's plan; this method never
        /// invents numbers). The echo must confirm every integer we
        /// sent (an absent Dtg/Invert means "keep" — the echo then
        /// tells the board's actual byte). Returns the echo (the
        /// device's own state — the panel displays THESE numbers).</summary>
        public EnfPwmEcho SetPwm(EnfPwmRequest request)
        {
            if (request == null) throw new ArgumentNullException("request");
            GuardPwmOutput(request.Output);
            using (BeginPwmOperation())
            {
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetPwm,
                    request.BuildPayload(), _options.CommandTimeoutMs, 2);
                RequireOk(response, "SET_PWM");
                EnfPwmEcho echo = VerifyPwmEcho(response, request.Output, true);
                if (echo.Psc != request.Psc || echo.Arr != request.Arr
                    || echo.Ccr != request.Ccr
                    || (request.Dtg >= 0 && echo.Dtg != request.Dtg)
                    || (request.Invert >= 0 && echo.Invert != (request.Invert != 0)))
                {
                    throw new InvalidOperationException(
                        "SET_PWM echo mismatch: requested PSC=" + request.Psc
                        + " ARR=" + request.Arr + " CCR=" + request.Ccr
                        + (request.Dtg >= 0 ? " DTG=" + request.Dtg : "")
                        + (request.Invert >= 0 ? " INVERT=" + request.Invert : "")
                        + " but the board reports PSC=" + echo.Psc
                        + " ARR=" + echo.Arr + " CCR=" + echo.Ccr
                        + " DTG=" + echo.Dtg + " INVERT=" + (echo.Invert ? 1 : 0)
                        + " — the board's numbers are the truth; the rack "
                        + "was NOT updated locally.");
                }
                lock (_gate) { _pwmEchoed[request.Output] = echo; }
                return echo;
            }
        }

        /// <summary>Stop one PWM output (the pin parks at its idle
        /// level; the timer keeps running for its other outputs).</summary>
        public EnfPwmEcho SetPwmStop(int output)
        {
            GuardPwmOutput(output);
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetPwm,
                EnfPwmRequest.BuildStopPayload(output),
                _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_PWM (stop)");
            EnfPwmEcho echo = VerifyPwmEcho(response, output, false);
            lock (_gate) { _pwmEchoed[output] = echo; }
            return echo;
        }

        private void GuardPwmOutput(int output)
        {
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected)
                {
                    throw new InvalidOperationException(
                        "SetPwm: open the device first.");
                }
                if (_caps != null && _caps.PwmOutputs.Count > 0
                    && (output < 0 || output >= _caps.PwmOutputs.Count))
                {
                    throw new ArgumentOutOfRangeException("output",
                        "This board describes " + _caps.PwmOutputs.Count
                        + " PWM outputs (0.." + (_caps.PwmOutputs.Count - 1)
                        + "); output " + output + " does not exist.");
                }
            }
            if (output < 0 || output > 255)
            {
                throw new ArgumentOutOfRangeException("output");
            }
        }


        /// <summary>R151: upload + run a variable-duty pattern (a table
        /// of per-period CCR values the board's DMA loops forever).
        /// The plan lands first (SET_PWM_PATTERN), then the table in
        /// 255-word binary chunks (the ctl MaxPayload law); every echo
        /// verifies the plan + progress, and the final echo verifies
        /// the content sum (FNV-1a) and Running. Any refusal throws —
        /// the pin then keeps whatever it was doing before (the board
        /// only swaps drivers when a table completes).</summary>
        public EnfPwmPatternEcho SetPwmPattern(EnfPwmPatternRequest request, uint[] table)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length != request.Points)
            {
                throw new ArgumentException(
                    "The table (" + table.Length + " words) must match the "
                    + "plan's Points (" + request.Points + ").", "table");
            }
            for (int i = 0; i < table.Length; i++)
            {
                if (table[i] > request.Arr + 1)
                {
                    throw new ArgumentOutOfRangeException("table",
                        "table[" + i + "] = " + table[i] + " exceeds ARR+1 ("
                        + (request.Arr + 1) + ") — the board would refuse it.");
                }
            }
            GuardPwmOutput(request.Output);
            // R153: the WHOLE upload is one unit on the wire — the plan,
            // every chunk and the content verify. Before, another thread's
            // SET_PWM could land BETWEEN chunks (the board's shared
            // staging + per-output plan then refuse or apply the wrong
            // table — his serial-interference report).
            using (BeginPwmOperation())
            {
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetPwmPattern,
                request.BuildPayload(), _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_PWM_PATTERN");
            EnfPwmPatternEcho echo = VerifyPwmPatternEcho(response, request.Output);
            if (echo.Psc != request.Psc || echo.Arr != request.Arr
                || echo.Points != request.Points || echo.Received != 0)
            {
                throw new InvalidOperationException(
                    "SET_PWM_PATTERN plan echo mismatch: requested PSC="
                    + request.Psc + " ARR=" + request.Arr + " points="
                    + request.Points + " but the board reports PSC=" + echo.Psc
                    + " ARR=" + echo.Arr + " points=" + echo.Points
                    + " received=" + echo.Received + ".");
            }
            const int ChunkWords = 255;   // 4 + 255*4 = 1024 = ctl MaxPayload
            int sent = 0;
            while (sent < table.Length)
            {
                int n = Math.Min(ChunkWords, table.Length - sent);
                response = SendCommand(EnfProtocol.CmdSetPwmPatternData,
                    EnfPwmPatternRequest.BuildChunkPayload(request.Output, table, sent, n),
                    _options.CommandTimeoutMs, 2);
                RequireOk(response, "SET_PWM_PATTERN_DATA");
                sent += n;
                echo = VerifyPwmPatternEcho(response, request.Output);
                if (echo.Received != sent)
                {
                    throw new InvalidOperationException(
                        "SET_PWM_PATTERN_DATA progress mismatch: sent " + sent
                        + " words, the board stored " + echo.Received + ".");
                }
            }
            uint wantSum = EnfPwmPatternRequest.TableSum(table);
            if (!echo.Running || echo.Sum != wantSum)
            {
                throw new InvalidOperationException(
                    "SET_PWM_PATTERN completed but the board reports "
                    + (echo.Running ? "running" : "NOT running") + " with sum 0x"
                    + echo.Sum.ToString("X8") + " (our table sums to 0x"
                    + wantSum.ToString("X8") + ") — the table on the board "
                    + "is not the table we sent.");
            }
            return echo;
            }   // R153: the upload lease ends here (one atomic unit)
        }

        /// <summary>R151: stop a running pattern (the pin parks; the
        /// plan stays on the board — re-uploading only needs the data
        /// plane again after a fresh plan frame).</summary>
        public EnfPwmPatternEcho SetPwmPatternStop(int output)
        {
            GuardPwmOutput(output);
            EnfCtlResponse response = SendCommand(EnfProtocol.CmdSetPwmPattern,
                EnfPwmPatternRequest.BuildStopPayload(output),
                _options.CommandTimeoutMs, 2);
            RequireOk(response, "SET_PWM_PATTERN (stop)");
            EnfPwmPatternEcho echo = VerifyPwmPatternEcho(response, output);
            if (echo.Running)
            {
                throw new InvalidOperationException(
                    "SET_PWM_PATTERN stop was ACKed but the board reports "
                    + "the pattern STILL running.");
            }
            return echo;
        }

        private EnfPwmPatternEcho VerifyPwmPatternEcho(EnfCtlResponse response, int output)
        {
            EnfPwmPatternEcho echo;
            string echoError;
            if (!EnfPwmPatternEcho.TryVerifyEcho(response.Body, out echo, out echoError)
                || !echo.HasOutput || !echo.HasPsc || !echo.HasArr
                || !echo.HasPoints || !echo.HasReceived || !echo.HasSum
                || !echo.HasRunning)
            {
                throw new InvalidOperationException(
                    "SET_PWM_PATTERN echo mismatch (" + (echoError ?? "an echo field is missing")
                    + ") — the reply is not a complete pattern state report "
                    + "(a pre-R151 flash answers 'bad command' instead).");
            }
            if (echo.Output != output)
            {
                throw new InvalidOperationException(
                    "SET_PWM_PATTERN echo names output " + echo.Output + ", not "
                    + output + " — a stale cached answer is suspected.");
            }
            return echo;
        }

        private EnfPwmEcho VerifyPwmEcho(EnfCtlResponse response, int output,
                                         bool expectRunning)
        {
            EnfPwmEcho echo;
            string echoError;
            if (!EnfPwmEcho.TryVerifyEcho(response.Body, out echo, out echoError)
                || !echo.HasOutput || !echo.HasRunning || !echo.HasPsc
                || !echo.HasArr || !echo.HasCcr || !echo.HasDtg || !echo.HasInvert)
            {
                throw new InvalidOperationException(
                    "SET_PWM echo mismatch (" + (echoError ?? "an echo field is missing")
                    + ") — the reply is not a complete PWM state report.");
            }
            if (echo.Output != output)
            {
                throw new InvalidOperationException(
                    "SET_PWM echo names output " + echo.Output + ", not "
                    + output + " — a stale cached answer is suspected.");
            }
            if (echo.Running != expectRunning)
            {
                throw new InvalidOperationException(
                    "SET_PWM was ACKed but the board reports the output "
                    + (expectRunning ? "NOT running (the port refused the apply)"
                                      : "STILL running"));
            }
            return echo;
        }

        private byte _transferMode;
        private ushort _decimK;
        private double _effectiveSampleRateHz;
        private uint _requestedRateHz;
        /// <summary>
        /// R295: THE DIALED RATE AND THE GENERATED RATE, kept apart on purpose.
        ///
        /// His log repeats one sentence 115 times -- "dial 20000.00 M  grid
        /// 4294.97 M" -- and 80 of those lines also printed "meas=-,-,-". The
        /// two numbers were never wrong. What was missing was a way for anything
        /// downstream to KNOW that 20 GS/s was the order and 4.29 GS/s was the
        /// timebase the samples were truly generated on.
        ///
        /// The simulator now states both (TagOrderedRateHz64 / TagGenerationRateHz64)
        /// on the sessions where they differ. These fields are that statement.
        /// 0 means "the device did not distinguish them", which is the truth for
        /// a real H743 and for every session inside the u32 rate field.
        /// </summary>
        private double _orderedRateHz64;
        private double _generationRateHz64;

        /// <summary>R282: the session's wire transfer mode (the board's
        /// own echo, not our request). R64 (S1-19): the getter takes the
        /// gate — the whole echo group is one consistent view.</summary>
        public byte TransferMode { get { lock (_gate) { return _transferMode; } } }

        /// <summary>R282: the session's decimation ratio (the echo's).
        /// R64 (S1-19): same law as the group.</summary>
        public ushort DecimK { get { lock (_gate) { return _decimK; } } }

        /// <summary>R282: the sample grid the app actually receives after
        /// the board's aggregation — EnfStreamLimits.EffectiveSampleRateHz
        /// (one law; the scope's meters, the display and the analyzers'
        /// time axis all ride it). R64 (S1-19): same law as the
        /// group.</summary>
        public double EffectiveSampleRateHz { get { lock (_gate) { return _effectiveSampleRateHz; } } }

        /// <summary>R282q: the REQUESTED rate (the ladder's twin in
        /// EchoedAcqSummary names the delta when the resolved echo
        /// differs — 110 kHz asks, 109.991 kHz runs). R64 (S1-19): same
        /// law as the group.</summary>
        public uint RequestedRateHz { get { lock (_gate) { return _requestedRateHz; } } }

        /// <summary>R295: the rate the device was ORDERED to acquire at (the
        /// dial), when the device states it. Equals the effective rate when the
        /// device drew no distinction -- so a caller never special-cases a real
        /// H743. THIS IS NOT A GRID: relabelling an axis with it would be the
        /// exact lie that makes every frequency reading wrong by K.</summary>
        public double OrderedRateHz
        {
            get
            {
                lock (_gate)
                {
                    return _orderedRateHz64 > 0.0 ? _orderedRateHz64 : (double)_effectiveSampleRateHz;
                }
            }
        }

        /// <summary>R295: the timebase the samples are ACTUALLY on (the grid), as
        /// the device stated it. Equals the effective rate when the device drew no
        /// distinction. This -- never OrderedRateHz -- is what a chart axis, a
        /// period or a frequency must be derived from.</summary>
        public double GenerationRateHz
        {
            get
            {
                lock (_gate)
                {
                    return _generationRateHz64 > 0.0 ? _generationRateHz64 : (double)_effectiveSampleRateHz;
                }
            }
        }

        /// <summary>True when the device ordered more than it can deliver in one
        /// sample per index -- i.e. the samples ride K decimation and the grid is
        /// legitimately narrower than the dial. A readout must say so; it must not
        /// hide it by scaling the axis.</summary>
        public bool IsRateDecimated
        {
            get
            {
                lock (_gate)
                {
                    return _orderedRateHz64 > 0.0
                        && _orderedRateHz64 > (double)_effectiveSampleRateHz * 1.0001;
                }
            }
        }

        private void RecoverUnconfirmedAdcStop()
        {
            // Only a board-ACKed STOP can recover unknown hardware ownership.
            // On failure keep the latch and do not modify the old board config.
            EnfCtlResponse recovery = SendCommand(EnfProtocol.CmdStop, null,
                _options.CommandTimeoutMs, _options.StopRetries);
            if (recovery == null || recovery.Status != EnfProtocol.StOk)
            {
                byte status = recovery == null ? (byte)0xFF : recovery.Status;
                throw new InvalidOperationException("Prior ADC STOP was unconfirmed; recovery STOP returned 0x"
                    + status.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                    + ". No new configuration/START was sent. Check the board's STOP/freeze fault; if recovery remains refused, reset/reflash the board.");
            }
            lock (_gate) { _logicAdcStopUnconfirmed = false; }
        }

        /// <summary>Legacy START: never opt into a new wire format.</summary>
        public void Start() { Start(false); }

        /// <summary>Optionally request packed RAW for this START only. Older
        /// firmware, RAW8/16 and aggregates remain on their legacy formats.</summary>
        public void Start(bool preferPackedRaw)
        {
            EnsureFrameOutputEpochReady("Start");
            byte packedBits = 0, packedMask = 0;
            bool recoverUnconfirmedStop, requestReplay, replayRequired;
            lock (_gate)
            {
                if (_logicMaxPerfTransition || _logicMaxPerfStateUnknown || _logicMaxPerfActive)
                    throw new InvalidOperationException("Start: MAXPERF is active or unconfirmed; confirm OFF first.");
                if (_state != DeviceState.Armed || _starting || _configuring || _closing || _stopping)
                {
                    throw new InvalidOperationException(
                        "Start: configure a request first and wait for any prior START (state " + _state + ").");
                }
                // A failed/timeout STOP leaves the board's physical state
                // unknown, even though the host has returned to Idle.
                recoverUnconfirmedStop = _logicAdcStopUnconfirmed;
                bool rawTransfer = _config != null && _config.Transfer == EnfProtocol.TmRaw;
                bool archiveObserver = _rawAdcHandlerSnapshot.Length != 0;
                bool planarObserver = _planarHandlerSnapshot.Length != 0;
                if (_udpReplayPolicy == UdpReplayPolicy.Disabled && archiveObserver && rawTransfer)
                    throw new InvalidOperationException("RAW archive requires replay; replay policy cannot be Disabled.");
                replayRequired = _udpReplayPolicy == UdpReplayPolicy.Required || (rawTransfer && archiveObserver);
                if (replayRequired && !rawTransfer)
                    throw new InvalidOperationException("Required ENF packet replay is only supported for RAW acquisition.");
                requestReplay = rawTransfer && (replayRequired || _udpReplayPolicy == UdpReplayPolicy.BestEffort
                    || (_udpReplayPolicy == UdpReplayPolicy.Auto && planarObserver));
                _replaySetupStatus = requestReplay ? "pending" : "disabled";
                // Finals belong to one completed STOP only. Once a fresh
                // START is attempted, an older response cannot describe it.
                LastFinals = default(EnfSessionFinals); // START epoch
                _publishedEndOfSession = null;
                _parsedEndOfSession = null;
                _lastPreferPackedRaw = preferPackedRaw;
                _packedRawActive = false;
                if (preferPackedRaw && _config != null && _config.Transfer == EnfProtocol.TmRaw)
                {
                    int widthFlag = _config.ResolutionBits == 10 ? 1
                        : _config.ResolutionBits == 12 ? 2 : _config.ResolutionBits == 14 ? 4 : 0;
                    if (widthFlag != 0 && (_packedRawWidths & widthFlag) != 0)
                    {
                        packedBits = (byte)_config.ResolutionBits;
                        packedMask = _config.ChannelsMask;
                    }
                }
                // Open the window before START can be sent. The receive pump
                // copies each actual ENFS packet before its reusable buffer dies.
                _startupPackets.Clear();
                _startupBytes = _startupBuffered = _startupReplayed = _startupPeakBytes = 0;
                _startupUnbuffered = 0;
                _startupOverflow = _startupCancelled = false;
                _startupControlParser = new EnfStreamParser();
                _starting = true;
                _startupBuffering = true;
            }
            bool startSent = false;
            bool ingressDiagnosticsStarted = false;
            IEnfRunIngressDiagnostics ingressDiagnostics = GetActiveRunIngressDiagnostics();
            try
            {
                if (recoverUnconfirmedStop) RecoverUnconfirmedAdcStop();
                if (requestReplay)
                {
                    EnfCtlResponse setup = SendCommand(EnfProtocol.CmdReplaySetup,
                        new byte[] { 1 }, _options.CommandTimeoutMs, 2);
                    if (!replayRequired && setup != null && (setup.Status == EnfProtocol.StBadCmd
                        || setup.Status == EnfProtocol.StUnsupported))
                    {
                        // Explicit refusal guarantees setup was not applied.
                        // Timeout, malformed ACK and other statuses remain
                        // fatal: the board state must not be guessed.
                        requestReplay = false;
                        lock (_gate) _replaySetupStatus = "unsupported";
                    }
                    else
                    {
                        RequireOk(setup, "RAW ENF packet replay setup");
                        if (setup.Body == null || setup.Body.Length != 1 || setup.Body[0] != 1)
                            throw new InvalidOperationException("RAW ENF packet replay version was not confirmed; acquisition was not started.");
                        lock (_gate) _replaySetupStatus = "enabled";
                    }
                }
                bool packed = packedBits != 0;
                byte[] startPayload = packed
                    ? new byte[] { (byte)'P', (byte)'K', EnfProtocol.PackedRawVersion, packedBits }
                    : null;
                if (ingressDiagnostics != null)
                {
                    ingressDiagnostics.BeginAcquisitionDiagnostics();
                    ingressDiagnosticsStarted = true;
                }
                BeginHostProfile();
                startSent = true;
                EnfCtlResponse response = SendCommand(EnfProtocol.CmdStart, startPayload,
                    _options.CommandTimeoutMs, 2);
                // These statuses explicitly refuse the extended command before
                // START; a stale capability / older flash may safely retry the
                // legacy empty START. Never retry PARAM, timeout or an OK with
                // a malformed ACK: the board may be running, so STOP and fail.
                if (packed && response != null && (response.Status == EnfProtocol.StBadLen
                    || response.Status == EnfProtocol.StUnsupported))
                {
                    packed = false;
                    response = SendCommand(EnfProtocol.CmdStart, null, _options.CommandTimeoutMs, 2);
                }
                RequireStartOk(response);
                if (response.Body.Length < 1)
                    throw new InvalidOperationException("START response carried no sid.");
                if (response.Body[0] == 0)
                    throw new InvalidOperationException("START returned sid 0.");
                if (packed && (response.Body.Length != 5 || response.Body[1] != (byte)'P'
                    || response.Body[2] != (byte)'K' || response.Body[3] != EnfProtocol.PackedRawVersion
                    || response.Body[4] != packedBits))
                    throw new InvalidOperationException("Packed RAW START ACK did not confirm the requested version and width.");
                lock (_gate)
                {
                    if (_startupCancelled || _state != DeviceState.Armed)
                        throw new InvalidOperationException("START was cancelled before its SID was applied.");
                    _sid = response.Body[0];
                    _sessionEmitted = 0;
                    SumWindowsEmitted = 0;
                    LastSumWindow = 0;
                    _unpositionableAxisFrames = _unpositionableAxisSamples = 0;
                    _packedNarrowSamples = _packedEscape16Samples = 0;
                    _malformedAnnounced = false;
                    _ambiguousSequenceAnnounced = false;
                    _timestampUnusableAnnounced = false;
                    _timestampQuantizedAnnounced = false;
                    _fractionalGapAnnounced = false;
                    _sessionWireIndex = 0;
                    _wireAxisEstimated = false;
                    _runIntegrityFaultAnnounced = false;
                    LastStatsValue = null; // do not reuse a preceding Run's STATS
                    _wireGapSamples = 0;
                    _prevDataT = 0;
                    _prevDataTValid = false;
                    _prevGridReal = 0;
                    _prevSampleIndex = 0;
                    _prevSampleIndexValid = false;
                    _parser.Reset();
                    if (packed) _parser.ConfigurePackedRaw(_sid, packedMask, packedBits);
                    else _parser.ConfigureLegacySession(_sid, _config.ChannelsMask, _transferMode);
                    _packedRawActive = packed;
                    // Do not clear _pending here: the FIFO may already have
                    // admitted another command, whose answer belongs to it.
                    _state = DeviceState.Streaming;
                }
                // No _gate -> _repairGate inversion: the receive plane is
                // still buffering until this epoch is ready to replay.
                StartOrderedRecovery(requestReplay, response.Body[0]);
                ReplayStartupDatagrams();
            }
            catch
            {
                lock (_gate)
                {
                    _startupBuffering = false;
                    _startupControlParser = null;
                    _startupPackets.Clear();
                    _startupBytes = 0;
                    _sid = 0;
                    _packedRawActive = false;
                    // Even a timed-out START might have run on the board;
                    // STOP is best-effort and does not validate our old arm.
                    // Require a fresh Configure before another START.
                    if (_state == DeviceState.Streaming || _state == DeviceState.Armed)
                        _state = DeviceState.Idle;
                }
                // If START's buffered replay failed after the SID was
                // published, retire its repair worker and held packets too.
                // Never let an old epoch's replay command/stream suffix bleed
                // into a later Configure/START or keep an idle device armed.
                StopOrderedRecovery();
                // No START was sent when the recovery STOP itself refused.
                // Otherwise even a malformed/lost START ACK could mean the
                // board is running. Only an OK STOP confirms physical idle;
                // retain uncertainty across Configure/Start if cleanup fails.
                if (startSent)
                {
                    bool confirmed = false;
                    try
                    {
                        EnfCtlResponse cleanup = SendCommand(EnfProtocol.CmdStop, null, 150, 1);
                        confirmed = cleanup != null && cleanup.Status == EnfProtocol.StOk;
                    }
                    catch (Exception) { }
                    lock (_gate) { _logicAdcStopUnconfirmed = !confirmed; }
                }
                if (!WaitForFramePipelineIdle(5000))
                {
                    lock (_gate)
                    {
                        _wireAxisEstimated = true;
                        _frameOutputDrainUnconfirmed = true;
                    }
                    Enf.OcsFFT.Core.Log.Warn("ENF frame-output pipeline did not drain within 5 s after failed START; the next acquisition epoch is blocked.");
                }
                if (ingressDiagnosticsStarted)
                {
                    string ingressLine = ingressDiagnostics.EndAcquisitionDiagnostics("START-FAILED");
                    if (!string.IsNullOrEmpty(ingressLine))
                        Enf.OcsFFT.Core.Log.Warn(ingressLine);
                }
                string hostProfileLine = EndHostProfile("START-FAILED");
                if (!string.IsNullOrEmpty(hostProfileLine))
                    Enf.OcsFFT.Core.Log.Warn(hostProfileLine);
                throw;
            }
            finally
            {
                // Retain the transaction lease through failure cleanup too:
                // an old best-effort STOP must not stop a newly started run.
                lock (_gate) { _starting = false; }
            }
        }

        private void ReplayStartupDatagrams()
        {
            while (true)
            {
                byte[] packet = null;
                bool replayComplete = false;
                lock (_gate)
                {
                    if (_startupCancelled || _state != DeviceState.Streaming)
                        throw new InvalidOperationException("START was interrupted while replaying its buffered data.");
                    if (_startupPackets.Count == 0)
                    {
                        _startupBuffering = false;
                        _startupControlParser = null;
                        if (_startupOverflow)
                            throw new InvalidOperationException("START buffer overflow: " + _startupUnbuffered
                                + " datagram(s) were not retained; the run is incomplete. A best-effort STOP will be requested; board state is unconfirmed.");
                        replayComplete = true;
                    }
                    else
                    {
                        packet = _startupPackets.Dequeue();
                        _startupBytes -= packet.Length;
                    }
                }
                if (replayComplete)
                {
                    // The START prefix is processed synchronously on this
                    // caller thread, preserving the pre-worker START contract.
                    return;
                }
                // No gate is held across callbacks. New arrivals remain in
                // the FIFO, while their control responses can still pass.
                OnOrderedSessionDatagram(packet, packet.Length, true, true);
                lock (_gate) { _startupReplayed++; }
            }
        }

        public void Stop()
        {
            bool acknowledged;
            StopCore(false, 0, out acknowledged);
        }

        /// <summary>Opt-in archive STOP: wait off the UI thread for the
        /// firmware's same-SID UDP END_OF_SESSION after STOP ACK. The SID
        /// remains live during the wait so late data callbacks can reach
        /// the archive. False means the marker was not seen before timeout.
        /// Even true is NOT proof of lossless delivery: compare independent
        /// counts, sequence gaps, writer verdict and board overflows.</summary>
        public bool StopAndObserveTail(int timeoutMs)
        {
            bool stopAcknowledged;
            return StopAndObserveTail(timeoutMs, out stopAcknowledged);
        }

        /// <summary>Returns the END_OF_SESSION observation separately from
        /// the STOP acknowledgement. A false marker result does not imply that
        /// STOP failed; inspect stopAcknowledged for the independent ACK verdict.</summary>
        public bool StopAndObserveTail(int timeoutMs, out bool stopAcknowledged)
        {
            stopAcknowledged = false;
            if (timeoutMs < 0) throw new ArgumentOutOfRangeException("timeoutMs");
            return StopCore(true, timeoutMs, out stopAcknowledged);
        }

        /// <summary>
        /// True when the device answered BUSY with the three-byte "DRN" body,
        /// meaning it still holds a buffered tail and refused to discard it.
        /// </summary>
        private static bool IsTailDrainRefusal(byte status, byte[] body, int bodyLength)
        {
            return status == EnfProtocol.StBusy
                && body != null
                && bodyLength >= 3
                && body[0] == (byte)'D'
                && body[1] == (byte)'R'
                && body[2] == (byte)'N';
        }

        private static bool HasNonZero(uint[] values)
        {
            if (values == null) return false;
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] != 0u) return true;
            }
            return false;
        }

        /// <summary>
        /// Classifies how the session ended. Order matters: a hardware fault
        /// outranks a capacity stop, because the capacity flag can be set on a
        /// run that also lost samples in hardware.
        /// </summary>
        public AcquisitionStopReason ClassifyStop(
            bool userInitiated,
            byte stopStatus,
            byte[] stopBody,
            int stopBodyLength,
            bool eosReceived,
            bool capacityEventSeen,
            uint[] adcOvr,
            uint[] adcDmaError,
            bool transportAlive,
            byte firmwareStopReason)   // 0 when Task 4 firmware was not flashed
        {
            if (!transportAlive)
            {
                return AcquisitionStopReason.TransportLost;
            }

            if (HasNonZero(adcOvr) || HasNonZero(adcDmaError))
            {
                return AcquisitionStopReason.DeviceHardwareFault;
            }

            // Firmware told us directly (Task 4 present). The wire values are
            // pinned in firmware/enf_internal.h (enf_stop_reason_t):
            //   0 NONE  1 HOST_REQUEST  2 CAPACITY  3 FREEZE_FAULT
            //   4 TX_REFUSED  5 LINK_LOST
            // 0 is "not flashed / not started" and stays on the fall-through.
            // 1 and 5 are terminal facts too: HOST_REQUEST means the board
            // acked a normal STOP and sent EOS; LINK_LOST means the transport
            // went away. Neither is a capacity or freeze event.
            switch (firmwareStopReason)
            {
                case 1: return AcquisitionStopReason.UserRequested;
                case 2: return AcquisitionStopReason.DeviceCapacityStop;
                case 3: return AcquisitionStopReason.DeviceFreezeFault;
                case 4: return AcquisitionStopReason.DeviceTxRefused;
                case 5: return AcquisitionStopReason.TransportLost;
            }

            if (IsTailDrainRefusal(stopStatus, stopBody, stopBodyLength))
            {
                return AcquisitionStopReason.DeviceTxRefused;
            }

            if (capacityEventSeen)
            {
                return AcquisitionStopReason.DeviceCapacityStop;
            }

            if (stopStatus == EnfProtocol.StBusy && !eosReceived)
            {
                return AcquisitionStopReason.DeviceFreezeFault;
            }

            if (userInitiated && eosReceived)
            {
                return AcquisitionStopReason.UserRequested;
            }

            return AcquisitionStopReason.Unknown;
        }

        private bool StopCore(bool observeTail, int timeoutMs, out bool stopAcknowledged)
        {
            stopAcknowledged = false;
            byte stoppingSid;
            lock (_gate)
            {
                // Never enqueue a second STOP behind the first: it can
                // outlive the first transition to Idle and target a later run.
                // A synchronous caller gets an explicit refusal, not a
                // false claim that the still-pending STOP has completed.
                if (_stopping || _closing)
                    throw new InvalidOperationException("Stop: STOP or Close is already in progress.");
                // Stop may race a pending START. Mark cancellation before
                // queuing STOP so an eventual SID can never resurrect it.
                if (_startupBuffering) _startupCancelled = true;
                // FireError retires the host stream immediately, but a board
                // may still be acquiring under this SID. The owner must still
                // attempt STOP once; retain Faulted until Close, and never
                // promise the board stopped when its acknowledgement is lost.
                else if (_state != DeviceState.Streaming
                    && !(_state == DeviceState.Faulted && _sid != 0)) return false; // otherwise a no-op
                stoppingSid = _sid;
                _stopping = true;
                // Invalidate before waiting: a timeout or failed STOP cannot
                // leave an earlier session's finals looking current.
                LastFinals = default(EnfSessionFinals); // before STOP command
            }
            try
            {
                EnfCtlResponse response;
                try
                {
                    // The last STOP CTL response is kept for the stop-reason
                    // classifier (Task 5): a BUSY/DRN answer proves the wire
                    // answered, a timeout proves nothing answered.
                    lock (_gate)
                    {
                        _lastStopResponseReceived = false;
                        _lastStopStatus = 0;
                        _lastStopBody = null;
                    }
                    response = SendCommand(EnfProtocol.CmdStop, null,
                        _options.CommandTimeoutMs, _options.StopRetries);
                    // Only the new DRN response proves that the ADC is
                    // frozen while the board retains a TX-blocked tail.
                    // Issue a FRESH command sequence on every retry (the
                    // firmware caches duplicate (cmd,seq) responses). Keep
                    // the old SID and RAW callback until a final OK+EOS.
                    var drainDeadline = System.Diagnostics.Stopwatch.StartNew();
                    while (response != null && response.Status == EnfProtocol.StBusy
                        && response.Body != null && response.Body.Length == 3
                        && response.Body[0] == 'D' && response.Body[1] == 'R'
                        && response.Body[2] == 'N' && drainDeadline.ElapsedMilliseconds < 3000)
                    {
                        Thread.Sleep(10);
                        response = SendCommand(EnfProtocol.CmdStop, null,
                            _options.CommandTimeoutMs, _options.StopRetries);
                    }
                    lock (_gate)
                    {
                        _lastStopResponseReceived = response != null;
                        _lastStopStatus = response == null ? (byte)0 : response.Status;
                        _lastStopBody = response == null ? null : response.Body;
                    }
                    // A response is not an acknowledgement unless its
                    // status is OK. A refusal leaves physical STOP unknown,
                    // just like a timeout; never publish stale finals.
                    RequireOk(response, "STOP");
                    stopAcknowledged = true;
                }
                catch (Exception)
                {
                    // R31/V2 S1-11: the board never confirmed STOP. End the HOST session,
                    // preserve the timeout for the caller, and require a new
                    // configuration; Close still sends its blind STOP.
                    lock (_gate)
                    {
                        _sid = 0;
                        _packedRawActive = false;
                        _logicAdcStopUnconfirmed = true;
                        if (_state == DeviceState.Streaming || _state == DeviceState.Armed)
                            _state = DeviceState.Idle;
                    }
                    throw;
                }
                if (observeTail && stoppingSid != 0)
                    RequestTerminalRecovery(stoppingSid);
                bool markerObserved = false;
                lock (_gate)
                {
                    _logicAdcStopUnconfirmed = false;
                    LastFinals = default(EnfSessionFinals);
                    if (response != null && response.Status == EnfProtocol.StOk
                        && response.Body.Length >= 12)
                    {
                        LastFinals.Produced = ReadU32(response.Body, 0);
                        LastFinals.Sent = ReadU32(response.Body, 4);
                        LastFinals.Dropped = ReadU32(response.Body, 8);
                        LastFinals.Valid = true;
                        if ((response.Body.Length == 48 || response.Body.Length == 52
                                || response.Body.Length == 100) && response.Body[12] == 'W'
                            && response.Body[13] == '6' && response.Body[14] == '4'
                            && response.Body[15] == 1)
                        {
                            ulong produced = EnfProtocol.ReadU64(response.Body, 16);
                            ulong sent = EnfProtocol.ReadU64(response.Body, 24);
                            ulong dropped = EnfProtocol.ReadU64(response.Body, 32);
                            ulong dma = EnfProtocol.ReadU64(response.Body, 40);
                            if ((uint)produced == LastFinals.Produced
                                && (uint)sent == LastFinals.Sent
                                && (uint)dropped == LastFinals.Dropped
                                && dropped <= produced && sent == produced - dropped)
                            {
                                LastFinals.WideValid = true;
                                LastFinals.Produced64 = produced;
                                LastFinals.Sent64 = sent;
                                LastFinals.Dropped64 = dropped;
                                LastFinals.DmaOverruns64 = dma;
                                if (response.Body.Length >= 52)
                                    LastFinals.AdcPollGapMaxUs = ReadU32(response.Body, 48);
                                if (response.Body.Length == 100)
                                {
                                    if (response.Body[52] == 'H' && response.Body[53] == 'W'
                                        && response.Body[54] == 'D' && response.Body[55] == 1)
                                    {
                                        LastFinals.AdcOvrLatchObservations = new uint[3];
                                        LastFinals.AdcDmaErrorCodes = new uint[3];
                                        LastFinals.DacUnderrunRecoveries = new uint[2];
                                        LastFinals.DacRearmFailures = new uint[2];
                                        for (int i = 0; i < 3; i++)
                                            LastFinals.AdcOvrLatchObservations[i] = ReadU32(response.Body, 56 + i * 4);
                                        for (int i = 0; i < 3; i++)
                                            LastFinals.AdcDmaErrorCodes[i] = ReadU32(response.Body, 68 + i * 4);
                                        for (int i = 0; i < 2; i++)
                                            LastFinals.DacUnderrunRecoveries[i] = ReadU32(response.Body, 80 + i * 4);
                                        for (int i = 0; i < 2; i++)
                                            LastFinals.DacRearmFailures[i] = ReadU32(response.Body, 88 + i * 4);
                                        LastFinals.AdcStageHighWater = ReadU32(response.Body, 96);
                                        LastFinals.HardwareDiagnosticsValid = true;
                                    }
                                    else LastFinals.Valid = false; // unknown/corrupt HWD extension
                                }
                            }
                            else LastFinals.Valid = false; // contradictory proof, not a legacy STOP
                        }
                        else if (response.Body.Length != 12)
                            LastFinals.Valid = false; // truncated/unknown suffix is not legacy evidence
                    }
                    // Firmware flushes the last data, sends the STOP ACK,
                    // then emits END_OF_SESSION on the same UDP SID. Leave
                    // the RAW callback live through that bounded interval.
                    // The marker is signalled only after its datagram's
                    // receive callbacks have finished, not just parsed.
                    if (observeTail && stoppingSid != 0 && _state == DeviceState.Streaming)
                    {
                        var clock = System.Diagnostics.Stopwatch.StartNew();
                        while (_publishedEndOfSession == null)
                        {
                            long remaining = timeoutMs - clock.ElapsedMilliseconds;
                            if (remaining <= 0) break;
                            Monitor.Wait(_gate, (int)remaining);
                        }
                        markerObserved = _publishedEndOfSession != null
                            && _publishedEndOfSession.Sid == stoppingSid;
                    }
                    _sid = 0;
                    _packedRawActive = false;
                    if (_state == DeviceState.Streaming || _state == DeviceState.Armed)
                        _state = DeviceState.Idle;
                }
                if (LastFinals.WideValid)
                {
                    ulong txDrop = LastFinals.Dropped64 >= LastFinals.DmaOverruns64
                        ? LastFinals.Dropped64 - LastFinals.DmaOverruns64 : 0UL;
                    Enf.OcsFFT.Core.Log.Warn("ENF acquisition diagnostics: produced="
                        + LastFinals.Produced64.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " sent=" + LastFinals.Sent64.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " dropped=" + LastFinals.Dropped64.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " dma_overrun=" + LastFinals.DmaOverruns64.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " non_dma_drop=" + txDrop.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " poll_gap_max_us=" + LastFinals.AdcPollGapMaxUs.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                if (LastFinals.HardwareDiagnosticsValid)
                {
                    Enf.OcsFFT.Core.Log.Warn("ENF hardware diagnostics (STOP ACK): "
                        + "ADC OVR latch observations CH1/CH2/CH3="
                        + LastFinals.AdcOvrLatchObservations[0] + "/"
                        + LastFinals.AdcOvrLatchObservations[1] + "/"
                        + LastFinals.AdcOvrLatchObservations[2]
                        + "; ADC DMA ErrorCode CH1/CH2/CH3="
                        + LastFinals.AdcDmaErrorCodes[0] + "/"
                        + LastFinals.AdcDmaErrorCodes[1] + "/"
                        + LastFinals.AdcDmaErrorCodes[2]
                        + "; DAC underrun recoveries CH1/CH2="
                        + LastFinals.DacUnderrunRecoveries[0] + "/"
                        + LastFinals.DacUnderrunRecoveries[1]
                        + "; DAC rearm failures CH1/CH2="
                        + LastFinals.DacRearmFailures[0] + "/"
                        + LastFinals.DacRearmFailures[1]
                        + "; adc_stage_high_water=" + LastFinals.AdcStageHighWater);
                }
                // R682/R new ADC timing audit: STOP has frozen the DMA engine,
                // so fetch the board's complete DWT profile now. Reset only
                // AFTER the reply is encoded, preserving this run's results.
                try
                {
                    EnfCtlResponse profileResponse = SendCommand(EnfProtocol.CmdGetProfile,
                        new byte[] { 1 }, _options.CommandTimeoutMs, _options.StopRetries);
                    RequireOk(profileResponse, "GET_PROFILE");
                    byte[] profile = profileResponse.Body;
                    if (profile == null || profile.Length < 6 || profile[0] != 1
                        || profile.Length != 6 + profile[1] * 18)
                        throw new InvalidOperationException("GET_PROFILE returned an invalid v1 payload.");
                    uint cyclesPerUs = ReadU32(profile, 2);
                    if (cyclesPerUs == 0)
                        throw new InvalidOperationException("GET_PROFILE has no valid DWT clock divisor.");
                    string[] profileNames = new string[]
                    {
                        "ADC_DMA_ISR", "PACK", "STREAM_SEND", "FFT", "DAC_REFILL",
                        "PWM_UPDATE", "LOGIC_DRAIN", "CTL_DISPATCH", "BRACKET_OVERHEAD",
                        "STREAM_COPY", "LOGIC_PUMP", "ADC_STAGE_COPY",
                        "ADC_CACHE_INVALIDATE", "ADC_STATUS_POLL", "ADC_RAW_BLOCK",
                        "ENF_POLL", "ADC_STAGE_MDMA", "ADC_STAGE_MDMA_CACHE",
                        "MDMA_PENDING_CH1", "MDMA_PENDING_CH2", "MDMA_PENDING_CH3",
                        "MDMA_MODE", "MDMA_CFG_CH1", "MDMA_CFG_CH2", "MDMA_CFG_CH3",
                        "MDMA_START_FAIL", "MDMA_ERROR", "MDMA_GUARD_TC", "MDMA_GUARD_MARGIN",
                        "MDMA_GUARD_REARM", "ADC_LOSS_CURSOR_SPREAD", "ADC_LOSS_NO_COMMON", "DATA_TX_REFUSED",
                        "DIAGNOSTIC_CAPS", "ADC_TC_COVERED", "ADC_TC_EXTRA", "ADC_TIME_EXTRA",
                        "REPLAY_UNAVAILABLE", "REPLAY_SID", "REPLAY_EMPTY", "REPLAY_SLOT_MISMATCH",
                        "ADC_FREEZE_OFFSET_CH1", "ADC_FREEZE_OFFSET_CH2", "ADC_FREEZE_OFFSET_CH3",
                        "ADC_TC_AT_FREEZE_CH1", "ADC_TC_AT_FREEZE_CH2", "ADC_TC_AT_FREEZE_CH3", "REPLAY_CAPACITY",
                        "ADC_TIME_EXTRA_CH1_MS", "ADC_TIME_EXTRA_CH2_MS", "ADC_TIME_EXTRA_CH3_MS",
                        "DAC_UNDERRUN_CH1_MS", "DAC_UNDERRUN_CH2_MS",
                        "ADC_OVR_CH1_MS", "ADC_OVR_CH2_MS", "ADC_OVR_CH3_MS",
                        "ADC_STATUS_IDLE"
                    };
                    Enf.OcsFFT.Core.Log.Info("ENF DWT PROFILE BEGIN; cycles_per_us="
                        + cyclesPerUs.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + "; rows=" + profile[1].ToString(System.Globalization.CultureInfo.InvariantCulture));
                    // WO2 consolidation: remember the per-channel freeze-time
                    // cursor diagnostics so the STOP path can print one
                    // parseable laps=/cursorSkew= line (W_i - min(W), biased
                    // encode decoded). lastStop epoch only; the live census
                    // does not have running access to these.
                    long[] freezeOffset = new long[3];
                    long[] freezeTc = new long[3];
                    bool[] freezeOffsetSeen = new bool[3];
                    bool[] freezeTcSeen = new bool[3];
                    for (int fi = 0; fi < 3; fi++)
                    {
                        freezeOffset[fi] = 0L;
                        freezeTc[fi] = 0L;
                    }
                    for (int p = 6; p < profile.Length; p += 18)
                    {
                        int site = profile[p];
                        int flags = profile[p + 1];
                        uint count = ReadU32(profile, p + 2);
                        uint minCycles = ReadU32(profile, p + 6);
                        uint maxCycles = ReadU32(profile, p + 10);
                        uint meanCycles = ReadU32(profile, p + 14);
                        string name = site < profileNames.Length ? profileNames[site]
                            : "UNKNOWN_" + site.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        // Appended sites 21..24 are START-time codes; 25..29
                        // and 32 are event counts; 33 is a START-time
                        // capability bitmask. 30..31 are observed grid
                        // distances at loss polls, not cycles or loss counts.
                        if (site == 30 || site == 31)
                        {
                            Enf.OcsFFT.Core.Log.Info("ENF PROFILE " + name
                                + "; observations=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; min_grid=" + minCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; mean_grid=" + meanCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; max_grid=" + maxCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + (maxCycles == uint.MaxValue ? "+(saturated)" : "")
                                + "; flags=" + flags.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            continue;
                        }
                        if (site >= 48 && site <= 55)
                        {
                            Enf.OcsFFT.Core.Log.Info("ENF PROFILE " + name
                                + "; observations=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; min_elapsed_ms=" + minCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; max_elapsed_ms=" + maxCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + (maxCycles == uint.MaxValue ? "+(saturated)" : "")
                                + "; flags=" + flags.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            continue;
                        }
                        if (site >= 41 && site <= 47)
                        {
                            if (site <= 43)
                            {
                                freezeOffset[site - 41] = (long)minCycles - 2147483648L;
                                freezeOffsetSeen[site - 41] = true;
                            }
                            else if (site <= 46)
                            {
                                freezeTc[site - 44] = (long)minCycles;
                                freezeTcSeen[site - 44] = true;
                            }
                            Enf.OcsFFT.Core.Log.Info("ENF PROFILE " + name
                                + (site <= 43 ? "; offset_grid=" + ((long)minCycles - 2147483648L).ToString(System.Globalization.CultureInfo.InvariantCulture)
                                    : (site <= 46 ? "; tc_count=" : "; slots=") + minCycles.ToString(System.Globalization.CultureInfo.InvariantCulture))
                                + "; observations=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + "; flags=" + flags.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            continue;
                        }
                        if ((site >= 21 && site <= 29) || site == 32 || site == 33 || (site >= 34 && site <= 40))
                        {
                            Enf.OcsFFT.Core.Log.Info("ENF DWT " + name
                                + "; count=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                + (site <= 24 || site == 33 ? "; value=0x" + minCycles.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) : "")
                                + "; flags=" + flags.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            continue;
                        }
                        double meanUs = (double)meanCycles / cyclesPerUs;
                        double minUs = (double)minCycles / cyclesPerUs;
                        double maxUs = (double)maxCycles / cyclesPerUs;
                        Enf.OcsFFT.Core.Log.Info("ENF DWT " + name
                            + "; count=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "; min_cycles=" + minCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "; mean_cycles=" + meanCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "; max_cycles=" + maxCycles.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + "; min_us=" + minUs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                            + "; mean_us=" + meanUs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                            + "; max_us=" + maxUs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                            + "; flags=" + flags.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                    // WO2: one consolidated per-channel STOP-time line.
                    // tc_irq = transfer-complete IRQ count per channel since
                    // START. On boards whose DMA TC IRQ is not wired this
                    // stays 0 and is NOT proof of zero ring laps (real lap
                    // accounting rides the clock unwrap in firmware and is
                    // not exported per channel). cursorSkew = W_ch - W_ref
                    // (biased-decoded grid samples), W_ref the lowest armed
                    // engine at freeze — exactly the report's W_i - min(W).
                    // Values are STOP-time facts about the run that just
                    // ended; '?' means the row never arrived.
                    string fri(int i, bool seen, long v)
                        => seen ? v.ToString(System.Globalization.CultureInfo.InvariantCulture) : "?";
                    Enf.OcsFFT.Core.Log.Info("STOP-DIAG laps=ch1:" + fri(0, freezeTcSeen[0], freezeTc[0])
                        + "/ch2:" + fri(1, freezeTcSeen[1], freezeTc[1])
                        + "/ch3:" + fri(2, freezeTcSeen[2], freezeTc[2])
                        + " cursorSkew=ch1:" + fri(0, freezeOffsetSeen[0], freezeOffset[0])
                        + "/ch2:" + fri(1, freezeOffsetSeen[1], freezeOffset[1])
                        + "/ch3:" + fri(2, freezeOffsetSeen[2], freezeOffset[2])
                        + " (freeze-time grid samples vs lowest armed engine; laps=IRQ-TC counts, see tc_count rows)");
                    Enf.OcsFFT.Core.Log.Info("ENF DWT PROFILE END");
                }
                catch (Exception profileError)
                {
                    // Profiling is diagnostic only: a GET_PROFILE failure
                    // must never turn an already-confirmed STOP into failure.
                    Enf.OcsFFT.Core.Log.Warn("ENF GET_PROFILE unavailable after STOP: " + profileError.Message);
                }
                return markerObserved;
            }
            finally
            {
                // Keep the lifecycle lease through state/final publication;
                // no new Open/Configure/START may overtake its cleanup.
                try
                {
                    // Stop/replay must be retired before the output fence so
                    // no recovery worker can enqueue after the queue is idle.
                    StopOrderedRecovery();
                    if (!WaitForFramePipelineIdle(5000))
                    {
                        lock (_gate)
                        {
                            _wireAxisEstimated = true;
                            _frameOutputDrainUnconfirmed = true;
                        }
                        Enf.OcsFFT.Core.Log.Warn("ENF frame-output pipeline did not drain within 5 s after STOP; host delivery is unconfirmed and the next epoch is blocked.");
                    }
                }
                finally
                {
                    IEnfRunIngressDiagnostics ingressDiagnostics = GetActiveRunIngressDiagnostics();
                    if (ingressDiagnostics != null)
                    {
                        string ingressLine = ingressDiagnostics.EndAcquisitionDiagnostics("STOP");
                        if (!string.IsNullOrEmpty(ingressLine))
                            Enf.OcsFFT.Core.Log.Info(ingressLine);
                    }
                    string hostProfileLine = EndHostProfile(
                        stopAcknowledged ? "STOP" : "STOP-UNCONFIRMED");
                    if (!string.IsNullOrEmpty(hostProfileLine))
                        Enf.OcsFFT.Core.Log.Info(hostProfileLine);
                    lock (_gate) { _stopping = false; }
                }
            }
        }

        public void Close()
        {
            lock (_gate)
            {
                if (_closing) return;
                _closing = true;
                if (_starting) _startupCancelled = true;
                if (_configuring) _configurationCancelled = true;
            }
            try
            {
                // The closing law: ALWAYS blind-STOP (a leftover session must not
                // outlive the app — cache-safe, capable, best-effort).
                try
                {
                    SendCommand(EnfProtocol.CmdStop, null, 150, 1);
                }
                catch (Exception)
                {
                    // a dead link at close is not worth masking the state over
                }
                _stream.Stop();
                StopOrderedRecovery();
                if (!WaitForFramePipelineIdle(5000))
                {
                    lock (_gate)
                    {
                        _wireAxisEstimated = true;
                        _frameOutputDrainUnconfirmed = true;
                    }
                    Enf.OcsFFT.Core.Log.Warn("ENF frame-output pipeline did not drain within 5 s during Close; queued host output remains unconfirmed.");
                }
                IEnfRunIngressDiagnostics ingressDiagnostics = GetActiveRunIngressDiagnostics();
                if (ingressDiagnostics != null)
                {
                    string ingressLine = ingressDiagnostics.EndAcquisitionDiagnostics("CLOSE");
                    if (!string.IsNullOrEmpty(ingressLine))
                        Enf.OcsFFT.Core.Log.Warn(ingressLine);
                }
                string hostProfileLine = EndHostProfile("CLOSE");
                if (!string.IsNullOrEmpty(hostProfileLine))
                    Enf.OcsFFT.Core.Log.Warn(hostProfileLine);
                lock (_gate)
                {
                    _request = null;
                    _config = null;
                    _sid = 0;
                    _packedRawActive = false;
                    _packedRawWidths = 0;
                    // R31/V2 S1-12: Faulted is not a grave — Close is the
                    // recovery. The instance returns to Disconnected (Open is
                    // legal again) and the one-error-per-connection latch
                    // re-arms. The old shape left a Faulted device unopenable
                    // FOREVER — "already open (Faulted)" — after a single
                    // consumer exception in DataAvailable.
                    _state = DeviceState.Disconnected;
                    _errorFired = false;
                    // R681 (B-4 / B14, found while reviewing R1's
                    // reboot/unplug section): the negotiated ENCODER CAPS
                    // die with the session too. They describe ONE BOARD,
                    // and the next Open may reach a different one — the
                    // port list is re-enumerated after an unplug and the
                    // same instance is reused. Keeping them would let a
                    // board that never answered 0x27 inherit the caps of
                    // the board before it, which is the exact silent
                    // mis-assumption this command was added to end.
                    _encoderCaps = null;
                    // R282: the transfer state dies with the session — a
                    // reused instance must not speak a closed session's grid
                    _transferMode = EnfProtocol.TmRaw;
                    _decimK = 1;
                    _effectiveSampleRateHz = 0;
                    _requestedRateHz = 0;
                }
                try { _command.Close(); } catch (Exception) { }
            }
            finally
            {
                StopOrderedRecovery();
                lock (_gate) { _closing = false; }
            }
        }

        public void Dispose()
        {
            Close();
            try { _stream.Dispose(); } catch (Exception) { }
            StopFrameOutputWorker();
        }

        // ------------------------------------------------------------------
        // The stream plane
        // ------------------------------------------------------------------

        // ---- R281: the wire tap's own formatters (pure, lock-free) ---------

        private static string DescribeDatagram(byte[] dgram, int length)
        {
            if (dgram == null || length < 12
                || dgram[0] != 0x45 || dgram[1] != 0x4E
                || dgram[2] != 0x46 || dgram[3] != 0x53)
            {
                return "RX " + (dgram == null ? 0 : length).ToString(
                    System.Globalization.CultureInfo.InvariantCulture) + " B (not ENFS)";
            }
            var sb = new StringBuilder(64);
            sb.Append("RX ENFS sid=").Append(dgram[5].ToString(
                    System.Globalization.CultureInfo.InvariantCulture))
              .Append(" dseq=").Append(EnfProtocol.ReadU32(dgram, 8).ToString(
                    System.Globalization.CultureInfo.InvariantCulture))
              .Append(" · ").Append(length.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)).Append(" B · ch:");
            int off = 12;
            while (off + 3 <= length)
            {
                byte id = dgram[off];
                int len = dgram[off + 1] | (dgram[off + 2] << 8);
                sb.Append(' ').Append(id.ToString("X2",
                    System.Globalization.CultureInfo.InvariantCulture));
                if (len > 0)
                {
                    sb.Append('[').Append(len.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)).Append(']');
                }
                off += 3 + len;
            }
            return sb.ToString();
        }

        private static string DescribeCommand(byte cmd)
        {
            switch (cmd)
            {
                case EnfProtocol.CmdPing: return "PING";
                case EnfProtocol.CmdGetInfo: return "GET_INFO";
                case EnfProtocol.CmdGetStatus: return "GET_STATUS";
                case EnfProtocol.CmdGetConfig: return "GET_CONFIG";
                case EnfProtocol.CmdSetAcqConfig: return "SET_ACQ_CONFIG";
                case EnfProtocol.CmdStart: return "START";
                case EnfProtocol.CmdStop: return "STOP";
                case EnfProtocol.CmdSetTrigger: return "SET_TRIGGER";
                case EnfProtocol.CmdSetNet: return "SET_NET";
                case EnfProtocol.CmdSetFftConfig: return "SET_FFT_CONFIG";
                case EnfProtocol.CmdSetDac: return "SET_DAC";
                case EnfProtocol.CmdSetDacData: return "SET_DAC_DATA";
                default: return "cmd 0x" + cmd.ToString("X2",
                    System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public static string TransferModeText(byte mode)
        {
            switch (mode)
            {
                case EnfProtocol.TmMinmax: return "MINMAX";
                case EnfProtocol.TmAvg: return "AVG";
                case EnfProtocol.TmSkip: return "SKIP";
                case EnfProtocol.TmRms: return "RMS";
                case EnfProtocol.TmSum: return "SUM";
                default: return "RAW";
            }
        }

        private static string ChannelMaskText(byte mask)
        {
            var sb = new StringBuilder(12);
            for (int i = 0; i < 3; i++)
            {
                if ((mask & (1 << i)) != 0)
                {
                    if (sb.Length > 0) sb.Append('+');
                    sb.Append("CH").Append((i + 1).ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            return sb.Length > 0 ? sb.ToString() : "(none)";
        }

        private int[] _beforeCounts;   // R55: the reusable before-count scratch (pump thread)

        // R282.683: lightweight host-side profiling, scoped to one START..STOP.
        // Timers bracket stages, never individual samples or allocations.
        private int _hostProfileActive;
        private long _hostParseBuildCount, _hostParseBuildTicks, _hostParseBuildMaxTicks;
        private long _hostConvertCount, _hostConvertTicks, _hostConvertMaxTicks;
        private long _hostDataCallbackCount, _hostDataCallbackTicks, _hostDataCallbackMaxTicks;
        private long _hostTapCallbackCount, _hostTapCallbackTicks, _hostTapCallbackMaxTicks;
        private long _hostGateWaitCount, _hostGateWaitTicks, _hostGateWaitMaxTicks;
        private long _hostRawCallbackCount, _hostRawCallbackTicks, _hostRawCallbackMaxTicks;
        private long _hostEmitFrameCount, _hostEmitFrameTicks, _hostEmitFrameMaxTicks;
        private long _hostFramesEmitted, _hostSamplesPerChannel;

        private void BeginHostProfile()
        {
            Interlocked.Exchange(ref _hostParseBuildCount, 0);
            Interlocked.Exchange(ref _hostParseBuildTicks, 0);
            Interlocked.Exchange(ref _hostParseBuildMaxTicks, 0);
            Interlocked.Exchange(ref _hostConvertCount, 0);
            Interlocked.Exchange(ref _hostConvertTicks, 0);
            Interlocked.Exchange(ref _hostConvertMaxTicks, 0);
            Interlocked.Exchange(ref _hostDataCallbackCount, 0);
            Interlocked.Exchange(ref _hostDataCallbackTicks, 0);
            Interlocked.Exchange(ref _hostDataCallbackMaxTicks, 0);
            Interlocked.Exchange(ref _hostTapCallbackCount, 0);
            Interlocked.Exchange(ref _hostTapCallbackTicks, 0);
            Interlocked.Exchange(ref _hostTapCallbackMaxTicks, 0);
            Interlocked.Exchange(ref _hostGateWaitCount, 0);
            Interlocked.Exchange(ref _hostGateWaitTicks, 0);
            Interlocked.Exchange(ref _hostGateWaitMaxTicks, 0);
            Interlocked.Exchange(ref _hostRawCallbackCount, 0);
            Interlocked.Exchange(ref _hostRawCallbackTicks, 0);
            Interlocked.Exchange(ref _hostRawCallbackMaxTicks, 0);
            Interlocked.Exchange(ref _hostEmitFrameCount, 0);
            Interlocked.Exchange(ref _hostEmitFrameTicks, 0);
            Interlocked.Exchange(ref _hostEmitFrameMaxTicks, 0);
            Interlocked.Exchange(ref _hostFramesEmitted, 0);
            Interlocked.Exchange(ref _hostSamplesPerChannel, 0);
            Interlocked.Exchange(ref _hostFrameOutputCount, 0);
            Interlocked.Exchange(ref _hostFrameOutputTicks, 0);
            Interlocked.Exchange(ref _hostFrameOutputMaxTicks, 0);
            Interlocked.Exchange(ref _hostFrameQueueWaitCount, 0);
            Interlocked.Exchange(ref _hostFrameQueueWaitTicks, 0);
            Interlocked.Exchange(ref _hostFrameQueueWaitMaxTicks, 0);
            Interlocked.Exchange(ref _frameOutputQueueHighWater, 0);
            Interlocked.Exchange(ref _frameOutputQueuePeakBytes, 0);
            Volatile.Write(ref _hostProfileActive, 1);
        }

        private static void RecordHostTiming(ref long count, ref long totalTicks,
            ref long maxTicks, long elapsedTicks)
        {
            if (elapsedTicks < 0) return;
            Interlocked.Increment(ref count);
            Interlocked.Add(ref totalTicks, elapsedTicks);
            long observed = Interlocked.Read(ref maxTicks);
            while (elapsedTicks > observed)
            {
                long prior = Interlocked.CompareExchange(ref maxTicks, elapsedTicks, observed);
                if (prior == observed) break;
                observed = prior;
            }
        }

        private static string FormatHostTiming(string name, long count,
            long totalTicks, long maxTicks)
        {
            double totalMs = (double)totalTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            double meanUs = count > 0
                ? (double)totalTicks * 1000000.0 / System.Diagnostics.Stopwatch.Frequency / count
                : 0.0;
            double maxUs = (double)maxTicks * 1000000.0 / System.Diagnostics.Stopwatch.Frequency;
            return name + "_n=" + count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "/total_ms=" + totalMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + "/mean_us=" + meanUs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + "/max_us=" + maxUs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        }

        private string EndHostProfile(string reason)
        {
            if (Interlocked.Exchange(ref _hostProfileActive, 0) == 0) return null;
            return "ENF HOST PROFILE — " + (reason ?? "end")
                + "; " + FormatHostTiming("gate_wait",
                    Interlocked.Read(ref _hostGateWaitCount),
                    Interlocked.Read(ref _hostGateWaitTicks),
                    Interlocked.Read(ref _hostGateWaitMaxTicks))
                + "; " + FormatHostTiming("parse_frame",
                    Interlocked.Read(ref _hostParseBuildCount),
                    Interlocked.Read(ref _hostParseBuildTicks),
                    Interlocked.Read(ref _hostParseBuildMaxTicks))
                + "; " + FormatHostTiming("emit_frame",
                    Interlocked.Read(ref _hostEmitFrameCount),
                    Interlocked.Read(ref _hostEmitFrameTicks),
                    Interlocked.Read(ref _hostEmitFrameMaxTicks))
                + "; frames=" + Interlocked.Read(ref _hostFramesEmitted)
                + "; samples_per_channel=" + Interlocked.Read(ref _hostSamplesPerChannel)
                + "; " + FormatHostTiming("raw_callback",
                    Interlocked.Read(ref _hostRawCallbackCount),
                    Interlocked.Read(ref _hostRawCallbackTicks),
                    Interlocked.Read(ref _hostRawCallbackMaxTicks))
                + "; " + FormatHostTiming("conversion",
                    Interlocked.Read(ref _hostConvertCount),
                    Interlocked.Read(ref _hostConvertTicks),
                    Interlocked.Read(ref _hostConvertMaxTicks))
                + "; " + FormatHostTiming("data_callback",
                    Interlocked.Read(ref _hostDataCallbackCount),
                    Interlocked.Read(ref _hostDataCallbackTicks),
                    Interlocked.Read(ref _hostDataCallbackMaxTicks))
                + "; " + FormatHostTiming("planar_callback",
                    Interlocked.Read(ref _hostTapCallbackCount),
                    Interlocked.Read(ref _hostTapCallbackTicks),
                    Interlocked.Read(ref _hostTapCallbackMaxTicks))
                + "; " + FormatHostTiming("frame_output",
                    Interlocked.Read(ref _hostFrameOutputCount),
                    Interlocked.Read(ref _hostFrameOutputTicks),
                    Interlocked.Read(ref _hostFrameOutputMaxTicks))
                + "; " + FormatHostTiming("frame_queue_wait",
                    Interlocked.Read(ref _hostFrameQueueWaitCount),
                    Interlocked.Read(ref _hostFrameQueueWaitTicks),
                    Interlocked.Read(ref _hostFrameQueueWaitMaxTicks))
                + "; frame_queue_high=" + Interlocked.Read(ref _frameOutputQueueHighWater)
                + "; frame_queue_bytes_high=" + Interlocked.Read(ref _frameOutputQueuePeakBytes)
                + "; frame_queue_bytes_now=" + Interlocked.Read(ref _frameOutputOutstandingBytes);
        }

        private static void ClearStartupParserOutputs(EnfStreamParser parser)
        {
            // Keep its per-SID sequence ledger, but never retain parsed
            // samples or emit events from this response-only shadow pass.
            parser.CtlResponses.Clear();
            parser.Stats.Clear();
            parser.EndOfSession = null;
            parser.FftResults.Clear();
            parser.LogicStreamEvents.Clear();
            parser.SumWindows.Clear();
            parser.SumWindowsByChannel.Clear();
            parser.Samples.Clear();
        }

        private void EnsureFrameOutputEpochReady(string operation)
        {
            if (!_useFrameOutputQueue) return;
            lock (_gate)
            {
                if (!_frameOutputDrainUnconfirmed) return;
            }
            // A prior consumer failure may have terminated the worker with
            // an owned queue prefix still pending. Restart/re-arm it before
            // deciding that the previous epoch can never drain.
            StartFrameOutputWorker();
            if (!WaitForFramePipelineIdle(5000))
                throw new InvalidOperationException(operation
                    + ": the previous frame-output epoch has not drained; Close or wait for the blocked consumer before starting a new acquisition.");
            lock (_gate) { _frameOutputDrainUnconfirmed = false; }
        }

        private void StartFrameOutputWorker()
        {
            if (!_useFrameOutputQueue) return;
            lock (_frameOutputGate)
            {
                if (_frameOutputThread != null && _frameOutputThread.IsAlive)
                {
                    _frameOutputStopRequested = false;
                    Monitor.PulseAll(_frameOutputGate);
                    return;
                }
                _frameOutputStopRequested = false;
                Thread worker = new Thread(FrameOutputLoop);
                worker.IsBackground = true;
                worker.Name = "ENF frame output";
                _frameOutputThread = worker;
                worker.Start();
            }
        }

        private void StopFrameOutputWorker()
        {
            if (!_useFrameOutputQueue) return;
            Thread worker;
            lock (_frameOutputGate)
            {
                worker = _frameOutputThread;
                if (worker == null) return;
                if (object.ReferenceEquals(Thread.CurrentThread, worker))
                {
                    // A callback may dispose its own device. Request exit after
                    // the current batch and the already-owned queue prefix.
                    _frameOutputStopRequested = true;
                    Monitor.PulseAll(_frameOutputGate);
                    return;
                }
            }
            if (!WaitForFramePipelineIdle(5000))
            {
                Enf.OcsFFT.Core.Log.Warn("ENF frame-output worker was kept alive because ingress/output did not reach an idle fence.");
                return;
            }
            lock (_frameOutputGate)
            {
                worker = _frameOutputThread;
                if (worker == null) return;
                _frameOutputStopRequested = true;
                Monitor.PulseAll(_frameOutputGate);
            }
            if (!worker.Join(5000))
                Enf.OcsFFT.Core.Log.Warn("ENF frame-output worker did not stop within 5 s; it remains a background worker.");
        }

        private bool WaitForFramePipelineIdle(int timeoutMs)
        {
            if (!_useFrameOutputQueue) return true;
            // A consumer callback may synchronously request Stop/Dispose.
            // The worker cannot wait for its own in-flight batch to finish.
            if (object.ReferenceEquals(Thread.CurrentThread, _frameOutputThread)) return false;
            if (timeoutMs < 0) timeoutMs = 0;
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                bool ingressIdle = GetStreamDispatchQueueDepth() == 0;
                lock (_frameOutputGate)
                {
                    bool outputIdle = _frameOutputQueue.Count == 0
                        && !_frameOutputInFlight && _frameOutputOutstandingBytes == 0;
                    if (ingressIdle && outputIdle && GetStreamDispatchQueueDepth() == 0)
                        return true;
                    long remaining = timeoutMs - clock.ElapsedMilliseconds;
                    if (remaining <= 0) return false;
                    Monitor.Wait(_frameOutputGate, (int)Math.Min(10L, remaining));
                }
            }
        }

        private static long EstimateFrameOutputBatchBytes(FrameOutputBatch batch)
        {
            // The queue owns the raw/sum arrays until its worker finishes the
            // batch. Count those payloads, not just queue nodes.
            long bytes = 128;
            if (batch.HasFrame)
            {
                PendingFrame frame = batch.Frame;
                if (frame.RawChannels != null)
                    for (int i = 0; i < frame.RawChannels.Length; i++)
                        if (frame.RawChannels[i] != null) bytes += (long)frame.RawChannels[i].Length * sizeof(short);
                if (frame.SumChannels != null)
                    for (int i = 0; i < frame.SumChannels.Length; i++)
                        if (frame.SumChannels[i] != null) bytes += (long)frame.SumChannels[i].Length * sizeof(int);
                if (frame.Channels != null) bytes += (long)frame.Channels.Length * 64;
            }
            if (batch.FftEvents != null) bytes += (long)batch.FftEvents.Count * 256;
            if (batch.WireTap != null) bytes += (long)batch.WireTap.Length * IntPtr.Size;
            if (batch.IngressWireLine != null) bytes += (long)batch.IngressWireLine.Length * sizeof(char);
            if (batch.MalformedWireLine != null) bytes += (long)batch.MalformedWireLine.Length * sizeof(char);
            if (batch.AmbiguousWireLine != null) bytes += (long)batch.AmbiguousWireLine.Length * sizeof(char);
            if (batch.TimestampWireLine != null) bytes += (long)batch.TimestampWireLine.Length * sizeof(char);
            if (batch.FractionalGapWireLine != null) bytes += (long)batch.FractionalGapWireLine.Length * sizeof(char);
            if (batch.EndOfSessionWireLine != null) bytes += (long)batch.EndOfSessionWireLine.Length * sizeof(char);
            if (batch.GapWireLine != null) bytes += (long)batch.GapWireLine.Length * sizeof(char);
            if (batch.IndexFaultMessage != null) bytes += (long)batch.IndexFaultMessage.Length * sizeof(char);
            if (batch.RunIntegrityFault != null) bytes += (long)batch.RunIntegrityFault.Length * sizeof(char);
            return bytes;
        }

        private void DeliverFrameOutputBatch(FrameOutputBatch batch)
        {
            if (!_useFrameOutputQueue)
            {
                ProcessFrameOutputBatch(batch);
                return;
            }

            long batchBytes = EstimateFrameOutputBatchBytes(batch);
            if (batchBytes > FrameOutputQueueByteBudget)
            {
                if (batch.HasFrame) ReturnRawFrameBuffers(batch.Frame);
                throw new InvalidOperationException("One ENF output batch exceeds the bounded frame-output byte budget.");
            }

            long waitStart = 0;
            bool waited = false;
            lock (_frameOutputGate)
            {
                while ((_frameOutputQueue.Count >= FrameOutputQueueCapacity
                        || _frameOutputOutstandingBytes > FrameOutputQueueByteBudget - batchBytes)
                    && !_frameOutputStopRequested
                    && _frameOutputThread != null && _frameOutputThread.IsAlive)
                {
                    if (!waited)
                    {
                        waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                        waited = true;
                    }
                    Monitor.Wait(_frameOutputGate);
                }

                if (_frameOutputStopRequested || _frameOutputThread == null
                    || !_frameOutputThread.IsAlive)
                {
                    if (batch.HasFrame) ReturnRawFrameBuffers(batch.Frame);
                    throw new InvalidOperationException("ENF frame-output worker is not accepting batches.");
                }

                batch.ByteCost = batchBytes;
                _frameOutputQueue.Enqueue(batch);
                _frameOutputOutstandingBytes += batchBytes;
                long depth = _frameOutputQueue.Count;
                long prior = Interlocked.Read(ref _frameOutputQueueHighWater);
                if (depth > prior) Interlocked.Exchange(ref _frameOutputQueueHighWater, depth);
                long priorBytes = Interlocked.Read(ref _frameOutputQueuePeakBytes);
                if (_frameOutputOutstandingBytes > priorBytes)
                    Interlocked.Exchange(ref _frameOutputQueuePeakBytes, _frameOutputOutstandingBytes);
                Monitor.PulseAll(_frameOutputGate);
            }

            if (waited)
            {
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - waitStart;
                RecordHostTiming(ref _hostFrameQueueWaitCount, ref _hostFrameQueueWaitTicks,
                    ref _hostFrameQueueWaitMaxTicks, elapsed);
            }
        }

        private void FrameOutputLoop()
        {
            try
            {
                while (true)
                {
                    FrameOutputBatch batch;
                    lock (_frameOutputGate)
                    {
                        while (_frameOutputQueue.Count == 0 && !_frameOutputStopRequested)
                            Monitor.Wait(_frameOutputGate);
                        if (_frameOutputQueue.Count == 0 && _frameOutputStopRequested)
                            break;
                        batch = _frameOutputQueue.Dequeue();
                        _frameOutputInFlight = true;
                        Monitor.PulseAll(_frameOutputGate);
                    }

                    long outputStart = Volatile.Read(ref _hostProfileActive) != 0
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    try
                    {
                        ProcessFrameOutputBatch(batch);
                    }
                    catch (Exception ex)
                    {
                        RecordFrameOutputFault(ex);
                    }
                    finally
                    {
                        if (outputStart != 0)
                            RecordHostTiming(ref _hostFrameOutputCount, ref _hostFrameOutputTicks,
                                ref _hostFrameOutputMaxTicks,
                                System.Diagnostics.Stopwatch.GetTimestamp() - outputStart);
                        lock (_frameOutputGate)
                        {
                            _frameOutputOutstandingBytes -= batch.ByteCost;
                            if (_frameOutputOutstandingBytes < 0) _frameOutputOutstandingBytes = 0;
                            _frameOutputInFlight = false;
                            Monitor.PulseAll(_frameOutputGate);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                RecordFrameOutputFault(ex);
            }
            finally
            {
                lock (_frameOutputGate)
                {
                    if (object.ReferenceEquals(_frameOutputThread, Thread.CurrentThread))
                        _frameOutputThread = null;
                    _frameOutputInFlight = false;
                    Monitor.PulseAll(_frameOutputGate);
                }
            }
        }

        private void RecordFrameOutputFault(Exception ex)
        {
            lock (_gate) { _wireAxisEstimated = true; }
            FireError("ENF host frame-output stage failed; delivery continuity is unknown. " + ex.Message, ex);
            Enf.OcsFFT.Core.Log.Error("ENF frame-output stage fault; acquisition integrity is unconfirmed.", ex);
        }

        private void ProcessFrameOutputBatch(FrameOutputBatch batch)
        {
            Action<string>[] wireTap = batch.WireTap;
            if (wireTap != null && wireTap.Length != 0)
            {
                if (batch.IngressWireLine != null) PublishWireLine(wireTap, batch.IngressWireLine);
                if (batch.MalformedWireLine != null) PublishWireLine(wireTap, batch.MalformedWireLine);
                if (batch.AmbiguousWireLine != null) PublishWireLine(wireTap, batch.AmbiguousWireLine);
                if (batch.TimestampWireLine != null) PublishWireLine(wireTap, batch.TimestampWireLine);
                if (batch.FractionalGapWireLine != null) PublishWireLine(wireTap, batch.FractionalGapWireLine);
            }
            if (batch.IndexFaultMessage != null) PublishError(batch.IndexFaultMessage, null);

            if (batch.HasFrame)
            {
                try { EmitFrame(batch.Frame); }
                catch (Exception ex) { RecordFrameOutputFault(ex); }
                finally { ReturnRawFrameBuffers(batch.Frame); }
            }

            if (batch.RunIntegrityFault != null)
            {
                Action<string> observer = RunIntegrityFaultObserved;
                if (observer != null)
                {
                    foreach (Action<string> callback in observer.GetInvocationList())
                    {
                        try { callback(batch.RunIntegrityFault); }
                        catch (Exception ex)
                        {
                            Enf.OcsFFT.Core.Log.Error("Run-integrity observer fault; the run remains incomplete.", ex);
                        }
                    }
                }
            }
            if (batch.FftEvents != null)
            {
                EventHandler<EnfFftResultsEventArgs> fftHandler = FftResultsReceived;
                if (fftHandler != null)
                {
                    foreach (EnfFftResults fft in batch.FftEvents)
                    {
                        try { fftHandler(this, new EnfFftResultsEventArgs(fft)); }
                        catch (Exception ex)
                        {
                            FireError("FftResultsReceived consumer failed: " + ex.Message, ex);
                        }
                    }
                }
            }
            if (batch.HasEndOfSession)
            {
                EnfEndOfSession eos = batch.EndOfSession;
                Action<EnfEndOfSession> eosHandler = EndOfSessionReceived;
                if (eosHandler != null)
                {
                    try { eosHandler(eos); }
                    catch (Exception ex)
                    {
                        FireError("EndOfSessionReceived consumer failed: " + ex.Message, ex);
                    }
                }
                if (batch.EndOfSessionForLiveSid)
                {
                    lock (_gate)
                    {
                        if (_sid == eos.Sid && _state == DeviceState.Streaming)
                        {
                            _publishedEndOfSession = eos;
                            Monitor.PulseAll(_gate);
                        }
                    }
                }
                if (batch.WireTap != null && batch.WireTap.Length != 0)
                    PublishWireLine(batch.WireTap, batch.EndOfSessionWireLine);
                if (batch.EndOfSessionForLiveSid && eos.CapacityStopped)
                {
                    // Capacity-stop is a real, early physical acquisition
                    // boundary even when produced == sent and replay filled
                    // every ENFS sequence position. The optional archive observer is
                    // not enough: planar-only UI must be told as well.
                    const string capacityMessage = "ENF board stopped ADC early at the finite retention high-water; the requested acquisition is incomplete. Lower the sample rate or channel count, or reduce downstream load, before retrying.";
                    Enf.OcsFFT.Core.Log.Warn(capacityMessage);
                    PublishError(capacityMessage, null);
                }
                // An EOS observation is not proof of when the ADC stopped.
                // Use captured parse-time ticks, not output/log order.
                try
                {
                    Enf.OcsFFT.Core.Log.Info("ENF EOS observation: trace_id=" + (batch.EndOfSessionTraceId < 0
                        ? "off" : batch.EndOfSessionTraceId.ToString(System.Globalization.CultureInfo.InvariantCulture))
                        + " sid=" + eos.Sid.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " live_sid_at_parse=" + batch.EndOfSessionForLiveSid.ToString()
                        + " host_stop_in_progress_at_parse=" + batch.EndOfSessionStopAtParse.ToString()
                        + " host_parse_ticks=" + batch.EndOfSessionParsedTicks.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " host_tick_hz=" + System.Diagnostics.Stopwatch.Frequency.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        + " board_capacity_stop=" + eos.CapacityStopped.ToString());
                }
                catch (Exception) { /* Diagnostics must not block EOS delivery. */ }
            }
            if (batch.GapWireLine != null && batch.WireTap != null && batch.WireTap.Length != 0)
                PublishWireLine(batch.WireTap, batch.GapWireLine);
        }

        private void OnDatagram(byte[] dgram, int length)
        {
            // START's shadow queue owns ingress until the negotiated SID is
            // known. After that, hold later session packets ONLY when a
            // missing dseq is being recovered; ctl SID 0 remains responsive.
            var trace = Volatile.Read(ref _scopeIngressTrace);
            // Control traffic (SID 0) must not consume the data checkpoint.
            if (trace != null && dgram != null && length >= 12 && length <= dgram.Length
                && dgram[5] != 0 && trace.ProbeDue(6))
            {
                try
                {
                    bool valid = dgram != null && length >= 12 && length <= dgram.Length;
                    long dseq = valid ? (uint)(dgram[8] | (dgram[9] << 8) | (dgram[10] << 16) | (dgram[11] << 24)) : -1L;
                    trace.ProbeContext(6, dseq, length);
                    trace.ProbeValue(ScopeTraceValueStage.DatagramSid, 0, dseq, valid ? dgram[5] : -1);
                }
                catch (Exception) { trace.ProbeValue(ScopeTraceValueStage.ProbeError, 0, 6, 0); }
            }
            if (_startupBuffering) OnDatagramCore(dgram, length, false);
            else OnOrderedSessionDatagram(dgram, length, false);
        }

        private void OnDatagramHandlerFault(Exception ex, Action<byte[], int> failedHandler,
                                            int sid, uint dseq, long faults)
        {
            // Only failure of THIS device's parser can invalidate its axis;
            // another independent stream observer may fail without losing data.
            if (failedHandler != (Action<byte[], int>)OnDatagram) return;
            lock (_gate)
            {
                if (_closing || _state == DeviceState.Disconnected) return;
                _wireAxisEstimated = true;
            }
            FireError("ENF stream parser callback failed (sid " + (sid < 0 ? "unknown" : sid.ToString())
                + ", dseq " + (sid < 0 ? "unknown" : dseq.ToString())
                + "); sample continuity is unknown. " + ex.Message, ex);
        }

        private void OnReceiveFailed(Exception ex)
        {
            lock (_gate)
            {
                if (_closing || _state == DeviceState.Disconnected) return;
                _wireAxisEstimated = true;
            }
            FireError("ENF stream receive reported an error; sample continuity is unknown. "
                + ex.Message, ex);
        }

        private void PublishWireLine(Action<string>[] wireTap, string line)
        {
            for (int i = 0; i < wireTap.Length; i++)
            {
                try { wireTap[i](line); }
                catch (Exception ex)
                {
                    long n = EnfFaultCounters.Increment(ref _wireHandlerFaults);
                    if (n == 1 || (n != long.MaxValue && n % 1000 == 0))
                        Enf.OcsFFT.Core.Log.Error("ENF wire trace consumer fault #" + n, ex);
                }
            }
        }

        private void OnDatagramCore(byte[] dgram, int length, bool replay,
                                    bool synchronousOutput = false)
        {
            // R55 (S1-14): dgram is the pump's REUSED buffer — valid
            // only for this call; the parser reads by index and copies
            // its payloads out (never retains), the tap reads by index
            // — nothing here outlives the buffer.
            // R281: build wire text only while subscribed. Publication is
            // deferred with this packet's output batch so a slow console
            // cannot stall the ordered ENF stream parser.
            Action<string>[] wireTap = _wireHandlerSnapshot;
            string ingressWireLine = wireTap.Length != 0 && !replay
                ? DescribeDatagram(dgram, length) : null;

            PendingFrame pendingFrame = default(PendingFrame);
            bool hasPendingFrame = false;
            List<EnfCtlResponse> responses = null;
            EnfStats stats = null;
            string runIntegrityFault = null;
            List<EnfFftResults> fftEvents = null;
            EnfEndOfSession eos = null;       // GPT-F03: the session's own truth
            bool eosForLiveSid = false, eosDuringHostStop = false;
            long eosParsedTicks = 0, eosTraceId = -1;
            string eosWireLine = null;
            string gapWireLine = null;        // GPT-F01: the wire-hole naming (fires outside the lock)
            string malformedWireLine = null;
            string ambiguousWireLine = null;
            string timestampWireLine = null;
            string fractionalGapWireLine = null;
            string indexFaultMessage = null;
            long pendingGapAxis = 0;
            long parseFrameElapsedTicks = 0;
            long gateWaitElapsedTicks = 0;
            bool pendingGapMeasured = false, pendingGapQuantized = false, pendingGapSaturated = false;
            long gateWaitStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            lock (_gate)
            {
                if (gateWaitStartTicks != 0)
                    gateWaitElapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - gateWaitStartTicks;
                // Start after acquiring _gate so lock-wait time is not charged
                // to the parser/frame-build stage.
                long parseFrameStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                    ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                bool defer = false;
                if (!replay)
                {
                    _datagramsReceived++;   // actual arrival once, never on replay
                    _bytesReceived += length;
                    if (_startupBuffering)
                    {
                        defer = true;
                        bool validBuffer = dgram != null && length >= 0 && length <= dgram.Length;
                        if (!_startupOverflow && validBuffer && _startupPackets.Count < StartupPacketLimit
                            && length <= StartupByteLimit - _startupBytes)
                        {
                            var copy = new byte[length];
                            Buffer.BlockCopy(dgram, 0, copy, 0, length);
                            _startupPackets.Enqueue(copy);
                            _startupBytes += length;
                            _startupBuffered++;
                            if (_startupBytes > _startupPeakBytes) _startupPeakBytes = _startupBytes;
                        }
                        else
                        {
                            // Once overflowed, retain only the prefix and
                            // reject the run explicitly. Do not resume after
                            // an unknowable hole or pretend a sample count.
                            _startupOverflow = true;
                            if (_startupUnbuffered < long.MaxValue) _startupUnbuffered++;
                        }
                        if (validBuffer && _startupControlParser != null)
                        {
                            _startupControlParser.Feed(dgram, length);
                            if (_startupControlParser.CtlResponses.Count > 0)
                                responses = new List<EnfCtlResponse>(_startupControlParser.CtlResponses);
                            ClearStartupParserOutputs(_startupControlParser);
                        }
                    }
                }
                if (!defer)
                {
                    // R251: the multi-channel law — snapshot every session
                    // channel's buffered count BEFORE the feed; what each gains
                    // through this datagram is one lockstep frame (the board
                    // packs every ACTIVE channel's chunk per datagram, on one
                    // sample grid).
                    DeviceChannel[] sessionChannels = _sessionChannels;
                    byte[] sessionChannelBytes = _sessionChannelBytes;
                    bool live = _state == DeviceState.Streaming && _sid != 0
                        && sessionChannels != null && sessionChannelBytes != null;
                    // R55 (S1-14): the before-counts ride a REUSABLE scratch
                    // (pump-thread state; reallocated ONLY when the
                    // session's channel count changes — was a fresh int[]
                    // per datagram, ~5.5k/s). R59 (the console-debt round,
                    // part 2): the sizing rides the LIVENESS guard — during
                    // Open there is no session and sessionChannelBytes is
                    // null; the bare sizing read threw an NRE on EVERY
                    // datagram (after the received counter, before the
                    // matcher — the pump's catch swallowed it, the responses
                    // never reached _pending, and every command timed out:
                    // his bench's "4 received, 0 matched" Open hang).
                    int[] before = null;
                    if (live)
                    {
                        if (_beforeCounts == null
                            || _beforeCounts.Length != sessionChannelBytes.Length)
                        {
                            _beforeCounts = new int[sessionChannelBytes.Length];
                        }
                        before = _beforeCounts;
                        for (int i = 0; i < sessionChannelBytes.Length; i++)
                        {
                            // R282g: in SUM mode the frame's unit is a WINDOW —
                            // the before-counts read the per-channel sum lists.
                            before[i] = TransferMode == EnfProtocol.TmSum
                                ? SumListOf(sessionChannelBytes[i]).Count
                                : CountChannelSamples(sessionChannelBytes[i]);
                        }
                    }
                    // GPT-F02: the parser is TRANSACTIONAL — a rejected
                    // datagram leaves ZERO state behind (the old shape
                    // half-committed its valid chunks and this call site
                    // ignored the false, so the half-datagram EMITTED while
                    // being counted garbage). The result is consumed now: the
                    // malformed datagram is counted by the parser and named
                    // ONCE per session on the wire.
                    int malformedBefore = _parser.MalformedDatagrams;
                    int garbageBefore = _parser.Garbage;
                    int gapsBefore = _parser.DseqGaps;
                    bool accepted = _parser.Feed(dgram, length);
                    var ingressTrace = Volatile.Read(ref _scopeIngressTrace);
                    bool probeParsedDatagram = ingressTrace != null && dgram != null && length >= 12
                        && length <= dgram.Length && dgram[5] != 0 && ingressTrace.ProbeDue(7);
                    if (probeParsedDatagram)
                    {
                        try
                        {
                            bool valid = dgram != null && length >= 12 && length <= dgram.Length;
                            long seq = valid ? (uint)(dgram[8] | (dgram[9] << 8) | (dgram[10] << 16) | (dgram[11] << 24)) : -1L;
                            ingressTrace.ProbeContext(7, seq, length);
                            ingressTrace.ProbeValue(ScopeTraceValueStage.DatagramSid, 0, seq, valid ? dgram[5] : -1);
                            ingressTrace.ProbeValue(ScopeTraceValueStage.DatagramAccepted, 0, seq, accepted ? 1 : 0);
                            ingressTrace.ProbeValue(ScopeTraceValueStage.DatagramReplay, 0, seq, replay ? 1 : 0);
                        }
                        catch (Exception) { ingressTrace.ProbeValue(ScopeTraceValueStage.ProbeError, 0, 7, 0); }
                    }
                    if (dgram != null && length >= 12 && length <= dgram.Length && dgram[5] != 0)
                    {
                        _lastOrderedFeedSid = dgram[5];
                        _lastOrderedFeedDseq = (uint)(dgram[8] | (dgram[9] << 8)
                            | (dgram[10] << 16) | (dgram[11] << 24));
                        _lastOrderedFeedAccepted = accepted;
                    }
                    bool ambiguous = !accepted && _parser.LastRejectedAmbiguous;
                    // A valid-header, malformed packet for this live SID may
                    // have carried samples. Even the first reject has no prior
                    // sequence head from which to infer a gap: mark subsequent
                    // indices estimated instead of reporting a verified zero.
                    if (!accepted && live && dgram != null && length >= 6 && length <= dgram.Length && dgram[5] == _sid
                        && _parser.MalformedDatagrams != malformedBefore)
                        _wireAxisEstimated = true;
                    if (ambiguous && live && length >= 6 && dgram[5] == _sid)
                        _wireAxisEstimated = true;
                    if (ambiguous && !_ambiguousSequenceAnnounced)
                    {
                        _ambiguousSequenceAnnounced = true;
                        ambiguousWireLine = "ENF stream: dseq is exactly half-range from the ledger; packet rejected whole (ordering unknown). "
                            + "See AmbiguousSequenceDatagrams; this is not a sample-loss count.";
                    }
                    // Duplicate/out-of-order packets are rejected by the
                    // sequence ledger, not malformed; don't call them corrupt
                    // or reuse LastAccepted for their continuity calculation.
                    if (!accepted && !_malformedAnnounced
                        && (_parser.MalformedDatagrams != malformedBefore || _parser.Garbage != garbageBefore))
                    {
                        _malformedAnnounced = true;
                        malformedWireLine = "ENF stream: a malformed datagram was rejected WHOLE (len "
                            + length + ") — its valid chunks committed nothing; the count rides MalformedDatagrams";
                    }
                    if (_parser.CtlResponses.Count > 0)
                    {
                        // START-time responses already passed through the
                        // shadow parser. Replaying them would create a stale
                        // twin or satisfy an unrelated wrapped command.
                        if (!replay) responses = new List<EnfCtlResponse>(_parser.CtlResponses);
                        _parser.CtlResponses.Clear();
                    }
                    if (_parser.Stats.Count > 0)
                    {
                        stats = _parser.Stats[_parser.Stats.Count - 1];
                        _parser.Stats.Clear();
                        LastStatsValue = stats;
                    }
                    // An explicit loss report must not wait until the user
                    // manually stops a run that is already incomplete. This
                    // alert is OPTIONAL and sent only once per live SID; it
                    // never halts the receive thread or discards this frame.
                    if (live && !_runIntegrityFaultAnnounced)
                    {
                        bool sameSid = accepted && _parser.LastAccepted != null
                            && _parser.LastAccepted.Sid == _sid;
                        if (sameSid && stats != null && stats.Dropped != 0)
                            runIntegrityFault = "board STATS reports dropped ADC grid samples";
                        else if (sameSid && _parser.DseqGaps > gapsBefore)
                            runIntegrityFault = "session ENFS sequence gap (data delivery uncertain)";
                        if (runIntegrityFault != null) _runIntegrityFaultAnnounced = true;
                    }
                    if (_parser.FftResults.Count > 0)
                    {
                        fftEvents = new List<EnfFftResults>(_parser.FftResults);
                        _parser.FftResults.Clear();
                    }
                    if (_parser.LogicStreamEvents.Count > 0)
                        DrainParserLogicPushLocked();
                    // GPT-F03: consume the session's own truth — the board's
                    // EOS (the FIRMWARE's shape: chunk len 8, SID from the
                    // datagram header). Read and CLEARED under the lock: a
                    // stale EOS never re-fires; the event and reconcile line
                    // ride the ordered output batch after preceding frames.
                    if (_parser.EndOfSession != null)
                    {
                        eos = _parser.EndOfSession;
                        _parsedEndOfSession = eos;
                        _parser.EndOfSession = null;
                        eosForLiveSid = live && eos.Sid == _sid;
                        // Capture ordering here, under the same gate as _stopping.
                        // Publication may happen later on the output worker.
                        eosParsedTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                        eosDuringHostStop = _stopping;
                        eosTraceId = ingressTrace == null ? -1 : ingressTrace.Id;
                        if (eosForLiveSid && eos.CapacityStopped && !_runIntegrityFaultAnnounced)
                        {
                            runIntegrityFault = "board froze ADC early at retention high-water: source rate exceeded sustainable delivery";
                            _runIntegrityFaultAnnounced = true;
                        }
                        eosWireLine = "EOS: device produced=" + eos.Produced + " sent=" + eos.Sent
                            + " (u32 low words) — host datagrams=" + _datagramsReceived
                            + " malformed=" + _parser.MalformedDatagrams
                            + " dseqGaps=" + (_parser.DseqGapsSaturated ? ">=" : "") + _parser.DseqGaps
                            + " samplesEmitted=" + _sessionEmitted;
                    }
                    // GPT-F01: THE CONTINUITY LEDGER — before this datagram's
                    // frame is built, the wire hole (if any) jumps the axis.
                    // The old shape set FirstSampleIndex = _sessionEmitted (the
                    // DELIVERED count): a lost datagram time-compressed the
                    // stream — the post-gap samples landed where the lost ones
                    // should have been, and the downstream (which detects
                    // jumps, not losses) never saw a thing. The timestamp
                    // can constrain a unique gap or only a lower bound; dseq
                    // fallback is a presumption. Unrepresentable positions are
                    // explicitly estimated or refused, never silently wrapped.
                    if (live)
                    {
                        // GPT build-fix (his compiler, CS0426): EnfDatagramInfo is
                        // a namespace-level SIBLING of the static EnfProtocol, not a
                        // nested type -- the qualified form never compiled.
                        EnfDatagramInfo info = _parser.LastAccepted;
                        if (accepted && info != null && info.HasData && info.Sid == _sid)
                        {
                            // The parser has validated and committed the whole
                            // data packet and its one shared width. Count one
                            // grid, not once per channel; reject/duplicate and
                            // START replay must never be double-counted.
                            if (_packedRawActive && info.Format == EnfProtocol.FmtPackedRaw)
                            {
                                if (info.PackedWireBits == 16)
                                    _packedEscape16Samples = AddPackedSamples(_packedEscape16Samples, info.PackedSampleCount);
                                else
                                    _packedNarrowSamples = AddPackedSamples(_packedNarrowSamples, info.PackedSampleCount);
                            }
                            bool gapMeasured, timestampUnusable, fractionalGap, timestampQuantized;
                            long gapAxis = ContinuityGapAxis(info, out gapMeasured, out timestampUnusable,
                                out fractionalGap, out timestampQuantized);
                            if (timestampUnusable)
                            {
                                _wireAxisEstimated = true;
                                if (!_timestampUnusableAnnounced)
                                {
                                    _timestampUnusableAnnounced = true;
                                    timestampWireLine = "ENF stream: timestamp missing, inconsistent or unrepresentable; "
                                        + "continuity is estimated, not verified; exact gap unknown.";
                                }
                            }
                            if (timestampQuantized)
                            {
                                _wireAxisEstimated = true;
                                if (!_timestampQuantizedAnnounced)
                                {
                                    _timestampQuantizedAnnounced = true;
                                    timestampWireLine = "ENF stream: timestamp resolution allows multiple grid gaps; "
                                        + "continuity is estimated, exact gap unknown.";
                                }
                            }
                            if (fractionalGap)
                            {
                                _wireAxisEstimated = true;
                                if (!_fractionalGapAnnounced)
                                {
                                    _fractionalGapAnnounced = true;
                                    fractionalGapWireLine = "ENF stream: aggregate gap is not aligned to K; "
                                        + "integer axis cannot represent its phase, exact position unknown.";
                                }
                            }
                            if (!gapMeasured && info.HoleBeforeData > 0)
                                _wireAxisEstimated = true; // missing dgrams may have been stats, not samples
                            // Position only after the frame's exact axis width
                            // is known. A gap and its following exclusive end
                            // must both fit, or the apparent gap is omitted and
                            // marked unknown rather than wrapping the index.
                            pendingGapAxis = gapAxis;
                            pendingGapMeasured = gapMeasured;
                            pendingGapQuantized = timestampQuantized;
                            pendingGapSaturated = info.HoleBeforeDataSaturated;
                        }
                    }
                    bool sessionPacket = accepted && _parser.LastAccepted != null
                        && _parser.LastAccepted.Sid == _sid;
                    if (live && sessionPacket)
                    {
                        int frameWidth = int.MaxValue;
                        for (int i = 0; i < sessionChannelBytes.Length; i++)
                        {
                            int fresh = (TransferMode == EnfProtocol.TmSum
                                ? SumListOf(sessionChannelBytes[i]).Count
                                : CountChannelSamples(sessionChannelBytes[i])) - before[i];
                            if (fresh < frameWidth) frameWidth = fresh;
                        }
                        if (frameWidth > 0 && frameWidth != int.MaxValue)
                        {
                            if (_sessionWireIndex < 0 || _sessionWireIndex > long.MaxValue - frameWidth)
                            {
                                // No monotone Int64 position exists even with
                                // no gap. Do not fabricate a wrap/rebase or
                                // emit a frame the tap would reject. The first
                                // withheld frame is counted once; subsequent
                                // board tail is unknown after the host faults.
                                _wireAxisEstimated = true;
                                _unpositionableAxisFrames = AddPackedSamples(_unpositionableAxisFrames, 1);
                                _unpositionableAxisSamples = AddPackedSamples(_unpositionableAxisSamples, frameWidth);
                                _state = DeviceState.Faulted;
                                if (!_errorFired)
                                {
                                    _errorFired = true;
                                    indexFaultMessage = "ENF sample index exhausted; withheld " + frameWidth
                                        + " axis sample(s) per channel in one validated frame; subsequent tail unknown. "
                                        + "STOP is still required; no lossless continuation is claimed.";
                                }
                                live = false;
                            }
                            else if (pendingGapAxis > long.MaxValue - _sessionWireIndex - frameWidth)
                            {
                                _wireAxisEstimated = true;
                                gapWireLine = "ENF stream: axis gap cannot be represented; samples retained "
                                    + "at estimated positions, exact gap unknown.";
                            }
                            else if (pendingGapAxis > 0)
                            {
                                _sessionWireIndex += pendingGapAxis;
                                if (_wireGapSamples > long.MaxValue - pendingGapAxis)
                                {
                                    _wireGapSamples = long.MaxValue;
                                    _wireAxisEstimated = true;
                                }
                                else _wireGapSamples += pendingGapAxis;
                                gapWireLine = "ENF wire hole: " + pendingGapAxis + " samples ("
                                    + (pendingGapMeasured ? "uniquely constrained by the board's timestamp"
                                        : pendingGapQuantized ? "lower bound from timestamp resolution"
                                        : "estimated from the dseq hole")
                                    + (!pendingGapMeasured && pendingGapSaturated
                                        ? "; missing-datagram count saturated, exact gap unknown" : "")
                                    + ") before index " + _sessionWireIndex + " — the axis jumps";
                            }
                            if (live && _sessionEmitted > long.MaxValue - frameWidth)
                                _wireAxisEstimated = true;
                        }
                    }
                    if (live && sessionPacket && TransferMode == EnfProtocol.TmSum)
                    {
                        // SUM contains the signed i32 sum of K source codes,
                        // not energy. Keep each sum intact until conversion:
                        // rounding the mean to i16 here threw away fractional
                        // code precision before the linear volts/calibration
                        // conversion. This does not restore the samples within
                        // a window, nor resolve legacy ADC8 source scaling.
                        int count = int.MaxValue;
                        for (int i = 0; i < sessionChannelBytes.Length; i++)
                        {
                            int fresh = SumListOf(sessionChannelBytes[i]).Count - before[i];
                            if (fresh < count) count = fresh;
                        }
                        if (count > 0)
                        {
                            var sumChannels = new int[sessionChannelBytes.Length][];
                            for (int i = 0; i < sessionChannelBytes.Length; i++)
                            {
                                List<int> sums = SumListOf(sessionChannelBytes[i]);
                                sumChannels[i] = new int[count];
                                sums.CopyTo(before[i], sumChannels[i], 0, count);
                                if (i == 0)
                                {
                                    LastSumWindow = sums[before[i] + count - 1];
                                }
                            }
                            SumWindowsEmitted += count;
                            pendingFrame = new PendingFrame
                            {
                                FirstSampleIndex = _sessionWireIndex,   // GPT-F01: the honest axis (emitted + gaps)
                                SampleIndexEstimated = _wireAxisEstimated,
                                Channels = sessionChannels,
                                SumChannels = sumChannels,
                                SumK = DecimK
                            };
                            hasPendingFrame = true;
                            _sessionEmitted = AddPackedSamples(_sessionEmitted, count);
                            _sessionWireIndex += count;
                        }
                    }
                    else if (live && sessionPacket)
                    {
                        // The parser has validated one equal-size chunk per
                        // configured channel for this session. Retain the
                        // defensive minimum; no legacy overhang is silently
                        // discarded when a peer violates that grid contract.
                        int count = int.MaxValue;
                        for (int i = 0; i < sessionChannelBytes.Length; i++)
                        {
                            int fresh = CountChannelSamples(sessionChannelBytes[i]) - before[i];
                            if (fresh < count) count = fresh;
                        }
                        if (count > 0)
                        {
                            short[][] rawChannels = RentRawChannelArray(sessionChannelBytes.Length);
                            for (int i = 0; i < sessionChannelBytes.Length; i++)
                            {
                                rawChannels[i] = RentRawBuffer(count);
                                ChannelSamples(sessionChannelBytes[i])
                                    .CopyTo(before[i], rawChannels[i], 0, count);
                            }
                            pendingFrame = new PendingFrame
                            {
                                FirstSampleIndex = _sessionWireIndex,   // GPT-F01: the honest axis (emitted + gaps)
                                SampleIndexEstimated = _wireAxisEstimated,
                                Channels = sessionChannels,
                                RawChannels = rawChannels,
                                // Snapshot the verified RUN metadata before
                                // EmitFrame leaves the device gate; a later
                                // STOP/configure cannot relabel old codes.
                                RawTransfer = _config != null && _config.Transfer == EnfProtocol.TmRaw,
                                ResolutionBits = _config == null ? 0 : _config.ResolutionBits,
                                RawRateHz = _effectiveSampleRateHz,
                                // EmitFrame runs outside _gate; capture this
                                // accepted datagram's format now, before a
                                // later packet can replace LastAccepted.
                                RawI8 = _parser.LastAccepted.Format == EnfProtocol.FmtI8
                            };
                            hasPendingFrame = true;
                            _sessionEmitted = AddPackedSamples(_sessionEmitted, count);
                            _sessionWireIndex += count;
                        }
                    }
                    if (probeParsedDatagram && hasPendingFrame)
                    {
                        try
                        {
                            long seq = dgram != null && length >= 12 && length <= dgram.Length
                                ? (uint)(dgram[8] | (dgram[9] << 8) | (dgram[10] << 16) | (dgram[11] << 24)) : -1L;
                            int samples = pendingFrame.RawChannels != null ? pendingFrame.RawChannels[0].Length
                                : pendingFrame.SumChannels != null ? pendingFrame.SumChannels[0].Length : 0;
                            ingressTrace.ProbeValue(ScopeTraceValueStage.DatagramFrameSeq, 0, pendingFrame.FirstSampleIndex, seq);
                            ingressTrace.ProbeValue(ScopeTraceValueStage.DatagramFrameCount, 0, pendingFrame.FirstSampleIndex, samples);
                            ProbeRawWirePrefix(ingressTrace, dgram, length, sessionChannelBytes, pendingFrame,
                                _parser.LastAccepted.Format, samples);
                            for (int p = 0; p < pendingFrame.Channels.Length; p++)
                            {
                                int channel = p, number;
                                string id = pendingFrame.Channels[p].Id;
                                if (id != null && id.StartsWith("CH", StringComparison.OrdinalIgnoreCase)
                                    && int.TryParse(id.Substring(2), out number) && number >= 1 && number <= 16)
                                    channel = number - 1;
                                ingressTrace.ProbeValue(ScopeTraceValueStage.DecodedFormat, channel, pendingFrame.FirstSampleIndex,
                                    pendingFrame.SumChannels != null ? 3 : pendingFrame.RawI8 ? 1 : 2);
                                int last = samples - 1;
                                for (int k = 0; k < 3 && last >= 0; k++)
                                {
                                    int n = k == 0 ? 0 : k == 1 ? last / 2 : last;
                                    if (k == 1 && n == 0 || k == 2 && n == last / 2) continue;
                                    if (pendingFrame.RawChannels != null)
                                        ingressTrace.ProbeValue(ScopeTraceValueStage.DecodedCode, channel, pendingFrame.FirstSampleIndex + n, pendingFrame.RawChannels[p][n]);
                                    else if (pendingFrame.SumChannels != null)
                                        ingressTrace.ProbeValue(ScopeTraceValueStage.DecodedSum, channel, pendingFrame.FirstSampleIndex + n, pendingFrame.SumChannels[p][n]);
                                }
                            }
                        }
                        catch (Exception) { ingressTrace.ProbeValue(ScopeTraceValueStage.ProbeError, 0, 7, 1); }
                    }
                    // The flat-memory law: whatever the parser buffered and we
                    // did NOT emit above (unrequested channels, other sids,
                    // data that arrived while not streaming) is dropped HERE —
                    // the parser's counters keep the accounting, its buffers
                    // hold no samples across datagrams.
                    ClearLiveSamples();
                }
                if (parseFrameStartTicks != 0)
                    parseFrameElapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                        - parseFrameStartTicks;
            }
            if (gateWaitElapsedTicks > 0)
                RecordHostTiming(ref _hostGateWaitCount, ref _hostGateWaitTicks,
                    ref _hostGateWaitMaxTicks, gateWaitElapsedTicks);
            if (parseFrameElapsedTicks > 0)
                RecordHostTiming(ref _hostParseBuildCount, ref _hostParseBuildTicks,
                    ref _hostParseBuildMaxTicks, parseFrameElapsedTicks);
            if (responses != null)
            {
                lock (_respGate)
                {
                    // R62 (S1-17 — THE DOOR): only the IN-FLIGHT command's
                    // responses enter the mailbox. Everything else — a late
                    // resend twin, a pre-arrival, a wrapped-seq leftover —
                    // is a straggler: dropped and counted, never parked
                    // until the next Start (the old shape is what made the
                    // 256-command seq wrap able to serve a stale twin).
                    for (int i = 0; i < responses.Count; i++)
                    {
                        if (_inflightSeq >= 0 && responses[i].Seq == (byte)_inflightSeq)
                        {
                            _pending.Add(responses[i]);
                        }
                        else
                        {
                            _staleResponsesDropped++;
                        }
                    }
                    Monitor.PulseAll(_respGate);
                }
            }
            bool hasFrameOutput = hasPendingFrame
                || runIntegrityFault != null || fftEvents != null
                || eos != null || gapWireLine != null
                || ingressWireLine != null || malformedWireLine != null
                || ambiguousWireLine != null || timestampWireLine != null
                || fractionalGapWireLine != null || indexFaultMessage != null;
            if (hasFrameOutput)
            {
                FrameOutputBatch outputBatch = new FrameOutputBatch
                {
                    IngressWireLine = ingressWireLine,
                    MalformedWireLine = malformedWireLine,
                    AmbiguousWireLine = ambiguousWireLine,
                    TimestampWireLine = timestampWireLine,
                    FractionalGapWireLine = fractionalGapWireLine,
                    IndexFaultMessage = indexFaultMessage,
                    Frame = pendingFrame,
                    HasFrame = hasPendingFrame,
                    RunIntegrityFault = runIntegrityFault,
                    FftEvents = fftEvents,
                    EndOfSession = eos,
                    HasEndOfSession = eos != null,
                    EndOfSessionForLiveSid = eosForLiveSid,
                    EndOfSessionStopAtParse = eosDuringHostStop,
                    EndOfSessionParsedTicks = eosParsedTicks,
                    EndOfSessionTraceId = eosTraceId,
                    EndOfSessionWireLine = eosWireLine,
                    GapWireLine = gapWireLine,
                    WireTap = wireTap
                };
                if (synchronousOutput) ProcessFrameOutputBatch(outputBatch);
                else DeliverFrameOutputBatch(outputBatch);
            }
        }

        // Diagnostic-only independent walk of the accepted legacy RAW wire
        // chunks. It does not feed the parser, change acquisition decisions,
        // or claim anything about ADC samples before this datagram existed.
        private static void ProbeRawWirePrefix(ScopeDataTrace trace, byte[] data, int length,
            byte[] channelBytes, PendingFrame frame, int format, int sampleCount)
        {
            if (trace == null || data == null || channelBytes == null || channelBytes.Length == 0 || frame.RawChannels == null
                || !frame.RawTransfer || length < 12 || length > data.Length
                || (format != EnfProtocol.FmtI8 && format != EnfProtocol.FmtI16)) return;
            int flags = data[6] | (data[7] << 8);
            int off = 12 + ((flags & 1) != 0 ? 8 : 0) + ((flags & 0x20) != 0 ? 8 : 0);
            int width = format == EnfProtocol.FmtI8 ? 1 : 2;
            int prefix = Math.Min(sampleCount, Math.Min(48, Math.Max(1, 144 / channelBytes.Length)));
            while (off <= length - 3)
            {
                byte id = data[off];
                int size = data[off + 1] | (data[off + 2] << 8);
                off += 3;
                if (size > length - off) break;
                for (int p = 0; p < channelBytes.Length && p < frame.RawChannels.Length; p++)
                {
                    if (channelBytes[p] != id || frame.RawChannels[p] == null
                        || size / width < prefix || frame.RawChannels[p].Length < prefix) continue;
                    int channel = p, number;
                    string name = frame.Channels[p].Id;
                    if (name != null && name.StartsWith("CH", StringComparison.OrdinalIgnoreCase)
                        && int.TryParse(name.Substring(2), out number) && number >= 1 && number <= 16)
                        channel = number - 1;
                    int mismatches = 0;
                    for (int n = 0; n < prefix; n++)
                    {
                        int wire = width == 1 ? unchecked((sbyte)data[off + n])
                            : unchecked((short)(data[off + 2 * n] | (data[off + 2 * n + 1] << 8)));
                        if (wire != frame.RawChannels[p][n]) mismatches++;
                        trace.ProbeValue(ScopeTraceValueStage.WireCodeSeries, channel, frame.FirstSampleIndex + n, wire);
                    }
                    trace.ProbeValue(ScopeTraceValueStage.WireCompared, channel, frame.FirstSampleIndex, prefix);
                    trace.ProbeValue(ScopeTraceValueStage.WireMismatches, channel, frame.FirstSampleIndex, mismatches);
                    break;
                }
                off += size;
            }
        }

        /// <summary>GPT-F01: this datagram's advance in REAL samples on the
        /// board's grid — the format + the first data chunk's DATA BYTE
        /// length + the decimation K (every session channel rides one
        /// packing grid, the lockstep law).</summary>
        private long GridRealSamples(int fmt, int chunkLen)
        {
            if (chunkLen <= 0) return 0;
            int k = DecimK > 0 ? DecimK : 1;
            switch (fmt)
            {
                // SKIP shares FmtI16 with RAW16: the format alone does not
                // identify its real ADC-grid step. One SKIP value represents
                // the first sample of each K-wide input window.
                case EnfProtocol.FmtI16:
                    return (long)(chunkLen / 2) * (TransferMode == EnfProtocol.TmSkip ? k : 1);
                case EnfProtocol.FmtI8: return chunkLen;
                case EnfProtocol.FmtMinmax32: return (long)(chunkLen / 4) * k;
                case EnfProtocol.FmtAvg16:
                case EnfProtocol.FmtRms16: return (long)(chunkLen / 2) * k;
                case EnfProtocol.FmtSum32: return (long)(chunkLen / 4) * k;
                default: return 0;
            }
        }

        /// <summary>Estimate the axis gap before a data packet. The portable
        /// firmware timestamps its first grid sample as t0+floor(n*1e6/rate).
        /// For two quantized timestamps, unknown fractional phase permits
        /// exactly the conservative integer interval
        /// (dt-1)*rate/1e6 &lt; advance &lt; (dt+1)*rate/1e6. A single
        /// candidate is uniquely constrained; multiple candidates retain the
        /// minimum gap but mark all later indices estimated. This is not proof
        /// of physical continuity or of the timestamp contract on old boards.
        /// If timestamps are unavailable/inconsistent, the dseq fallback
        /// remains a presumption. Called under _gate.</summary>
        private long ContinuityGapAxis(EnfDatagramInfo info, out bool measured,
            out bool timestampUnusable, out bool fractionalGap, out bool timestampQuantized)
        {
            measured = false;
            fractionalGap = false;
            timestampQuantized = false;
            // PRIORITY 1: exact sample index (new board, flag 0x0020) — measured gap, no quantisation at 3M.
            // This is the max-capability path: board sends FirstSampleIndex directly as u64.
            if (info.SampleIndexPresent)
            {
                long gridRealIdx = info.Format == EnfProtocol.FmtPackedRaw
                    ? info.PackedSampleCount : GridRealSamples(info.Format, info.FirstChunkLen);
                if (_prevSampleIndexValid)
                {
                    // gap = thisIndex - (prevIndex + prevGridReal) ; must be >=0 and fit
                    if (info.SampleIndex >= _prevSampleIndex + (ulong)_prevGridReal && info.SampleIndex <= (ulong)long.MaxValue)
                    {
                        long gapRealIdx = (long)(info.SampleIndex - (_prevSampleIndex + (ulong)_prevGridReal));
                        if (gapRealIdx >= 0)
                        {
                            measured = true; // exact, not estimated
                            timestampUnusable = false;
                            // MINMAX doubling check (same as timestamp path)
                            if (info.Format == EnfProtocol.FmtMinmax32 && gapRealIdx > long.MaxValue / 2)
                            {
                                timestampUnusable = true;
                                measured = false;
                            }
                            else
                            {
                                // Update trackers for next call and compute axis gap
                                _prevSampleIndex = info.SampleIndex;
                                _prevGridReal = gridRealIdx;
                                // Keep timestamp tracker in sync for legacy fallback after a gap in counter
                                if (info.TimestampPresent && info.TimestampUs > 0 && info.TimestampUs != ulong.MaxValue)
                                {
                                    _prevDataT = info.TimestampUs;
                                    _prevDataTValid = true;
                                }
                                long gapAxisIdx;
                                if ((info.Format == EnfProtocol.FmtI16 && TransferMode != EnfProtocol.TmSkip)
                                    || info.Format == EnfProtocol.FmtI8 || info.Format == EnfProtocol.FmtPackedRaw)
                                    gapAxisIdx = gapRealIdx;
                                else
                                {
                                    int k = DecimK > 0 ? DecimK : 1;
                                    fractionalGap = gapRealIdx % k != 0;
                                    gapAxisIdx = gapRealIdx * (info.Format == EnfProtocol.FmtMinmax32 ? 2 : 1) / k;
                                    if (fractionalGap) { _wireAxisEstimated = true; } // keep sticky but gap is still measured
                                }
                                return gapAxisIdx > 0 ? gapAxisIdx : 0;
                            }
                        }
                    }
                    // Counter went backwards or overflow — treat as unusable and fall through to timestamp/DSEQ
                    _wireAxisEstimated = true;
                    timestampUnusable = true;
                    _prevSampleIndexValid = false;
                }
                else
                {
                    // First datagram with counter — no gap, but arm the tracker
                    _prevSampleIndex = info.SampleIndex;
                    _prevSampleIndexValid = true;
                    _prevGridReal = gridRealIdx;
                    if (info.TimestampPresent && info.TimestampUs > 0 && info.TimestampUs != ulong.MaxValue)
                    {
                        _prevDataT = info.TimestampUs;
                        _prevDataTValid = true;
                    }
                    measured = true; // first gap is 0 by definition, not estimated
                    timestampUnusable = false;
                    return 0;
                }
            }
            // LEGACY: timestamp path (1 us quantized, fails at 3M) + DSEQ fallback
            // UINT64_MAX is the portable sender's saturated timestamp, not a
            // reliable clock value. Zero is kept as the legacy "unavailable".
            bool timestampPresent = info.TimestampPresent && info.TimestampUs > 0
                && info.TimestampUs != ulong.MaxValue;
            timestampUnusable = !timestampPresent;
            long gridReal = info.Format == EnfProtocol.FmtPackedRaw
                ? info.PackedSampleCount : GridRealSamples(info.Format, info.FirstChunkLen);
            long gapReal = -1;
            if (timestampPresent && _prevDataTValid)
            {
                double fs = _boardRateHz > 0 ? _boardRateHz
                    : (_request != null ? _request.SampleRateHz : 0.0);
                // The wire SET echo is an unsigned integral Hz. Never invent
                // a rational timestamp contract for an unverified rate.
                if (info.TimestampUs < _prevDataT || fs < 1 || fs > uint.MaxValue
                    || double.IsNaN(fs) || double.IsInfinity(fs) || fs != Math.Truncate(fs))
                    timestampUnusable = true;
                else
                {
                    // Subtract as u64 before conversion (large epochs retain
                    // adjacent µs). Decimal has enough integer range for
                    // (UInt64.MaxValue+1)*UInt32.MaxValue without overflow.
                    decimal elapsedUs = (decimal)(info.TimestampUs - _prevDataT);
                    decimal rate = (uint)fs;
                    decimal minAdvance = Math.Floor((elapsedUs - 1m) * rate / 1000000m) + 1m;
                    decimal maxAdvance = Math.Ceiling((elapsedUs + 1m) * rate / 1000000m) - 1m;
                    decimal minGap = Math.Max(0m, minAdvance - _prevGridReal);
                    decimal maxGap = maxAdvance - _prevGridReal;
                    if (maxGap < minGap || maxGap > long.MaxValue)
                        timestampUnusable = true;
                    else
                    {
                        gapReal = (long)minGap;
                        measured = minGap == maxGap;
                        timestampQuantized = !measured;
                    }
                }
            }
            // A MINMAX axis has two points per window. A measured real-grid
            // gap whose doubled value cannot be represented is not usable.
            if ((measured || timestampQuantized) && info.Format == EnfProtocol.FmtMinmax32
                && gapReal > long.MaxValue / 2)
            {
                timestampUnusable = true;
                measured = false;
                timestampQuantized = false;
            }
            if (!measured && !timestampQuantized)
            {
                // THE DSEQ PRESUMPTION: without an arbitrating timestamp the
                // hole's datagrams are presumed data, not proven sample loss.
                gapReal = (long)info.HoleBeforeData * gridReal;
            }
            // the axis unit: the minmax envelope doubles its windows; the
            // aggregates ride K real samples per axis point
            long gapAxis;
            if ((info.Format == EnfProtocol.FmtI16 && TransferMode != EnfProtocol.TmSkip)
                || info.Format == EnfProtocol.FmtI8 || info.Format == EnfProtocol.FmtPackedRaw)
            {
                gapAxis = gapReal;
            }
            else
            {
                int k = DecimK > 0 ? DecimK : 1;
                // An integer output-grid jump cannot encode a fractional K
                // window. Keep the existing display index but flag it; do
                // not invent a phase boundary or call it continuous.
                fractionalGap = measured && gapReal % k != 0;
                gapAxis = gapReal * (info.Format == EnfProtocol.FmtMinmax32 ? 2 : 1) / k;
            }
            if (timestampUnusable)
                _prevDataTValid = false; // never compare a later packet to a non-adjacent/invalid timestamp
            else if (timestampPresent)
            {
                _prevDataT = info.TimestampUs;
                _prevDataTValid = true;
            }
            _prevGridReal = gridReal;
            return gapAxis > 0 ? gapAxis : 0;
        }

        internal static void ConvertSampleCodeToEngineering(double code, double vref,
        double gainTrim, double offsetTrim, double probeTrim,
        double profileSlope, double profileOffset,
        out double rawVolts, out double pinVolts, out double dutVolts, out double engineering)
    {
        rawVolts = EnfVolts.ToVoltsCode(code, vref);
        pinVolts = rawVolts * gainTrim + offsetTrim;
        dutVolts = pinVolts * probeTrim;
        engineering = profileSlope * dutVolts + profileOffset;
    }

    // RAW frame arrays are borrowed until EmitFrame's synchronous
        // callbacks finish. Pool only after every observer and conversion
        // has returned; this reduces per-datagram array churn without
        // extending the borrowed lifetime or changing wire/frame order.
        private short[][] RentRawChannelArray(int channelCount)
        {
            lock (_rawBufferPoolGate)
            {
                Stack<short[][]> stacks;
                if (_rawChannelArrayPool.TryGetValue(channelCount, out stacks) && stacks.Count > 0)
                    return stacks.Pop();
            }
            return new short[channelCount][];
        }

        private short[] RentRawBuffer(int length)
        {
            lock (_rawBufferPoolGate)
            {
                Stack<short[]> buffers;
                if (_rawBufferPool.TryGetValue(length, out buffers) && buffers.Count > 0)
                {
                    _rawBufferPoolSamples -= length;
                    return buffers.Pop();
                }
            }
            return new short[length];
        }

        private void ReturnRawFrameBuffers(PendingFrame frame)
        {
            short[][] channels = frame.RawChannels;
            if (channels == null) return;
            for (int i = 0; i < channels.Length; i++)
            {
                short[] buffer = channels[i];
                channels[i] = null;
                if (buffer == null || buffer.Length == 0
                    || buffer.Length > MaxRawBufferPoolSamples) continue;
                lock (_rawBufferPoolGate)
                {
                    if (buffer.Length > MaxRawBufferPoolSamples - _rawBufferPoolSamples)
                        continue;
                    try
                    {
                        Stack<short[]> buffers;
                        if (!_rawBufferPool.TryGetValue(buffer.Length, out buffers))
                        {
                            buffers = new Stack<short[]>();
                            _rawBufferPool.Add(buffer.Length, buffers);
                        }
                        buffers.Push(buffer);
                        _rawBufferPoolSamples += buffer.Length;
                    }
                    catch (OutOfMemoryException)
                    {
                        // An optional cache must never fault live acquisition.
                    }
                }
            }
            if (channels.Length > 0 && channels.Length <= 8)
            {
                lock (_rawBufferPoolGate)
                {
                    Stack<short[][]> stacks;
                    if (!_rawChannelArrayPool.TryGetValue(channels.Length, out stacks))
                    {
                        stacks = new Stack<short[][]>();
                        _rawChannelArrayPool.Add(channels.Length, stacks);
                    }
                    if (stacks.Count < 64)
                        stacks.Push(channels);
                }
            }
        }

        private void EmitFrame(PendingFrame pending)
        {
            long emitFrameStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            AcquisitionRequest request = _request;
            if (request == null || pending.Channels == null) return;
            EventHandler<DeviceDataEventArgs>[] handlers = _dataHandlerSnapshot;
            EmitFrameCore(pending, request, handlers, emitFrameStartTicks);
        }

        private void EmitFrameCore(PendingFrame pending, AcquisitionRequest request,
            EventHandler<DeviceDataEventArgs>[] handlers,
            long emitFrameStartTicks)
        {
            double frameSampleRateHz = EffectiveSampleRateHz > 0
                ? EffectiveSampleRateHz : request.SampleRateHz;
            var deviceFrame = new DeviceFrame
            {
                FirstSampleIndex = pending.FirstSampleIndex,
                SampleIndexEstimated = pending.SampleIndexEstimated,
                SampleRateHz = frameSampleRateHz
            };
            // The optional archival handoff observes the ORIGINAL signed
            // codes, before volts, trim, engineering units, acquire-mode
            // processing or any chart min/max. SUM/SKIP/AVG/MINMAX are not
            // RAW preservation and must never masquerade as such.
            Exception rawFault = null;
            EventHandler<EnfRawAdcEventArgs>[] rawObservers = _rawAdcHandlerSnapshot;
            if (pending.RawTransfer && pending.RawChannels != null && rawObservers.Length != 0)
            {
                var rawArgs = new EnfRawAdcEventArgs(pending.FirstSampleIndex,
                    pending.SampleIndexEstimated, pending.ResolutionBits,
                    pending.RawI8 ? 8 : 16, pending.RawRateHz,
                    pending.Channels, pending.RawChannels);
                for (int i = 0; i < rawObservers.Length; i++)
                {
                    long rawCallbackStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    try { rawObservers[i](this, rawArgs); }
                    catch (Exception ex)
                    {
                        long faults = EnfFaultCounters.Increment(ref _rawAdcHandlerFaults);
                        if (faults == 1 || (faults != long.MaxValue && faults % 1000 == 0))
                            Enf.OcsFFT.Core.Log.Error("ENF raw ADC consumer fault #" + faults, ex);
                        if (rawFault == null) rawFault = ex;
                    }
                    finally
                    {
                        if (rawCallbackStartTicks != 0)
                            RecordHostTiming(ref _hostRawCallbackCount, ref _hostRawCallbackTicks,
                                ref _hostRawCallbackMaxTicks,
                                System.Diagnostics.Stopwatch.GetTimestamp() - rawCallbackStartTicks);
                    }
                }
            }
            CalTable activeCal = _calibration;
            double effVref = activeCal != null ? activeCal.EffectiveVrefVolts : _options.VrefVolts;

            // Next-Gen Planar Fast Path: emit raw Int8/Int16 planes + exact affine ChannelLinearMap
            // directly to PlanarAcquisitionStore without allocating double[] or converting per sample.
            Exception planarFault = null;
            EventHandler<PlanarFrameEventArgs>[] planarObservers = _planarHandlerSnapshot;
            if (planarObservers.Length != 0 && pending.Channels != null && pending.Channels.Length > 0)
            {
                int chCount = pending.Channels.Length;
                int sampleCount = 0;
                if (pending.SumChannels != null && pending.SumChannels.Length > 0 && pending.SumChannels[0] != null)
                {
                    sampleCount = pending.SumChannels[0].Length;
                }
                else if (pending.RawChannels != null && pending.RawChannels.Length > 0 && pending.RawChannels[0] != null)
                {
                    sampleCount = pending.RawChannels[0].Length;
                }

                bool onFrameWorker = object.ReferenceEquals(Thread.CurrentThread, _frameOutputThread);
                string[] chIds;
                ChannelLinearMap[] maps;
                if (onFrameWorker)
                {
                    if (_emitPlanarChIds == null || _emitPlanarChIds.Length != chCount)
                    {
                        _emitPlanarChIds = new string[chCount];
                        _emitPlanarMaps = new ChannelLinearMap[chCount];
                    }
                    chIds = _emitPlanarChIds;
                    maps = _emitPlanarMaps;
                }
                else
                {
                    chIds = new string[chCount];
                    maps = new ChannelLinearMap[chCount];
                }
                for (int c = 0; c < chCount; c++)
                {
                    DeviceChannel ch = pending.Channels[c];
                    chIds[c] = ch.Id;
                    SensorProfile prof = ch.Profile;
                    double pSlope = prof != null ? prof.Slope : 1.0;
                    double pOffset = prof != null ? prof.Offset : 0.0;
                    string pUnit = prof != null ? prof.Unit : "V";
                    bool pValid = prof == null
                        || (!double.IsNaN(pSlope) && !double.IsInfinity(pSlope)
                            && pSlope != 0.0
                            && !double.IsNaN(pOffset) && !double.IsInfinity(pOffset)
                            && !string.IsNullOrWhiteSpace(pUnit));
                    AdcChannelCal adcTrim = activeCal != null ? activeCal.FindAdc(ch.Id) : null;
                    bool hasTrim = adcTrim != null && !adcTrim.IsIdentity;
                    double gTrim = hasTrim ? adcTrim.GainTrim : 1.0;
                    double oTrim = hasTrim ? adcTrim.OffsetVolts : 0.0;
                    double prTrim = hasTrim ? adcTrim.ProbeTrim : 1.0;

                    ChannelLinearMap map = ChannelLinearMap.FromEnfCalibration(
                        pending.RawI8,
                        pending.ResolutionBits > 0 ? pending.ResolutionBits : (pending.RawI8 ? 8 : 16),
                        effVref, gTrim, oTrim, prTrim,
                        pValid ? pSlope : 0.0,
                        pOffset,
                        pUnit);
                    if (!map.IsValid && handlers.Length == 0 && sampleCount > 0)
                    {
                        Interlocked.Increment(ref _voltRangeOverruns);
                    }
                    maps[c] = map;
                }

                PlanarFrameGroup planarGroup;
                PlanarFrameEventArgs planarArgs;
                if (pending.SumChannels != null)
                {
                    double[][] sumF64 = new double[chCount][];
                    ChannelLinearMap[] idMaps = new ChannelLinearMap[chCount];
                    bool sumOk = pending.SumK > 0;
                    for (int c = 0; c < chCount; c++)
                    {
                        int[] sums = pending.SumChannels[c];
                        double[] arr = new double[sampleCount];
                        ChannelLinearMap m = maps[c];
                        for (int i = 0; i < sampleCount; i++)
                        {
                            arr[i] = (sumOk && m.IsValid)
                                ? m.MapValue(sums[i] / (double)pending.SumK)
                                : double.NaN;
                        }
                        sumF64[c] = arr;
                        idMaps[c] = ChannelLinearMap.Identity(64);
                        idMaps[c].Unit = m.Unit; // values are already in this engineering unit
                    }
                    planarGroup = new PlanarFrameGroup
                    {
                        FirstSampleIndex = pending.FirstSampleIndex,
                        SampleIndexEstimated = pending.SampleIndexEstimated,
                        SampleRateHz = frameSampleRateHz,
                        SampleCount = sampleCount,
                        Format = SampleCodeFormat.Float64,
                        ChannelIds = chIds,
                        LinearMaps = idMaps,
                        Float64Planes = sumF64
                    };
                    planarArgs = new PlanarFrameEventArgs(planarGroup);
                }
                else
                {
                    if (onFrameWorker)
                    {
                        if (_emitPlanarGroup == null)
                        {
                            _emitPlanarGroup = new PlanarFrameGroup();
                            _emitPlanarArgs = new PlanarFrameEventArgs(_emitPlanarGroup);
                        }
                        planarGroup = _emitPlanarGroup;
                        planarArgs = _emitPlanarArgs;
                    }
                    else
                    {
                        planarGroup = new PlanarFrameGroup();
                        planarArgs = new PlanarFrameEventArgs(planarGroup);
                    }
                    planarGroup.FirstSampleIndex = pending.FirstSampleIndex;
                    planarGroup.SampleIndexEstimated = pending.SampleIndexEstimated;
                    planarGroup.SampleRateHz = frameSampleRateHz;
                    planarGroup.SampleCount = sampleCount;
                    planarGroup.Format = pending.RawI8 ? SampleCodeFormat.Int8 : SampleCodeFormat.Int16;
                    planarGroup.IsRawAdcCodeData = pending.RawTransfer;
                    planarGroup.ResolutionBits = pending.ResolutionBits;
                    planarGroup.Int16ContainsSignedByteCodes = pending.RawI8;
                    planarGroup.ChannelIds = chIds;
                    planarGroup.LinearMaps = maps;
                    planarGroup.Float64Planes = null;
                    planarGroup.Int8Planes = null;
                    planarGroup.Int16Planes = pending.RawChannels;
                }

                Interlocked.Increment(ref _planarFramesEmitted);
                for (int i = 0; i < planarObservers.Length; i++)
                {
                    long planarCbStart = Volatile.Read(ref _hostProfileActive) != 0
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    try { planarObservers[i](this, planarArgs); }
                    catch (Exception ex)
                    {
                        long faults = EnfFaultCounters.Increment(ref _planarHandlerFaults);
                        if (faults == 1 || (faults != long.MaxValue && faults % 1000 == 0))
                            Enf.OcsFFT.Core.Log.Error("ENF planar consumer fault #" + faults, ex);
                        if (planarFault == null) planarFault = ex;
                    }
                    finally
                    {
                        if (planarCbStart != 0)
                        {
                            RecordHostTiming(ref _hostTapCallbackCount, ref _hostTapCallbackTicks,
                                ref _hostTapCallbackMaxTicks,
                                System.Diagnostics.Stopwatch.GetTimestamp() - planarCbStart);
                        }
                    }
                }
                if (pending.SumChannels == null)
                {
                    planarGroup.ChannelIds = null;
                    planarGroup.LinearMaps = null;
                    planarGroup.Int16Planes = null;
                }
            }

            if (handlers.Length == 0)
            {
                if (planarFault != null) FireError("PlanarDataAvailable consumer failed: " + planarFault.Message, planarFault);
                if (rawFault != null) FireError("RawAdcAvailable consumer failed: " + rawFault.Message, rawFault);
                if (emitFrameStartTicks != 0)
                    RecordHostTiming(ref _hostEmitFrameCount, ref _hostEmitFrameTicks,
                        ref _hostEmitFrameMaxTicks,
                        System.Diagnostics.Stopwatch.GetTimestamp() - emitFrameStartTicks);
                return;
            }

            Interlocked.Add(ref _legacyDoubleChannelConversions, pending.Channels.Length);
            long conversionStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            for (int c = 0; c < pending.Channels.Length; c++)
            {
                DeviceChannel channel = pending.Channels[c];
                int[] sums = pending.SumChannels != null ? pending.SumChannels[c] : null;
                short[] raw = sums == null ? pending.RawChannels[c] : null;
                int length = sums != null ? sums.Length : raw.Length;
                double[] analog = new double[length];
                SensorProfile profile = channel.Profile;

                // Freeze every mutable conversion coefficient once per frame.
                // SensorProfile is a mutable model object; reading Slope/Offset
                // inside the sample loop allowed a UI edit to change the Y map
                // halfway through one published frame.
                double profileSlope = profile != null ? profile.Slope : 1.0;
                double profileOffset = profile != null ? profile.Offset : 0.0;
                string profileType = profile != null ? profile.SensorType : "voltage";
                string profileUnit = profile != null ? profile.Unit : "V";
                bool profileValid = profile == null
                    || (!double.IsNaN(profileSlope) && !double.IsInfinity(profileSlope)
                        && profileSlope != 0.0
                        && !double.IsNaN(profileOffset) && !double.IsInfinity(profileOffset)
                        && !string.IsNullOrWhiteSpace(profileUnit));

                AdcChannelCal adcTrim = activeCal != null ? activeCal.FindAdc(channel.Id) : null;
                bool hasTrim = adcTrim != null && !adcTrim.IsIdentity;
                double gainTrim = hasTrim ? adcTrim.GainTrim : 1.0;
                double offsetTrim = hasTrim ? adcTrim.OffsetVolts : 0.0;
                double probeTrim = hasTrim ? adcTrim.ProbeTrim : 1.0;
                bool coefficientsValid = effVref > 0.0 && !double.IsNaN(effVref)
                    && !double.IsInfinity(effVref)
                    && gainTrim > 0.0 && !double.IsNaN(gainTrim) && !double.IsInfinity(gainTrim)
                    && !double.IsNaN(offsetTrim) && !double.IsInfinity(offsetTrim)
                    && probeTrim > 0.0 && !double.IsNaN(probeTrim) && !double.IsInfinity(probeTrim);

                // Expected engineering endpoints are derived through the FULL
                // configured chain. ProbeTrim and SensorProfile can legitimately
                // make the engineering range larger than Vref; never compare a
                // DUT/engineering value directly with the ADC pin's Vref.
                double expectedEngLow = double.NaN;
                double expectedEngHigh = double.NaN;
                if (coefficientsValid && profileValid)
                {
                    double pinLow = offsetTrim;
                    double pinHigh = effVref * gainTrim + offsetTrim;
                    double engLow = profileSlope * (pinLow * probeTrim) + profileOffset;
                    double engHigh = profileSlope * (pinHigh * probeTrim) + profileOffset;
                    if (!double.IsNaN(engLow) && !double.IsInfinity(engLow)
                        && !double.IsNaN(engHigh) && !double.IsInfinity(engHigh))
                    {
                        expectedEngLow = Math.Min(engLow, engHigh);
                        expectedEngHigh = Math.Max(engLow, engHigh);
                    }
                }
                bool expectedRangeValid = !double.IsNaN(expectedEngLow)
                    && !double.IsInfinity(expectedEngLow)
                    && !double.IsNaN(expectedEngHigh)
                    && !double.IsInfinity(expectedEngHigh);

                // R762: preserve the whole conversion provenance when a frame
                // produces an impossible value. Track the exact sample index
                // and every stage; this lets the next log distinguish a bad
                // wire code from calibration/profile mapping or a later
                // Host-side mutation. No clipping or hold-last is applied here.
                const double legalCodeMin = -32768.0;
                const double legalCodeMax = 32767.0;
                bool sumDivisorValid = sums == null || pending.SumK > 0;
                double worstCode = 0.0;
                double worstCodeMagnitude = -1.0;
                double worstRawVolts = 0.0;
                double worstPinVolts = 0.0;
                double worstDutVolts = 0.0;
                double worstEngineering = 0.0;
                double worstEngineeringCode = 0.0;
                double worstEngineeringRawVolts = 0.0;
                double worstEngineeringPinVolts = 0.0;
                double worstEngineeringDutVolts = 0.0;
                double worstEngineeringValue = 0.0;
                double actualEngineeringMin = double.PositiveInfinity;
                double actualEngineeringMax = double.NegativeInfinity;
                double minEngineeringCode = 0.0;
                double maxEngineeringCode = 0.0;
                int worstCodeSample = -1;
                int minEngineeringSample = -1;
                int maxEngineeringSample = -1;
                int worstEngineeringSample = -1;
                bool codeOutOfRange = length > 0 && !sumDivisorValid;
                bool conversionNonFinite = !coefficientsValid || !profileValid || !sumDivisorValid;
                for (int i = 0; i < length; i++)
                {
                    // FmtI8 carries the signed high byte of the firmware's
                    // left-aligned i16 code. SUM retains its fractional mean.
                    double code = sums != null
                        ? (sumDivisorValid ? sums[i] / (double)pending.SumK : double.NaN)
                        : pending.RawI8 ? raw[i] * 256.0 : raw[i];

                    // A raw code is stored in Int16, so it is necessarily
                    // finite and within the legal ADC-code range. SUM is
                    // different: its mean can be outside that range and is
                    // checked without any per-sample diagnostic bookkeeping.
                    if (sums != null && sumDivisorValid
                        && (code < legalCodeMin || code > legalCodeMax))
                        codeOutOfRange = true;

                    double engineering;
                    if (coefficientsValid && profileValid && sumDivisorValid)
                    {
                        // Keep the exact conversion order used by
                        // ConvertSampleCodeToEngineering, but calculate only
                        // the value needed by the hot path. Intermediate
                        // raw/pin/DUT values are reconstructed only when an
                        // anomalous frame is actually logged.
                        engineering = profileSlope
                            * ((EnfVolts.ToVoltsCode(code, effVref) * gainTrim + offsetTrim) * probeTrim)
                            + profileOffset;
                    }
                    else
                    {
                        engineering = double.NaN;
                    }
                    analog[i] = engineering;

                    if (double.IsNaN(engineering) || double.IsInfinity(engineering))
                    {
                        conversionNonFinite = true;
                    }
                    else
                    {
                        if (engineering < actualEngineeringMin)
                        {
                            actualEngineeringMin = engineering;
                            minEngineeringCode = code;
                            minEngineeringSample = i;
                        }
                        if (engineering > actualEngineeringMax)
                        {
                            actualEngineeringMax = engineering;
                            maxEngineeringCode = code;
                            maxEngineeringSample = i;
                        }
                    }
                }

                // For a finite expected interval, the largest excursion can
                // only be the observed minimum or maximum. This replaces a
                // per-sample deviation calculation with two comparisons per
                // sample; the exact offending sample is still retained.
                double worstEngineeringDeviation = -1.0;
                if (expectedRangeValid && minEngineeringSample >= 0)
                {
                    double lowDeviation = actualEngineeringMin < expectedEngLow
                        ? expectedEngLow - actualEngineeringMin : 0.0;
                    double highDeviation = actualEngineeringMax > expectedEngHigh
                        ? actualEngineeringMax - expectedEngHigh : 0.0;
                    if (lowDeviation > highDeviation)
                    {
                        worstEngineeringDeviation = lowDeviation;
                        worstEngineeringSample = minEngineeringSample;
                        worstEngineeringCode = minEngineeringCode;
                        worstEngineeringValue = actualEngineeringMin;
                    }
                    else
                    {
                        worstEngineeringDeviation = highDeviation;
                        worstEngineeringSample = maxEngineeringSample;
                        worstEngineeringCode = maxEngineeringCode;
                        worstEngineeringValue = actualEngineeringMax;
                    }
                }

                double engineeringTolerance = expectedRangeValid
                    ? Math.Max(1.0e-6, (expectedEngHigh - expectedEngLow) * 1.0e-6)
                    : 0.0;
                bool engineeringOutOfRange = length > 0 && expectedRangeValid
                    && worstEngineeringDeviation > engineeringTolerance;
                bool invalidConversion = length > 0 && conversionNonFinite;
                if (codeOutOfRange || engineeringOutOfRange || invalidConversion)
                {
                    long overruns = Interlocked.Increment(ref _voltRangeOverruns);
                    if (overruns == 1 || overruns % 100 == 0)
                    {
                        // The max-absolute code is used only in the
                        // diagnostic text. Find it in a second pass only for
                        // anomalous frames; normal raw frames avoid Abs and
                        // the associated branch for every sample.
                        if (length > 0)
                        {
                            if (!sumDivisorValid)
                            {
                                worstCode = double.NaN;
                                worstCodeSample = 0;
                            }
                            else
                            {
                                for (int i = 0; i < length; i++)
                                {
                                    double code = sums != null
                                        ? sums[i] / (double)pending.SumK
                                        : pending.RawI8 ? raw[i] * 256.0 : raw[i];
                                    double magnitude = Math.Abs(code);
                                    if (magnitude > worstCodeMagnitude)
                                    {
                                        worstCodeMagnitude = magnitude;
                                        worstCode = code;
                                        worstCodeSample = i;
                                    }
                                }
                            }
                        }
                        if (worstCodeSample >= 0)
                        {
                            double ignoredEngineering;
                            ConvertSampleCodeToEngineering(worstCode, effVref, gainTrim,
                                offsetTrim, probeTrim, profileSlope, profileOffset,
                                out worstRawVolts, out worstPinVolts, out worstDutVolts,
                                out ignoredEngineering);
                            worstEngineering = ignoredEngineering;
                        }
                        if (worstEngineeringSample >= 0)
                        {
                            ConvertSampleCodeToEngineering(worstEngineeringCode, effVref,
                                gainTrim, offsetTrim, probeTrim, profileSlope, profileOffset,
                                out worstEngineeringRawVolts, out worstEngineeringPinVolts,
                                out worstEngineeringDutVolts, out worstEngineeringValue);
                        }
                        long codeSampleIndex = pending.FirstSampleIndex >= 0 && worstCodeSample >= 0
                            && pending.FirstSampleIndex <= long.MaxValue - worstCodeSample
                            ? pending.FirstSampleIndex + worstCodeSample : -1L;
                        long engineeringSampleIndex = pending.FirstSampleIndex >= 0 && worstEngineeringSample >= 0
                            && pending.FirstSampleIndex <= long.MaxValue - worstEngineeringSample
                            ? pending.FirstSampleIndex + worstEngineeringSample : -1L;
                        Enf.OcsFFT.Core.Log.Warn(
                            "ENF volt range / conversion integrity: " + overruns.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " anomalous frame(s); ch=" + channel.Id
                            + " firstIndex=" + pending.FirstSampleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " codeSample=" + worstCodeSample.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " codeIndex=" + codeSampleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringSample=" + worstEngineeringSample.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringIndex=" + engineeringSampleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " indexEstimated=" + deviceFrame.SampleIndexEstimated.ToString()
                            + " format=" + (sums != null
                                ? "SUM/" + pending.SumK.ToString(System.Globalization.CultureInfo.InvariantCulture)
                                : pending.RawI8 ? "I8<<8" : "I16")
                            + " code=" + worstCode.ToString("G17", System.Globalization.CultureInfo.InvariantCulture)
                            + " codeEngineering=" + worstEngineering.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " rawV=" + worstRawVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " pinV=" + worstPinVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " dutV=" + worstDutVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringCode=" + worstEngineeringCode.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringRawV=" + worstEngineeringRawVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringPinV=" + worstEngineeringPinVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " engineeringDutV=" + worstEngineeringDutVolts.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " engineering=" + worstEngineeringValue.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " observedRange=[" + actualEngineeringMin.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + "," + actualEngineeringMax.ToString("G8", System.Globalization.CultureInfo.InvariantCulture) + "]"
                            + " expectedRange=[" + expectedEngLow.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + "," + expectedEngHigh.ToString("G8", System.Globalization.CultureInfo.InvariantCulture) + "]"
                            + " unit=" + (profileUnit ?? "")
                            + " profile=" + (profileType ?? "")
                            + " slope=" + profileSlope.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " profileOffset=" + profileOffset.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " vref=" + effVref.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " gain=" + gainTrim.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " adcOffset=" + offsetTrim.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " probe=" + probeTrim.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + " bits=" + pending.ResolutionBits.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            + " legalCode=[" + legalCodeMin.ToString("G8", System.Globalization.CultureInfo.InvariantCulture)
                            + "," + legalCodeMax.ToString("G8", System.Globalization.CultureInfo.InvariantCulture) + "]"
                            + " flags=" + (codeOutOfRange ? "CODE " : "")
                            + (engineeringOutOfRange ? "ENGINEERING_RANGE " : "")
                            + (invalidConversion ? "INVALID_COEFFICIENT_OR_NONFINITE" : ""));
                    }
                }
                var channelData = new DeviceChannelData();
                channelData.ChannelId = channel.Id;
                channelData.Unit = profileUnit;
                channelData.LaneCount = 0;
                channelData.Analog = analog;
                channelData.Digital = null;
                deviceFrame.Channels.Add(channelData);
            }
            if (conversionStartTicks != 0)
            {
                RecordHostTiming(ref _hostConvertCount, ref _hostConvertTicks,
                    ref _hostConvertMaxTicks,
                    System.Diagnostics.Stopwatch.GetTimestamp() - conversionStartTicks);
                Interlocked.Increment(ref _hostFramesEmitted);
                if (deviceFrame.Channels.Count > 0 && deviceFrame.Channels[0].Analog != null)
                    Interlocked.Add(ref _hostSamplesPerChannel, deviceFrame.Channels[0].Analog.Length);
            }
            if (handlers.Length != 0)
            {
                var args = new DeviceDataEventArgs(deviceFrame);
                Exception first = null;
                for (int i = 0; i < handlers.Length; i++)
                {
                    long callbackStartTicks = Volatile.Read(ref _hostProfileActive) != 0
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    try { handlers[i](this, args); }
                    catch (Exception ex)
                    {
                        long faults = EnfFaultCounters.Increment(ref _dataHandlerFaults);
                        if (faults == 1 || (faults != long.MaxValue && faults % 1000 == 0))
                            Enf.OcsFFT.Core.Log.Error("ENF data consumer fault #" + faults, ex);
                        if (first == null) first = ex;
                    }
                    finally
                    {
                        if (callbackStartTicks != 0)
                        {
                            long callbackElapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp()
                                - callbackStartTicks;
                            RecordHostTiming(ref _hostDataCallbackCount, ref _hostDataCallbackTicks,
                                ref _hostDataCallbackMaxTicks, callbackElapsedTicks);
                        }
                    }
                }
                // Preserve the existing one-error/faulted policy, but only
                // after all subscribers saw this frame. Do not pretend that
                // a failing consumer delivered its samples.
                if (first != null) FireError("DataAvailable consumer failed: " + first.Message, first);
            }
            if (planarFault != null) FireError("PlanarDataAvailable consumer failed: " + planarFault.Message, planarFault);
            // Report an archival consumer failure AFTER the ordinary data
            // observers were served. An archive fault must not suppress the
            // waveform and then disappear behind a misleading empty frame.
            if (rawFault != null) FireError("RawAdcAvailable consumer failed: " + rawFault.Message, rawFault);
            if (emitFrameStartTicks != 0)
                RecordHostTiming(ref _hostEmitFrameCount, ref _hostEmitFrameTicks,
                    ref _hostEmitFrameMaxTicks,
                    System.Diagnostics.Stopwatch.GetTimestamp() - emitFrameStartTicks);
        }

        /// <summary>The live i16 buffer of ONE channel of the running
        /// session (the parser indexes sid -> channel byte -> samples),
        /// or null when there is none yet.</summary>
        private List<short> ChannelSamples(byte channelByte)
        {
            if (_sid == 0) return null;
            Dictionary<byte, List<short>> channels;
            if (!_parser.Samples.TryGetValue(_sid, out channels)) return null;
            List<short> values;
            if (!channels.TryGetValue(channelByte, out values)) return null;
            return values;
        }

        private List<int> SumListOf(byte channelByte)
        {
            List<int> sums;
            return _parser.SumWindowsByChannel.TryGetValue(channelByte, out sums)
                ? sums : EmptySums;
        }
        private static readonly List<int> EmptySums = new List<int>();

        /// <summary>R282g: the last emitted SUM window (i32, the first
        /// session channel's) — the census's Sigma= readout. It is a raw
        /// signed code sum, not energy.</summary>
        public int LastSumWindow { get; private set; }
        /// <summary>Total SUM windows emitted this session; this count does
        /// not establish raw sample delivery or physical continuity.</summary>
        public long SumWindowsEmitted { get; private set; }

        private int CountChannelSamples(byte channelByte)
        {
            List<short> live = ChannelSamples(channelByte);
            return live != null ? live.Count : 0;
        }

        /// <summary>Drop every buffered sample in the parser (any session,
        /// any channel) — the not-consumed path must not grow memory.</summary>
        private void ClearLiveSamples()
        {
            // R282g (his data-integrity law — «هیچ دیتایی رو نریزی دور»):
            // the SUM windows ride the same flat-memory sweep. Before this
            // the lists grew UNBOUNDED across the whole session (a leak)
            // while nothing ever read them — data neither shown nor
            // accounted. The emit path consumes them every frame.
            _parser.SumWindows.Clear();
            foreach (KeyValuePair<byte, List<int>> entry in _parser.SumWindowsByChannel)
            {
                entry.Value.Clear();
            }
            foreach (Dictionary<byte, List<short>> channels in _parser.Samples.Values)
            {
                foreach (List<short> values in channels.Values)
                {
                    values.Clear();
                }
            }
        }

        // ------------------------------------------------------------------
        // The command plane
        // ------------------------------------------------------------------

        /// <summary>R153: waiters at the command plane's door (the honest
        /// gauge — a stuck upload is VISIBLE, not a silent freeze).</summary>
        public int CommandQueueDepth { get { return System.Threading.Volatile.Read(ref _queueDepth); } }

        /// <summary>R153: hold the wire across several frames (a table
        /// upload is ONE unit — no foreign command can land between its
        /// chunks). Nestable; dispose to release. Order is preserved:
        /// waiters behind the lease are admitted in their ticket order.</summary>
        public IDisposable BeginCommandBatch()
        {
            EnterCommandQueue();
            return new CommandBatch(this);
        }

        private sealed class CommandBatch : IDisposable
        {
            private readonly EnfDevice _device;
            private int _released;   // R667 (B20): 0 = holding, 1 = released
            public CommandBatch(EnfDevice device) { _device = device; }
            public void Dispose()
            {
                // R667 (B20), failure path 1. IDisposable is idempotent by
                // contract and a second release here used to skip a
                // ticket and deadlock the device for good. Interlocked,
                // not a bool: a lease can legitimately be disposed from a
                // finally on one thread while another unwinds.
                if (System.Threading.Interlocked.Exchange(ref _released, 1) != 0)
                {
                    _device.NoteDoubleRelease();
                    return;
                }
                _device.ExitCommandQueue();
            }
        }

        private void NoteDoubleRelease()
        {
            lock (_queueGate) { _refusedDoubleReleases++; }
        }

        // The strict FIFO: a ticket per caller, the wire serves 0,1,2,…
        // in ISSUE order (Monitor's own admission is arbitrary; this is
        // not). Re-entrant for the lease's owner (the batch holds the
        // door, its own frames walk straight through).
        private void EnterCommandQueue()
        {
            System.Threading.Monitor.Enter(_queueGate);
            try
            {
                if (_batchDepth > 0 && _batchOwner == System.Threading.Thread.CurrentThread)
                {
                    _batchDepth++;
                    return;
                }
                // R153: the ticket is taken BEFORE any wait — order is the
                // ISSUE order, never the monitor's wake order. ticket ==
                // next implies the door is free by construction (next only
                // advances when a holder exits), so no second condition.
                long ticket = _queueLastIssued++;
                _queueDepth++;
                // R667 (B20), failure path 2. The wait is BOUNDED. The
                // ticket order is unchanged and the fast path is
                // unchanged - a free door still admits immediately - but
                // a holder that never releases can no longer park this
                // thread forever.
                int waitedMs = 0;
                const int Slice = 250;
                while (ticket != _queueNextTicket)
                {
                    System.Threading.Monitor.Wait(_queueGate, Slice);
                    if (ticket == _queueNextTicket) break;
                    waitedMs += Slice;
                    if (waitedMs < CommandQueueWaitCeilingMs) continue;

                    // Give up - and LEAVE NO HOLE. This ticket will never
                    // be served, so the sequence must be told, or every
                    // caller behind it would inherit the deadlock this
                    // very code is escaping.
                    _abandonedTickets.Add(ticket);
                    _queueDepth--;
                    _abandonedHoldWaits++;
                    SkipAbandonedTicketsLocked();
                    System.Threading.Monitor.PulseAll(_queueGate);
                    string holder = _batchOwner != null
                        ? ("thread " + _batchOwner.ManagedThreadId.ToString(
                            System.Globalization.CultureInfo.InvariantCulture))
                        : "an unidentified caller";
                    throw new TimeoutException(
                        "The device command plane was held by " + holder + " for longer than "
                        + (CommandQueueWaitCeilingMs / 1000).ToString(
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " s; this command was abandoned rather than waiting indefinitely. "
                        + "A command batch was most likely never released.");
                }
                _batchDepth = 1;
                _batchOwner = System.Threading.Thread.CurrentThread;
            }
            finally
            {
                System.Threading.Monitor.Exit(_queueGate);
            }
        }

        /// <summary>R667 (B20): advance the served ticket past any that
        /// were abandoned by a timed-out waiter. Called with the gate
        /// held, from every place that moves the head.</summary>
        private void SkipAbandonedTicketsLocked()
        {
            while (_abandonedTickets.Count > 0 && _abandonedTickets.Contains(_queueNextTicket))
            {
                _abandonedTickets.Remove(_queueNextTicket);
                _queueNextTicket++;
            }
        }

        private void ExitCommandQueue()
        {
            System.Threading.Monitor.Enter(_queueGate);
            try
            {
                // R667 (B20), failure path 3. A release from a thread that
                // does not hold the wire corrupts the ticket sequence in
                // exactly the way a double release does. Refuse it, count
                // it, and say so - a release that was never an acquire is
                // a caller bug and must not become a device-wide hang.
                if (_batchDepth <= 0
                    || (_batchOwner != null && _batchOwner != System.Threading.Thread.CurrentThread))
                {
                    _refusedForeignReleases++;
                    return;
                }
                if (_batchDepth > 1)
                {
                    _batchDepth--;
                    return;
                }
                _batchDepth = 0;
                _batchOwner = null;
                _queueNextTicket++;
                SkipAbandonedTicketsLocked();   // R667 (B20): never serve a ticket nobody holds
                _queueDepth--;
                System.Threading.Monitor.PulseAll(_queueGate);
            }
            finally
            {
                System.Threading.Monitor.Exit(_queueGate);
            }
        }

        private EnfCtlResponse SendCommand(byte cmd, byte[] payload, int timeoutMs,
                                           int tries)
        {
            // R153: STRICT FIFO + operation atomicity (the old plain lock
            // is kept inside as the deepest safety net — belt and braces,
            // it costs one uncontended Enter).
            EnterCommandQueue();
            try
            {
                lock (_commandLock)
                {
                    return SendCommandLocked(cmd, payload, timeoutMs, tries);
                }
            }
            finally
            {
                ExitCommandQueue();
            }
        }

        private EnfCtlResponse SendCommandLocked(byte cmd, byte[] payload, int timeoutMs,
                                                 int tries)
        {
            bool wasConnected;
            lock (_gate)
            {
                wasConnected = _state == DeviceState.Idle
                    || _state == DeviceState.Armed
                    || _state == DeviceState.Streaming;
            }
            if (_command == null || !_command.IsOpen)
            {
                var closedEx = new InvalidOperationException("The port is not open.");
                if (wasConnected) FireError("Command port is not open.", closedEx);
                throw closedEx;
            }
            byte seq = _seq++;
            // R62: this command owns the mailbox for its whole flight (the
            // door admits only its seq; the sweep below retires it).
            lock (_respGate) { _inflightSeq = seq; }
            byte[] frame = EnfProtocol.BuildFrame(cmd, seq, payload);
            // R281: the wire tap's TX half — the command's own line
            Action<string>[] wireTap = _wireHandlerSnapshot;
            if (wireTap.Length != 0)
            {
                PublishWireLine(wireTap, "TX ENFC " + DescribeCommand(cmd) + " seq="
                    + seq.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " · " + (payload == null ? 0 : payload.Length).ToString(
                        System.Globalization.CultureInfo.InvariantCulture) + " B");
            }
            int staleSwept = 0;
            try
            {
                for (int attempt = 0; attempt < tries; attempt++)
                {
                    if (!_command.IsOpen)
                    {
                        var closedEx = new InvalidOperationException("The port is not open.");
                        if (wasConnected) FireError("Command port is not open.", closedEx);
                        throw closedEx;
                    }
                    try
                    {
                        _command.Write(frame, 0, frame.Length);
                    }
                    catch (System.IO.IOException writeEx)
                    {
                        if (wasConnected) FireError("Command port disconnected: " + writeEx.Message, writeEx);
                        throw;
                    }
                    catch (InvalidOperationException writeEx)
                    {
                        if (wasConnected) FireError("Command port unavailable: " + writeEx.Message, writeEx);
                        throw;
                    }
                    catch (UnauthorizedAccessException writeEx)
                    {
                        if (wasConnected) FireError("Command port access lost: " + writeEx.Message, writeEx);
                        throw;
                    }
                    long deadlineTicks = DateTime.UtcNow.Ticks + timeoutMs * TimeSpan.TicksPerMillisecond;
                    lock (_respGate)
                    {
                        while (true)
                        {
                            // R62 (FRESHEST-WINS): the scan runs BACKWARD —
                            // a re-emitting board may answer one (CMD,SEQ)
                            // twice (its cache law, S1-16), and the LAST
                            // answer is the current one. The twins die with
                            // the match.
                            for (int i = _pending.Count - 1; i >= 0; i--)
                            {
                                if (_pending[i].Cmd == (byte)(cmd | 0x80)
                                    && _pending[i].Seq == seq)
                                {
                                    EnfCtlResponse match = _pending[i];
                                    _pending.RemoveAt(i);
                                    for (int j = _pending.Count - 1; j >= 0; j--)
                                    {
                                        if (_pending[j].Seq == seq)
                                        {
                                            _pending.RemoveAt(j);
                                            staleSwept++;
                                        }
                                    }
                                    return match;
                                }
                            }
                            long remaining = deadlineTicks - DateTime.UtcNow.Ticks;
                            if (remaining <= 0) break;
                            Monitor.Wait(_respGate, new TimeSpan(remaining));
                        }
                    }
                }
            }
            finally
            {
                // R62 (S1-17 — THE SWEEP): whatever shares this command's
                // seq outlived it (a late twin that slipped in while the
                // flight was still open). It dies now — counted, never
                // parked: the mailbox is empty between commands, and the
                // 256-command seq wrap finds nothing stale to serve.
                lock (_respGate)
                {
                    for (int j = _pending.Count - 1; j >= 0; j--)
                    {
                        if (_pending[j].Seq == seq)
                        {
                            _pending.RemoveAt(j);
                            staleSwept++;
                        }
                    }
                    _inflightSeq = -1;
                    if (staleSwept > 0) _staleResponsesDropped += staleSwept;
                }
            }
            int received;
            int garbage;
            lock (_gate)
            {
                received = _datagramsReceived;
                garbage = _parser.Garbage;
            }
            int serialWaiting;
            try { serialWaiting = _command.BytesAvailable; }
            catch (Exception) { serialWaiting = -1; }
            throw new TimeoutException("ENF command 0x" + cmd.ToString("X2",
                System.Globalization.CultureInfo.InvariantCulture)
                + " (seq " + seq + "): no response on the active ENF stream path after " + tries + " tries."
                + " Wire: " + received.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                + " ENFS packet(s) received since open, "
                + garbage.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " garbage; "
                + (serialWaiting < 0
                    ? "serial RX unreadable"
                    : serialWaiting.ToString(
                          System.Globalization.CultureInfo.InvariantCulture)
                      + " byte(s) waiting on serial RX"
                      + (serialWaiting > 0
                          ? " (the board's DBG text — the board is alive)"
                          : ""))
                + "; receive-pump errors: " + _stream.ReceiveErrors.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                + ".");
        }

        /// <summary>R700: the MCU revision the board last named in a START
        /// diagnostic (0 = never reported). Published so the UI can state
        /// WHY its ADC ceiling is what it is.</summary>
        public uint SiliconRevisionId
        {
            get { return Enf.OcsFFT.Core.Devices.AdcSampleTimeTable.SiliconRevisionId; }
        }

        /// <summary>R700: read the revision out of a v1 START diagnostic
        /// ('A','S',1,stage,engine,resolution,HAL,0, u32 revision, ...).
        /// The converter's kernel clock is silicon, not the clock tree's
        /// wish: above Rev Y it is halved, and every rate law built on
        /// the nominal 36 MHz is then exactly twice too generous — the
        /// arithmetic behind his 200 kHz-&gt;400 kHz bench report.</summary>
        private static void LearnSiliconRevision(byte[] body)
        {
            if (body == null || body.Length != 20 || body[0] != (byte)'A'
                || body[1] != (byte)'S' || body[2] != 1) return;
            uint revision = ReadU32(body, 8);
            if (revision == 0) return;
            Enf.OcsFFT.Core.Devices.AdcSampleTimeTable.SetSiliconRevision(revision);
        }

        private void RequireStartOk(EnfCtlResponse response)
        {
            if (response != null && response.Status == EnfProtocol.StParam)
            {
                LearnSiliconRevision(response.Body);
                string echo, firmware;
                lock (_gate)
                {
                    echo = _echoedAcqSummary;
                    firmware = _caps == null ? null : _caps.Firmware;
                }
                // A successful SET echo confirms the accepted configuration,
                // not which ADC/DMA/timer operation failed inside START.
                // Old firmware reports no such step; do not invent a cause
                // or silently retry at a different resolution.
                throw new InvalidOperationException(
                    "START refused: status 0x03 (bad parameter). "
                    + "SET_ACQ_CONFIG echo (accepted values, not proof ADC armed): "
                    + (string.IsNullOrEmpty(echo) ? "not available" : echo)
                    + "; firmware: "
                    + (string.IsNullOrEmpty(firmware) ? "not reported" : firmware)
                    + ". " + FormatStartFault(response.Body));
            }
            if (response != null && (response.Status == EnfProtocol.StBusy
                || response.Status == EnfProtocol.StOrder))
            {
                // 0x05 is NOT synonymous with "already streaming": current
                // firmware reports three distinct BUSY substages, including
                // a latched failed STOP. Decode its own evidence for all
                // refusals, not just ST_PARAM, and don't retry START blindly.
                string why = response.Body != null && response.Body.Length == 20
                    ? FormatStartFault(response.Body)
                    : "No START substage was reported (older firmware); check prior STOP, Max-Performance and output ownership.";
                throw new InvalidOperationException("START refused: status 0x"
                    + response.Status.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                    + " (" + StatusText(response.Status) + "). " + why);
            }
            RequireOk(response, "START");
        }

        // Optional additive v1 (ADC/HAL) or v2 (library start_refuse) error
        // evidence from the STM32 port; legacy firmware and other ports send
        // no body. Reject malformed/future bodies instead of asserting a
        // diagnosis from status 0x03 alone.
        internal static string FormatStartFault(byte[] body)
        {
            const string unknown = "The board's internal failure stage is unknown; "
                + "check the rate/sample-time combination and the firmware ADC/DMA/timer path.";
            if (body == null || body.Length != 20 || body[0] != (byte)'A'
                || body[1] != (byte)'S' || body[7] != 0
                || body[3] == 0) return unknown;

            if (body[2] == 2)
            {
                string sub;
                switch (body[3])
                {
                    case 0x81: sub = "invalid START payload length"; break;
                    case 0x82: sub = "invalid packed-RAW magic or version"; break;
                    case 0x83: sub = "SET_ACQ_CONFIG must be sent before START"; break;
                    case 0x84: sub = "previous engine freeze failed (STOP fault); retry a confirmed STOP before START"; break;
                    case 0x85: sub = "previous output quiesce failed; inspect/stop DAC and PWM outputs"; break;
                    case 0x86: sub = "LA Max-Performance mode owns the bus; turn it OFF"; break;
                    case 0x87: sub = "acquisition already streaming"; break;
                    case 0x88: sub = "unpaired 64-bit engine port callbacks"; break;
                    case 0x89: sub = "packed-RAW width or RAW-mode mismatch"; break;
                    case 0x8A: sub = "packed-RAW unsupported on this firmware/port"; break;
                    case 0x8B: sub = "aggregate window K exceeds firmware 2048-sample poll budget"; break;
                    case 0x8C: sub = "empty channel mask"; break;
                    case 0x8D: sub = "aggregate wire throughput exceeds the 100 Mbit Ethernet link budget (10 MB/s) — lower the sample rate, use fewer channels, or switch to an aggregate transfer mode"; break;
                    case 0x8E: sub = "packed-RAW requires 10-, 12-, or 14-bit resolution"; break;
                    default: sub = "unrecognized substage 0x" + body[3].ToString("X2",
                        System.Globalization.CultureInfo.InvariantCulture); break;
                }
                return "board START diagnostic v2: " + sub
                    + "; resolution=" + body[5].ToString(
                        System.Globalization.CultureInfo.InvariantCulture) + "-bit.";
            }

            if (body[2] != 1 || body[4] > 3 || (body[6] > 3 && body[6] != 0xff)) return unknown;

            string stage;
            switch (body[3])
            {
                case 1: stage = "rate outside the port range"; break;
                case 2: stage = "unsupported ADC resolution"; break;
                case 3: stage = "rate exceeds the conversion window"; break;
                case 4: stage = "invalid sample time"; break;
                case 5: stage = "HAL DMA init"; break;
                case 6: stage = "HAL ADC init"; break;
                case 7: stage = "ADC CFGR.RES readback mismatch"; break;
                case 8: stage = "HAL ADC channel configuration"; break;
                case 9: stage = "HAL ADC calibration"; break;
                case 10: stage = "HAL timer init"; break;
                case 11: stage = "HAL timer configuration"; break;
                case 12: stage = "HAL ADC DMA start"; break;
                case 13: stage = "HAL timer start"; break;
                case 14: stage = "HAL shared timer start"; break;
                default: stage = "unrecognized stage " + body[3].ToString(
                    System.Globalization.CultureInfo.InvariantCulture); break;
            }
            uint revision = ReadU32(body, 8), actual = ReadU32(body, 12), expected = ReadU32(body, 16);
            string text = "board START diagnostic v1: stage=" + stage
                + "; " + (body[4] == 0 ? "ADC not selected" : "ADC" + body[4].ToString(
                    System.Globalization.CultureInfo.InvariantCulture))
                + "; reported resolution=" + body[5].ToString(
                    System.Globalization.CultureInfo.InvariantCulture) + "-bit"
                + "; MCU revision=0x" + revision.ToString("X4");
            if (body[3] == 3)
            {
                // R700: name the REAL kernel clock and the ceilings it
                // implies. This is the stage that used to pass while the
                // converter quietly dropped every second trigger.
                double kernel = Enf.OcsFFT.Core.Devices.AdcSampleTimeTable.EffectiveKernelHz;
                int bits = body[5] == 8 || body[5] == 10 || body[5] == 12
                    || body[5] == 14 || body[5] == 16 ? body[5] : 16;
                text += " (this silicon's ADC kernel is "
                    + (kernel / 1e6).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    + " MHz — above Rev Y the converter halves it, so every ceiling is half the clock tree's);"
                    + " at " + bits.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "-bit the 8.5-cycle rung tops out at "
                    + (Enf.OcsFFT.Core.Devices.AdcSampleTimeTable.MaxRateHz(85, bits) / 1e6)
                        .ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                    + " MS/s";
            }
            if (body[6] != 0xff)
                text += "; HAL status=" + body[6].ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
            if (actual != uint.MaxValue && expected != uint.MaxValue)
                text += "; CFGR.RES actual=0x" + actual.ToString("X8")
                    + " expected=0x" + expected.ToString("X8");
            return text + ".";
        }

        private void ApplyStreamTransportSelection()
        {
            byte mode = _options.DataTransport == EnfDataTransport.Tcp
                ? EnfProtocol.StreamTransportTcp : EnfProtocol.StreamTransportUdp;
            byte[] payload = EnfProtocol.SetStreamTransportPayload(mode);
            EnfCtlResponse response = SendCommand(
                EnfProtocol.CmdSetStreamTransport, payload,
                _options.CommandTimeoutMs, 2);

            // A pre-R817 board is UDP-only and answers this additive opcode
            // with BAD_CMD. Preserve its default UDP operation; TCP is an
            // explicit opt-in and must fail clearly instead of timing out.
            if (response.Status == EnfProtocol.StBadCmd)
            {
                if (mode == EnfProtocol.StreamTransportUdp)
                {
                    EnfDualDatagramSource legacyDual = _stream as EnfDualDatagramSource;
                    if (legacyDual != null)
                        legacyDual.SetSelectedTransport(EnfProtocol.StreamTransportUdp);
                    return;
                }
                throw new NotSupportedException(
                    "TCP ENF streaming needs firmware with SET_STREAM_TRANSPORT (0x2B); "
                    + "this board answered BAD_CMD. Select UDP or update the board firmware.");
            }
            if (mode == EnfProtocol.StreamTransportTcp
                && response.Status == EnfProtocol.StParam)
            {
                throw new NotSupportedException(
                    "The board refused TCP ENF streaming because its TCP listener is not ready. "
                    + "Check port 50001, the lwIP TCP setup, and the current host connection.");
            }
            RequireOk(response, "SET_STREAM_TRANSPORT");

            List<KeyValuePair<byte, byte[]>> tlvs;
            byte[] echoed;
            if (response.Body == null
                || !EnfProtocol.TryParseTlvs(response.Body, 0, response.Body.Length, out tlvs)
                || tlvs.Count != 1
                || !EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagStreamTransport, out echoed)
                || echoed == null || echoed.Length != 1 || echoed[0] != mode)
            {
                throw new InvalidOperationException(
                    "SET_STREAM_TRANSPORT echo mismatch; the board did not confirm the requested "
                    + (mode == EnfProtocol.StreamTransportTcp ? "TCP" : "UDP") + " mode.");
            }

            EnfDualDatagramSource dual = _stream as EnfDualDatagramSource;
            if (dual != null) dual.SetSelectedTransport(mode);
            if (mode == EnfProtocol.StreamTransportTcp)
            {
                if (dual != null && !dual.WaitForTcpConnected(_options.TcpConnectTimeoutMs))
                {
                    throw new TimeoutException(
                        "The board acknowledged TCP streaming but no TCP connection was established "
                        + "at " + _options.SourceIp + ":" + EnfProtocol.TcpStreamPort + ".");
                }
            }
        }

        private void RequireOk(EnfCtlResponse response, string what)
        {
            if (response == null || response.Status != EnfProtocol.StOk)
            {
                byte status = response != null ? response.Status : (byte)0xFF;
                throw new InvalidOperationException(what + " refused: status 0x"
                    + status.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                    + " (" + StatusText(status) + ").");
            }
        }

        private static string StatusText(byte status)
        {
            switch (status)
            {
                case EnfProtocol.StOk: return "OK";
                case EnfProtocol.StBadCmd: return "bad command";
                case EnfProtocol.StBadLen: return "bad length";
                case EnfProtocol.StParam: return "bad parameter";
                case EnfProtocol.StOrder: return "wrong order (config first?)";
                case EnfProtocol.StBusy: return "busy (see board substage; not necessarily streaming)";
                case EnfProtocol.StOverrun: return "overrun";
                default: return "unknown";
            }
        }

        // Reject duplicate, malformed or future-version descriptors rather
        // than accidentally negotiating on an ambiguous capability.
        private static byte ReadPackedRawWidths(byte[] infoBody)
        {
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (infoBody == null || !EnfProtocol.TryParseTlvs(infoBody, 0, infoBody.Length, out tlvs)) return 0;
            byte[] found = null;
            foreach (var item in tlvs)
            {
                if (item.Key != EnfProtocol.TagPackedRawCaps) continue;
                if (found != null) return 0;
                found = item.Value;
            }
            if (found == null || found.Length != 2 || found[0] != EnfProtocol.PackedRawVersion) return 0;
            return (byte)(found[1] & 0x07);
        }

        internal static DeviceCapabilities BuildCapabilities(byte[] infoBody, string fw)
        {
            List<KeyValuePair<byte, byte[]>> tlvs;
            if (!EnfProtocol.TryParseTlvs(infoBody, 0, infoBody.Length, out tlvs))
            {
                throw new InvalidOperationException("GET_INFO body is not a TLV span.");
            }
            string board = "ENF board";
            byte[] v;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagBoardId, out v) && v.Length > 0)
            {
                board = DecodeString(v, 0);
            }
            long sdram = 0;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagSdramBytes, out v) && v.Length >= 4)
            {
                sdram = ReadU32(v, 0);
            }
            // R148: the board introduces itself — the raw caps bitmask,
            // the commercial model name, and the PWM output table the
            // Digital Output rack is BUILT from. An old flash (v1
            // descriptor) leaves HwCaps=0 and the table empty, and the
            // rack stays locked: absent, not assumed.
            uint hwCaps = 0;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagHwCaps, out v) && v.Length >= 4)
            {
                hwCaps = ReadU32(v, 0);
            }
            string modelName = null;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagModelName, out v) && v.Length > 0)
            {
                modelName = DecodeString(v, 0);
            }
            // An explicitly different board must not inherit STM32 pin
            // names when its descriptor omits its own list.
            bool stmBoard = board == "ENF board"
                || board.IndexOf("H743", StringComparison.OrdinalIgnoreCase) >= 0;
            var pwmOutputs = new List<PwmOutputInfo>();
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagPwmOutputs, out v)
                && v.Length >= 4 && v.Length % 4 == 0)
            {
                for (int i = 0; i + 3 < v.Length; i += 4)
                {
                    pwmOutputs.Add(new PwmOutputInfo
                    {
                        Timer = v[i],
                        Channel = v[i + 1],
                        PinCode = v[i + 2],
                        Flags = v[i + 3]
                    });
                }
            }
            // R180: read explicit hardware DAC channel count & pin names from
            // descriptor v2 (tags 0x43 / 0x44), falling back cleanly to HwCaps
            // bit 2 (dac = 0x04) on older firmware flashes.
            int dacChannelCount = (hwCaps != 0 && (hwCaps & 0x04u) == 0) ? 0 : 2;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagDacCount, out v) && v.Length >= 1)
            {
                dacChannelCount = v[0];
            }
            var dacPins = new List<string>();
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagDacPinNames, out v) && v.Length > 0)
            {
                int segStart = 0;
                for (int i = 0; i <= v.Length; i++)
                {
                    if (i == v.Length || v[i] == 0)
                    {
                        if (i > segStart)
                        {
                            dacPins.Add(System.Text.Encoding.ASCII.GetString(v, segStart, i - segStart));
                        }
                        segStart = i + 1;
                    }
                }
            }
            if (dacPins.Count == 0 && dacChannelCount > 0)
            {
                dacPins.Add("PA4");
                if (dacChannelCount >= 2) dacPins.Add("PA5");
            }
            // R183: read explicit hardware Logic Analyzer lane count, pin map,
            // and capture group mask from descriptor v2 (tags 0x45 / 0x46 / 0x47),
            // defaulting to STM32H743's 7-pin single-port Port H profile and
            // auto-scaling when a future FPGA board reports wider capabilities.
            int laChannelCount = 7;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLaCount, out v) && v.Length >= 1)
            {
                laChannelCount = v[0];
            }
            var laPins = new List<string>();
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLaPinNames, out v) && v.Length > 0)
            {
                int segStart = 0;
                for (int i = 0; i <= v.Length; i++)
                {
                    if (i == v.Length || v[i] == 0)
                    {
                        if (i > segStart)
                        {
                            laPins.Add(System.Text.Encoding.ASCII.GetString(v, segStart, i - segStart));
                        }
                        segStart = i + 1;
                    }
                }
            }
            if (stmBoard && laPins.Count == 0 && laChannelCount > 0)
            {
                string[] defaultPortHPins = { "PH8", "PH9", "PH11", "PH12", "PH13", "PH14", "PH15" };
                for (int i = 0; i < laChannelCount; i++)
                {
                    laPins.Add(i < defaultPortHPins.Length
                        ? defaultPortHPins[i]
                        : ("D" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
            }
            int laGroups = 0x01;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLaGroups, out v) && v.Length >= 1 && v[0] != 0)
            {
                laGroups = v[0];
            }
            bool supportsLaPull = EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLaPullCaps, out v)
                && v.Length >= 1 && (v[0] & 0x01) != 0;
            double measuredVrefV = 0.0;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagVrefMeasUv, out v) && v.Length >= 4)
            {
                uint uv = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                if (uv >= 1600000u && uv <= 3800000u) measuredVrefV = uv / 1000000.0;
            }
            long linkBudgetBps = EnfStreamLimits.MaxLinkBudgetBytesPerSecond;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLinkBudgetBps, out v) && v.Length >= 4)
            {
                uint bps = (uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                if (bps >= 100000u) linkBudgetBps = (long)bps;
            }
            // R294: A SATURATED u32 IS NOT A CAPABILITY.
            //
            // 0x49 maxes at 4.29 GB/s (34.4 Gbit/s). A 100 Gbit link is 12.5 GB/s,
            // so on any link above ~34 Gbit the u32 is not a figure at all -- it
            // is the field's ceiling, and reading it as the device's claim refused
            // runs the link could carry. When 0x6D is present it is the truth, and
            // it wins over the saturated tag. Absent (old firmware, or a genuinely
            // smaller link) keeps the u32, which is then the correct number.
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagLinkBudgetBps64, out v) && v.Length >= 8)
            {
                ulong wide = EnfProtocol.ReadU64(v, 0);
                if (wide >= 100000u && wide <= long.MaxValue) linkBudgetBps = (long)wide;
            }
            // R285: read back the TCP ceiling the firmware publishes. Until now the
            // board emitted tag 0x6A and no host code looked for it, so the "TCP
            // ceiling is visible in the boot log" claim had no reader behind it.
            // Absent or zero means the board did not say (UDP-only, or older
            // firmware) — we keep HasTcpWindow false rather than defaulting.
            long tcpSndBuf = 0L, tcpWnd = 0L;
            bool hasTcpWindow = EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagTcpWindow, out v)
                && v.Length >= 8;
            if (hasTcpWindow)
            {
                tcpSndBuf = (long)(uint)(v[0] | (v[1] << 8) | (v[2] << 16) | (v[3] << 24));
                tcpWnd = (long)(uint)(v[4] | (v[5] << 8) | (v[6] << 16) | (v[7] << 24));
                // A real window is at least one MSS-ish; the firmware sends 0 for
                // "unknown". Anything below that is a parse we do not believe.
                if (tcpSndBuf < 1024L || tcpWnd <= 0L) hasTcpWindow = false;
            }
            var adcPinNames = new List<string>();
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagAdcPinNames, out v) && v.Length > 0)
            {
                int segStart = 0;
                for (int i = 0; i <= v.Length; i++)
                {
                    if (i == v.Length || v[i] == 0)
                    {
                        if (i > segStart)
                        {
                            adcPinNames.Add(System.Text.Encoding.ASCII.GetString(v, segStart, i - segStart));
                        }
                        segStart = i + 1;
                    }
                }
            }
            // R286: a device may DECLARE its own converter ceiling instead of
            // being classified by its name string. The identity defaults above
            // stay the conservative answer for a board that says nothing (every
            // flash before R286, and every STM32 board), so this is additive: a
            // tag that is absent changes no existing behaviour.
            double advertisedCeilingHz = 0.0;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagAdcCeilingHz, out v)
                && v.Length >= 4)
            {
                advertisedCeilingHz = ReadU32(v, 0);
            }
            // R287: the u32 ceiling tag cannot state a GS/s converter (4.29 GS/s
            // is the field's top). A device that runs past it states the truth in
            // 0x6C as u64; when present it WINS, because it is the same claim
            // made in a field wide enough to hold it. A device that omits 0x6C is
            // a real H743 whose converter is far below 4.29 GS/s anyway, so
            // absence is simply "no wider figure was stated".
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagAdcCeilingHz64, out v)
                && v.Length >= 8)
            {
                // EnfProtocol.ReadU64 by name. There is a SECOND ReadU64, private
                // to EnfStreamParser, and an unqualified call here binds to that
                // one -- a CS0103 his compiler would have caught and the static
                // check did, because this sandbox cannot compile.
                ulong wide = EnfProtocol.ReadU64(v, 0);
                if (wide > 0UL && wide > (ulong)advertisedCeilingHz)
                    advertisedCeilingHz = (double)wide;
            }
            // R289 (HIS DIAGNOSIS, AND HE WAS RIGHT): "زیرساخت پروژه روی
            // محدودیت‌های STM32 بنا شده ... این باید هوشمند عمل بکنه."
            //
            // Two STM32 constants used to decide the ceiling for every device:
            // RateCeilingHz (6 MS/s) and AcqMode0CapHz (24 MS/s). That is the
            // wrong SHAPE, not the wrong number: a device's ceiling is a
            // CAPABILITY IT REPORTS, and the host's job is to READ it. The
            // constants survive only as the conservative last resort for a board
            // that reported nothing -- old firmware, or a device still in bring-up.
            //
            // The order is now: what the DEVICE said > what we can infer from its
            // identity > the conservative STM32 constant. Only the last is a
            // hard-coded number, and it is reached only when nothing was said.
            double boardMaxRateHz = stmBoard
                ? EnfDeviceOptions.RateCeilingHz
                : (double)EnfStreamLimits.AcqMode0CapHz;
            if (advertisedCeilingHz > 0.0)
            {
                // TAKEN AT FACE VALUE, and that is the deliberate choice.
                //
                // The obvious alternative — clamp it to the firmware's 24 MS/s
                // mode-0 timer-ladder cap — was written first and is WRONG: the
                // ladder is a property of the FIRMWARE's 240 MHz timer, and the
                // one class of device that has nothing to do with that ladder is
                // the device that synthesises its samples (the R286 simulated
                // board, and any future DMA front end). Clamping turned the tag
                // into a no-op: a 40 MS/s ceiling still admitted nothing above
                // 24 MS/s, so the instrument built to test 30 MS/s could not
                // start one.
                //
                // What replaces the clamp is the same discipline the link budget
                // already uses (see TagLinkBudgetBps): the number is the DEVICE's
                // claim, it is restated in the boot log by name, and a device
                // that lies gets a wrong admission that the log makes auditable.
                // The one hard bound left is arithmetic hygiene — a corrupt or
                // hostile tag must not overflow the rate maths downstream.
                boardMaxRateHz = Math.Min(advertisedCeilingHz,
                    EnfStreamLimits.MaxAdvertisedSampleRateHz);
            }
            // Do not stamp an explicitly different future board with an
            // STM32 identity: its advertised LA width would then be clamped
            // to the current H-only profile. Missing identity remains the
            // conservative legacy STM32 default.
            string displayModel = stmBoard
                ? (modelName != null ? modelName + " — " : "")
                    + "STM32H743 ENF (3-engine front end: PF7/PA6/PA3, one ADC per channel)"
                : (!string.IsNullOrEmpty(modelName) ? modelName : board);
            var caps = new DeviceCapabilities
            {
                DeviceId = board,
                Model = displayModel,
                Firmware = fw,
                IsReplayOnly = false,
                MaxSampleRateHz = boardMaxRateHz,
                MemorySamples = 0,           // P1 is streaming-only (records = P3)
                SupportsTrigger = false,     // triggering arrives in P3
                HwCaps = hwCaps,
                PwmOutputs = pwmOutputs,
                DacChannelCount = dacChannelCount,
                DacPinNames = dacPins,
                LaChannelCount = laChannelCount,
                LaPinNames = laPins,
                LaSupportedGroups = laGroups,
                SupportsLaPullConfig = supportsLaPull,
                MeasuredVrefVolts = measuredVrefV,
                LinkBudgetBytesPerSecond = linkBudgetBps,
                TcpSendBufferBytes = hasTcpWindow ? tcpSndBuf : 0L,
                TcpWindowBytes = hasTcpWindow ? tcpWnd : 0L,
                HasTcpWindow = hasTcpWindow
            };
            // R286s (HIS 5 MS/s LIST): THE DEVICE'S ADC COUNT DECIDES HOW MANY
            // CHANNELS EXIST. Until now this method built three DeviceChannels
            // unconditionally, whatever TagAdcCount said -- so a simulator
            // opened with ChannelCount = 2 still advertised CH3 to the host.
            //
            // His report: "I turned the third channel off, still 2 channels at
            // 5 MS/s did not run. I turned CH2 off too... even 1 channel did not
            // start." What he saw as "channels do not matter" was the opposite:
            // the SCOPE's enable checkboxes do not remove a channel from the
            // host's capability list, so the run asked a 2-ADC device for CH3
            // and the device answered BAD_PARAM -- correctly, per its own
            // announcement -- and the run died with a parameters error that
            // named no channel.
            //
            // The count is now read from the tag the device actually sent. An
            // old flash that omits TagAdcCount keeps three, because that is
            // what the R250 board has and this is the hardware's default, not
            // a guess about the simulator.
            int announcedAdcs = 3;
            if (EnfProtocol.TryFindTlv(tlvs, EnfProtocol.TagAdcCount, out v) && v.Length >= 1
                && v[0] >= 1 && v[0] <= 3)
            {
                announcedAdcs = v[0];
            }
            // R251: the R250 board — THREE channels, one ADC each.
            // CH1 = PF7 (ADC3_INP3, TIM3-paced), CH2 = PA6 (ADC2_INP3, TIM8-paced),
            // CH3 = PA3 (ADC1_INP15, TIM6-paced). Bounds mirror physical silicon
            // (3663 Hz ARR floor .. 6.0 MS/s 8-bit 1.5c ceiling, further gated per
            // resolution & sample time by AdcSampleTimeTable + transport budget).
            string ch1Label = adcPinNames.Count > 0 ? adcPinNames[0] : "PF7";
            string ch2Label = adcPinNames.Count > 1 ? adcPinNames[1] : "PA6";
            string ch3Label = adcPinNames.Count > 2 ? adcPinNames[2] : "PA3";
            caps.Channels.Add(new DeviceChannel
            {
                Id = "CH1",
                Name = ch1Label == "PA3" ? "PA3 (ADC1_INP15, TIM6-paced)" : ch1Label + " (ADC3_INP3, TIM3-paced)",
                MinRateHz = EnfDeviceOptions.RateFloorHz,
                MaxRateHz = boardMaxRateHz,
                Profile = SensorProfile.Volts()
            });
            if (announcedAdcs >= 2)
            {
                caps.Channels.Add(new DeviceChannel
                {
                    Id = "CH2",
                    Name = ch2Label + " (ADC2_INP3, TIM8-paced)",
                    MinRateHz = EnfDeviceOptions.RateFloorHz,
                    MaxRateHz = boardMaxRateHz,
                    Profile = SensorProfile.Volts()
                });
            }
            if (announcedAdcs >= 3)
            {
                caps.Channels.Add(new DeviceChannel
                {
                    Id = "CH3",
                    Name = ch3Label == "PF7" ? "PF7 (ADC3_INP3, TIM3-paced)" : ch3Label + " (ADC1_INP15, TIM6-paced)",
                    MinRateHz = EnfDeviceOptions.RateFloorHz,
                    MaxRateHz = boardMaxRateHz,
                    Profile = SensorProfile.Volts()
                });
            }
            return caps;
        }

        private static string DecodeString(byte[] data, int offset)
        {
            if (data == null || offset < 0 || offset >= data.Length) return "";
            int len = data.Length - offset;
            return System.Text.Encoding.ASCII.GetString(data, offset, len).TrimEnd('\0');
        }

        /// <summary>Little-endian u32 from a response body. R164: the ONE
        /// reader for this type (a second copy in a partial file is CS0111),
        /// and it names an out-of-range offset instead of reading past it --
        /// the logic echo's parser feeds it lengths the board chose.</summary>
        private static uint ReadU32(byte[] d, int o)
        {
            if (d == null || o < 0 || o + 4 > d.Length)
            {
                throw new ArgumentException("A u32 at offset " + o.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                    + " does not fit a " + (d == null ? 0 : d.Length).ToString(
                        System.Globalization.CultureInfo.InvariantCulture) + "-byte body.");
            }
            return (uint)(d[o] | (d[o + 1] << 8) | (d[o + 2] << 16) | (d[o + 3] << 24));
        }

        private void FireError(string message, Exception ex)
        {
            lock (_gate)
            {
                if (_errorFired) return;
                _errorFired = true;
                _state = DeviceState.Faulted;
            }
            PublishError(message, ex);
        }

        // Used after a fault has been atomically latched under _gate. Error
        // observers are always called outside that gate, including index
        // exhaustion, so Stop/Close cannot race a delayed state transition.
        private void PublishError(string message, Exception ex)
        {
            EventHandler<DeviceErrorEventArgs> handler = Error;
            if (handler == null) return;
            var args = new DeviceErrorEventArgs(message, ex);
            // Fault reporting must not depend on which listener subscribed first.
            // Do not recursively FireError if a fault observer itself throws.
            foreach (EventHandler<DeviceErrorEventArgs> observer in handler.GetInvocationList())
            {
                try { observer(this, args); }
                catch (Exception observerError)
                {
                    long count = EnfFaultCounters.Increment(ref _errorHandlerFaults);
                    if (count == 1 || (count != long.MaxValue && count % 1000 == 0))
                        Enf.OcsFFT.Core.Log.Error("ENF error observer fault #" + count, observerError);
                }
            }
        }

        // ---- R185: Live Active DAC Target-Voltage Cache for Instant Calibration Re-Push ----
        private readonly double[][] _dacActiveTargetVolts = new double[2][];
        private readonly int[] _dacActivePsc = new int[2];
        private readonly int[] _dacActiveArr = new int[2];
        private readonly double[] _dacActiveHz = new double[2];
        private bool _reapplyingDacCal;

        private void RecordActiveDacSession(int channel, ushort[] codes, int psc, int arr, double targetHz)
        {
            if (_reapplyingDacCal || channel < 0 || channel > 1 || codes == null) return;
            CalTable cal = _calibration;
            double vref = cal != null ? cal.EffectiveVrefVolts : _options.VrefVolts;
            if (!(vref > 0.1)) vref = EnfVolts.DefaultVref;
            DacChannelCal dCal = cal != null ? cal.FindDac(channel) : null;
            double gain = (dCal != null && dCal.GainTrim > 0.0) ? dCal.GainTrim : 1.0;
            double off = dCal != null ? dCal.OffsetVolts : 0.0;

            var targetV = new double[codes.Length];
            for (int i = 0; i < codes.Length; i++)
            {
                double vComp = (codes[i] / 4095.0) * vref;
                targetV[i] = vComp * gain + off;
            }
            lock (_gate)
            {
                _dacActiveTargetVolts[channel] = targetV;
                _dacActivePsc[channel] = psc;
                _dacActiveArr[channel] = arr;
                _dacActiveHz[channel] = targetHz;
            }
        }

        private void ClearActiveDacSession(int channel)
        {
            if (channel < 0 || channel > 1) return;
            lock (_gate)
            {
                _dacActiveTargetVolts[channel] = null;
            }
        }

        /// <summary>R185: re-encodes and re-pushes any currently active DAC channel(s) using the
        /// newly applied CalTable so physical PA4/PA5 output shifts in real time on click.</summary>
        public int ReapplyActiveDacCalibration()
        {
            double[][] snapVolts = new double[2][];
            int[] snapPsc = new int[2];
            int[] snapArr = new int[2];
            double[] snapHz = new double[2];
            lock (_gate)
            {
                if (_state == DeviceState.Disconnected) return 0;
                for (int c = 0; c < 2; c++)
                {
                    snapVolts[c] = _dacActiveTargetVolts[c];
                    snapPsc[c] = _dacActivePsc[c];
                    snapArr[c] = _dacActiveArr[c];
                    snapHz[c] = _dacActiveHz[c];
                }
            }
            CalTable cal = _calibration;
            double vref = cal != null ? cal.EffectiveVrefVolts : _options.VrefVolts;
            if (!(vref > 0.1)) vref = EnfVolts.DefaultVref;

            int pushed = 0;
            _reapplyingDacCal = true;
            try
            {
                for (int c = 0; c < 2; c++)
                {
                    double[] targetV = snapVolts[c];
                    if (targetV == null || targetV.Length < 16) continue;
                    DacChannelCal dCal = cal != null ? cal.FindDac(c) : null;
                    double invGain = (dCal != null && dCal.GainTrim > 0.0) ? (1.0 / dCal.GainTrim) : 1.0;
                    double off = dCal != null ? dCal.OffsetVolts : 0.0;
                    var codes = new ushort[targetV.Length];
                    for (int i = 0; i < targetV.Length; i++)
                    {
                        double vComp = (targetV[i] - off) * invGain;
                        double norm = vComp / vref;
                        if (norm < 0.0) norm = 0.0;
                        else if (norm > 1.0) norm = 1.0;
                        codes[i] = (ushort)Math.Round(norm * 4095.0);
                    }
                    SetDacWaveform(c, codes, snapPsc[c], snapArr[c], snapHz[c]);
                    pushed++;
                }
                if (pushed == 2)
                {
                    try { SetDacSync(); } catch { }
                }
            }
            finally
            {
                _reapplyingDacCal = false;
            }
            return pushed;
        }

        private struct FrameOutputBatch
        {
            public long ByteCost;
            public string IngressWireLine;
            public string MalformedWireLine;
            public string AmbiguousWireLine;
            public string TimestampWireLine;
            public string FractionalGapWireLine;
            public string IndexFaultMessage;
            public PendingFrame Frame;
            public bool HasFrame;
            public string RunIntegrityFault;
            public List<EnfFftResults> FftEvents;
            public EnfEndOfSession EndOfSession;
            public bool HasEndOfSession;
            public bool EndOfSessionForLiveSid;
            public bool EndOfSessionStopAtParse;
            public long EndOfSessionParsedTicks;
            public long EndOfSessionTraceId;
            public string EndOfSessionWireLine;
            public string GapWireLine;
            public Action<string>[] WireTap;
        }

        private struct PendingFrame
        {
            public long FirstSampleIndex;
            public bool SampleIndexEstimated;
            /// <summary>The session's channels (caps order) this frame
            /// carries — one DeviceChannelData per entry, lockstep.</summary>
            public DeviceChannel[] Channels;
            public short[][] RawChannels;
            // SUM values and K must travel together: EmitFrame is outside the
            // device gate, where a later STOP/configure could change the K.
            public int[][] SumChannels;
            public ushort SumK;
            public bool RawI8;
            public bool RawTransfer;
            public int ResolutionBits;
            public double RawRateHz;
        }
    }
    /// <summary>RAW-only ADC codes as decoded from a verified ENFS packet.
    /// Borrowed buffers: subscribers must NOT mutate them or retain them
    /// beyond the callback; copy into a bounded queue immediately. These are
    /// not calibrated volts, not output of a min/max/AVG transfer, and are
    /// not evidence that any earlier missing ENFS packet was recovered.
    /// One frame has one wire-grid index shared by its lockstep channels.
    /// ResolutionBits is the echoed ADC setting; CodeBits describes the
    /// received signed code representation (I8 or I16).</summary>
    public sealed class EnfRawAdcEventArgs : EventArgs
    {
        public readonly long FirstSampleIndex;
        public readonly bool SampleIndexEstimated;
        public readonly int ResolutionBits;
        public readonly int CodeBits;
        public readonly double SampleRateHz;
        public readonly DeviceChannel[] Channels;
        public readonly short[][] Codes;

        internal EnfRawAdcEventArgs(long first, bool estimated, int resolution,
            int codeBits, double rate, DeviceChannel[] channels, short[][] codes)
        {
            FirstSampleIndex = first;
            SampleIndexEstimated = estimated;
            ResolutionBits = resolution;
            CodeBits = codeBits;
            SampleRateHz = rate;
            Channels = channels;
            Codes = codes;
        }
    }

    /// <summary>R280: the payload of EnfDevice.FftResultsReceived — one
    /// hardware-FFT results event, as parsed off the 0xFC chunk.</summary>
    public sealed class EnfFftResultsEventArgs : EventArgs
    {
        public readonly EnfFftResults Results;

        public EnfFftResultsEventArgs(EnfFftResults results)
        {
            if (results == null) throw new ArgumentNullException("results");
            Results = results;
        }
    }

}
