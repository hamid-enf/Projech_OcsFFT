// =====================================================================
// ENF OcsFFT — App / Services / SerialWorker.cs
// ---------------------------------------------------------------------------
// The serial reader/writer thread. Ported from
// serial_console/core/serial_worker.py.
//
// Threading model (identical to the Python original):
//   * One background thread owns the transport for the whole session.
//   * Received bytes go into an RxAggregator; the UI pulls them per frame.
//   * Outgoing frames go through a bounded queue; the UI never touches the
//     port, so a stalled device can never block the event loop.
//   * Lifecycle notifications are posted as WorkerEvent objects onto a
//     concurrent queue which the UI drains on the same timer tick. Nothing
//     is delivered by direct cross-thread callback, so there is no
//     re-entrancy hazard.
//   * Exactly one CLOSED event: whether the thread exits first (fault) or
//     Stop() runs first (user action), an Interlocked flag decides who
//     posts it.
// =====================================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Services
{
    public enum WorkerEventType
    {
        Opened,
        Closed,
        Error
    }

    public sealed class WorkerEvent
    {
        public WorkerEventType Type;
        public UserError Error;
        public DateTime TimestampUtc = DateTime.UtcNow;
    }

    public sealed class SerialWorker : IDisposable
    {
        /// <summary>Largest single read; keeps latency low while avoiding syscall storms.</summary>
        public const int ReadChunkBytes = 65536;

        /// <summary>Maximum number of queued TX frames before the sender is told to back off.</summary>
        public const int TxQueueLimit = 2048;

        private readonly ITransport _transport;
        private readonly RxAggregator _aggregator;
        private readonly ConcurrentQueue<WorkerEvent> _events = new ConcurrentQueue<WorkerEvent>();
        private readonly object _txLock = new object();
        private readonly Queue<byte[]> _tx = new Queue<byte[]>();

        private Thread _thread;
        private volatile bool _stop;
        private int _sessionActive;
        private long _txBytes;

        public SerialWorker(ITransport transport, RxAggregator aggregator)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            _transport = transport;
            _aggregator = aggregator ?? new RxAggregator();
        }

        /// <summary>Port name used in error messages.</summary>
        public string PortName { get; set; }

        public RxAggregator Aggregator
        {
            get { return _aggregator; }
        }

        public ITransport Transport
        {
            get { return _transport; }
        }

        public bool IsRunning
        {
            get { return _thread != null && _thread.IsAlive; }
        }

        public long TxBytes
        {
            get { return Interlocked.Read(ref _txBytes); }
        }

        public long RxBytes
        {
            get { return _aggregator.TotalReceived; }
        }

        public int PendingTx
        {
            get { lock (_txLock) { return _tx.Count; } }
        }

        public void ResetCounters()
        {
            Interlocked.Exchange(ref _txBytes, 0);
            _aggregator.ResetCounters();
        }

        // ------------------------------------------------------------------
        // Lifecycle
        // ------------------------------------------------------------------
        public void Start()
        {
            if (_thread != null)
            {
                throw new InvalidOperationException("Worker already started.");
            }
            _stop = false;
            _thread = new Thread(Run)
            {
                IsBackground = true,
                Name = "OcsFFT.SerialWorker",
                Priority = ThreadPriority.AboveNormal
            };
            _thread.Start();
        }

        /// <summary>
        /// Ask the loop to end and wait for it. Never blocks longer than the
        /// read timeout plus a small margin (the loop checks the stop flag at
        /// least every few milliseconds).
        /// </summary>
        public void Stop(int joinTimeoutMs = 2000)
        {
            _stop = true;
            Thread thread = _thread;
            if (thread != null && thread.IsAlive && !thread.Join(joinTimeoutMs))
            {
                Log.Warn("Serial worker did not stop within " + joinTimeoutMs + " ms; abandoning thread.");
            }
        }

        // ------------------------------------------------------------------
        // Data path
        // ------------------------------------------------------------------
        /// <summary>
        /// R179 (C4): an EXCLUSIVE raw RX tap. While set, incoming bytes go
        /// to the tap INSTEAD of the aggregator — a binary transfer (the
        /// XMODEM engine) owns the wire: the terminal stays clean and the
        /// bytes stay exact. Cleared by passing null. Called once per read
        /// from the loop thread — the tap must never block.
        /// </summary>
        public void SetRawTap(Action<byte[], int> tap)
        {
            _rawTap = tap;
        }

        private volatile Action<byte[], int> _rawTap;

        /// <summary>
        /// Queue a frame for transmission. Returns false when the queue is
        /// full (back-pressure) or the session has ended.
        /// </summary>
        public bool EnqueueTx(byte[] frame)
        {
            if (frame == null || frame.Length == 0) return false;
            if (_stop || _sessionActive == 0) return false;

            lock (_txLock)
            {
                if (_tx.Count >= TxQueueLimit) return false;
                _tx.Enqueue(frame);
            }
            Interlocked.Add(ref _txBytes, frame.Length);
            return true;
        }

        /// <summary>Drain pending lifecycle events (called from the UI thread).</summary>
        public List<WorkerEvent> DrainEvents()
        {
            var drained = new List<WorkerEvent>();
            WorkerEvent evt;
            while (_events.TryDequeue(out evt))
            {
                drained.Add(evt);
            }
            return drained;
        }

        // ------------------------------------------------------------------
        // The loop
        // ------------------------------------------------------------------
        private void Run()
        {
            UserError openError = null;
            try
            {
                _transport.Open();
            }
            catch (Exception ex)
            {
                openError = ErrorMapper.MapOpenError(ex, PortName);
            }

            if (openError != null)
            {
                PostEvent(new WorkerEvent { Type = WorkerEventType.Error, Error = openError });
                EndSession();
                DisposeTransport();
                return;
            }

            PostEvent(new WorkerEvent { Type = WorkerEventType.Opened });
            Interlocked.Exchange(ref _sessionActive, 1);

            var buffer = new byte[ReadChunkBytes];
            while (!_stop)
            {
                try
                {
                    // TX first: a click must not wait behind a long read batch.
                    DrainOneTxLocked();

                    int available = _transport.BytesAvailable;
                    if (available > 0)
                    {
                        int count = available < buffer.Length ? available : buffer.Length;
                        int read = _transport.Read(buffer, 0, count);
                        if (read > 0)
                        {
                            // R179 (C4): an installed raw tap owns the RX
                            // (the XMODEM transfer) — the aggregator only
                            // sees the bytes when nobody is tapping
                            Action<byte[], int> tap = _rawTap;
                            if (tap != null)
                            {
                                tap(buffer, read);
                            }
                            else
                            {
                                _aggregator.Push(buffer, read);
                            }
                        }
                    }
                    else if (PendingTx == 0)
                    {
                        // Idle: a short sleep keeps the loop responsive to stop
                        // requests while adding at most ~2 ms of latency.
                        Thread.Sleep(2);
                    }
                }
                catch (Exception ex)
                {
                    // Read and write failures are fatal for the session.
                    UserError error = IsWriteException(ex)
                        ? ErrorMapper.MapWriteError(ex, PortName)
                        : ErrorMapper.MapReadError(ex, PortName);
                    PostEvent(new WorkerEvent { Type = WorkerEventType.Error, Error = error });
                    break;
                }
            }

            EndSession();
            DisposeTransport();
        }

        private void DrainOneTxLocked()
        {
            byte[] frame;
            lock (_txLock)
            {
                if (_tx.Count == 0) return;
                frame = _tx.Dequeue();
            }
            // Written outside the lock: a stalled flow-controlled device must
            // not block the UI from queueing more frames.
            _transport.Write(frame, 0, frame.Length);
        }

        private static bool IsWriteException(Exception ex)
        {
            return ex is System.TimeoutException;
        }

        private void EndSession()
        {
            if (Interlocked.Exchange(ref _sessionActive, 0) == 1)
            {
                PostEvent(new WorkerEvent { Type = WorkerEventType.Closed });
            }
        }

        private void DisposeTransport()
        {
            try
            {
                _transport.Dispose();
            }
            catch (Exception ex)
            {
                Log.Warn("Transport dispose failed: " + ex.Message);
            }
        }

        private void PostEvent(WorkerEvent evt)
        {
            _events.Enqueue(evt);
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
