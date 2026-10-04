// =====================================================================
// ENF OcsFFT — App / Services / SerialService.cs
// ---------------------------------------------------------------------------
// The UI-facing service that owns the worker, the aggregator and the
// terminal buffer. Ported from serial_console/services/serial_service.py.
//
// The GUI thread never touches the transport: it talks to this service,
// which pulls data through the aggregator on a 33 ms DispatcherTimer and
// pushes text into the UI through the ChunksAppended event. One event per
// frame instead of one per read means a 2 Mbaud firehose costs the UI ~30
// updates a second.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Services
{
    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected
    }

    public sealed class SerialService : IDisposable
    {
        /// <summary>Default per-frame render budget (Balanced tier).</summary>
        public const int DefaultMaxBytesPerFrame = 512 * 1024;

        /// <summary>Default frame tick (Balanced tier).</summary>
        public const double DefaultFrameIntervalMs = 33;

        /// <summary>
        /// Per-frame render budget: at most this many RX bytes are handed to
        /// the UI in a single tick. The remainder stays in the aggregator —
        /// bounded latency, no unbounded frame cost. Tuned by the
        /// performance profile (see Performance.cs).
        /// </summary>
        public int MaxBytesPerFrame { get; private set; }

        /// <summary>Current frame tick interval in ms.</summary>
        public double FrameIntervalMs { get; private set; }

        private readonly DispatcherTimer _timer;
        private readonly RxAggregator _rx = new RxAggregator();
        private readonly TerminalBuffer _buffer = new TerminalBuffer();
        private readonly RateCounter _rxRate = new RateCounter();
        private readonly RateCounter _txRate = new RateCounter();

        private SerialWorker _worker;
        private SerialSettings _settings;
        private ConnectionState _state = ConnectionState.Disconnected;

        // R281 (his order: print the board's wire traffic in THIS console,
        // in its own color — the console's serial link and the scope's UDP
        // link are TWO units). The UDP pump thread enqueues; the frame tick
        // drains — bounded, so a datagram firehose can never flood the UI.
        private readonly object _wireLock = new object();
        private readonly Queue<string> _wireQueue = new Queue<string>();
        private int _wireDropped;

        /// <summary>New chunks are appended to the terminal buffer (UI thread).</summary>
        public event Action<IList<TerminalChunk>> ChunksAppended;

        /// <summary>Connection state changed (UI thread).</summary>
        public event Action<ConnectionState> StateChanged;

        /// <summary>An error the user must hear about (UI thread).</summary>
        public event Action<UserError> ErrorRaised;

        /// <summary>Counters/rates changed — re-read the stats properties (UI thread).</summary>
        public event Action StatsChanged;

        public SerialService()
        {
            MaxBytesPerFrame = DefaultMaxBytesPerFrame;
            FrameIntervalMs = DefaultFrameIntervalMs;
            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(FrameIntervalMs)
            };
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        /// <summary>
        /// Apply a performance profile: adapts the frame tick and the
        /// per-frame drain budget to the machine/tier. Values are clamped so
        /// no profile can destabilise the UI.
        /// </summary>
        public void ApplyProfile(PerformanceProfile profile)
        {
            if (profile == null) return;
            FrameIntervalMs = Math.Max(4.0, Math.Min(100.0, profile.FrameIntervalMs));
            MaxBytesPerFrame = Math.Max(16 * 1024, Math.Min(4 * 1024 * 1024, profile.SerialMaxBytesPerFrame));
            _timer.Interval = TimeSpan.FromMilliseconds(FrameIntervalMs);
            Log.Info("Performance profile applied: " + profile.Describe());
        }

        // ------------------------------------------------------------------
        // Introspection
        // ------------------------------------------------------------------
        public ConnectionState State
        {
            get { return _state; }
            private set
            {
                if (_state == value) return;
                _state = value;
                Action<ConnectionState> handler = StateChanged;
                if (handler != null) handler(value);
            }
        }

        public bool IsConnected
        {
            get { return _state == ConnectionState.Connected; }
        }

        public TerminalBuffer Buffer
        {
            get { return _buffer; }
        }

        public string PortName
        {
            get { return _settings == null ? "" : _settings.Port ?? ""; }
        }

        public string PortSummary
        {
            get
            {
                if (_settings == null) return "";
                return (_settings.Port ?? "") + " · " + _settings.BaudRate + " · " + _settings.Summary();
            }
        }

        public long RxTotal
        {
            get { return _worker == null ? 0 : _worker.RxBytes; }
        }

        public long TxTotal
        {
            get { return _worker == null ? 0 : _worker.TxBytes; }
        }

        public double RxRate
        {
            get { return _rxRate.RatePerSecond(); }
        }

        public double TxRate
        {
            get { return _txRate.RatePerSecond(); }
        }

        public long BufferBytes
        {
            get { return _buffer.TotalBytes; }
        }

        public long BufferBudget
        {
            get { return _buffer.ByteBudget; }
        }

        public long DroppedBytes
        {
            get { return _buffer.DroppedBytes; }
        }

        public int PendingRx
        {
            get { return _rx.Pending; }
        }

        // ------------------------------------------------------------------
        // Connection lifecycle
        // ------------------------------------------------------------------
        public void Connect(SerialSettings settings)
        {
            if (IsConnected || _worker != null) return;
            if (settings == null) throw new ArgumentNullException("settings");
            if (string.IsNullOrEmpty(settings.Port))
            {
                RaiseError(new UserError("No port selected", "Choose a serial port before connecting."));
                return;
            }

            _settings = settings.Clone();

            ITransport transport = new SerialPortTransport(_settings);
            _worker = new SerialWorker(transport, _rx) { PortName = _settings.Port };
            State = ConnectionState.Connecting;
            _worker.Start();
        }

        public void Disconnect()
        {
            SerialWorker worker = _worker;
            if (worker == null) return;
            _worker = null;

            _buffer.AppendText(Direction.Info, "— Disconnecting from " + (PortName ?? "") + " —");
            FireChunks(null);

            worker.Stop();
            State = ConnectionState.Disconnected;
        }

        // ------------------------------------------------------------------
        // Data
        // ------------------------------------------------------------------
        /// <summary>
        /// Send raw bytes. Returns false when the session is closed or the TX
        /// queue is saturated. TX echo into the terminal is handled here so
        /// the wire order and the echo order can never diverge.
        /// </summary>
        public bool Send(byte[] payload)
        {
            if (payload == null || payload.Length == 0) return false;
            SerialWorker worker = _worker;
            if (worker == null || !IsConnected) return false;

            if (!worker.EnqueueTx(payload)) return false;
            _txRate.Add(payload.Length);

            if (_echoTx)
            {
                TerminalChunk chunk = _buffer.Append(Direction.Tx, payload, payload.Length);
                FireChunks(chunk);
            }
            return true;
        }

        private bool _echoTx = true;

        public bool EchoTx
        {
            get { return _echoTx; }
            set { _echoTx = value; }
        }

        public void ClearTerminal()
        {
            _buffer.Clear();
        }

        // ------------------------------------------------------------------
        // R179 (C4): the XMODEM transfer surface
        // ------------------------------------------------------------------
        /// <summary>
        /// Route incoming bytes to an EXCLUSIVE raw tap (the XMODEM
        /// transfer — the terminal stops rendering while the tap owns the
        /// wire). Returns false when there is no live session to tap.
        /// </summary>
        public bool InstallRawTap(Action<byte[], int> tap)
        {
            if (tap == null) throw new ArgumentNullException("tap");
            SerialWorker worker = _worker;
            if (worker == null || !IsConnected) return false;
            worker.SetRawTap(tap);
            return true;
        }

        /// <summary>Stop tapping; the aggregator owns the RX again.</summary>
        public void RemoveRawTap()
        {
            SerialWorker worker = _worker;
            if (worker != null) worker.SetRawTap(null);
        }

        /// <summary>One Info line in the terminal (call from the UI
        /// thread, or marshal — the transfer completions marshal).</summary>
        public void Announce(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            TerminalChunk chunk = _buffer.AppendText(Direction.Info, text);
            FireChunks(chunk);
        }

        /// <summary>R281: one ENF wire line, from ANY thread (the UDP
        /// pump). Bounded: past 512 pending lines the oldest-looking
        /// arrivals drop and the drain names the count — a diagnostic
        /// feed must never stall the wire it watches.</summary>
        public void EnqueueWire(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            lock (_wireLock)
            {
                if (_wireQueue.Count >= 512)
                {
                    _wireDropped++;
                    return;
                }
                _wireQueue.Enqueue(line);
            }
        }

        private void DrainWire()
        {
            List<TerminalChunk> wireChunks = null;
            lock (_wireLock)
            {
                if (_wireQueue.Count > 0)
                {
                    wireChunks = new List<TerminalChunk>(_wireQueue.Count);
                    while (_wireQueue.Count > 0)
                    {
                        wireChunks.Add(_buffer.AppendText(Direction.Wire,
                            _wireQueue.Dequeue()));
                    }
                    if (_wireDropped > 0)
                    {
                        wireChunks.Add(_buffer.AppendText(Direction.Error,
                            "⚠ " + _wireDropped.ToString(
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " ENF wire line(s) dropped — the display could not keep up."));
                        _wireDropped = 0;
                    }
                }
            }
            if (wireChunks != null)
            {
                Action<IList<TerminalChunk>> handler = ChunksAppended;
                if (handler != null) handler(wireChunks);
            }
        }

        public void ResetCounters()
        {
            if (_worker != null) _worker.ResetCounters();
            _rxRate.Reset();
            _txRate.Reset();
        }

        // ------------------------------------------------------------------
        // Frame tick
        // ------------------------------------------------------------------
        private void OnTimerTick(object sender, EventArgs e)
        {
            // R281: the ENF wire lines print even with the serial link
            // CLOSED — the scope's UDP link is independent of the COM port.
            DrainWire();

            SerialWorker worker = _worker;
            if (worker == null)
            {
                FireStats();
                return;
            }

            // 1. Lifecycle events first, so the UI state matches the data.
            List<WorkerEvent> events = worker.DrainEvents();
            foreach (WorkerEvent evt in events)
            {
                switch (evt.Type)
                {
                    case WorkerEventType.Opened:
                        State = ConnectionState.Connected;
                        FireChunks(_buffer.AppendText(Direction.Info,
                            "— Connected to " + PortSummary + " —"));
                        Log.Info("Connected: " + PortSummary);
                        break;

                    case WorkerEventType.Closed:
                        _worker = null;
                        State = ConnectionState.Disconnected;
                        FireChunks(_buffer.AppendText(Direction.Info, "— Disconnected —"));
                        Log.Info("Disconnected: " + PortSummary);
                        break;

                    case WorkerEventType.Error:
                        _worker = null;
                        State = ConnectionState.Disconnected;
                        FireChunks(_buffer.AppendText(Direction.Error,
                            "— " + (evt.Error == null ? "Connection error" : evt.Error.ToString()) + " —"));
                        RaiseError(evt.Error);
                        Log.Warn("Connection error: " + (evt.Error == null ? "?" : evt.Error.ToString()));
                        break;
                }
            }

            // 2. Pull this frame's data.
            worker = _worker;
            if (worker != null)
            {
                RxBatch batch = _rx.Drain(MaxBytesPerFrame);
                if (batch.Dropped > 0)
                {
                    FireChunks(_buffer.AppendText(Direction.Error,
                        "⚠ " + batch.Dropped + " bytes dropped — the display could not keep up."));
                    Log.Warn("RX overflow: " + batch.Dropped + " bytes dropped.");
                }
                if (batch.Data != null && batch.Data.Length > 0)
                {
                    _rxRate.Add(batch.Data.Length);
                    FireChunks(_buffer.Append(Direction.Rx, batch.Data, batch.Data.Length));
                }
            }

            FireStats();
        }

        // ------------------------------------------------------------------
        private void FireChunks(TerminalChunk chunk)
        {
            if (chunk == null) return;
            var single = new List<TerminalChunk>(1) { chunk };
            Action<IList<TerminalChunk>> handler = ChunksAppended;
            if (handler != null) handler(single);
        }

        private void FireStats()
        {
            Action handler = StatsChanged;
            if (handler != null) handler();
        }

        private void RaiseError(UserError error)
        {
            Action<UserError> handler = ErrorRaised;
            if (handler != null)
            {
                handler(error ?? new UserError("Error", "Unknown connection error."));
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            SerialWorker worker = _worker;
            _worker = null;
            if (worker != null)
            {
                worker.Stop(500);
            }
        }
    }
}
