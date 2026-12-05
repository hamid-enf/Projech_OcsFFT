using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Power;

namespace Enf.OcsFFT.App.Services
{
    public sealed class PowerLiveStreamSnapshotEventArgs : EventArgs
    {
        public readonly PowerStreamSnapshot Snapshot;
        public PowerLiveStreamSnapshotEventArgs(PowerStreamSnapshot snapshot) { Snapshot = snapshot; }
    }

    /// <summary>
    /// One caller-owned raw block, delivered synchronously on the live worker.
    /// Subscribers must process/copy it before returning and must not touch WPF controls.
    /// </summary>
    public sealed class PowerLiveStreamBlockEventArgs : EventArgs
    {
        public readonly PlanarLiveReadBlock Block;
        public PowerLiveStreamBlockEventArgs(PlanarLiveReadBlock block) { Block = block; }
    }

    public sealed class PowerLiveStreamEndedEventArgs : EventArgs
    {
        public readonly PlanarLiveReadStatus? ReadStatus;
        public readonly string Message;
        public readonly bool Cancelled;

        public PowerLiveStreamEndedEventArgs(PlanarLiveReadStatus? readStatus, string message, bool cancelled)
        {
            ReadStatus = readStatus;
            Message = message ?? string.Empty;
            Cancelled = cancelled;
        }
    }

    /// <summary>
    /// Explicitly-started, bounded-rate worker for the Aetherion live scalar
    /// MVP. It owns one independent read cursor only; it never owns or stops
    /// Scope's session, store, device, or acquisition lifecycle.
    /// </summary>
    public sealed class PowerLiveStreamRunner : IDisposable
    {
        private const int MaxSamplesPerRead = 65536;
        private const int IdleWaitMilliseconds = 8;
        private const int PublishIntervalMilliseconds = 100;

        private readonly PlanarLiveReadOnlyTap _tap;
        private PowerStreamProcessor _processor;
        private readonly CancellationTokenSource _cancel = new CancellationTokenSource();
        private Task _worker;
        private int _started;
        private int _disposed;

        public event EventHandler<PowerLiveStreamSnapshotEventArgs> SnapshotAvailable;
        public event EventHandler<PowerLiveStreamBlockEventArgs> BlockAvailable;
        public event EventHandler<PowerLiveStreamEndedEventArgs> Ended;

        public long RunId { get { return _tap.RunId; } }

        public PowerLiveStreamRunner(PlanarLiveReadOnlyTap tap)
        {
            if (tap == null) throw new ArgumentNullException("tap");
            if (tap.IsRetired) throw new ObjectDisposedException("PlanarLiveReadOnlyTap");
            _tap = tap;
            _processor = null;
        }

        public PowerLiveStreamRunner(PlanarLiveReadOnlyTap tap,
            PowerStreamConfiguration configuration) : this(tap)
        {
            if (configuration == null) throw new ArgumentNullException("configuration");
            _processor = new PowerStreamProcessor(configuration);
        }

        public void Start()
        {
            if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException("PowerLiveStreamRunner");
            if (Interlocked.Exchange(ref _started, 1) != 0)
                throw new InvalidOperationException("The live power reader can only be started once.");
            _worker = Task.Run((Action)Pump);
        }

        public void Stop()
        {
            if (Volatile.Read(ref _disposed) == 0 && !_cancel.IsCancellationRequested)
                _cancel.Cancel();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            if (!_cancel.IsCancellationRequested) _cancel.Cancel();
            // Never block the UI thread waiting for a store copy to finish.
            Task worker = _worker;
            if (worker == null) _cancel.Dispose();
            else if (worker.IsCompleted) _cancel.Dispose();
            else worker.ContinueWith(delegate(Task ignored) { _cancel.Dispose(); },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        private void Pump()
        {
            PlanarLiveReadStatus? terminalStatus = null;
            string terminalMessage = "Live processing stopped.";
            bool cancelled = false;
            try
            {
                using (PlanarLiveReadOnlyReader reader = _tap.CreateReader())
                {
                    var clock = Stopwatch.StartNew();
                    long lastPublishedAt = -PublishIntervalMilliseconds;
                    while (!_cancel.IsCancellationRequested)
                    {
                        PlanarLiveReadBlock block;
                        PlanarLiveReadStatus status = reader.TryRead(MaxSamplesPerRead, out block);
                        if (status == PlanarLiveReadStatus.Data || status == PlanarLiveReadStatus.NoData)
                        {
                            if (block != null && (block.SampleCount > 0 || block.SkippedSamples > 0
                                || block.SkippedGapEvents > 0 || block.Overflowed || block.GapAfter))
                            {
                                PowerStreamSnapshot snapshot = _processor == null
                                    ? null : _processor.Process(block);
                                RaiseBlock(block);
                                if (snapshot != null)
                                {
                                    bool urgent = snapshot.SegmentBoundary || snapshot.GapDetected
                                        || snapshot.Status != PowerStreamBlockStatus.Data;
                                    if (snapshot.Status != PowerStreamBlockStatus.NoData
                                        && (urgent || clock.ElapsedMilliseconds - lastPublishedAt >= PublishIntervalMilliseconds))
                                    {
                                        lastPublishedAt = clock.ElapsedMilliseconds;
                                        RaiseSnapshot(snapshot);
                                    }
                                    if (snapshot.Status != PowerStreamBlockStatus.Data
                                        && snapshot.Status != PowerStreamBlockStatus.NoData)
                                    {
                                        terminalMessage = MessageFor(snapshot.Status);
                                        break;
                                    }
                                }
                            }

                            if (status == PlanarLiveReadStatus.NoData)
                                _cancel.Token.WaitHandle.WaitOne(IdleWaitMilliseconds);
                            continue;
                        }

                        terminalStatus = status;
                        terminalMessage = status == PlanarLiveReadStatus.ConfigurationChanged
                            ? "Scope configuration/calibration changed. Restart live processing for the new epoch."
                            : status == PlanarLiveReadStatus.StoreFaulted
                                ? "Scope planar store faulted; live processing stopped."
                                : "Scope run ended; live processing stopped.";
                        break;
                    }
                }
                cancelled = _cancel.IsCancellationRequested;
                if (cancelled) terminalMessage = "Live processing stopped by the operator; Scope acquisition was not stopped.";
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                terminalMessage = "Live processing stopped by the operator; Scope acquisition was not stopped.";
            }
            catch (Exception ex)
            {
                terminalMessage = "Live processing failed safely: " + ex.Message;
            }
            finally
            {
                RaiseEnded(new PowerLiveStreamEndedEventArgs(terminalStatus, terminalMessage, cancelled));
            }
        }

        private static string MessageFor(PowerStreamBlockStatus status)
        {
            switch (status)
            {
                case PowerStreamBlockStatus.ChannelNotInRun:
                    return "Live processing stopped — selected Scope channel is not present in this planar run.";
                case PowerStreamBlockStatus.InvalidHardwareMap:
                    return "Live processing stopped — a selected Scope channel has an invalid hardware map.";
                case PowerStreamBlockStatus.InvalidSample:
                    return "Live processing stopped — a non-finite or invalid sample index/rate was refused.";
                case PowerStreamBlockStatus.NumericRangeExceeded:
                    return "Live processing stopped — numeric accumulation exceeded the supported range.";
                default:
                    return "Live processing stopped — " + status + ".";
            }
        }

        private void RaiseBlock(PlanarLiveReadBlock block)
        {
            EventHandler<PowerLiveStreamBlockEventArgs> handler = BlockAvailable;
            if (handler == null) return;
            try { handler(this, new PowerLiveStreamBlockEventArgs(block)); }
            catch (Exception ex) { Trace.TraceError("Aetherion live block observer failed: " + ex.Message); }
        }

        private void RaiseSnapshot(PowerStreamSnapshot snapshot)
        {
            EventHandler<PowerLiveStreamSnapshotEventArgs> handler = SnapshotAvailable;
            if (handler == null) return;
            try { handler(this, new PowerLiveStreamSnapshotEventArgs(snapshot)); }
            catch (Exception ex) { Trace.TraceError("Aetherion snapshot observer failed: " + ex.Message); }
        }

        private void RaiseEnded(PowerLiveStreamEndedEventArgs args)
        {
            EventHandler<PowerLiveStreamEndedEventArgs> handler = Ended;
            if (handler == null) return;
            try { handler(this, args); }
            catch (Exception ex) { Trace.TraceError("Aetherion end observer failed: " + ex.Message); }
        }
    }
}
