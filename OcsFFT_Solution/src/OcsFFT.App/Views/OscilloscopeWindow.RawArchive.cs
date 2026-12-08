using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        private ScopeRawArchive _runRawArchive;

        // An archive is an explicit per-run opt-in, never an implicit attempt
        // to fill an unknown disk. Arm before START, just like Scope's taps:
        // START can deliver its first ENFS packets before it returns.
        private ScopeRawArchive ArmRawArchive(EnfDevice board,
            IList<DeviceChannel> channels, int bits, double rate, byte transfer)
        {
            if (RawArchiveEnable == null || RawArchiveEnable.IsChecked != true) return null;
            if (transfer != EnfProtocol.TmRaw)
                throw new InvalidOperationException("Exact ADC archive requires RAW transfer; MINMAX/AVG/SKIP cannot reconstruct original ADC codes.");
            string root = RawArchiveDirectory == null ? "" : RawArchiveDirectory.Text.Trim();
            if (root.Length == 0 || !Directory.Exists(root))
                throw new InvalidOperationException("Select an existing RAW archive directory before Run. No samples were recorded.");
            string dir = Path.Combine(root, "scope-raw-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff", CultureInfo.InvariantCulture)
                + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return new ScopeRawArchive(this, board, channels, bits, rate, dir);
        }

        // Only called from the background device teardown, AFTER the device
        // STOP attempt. Do not confuse a clean FILE seal with the physical
        // tail: EnfDevice still retires its SID at STOP without an end marker
        // proving that all outstanding ENFS packets reached this observer.
        private sealed class ScopeRawArchive
        {
            private readonly OscilloscopeWindow _scope;
            private readonly EnfDevice _board;
            private readonly RawAdcCapturePump[] _pumps;
            private readonly string[] _channels;
            private readonly string[] _paths;
            private readonly int _bits;
            private readonly double _rate;
            private readonly int _receiveErrorsAtArm;
            private readonly object _gate = new object();
            private readonly EventHandler<EnfRawAdcEventArgs> _onFrame;
            private readonly Action<string> _onIntegrityFault;
            private int _inFlight;
            private bool _closing;
            private long _failedSamples;
            private long _observedFrames;
            private int _stopRequested;
            private string _firstFailure;
            public readonly string DirectoryPath;

            public ScopeRawArchive(OscilloscopeWindow scope, EnfDevice board,
                IList<DeviceChannel> channels, int bits, double rate, string directory)
            {
                _scope = scope;
                _board = board;
                _bits = bits;
                _rate = rate;
                _receiveErrorsAtArm = board.DatagramReceiveErrors;
                DirectoryPath = directory;
                _channels = new string[channels.Count];
                _paths = new string[channels.Count];
                _pumps = new RawAdcCapturePump[channels.Count];
                try
                {
                    for (int i = 0; i < channels.Count; i++)
                    {
                        _channels[i] = channels[i].Id;
                        _paths[i] = Path.Combine(directory, "channel-" + (i + 1).ToString(CultureInfo.InvariantCulture) + ".enfraw");
                        var journal = new RawAdcJournal(_paths[i], _channels[i], bits,
                            bits == 8 ? 8 : 16, rate);
                        try { _pumps[i] = new RawAdcCapturePump(journal); }
                        catch { journal.Dispose(); throw; }
                    }
                    _onFrame = OnRawFrame;
                    // The established loss-policy text: wire gaps are shown,
                    // never budgeted. A wire-loss notice marks the archive
                    // INCOMPLETE (the GapLedger and the close-time verdict
                    // both say so) and the archive CONTINUES — stopping the
                    // acquisition over it closed live runs on his bench
                    // (2026-12-08). Stop-worthy classes (capacity stop,
                    // index exhaustion, writer faults) still call Fail.
                    _onIntegrityFault = delegate(string reason)
                    {
                        if (OscilloscopeWindow.IsWireLossNotice(reason)) NoteDegraded(reason);
                        else Fail(reason, 0);
                    };
                    board.RawAdcAvailable += _onFrame;
                    board.RunIntegrityFaultObserved += _onIntegrityFault;
                }
                catch
                {
                    if (_onFrame != null) board.RawAdcAvailable -= _onFrame;
                    if (_onIntegrityFault != null) board.RunIntegrityFaultObserved -= _onIntegrityFault;
                    foreach (RawAdcCapturePump pump in _pumps)
                        if (pump != null) pump.Dispose();
                    throw;
                }
            }

            private static long AddCount(long old, int count)
            {
                return old > long.MaxValue - count ? long.MaxValue : old + count;
            }

            // Wire loss is RECORDED, not hidden and not fatal to the run:
            // the archive verdict at CloseAndReport already flips to
            // INCOMPLETE on index gaps / replay failures / finals mismatch.
            private void NoteDegraded(string reason)
            {
                lock (_gate)
                {
                    if (_firstFailure == null) _firstFailure = reason;
                }
                Enf.OcsFFT.Core.Log.Warn(
                    "RAW ADC archive: wire loss notice kept; archive CONTINUES with gaps marked. "
                    + reason);
            }

            private void Fail(string reason, int missing)
            {
                lock (_gate)
                {
                    if (_firstFailure == null) _firstFailure = reason;
                    _failedSamples = AddCount(_failedSamples, missing);
                }
                // Dispatch only once; never call Stop or write a log inside
                // the receiver callback. It can fail during START's replay;
                // the identity guard then applies after publication.
                if (Interlocked.Exchange(ref _stopRequested, 1) == 0)
                    _scope.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (object.ReferenceEquals(_scope._runRawArchive, this) && _scope._running)
                            _scope.Stop("RAW ADC archive incomplete (" + reason + "); acquisition stopped. Check archive log.");
                    }));
            }

            private void OnRawFrame(object sender, EnfRawAdcEventArgs frame)
            {
                lock (_gate)
                {
                    if (_closing)
                    {
                        _failedSamples = AddCount(_failedSamples,
                            frame.Codes != null && frame.Codes.Length > 0 && frame.Codes[0] != null
                                ? frame.Codes[0].Length : 0);
                        if (_firstFailure == null) _firstFailure = "late frame after STOP handoff";
                        return;
                    }
                    _inFlight++;
                }
                try
                {
                    int n = frame.Codes != null && frame.Codes.Length > 0 && frame.Codes[0] != null
                        ? frame.Codes[0].Length : 0;
                    if (frame.ResolutionBits != _bits || frame.CodeBits != (_bits == 8 ? 8 : 16)
                        || frame.SampleRateHz != _rate || frame.Channels == null
                        || frame.Codes == null || frame.Channels.Length != _pumps.Length
                        || frame.Codes.Length != _pumps.Length)
                    {
                        Fail("wire width, rate or channel count changed", n);
                        return;
                    }
                    for (int i = 0; i < _pumps.Length; i++)
                    {
                        if (frame.Channels[i] == null || frame.Channels[i].Id != _channels[i]
                            || frame.Codes[i] == null || frame.Codes[i].Length != n || n == 0)
                        {
                            Fail("RAW channel grid changed", n);
                            return;
                        }
                    }
                    lock (_gate) _observedFrames++;
                    for (int i = 0; i < _pumps.Length; i++)
                    {
                        if (!_pumps[i].TryEnqueue(frame.FirstSampleIndex,
                            frame.SampleIndexEstimated, frame.Codes[i], 0, n))
                            Fail("archive writer queue full or faulted: " + _channels[i], n);
                    }
                }
                catch (Exception ex)
                {
                    Fail("archive callback: " + ex.GetType().Name, 0);
                }
                finally
                {
                    lock (_gate)
                    {
                        _inFlight--;
                        Monitor.PulseAll(_gate);
                    }
                }
            }

            // A failed START still owns this subscription. Detach and close
            // the writer on a background worker; the path is a partial run,
            // never an unattended task on the UI's START-failure stack.
            public void AbortStart()
            {
                _board.RunIntegrityFaultObserved -= _onIntegrityFault;
                _board.RawAdcAvailable -= _onFrame;
                System.Threading.Tasks.Task.Run(delegate { CloseAndReport(false, false); });
            }

            public void CloseAndReport(bool stopConfirmed, bool tailMarkerObserved)
            {
                _board.RunIntegrityFaultObserved -= _onIntegrityFault;
                _board.RawAdcAvailable -= _onFrame;
                lock (_gate)
                {
                    _closing = true;
                    while (_inFlight != 0) Monitor.Wait(_gate);
                }
                long refused = 0, accepted = 0, written = 0, gapBoundaries = 0;
                long peakQueuedPerChannel = 0;
                bool allFiles = true, sameChannelCounts = true, estimatedIndex = false;
                long perChannel = -1, firstIndex = -1;
                for (int i = 0; i < _pumps.Length; i++)
                {
                    RawAdcCapturePump pump = _pumps[i];
                    bool finished = false;
                    try { finished = pump.Complete(Timeout.Infinite); }
                    catch (Exception ex) { Fail("writer completion: " + ex.GetType().Name, 0); }
                    accepted += pump.AcceptedSamples;
                    written += pump.WrittenSamples;
                    refused += pump.RefusedSamples;
                    if (pump.PeakQueuedSamples > peakQueuedPerChannel)
                        peakQueuedPerChannel = pump.PeakQueuedSamples;
                    allFiles &= finished;
                    if (finished)
                    {
                        try
                        {
                            RawAdcInspection file = RawAdcJournal.Inspect(_paths[i], null);
                            allFiles &= file.Sealed && file.Samples == pump.WrittenSamples
                                && file.Channel == _channels[i] && file.ResolutionBits == _bits
                                && file.CodeBits == (_bits == 8 ? 8 : 16)
                                && file.SampleRateHz == _rate;
                            if (perChannel < 0) { perChannel = file.Samples; firstIndex = file.FirstIndex; }
                            else sameChannelCounts &= file.Samples == perChannel && file.FirstIndex == firstIndex;
                            estimatedIndex |= file.IndexEstimated;
                            gapBoundaries += file.IndexGaps;
                        }
                        catch (Exception ex)
                        {
                            allFiles = false;
                            Fail("archive readback: " + ex.GetType().Name, 0);
                        }
                    }
                }
                string failure;
                long failed;
                long frames;
                lock (_gate)
                {
                    failure = _firstFailure;
                    failed = _failedSamples;
                    frames = _observedFrames;
                }
                EnfSessionFinals finals = _board.LastFinals;
                EnfEndOfSession eos = _board.LastEndOfSession;
                int rxErrors = _board.DatagramReceiveErrors - _receiveErrorsAtArm;
                if (rxErrors < 0) rxErrors = int.MaxValue; // saturated/reset counter: unknown, not zero
                // Versioned wide STOP + same-packet EOS counters, where
                // available. Legacy boards retain the explicitly weaker
                // u32 comparison; never let one wide marker corroborate
                // a different-width STOP or silently truncate a wrap.
                bool comparable = finals.Valid && perChannel >= 0
                    && (finals.WideValid
                        ? finals.Produced64 <= long.MaxValue
                          && finals.Sent64 <= long.MaxValue
                          && finals.Dropped64 <= finals.Produced64
                          && finals.Sent64 == finals.Produced64 - finals.Dropped64
                        : perChannel < (1L << 32)
                          && finals.Produced >= finals.Dropped
                          && finals.Sent == finals.Produced - finals.Dropped);
                bool countMatches = comparable && sameChannelCounts
                    && (finals.WideValid ? (ulong)perChannel == finals.Sent64
                        : perChannel == finals.Sent)
                    && perChannel == _board.SamplesEmitted
                    && (perChannel == 0 ? firstIndex == -1 : firstIndex == 0);
                bool eosMatches = tailMarkerObserved && eos != null && finals.Valid
                    && eos.Produced == finals.Produced && eos.Sent == finals.Sent
                    && eos.WideValid == finals.WideValid
                    && (!finals.WideValid || (eos.Produced64 == finals.Produced64
                        && eos.Sent64 == finals.Sent64
                        && eos.Dropped64 == finals.Dropped64
                        && eos.DmaOverruns64 == finals.DmaOverruns64));
                bool anomalies = failure != null || failed != 0 || refused != 0
                    || gapBoundaries != 0 || estimatedIndex || !allFiles || !stopConfirmed
                    || !tailMarkerObserved || !eosMatches || !countMatches
                    || (eos != null && eos.CapacityStopped)
                    || _board.DseqGaps != 0 || _board.DseqGapsSaturated
                    // A late duplicate after byte-exact replay is harmless;
                    // actual missing data still trip the dseq/index/file laws.
                    || _board.AmbiguousSequenceDatagrams != 0 || _board.WireGapSamples != 0
                    || _board.WireAxisEstimated || _board.MalformedDatagrams != 0
                    || _board.UnpositionableAxisFrames != 0 || _board.OverflowEvents != 0
                    || _board.StartupUnbufferedDatagrams != 0 || _board.ReplayFailures != 0
                    || (finals.WideValid ? finals.Dropped64 != 0 : finals.Dropped != 0)
                    || rxErrors != 0 || _receiveErrorsAtArm == int.MaxValue;
                string result = "RAW ADC archive — " + (anomalies
                    ? "INCOMPLETE / INTEGRITY NOT VERIFIED"
                    : "file prefix + EOS/STOP counts agree; PHYSICAL TAIL STILL UNPROVEN")
                    + ": " + DirectoryPath + "; frames=" + frames.ToString(CultureInfo.InvariantCulture)
                    + " accepted-all-ch=" + accepted.ToString(CultureInfo.InvariantCulture)
                    + " written-all-ch=" + written.ToString(CultureInfo.InvariantCulture)
                    + " refused-all-ch=" + refused.ToString(CultureInfo.InvariantCulture)
                    + " callback-unaccepted(at least)=" + failed.ToString(CultureInfo.InvariantCulture)
                    + " index-gap-boundaries=" + gapBoundaries.ToString(CultureInfo.InvariantCulture)
                    + " wire-dseq-gaps=" + _board.DseqGaps.ToString(CultureInfo.InvariantCulture)
                    + " late/duplicate-packets=" + _board.OutOfOrderDatagrams.ToString(CultureInfo.InvariantCulture)
                    + "/" + _board.DuplicateDatagrams.ToString(CultureInfo.InvariantCulture)
                    + " stream-replay-requests/recovered/failures="
                    + _board.ReplayRequests.ToString(CultureInfo.InvariantCulture) + "/"
                    + _board.RecoveredUdpDatagrams.ToString(CultureInfo.InvariantCulture) + "/"
                    + _board.ReplayFailures.ToString(CultureInfo.InvariantCulture)
                    + " stop-ACK=" + stopConfirmed + " eos-observed=" + tailMarkerObserved
                    + " board-capacity-stop=" + (eos != null && eos.CapacityStopped)
                    + " eos-vs-stop=" + eosMatches
                    + " board-SENT-vs-file-" + (finals.WideValid ? "u64=" : "u32=")
                    + (comparable ? (countMatches ? "match" : "MISMATCH") : "unknown")
                    + " per-channel=" + perChannel.ToString(CultureInfo.InvariantCulture)
                    + " board-finals-valid=" + finals.Valid
                    + " board-produced/sent/dropped-u32="
                    + finals.Produced.ToString(CultureInfo.InvariantCulture) + "/"
                    + finals.Sent.ToString(CultureInfo.InvariantCulture) + "/"
                    + finals.Dropped.ToString(CultureInfo.InvariantCulture)
                    + " board-finals-wide=" + finals.WideValid
                    + (finals.WideValid ? " board-produced/sent/dropped/dma-u64="
                        + finals.Produced64.ToString(CultureInfo.InvariantCulture) + "/"
                        + finals.Sent64.ToString(CultureInfo.InvariantCulture) + "/"
                        + finals.Dropped64.ToString(CultureInfo.InvariantCulture) + "/"
                        + finals.DmaOverruns64.ToString(CultureInfo.InvariantCulture) : "")
                    + " udp-buffer-B=" + _board.ReceiveBufferBytes.ToString(CultureInfo.InvariantCulture)
                    + " stream-receive-errors-this-run="
                    + (_receiveErrorsAtArm == int.MaxValue ? "unknown (saturated)"
                        : rxErrors.ToString(CultureInfo.InvariantCulture))
                    + " peak-writer-queued/ch=" + peakQueuedPerChannel.ToString(CultureInfo.InvariantCulture)
                    + " first-index=" + firstIndex.ToString(CultureInfo.InvariantCulture)
                    + " index-estimated=" + estimatedIndex + " verified-files=" + allFiles
                    + (failure != null ? " reason=" + failure : "")
                    + (finals.WideValid && eosMatches
                        ? ". Wide counters exclude a hidden u32 wrap, not unobserved physical conversions; ENF packet replay can recover only packets still in the firmware cache."
                        : ". Legacy u32 counts cannot exclude a wrap; neither format proves every physical conversion or arbitrary stream recovery.");
                if (anomalies) Enf.OcsFFT.Core.Log.Warn(result);
                else Enf.OcsFFT.Core.Log.Info(result);
                _scope.Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_scope._running && _scope.RawArchiveStatus != null)
                        _scope.RawArchiveStatus.Text = result; // a new Run owns its own status
                }));
            }
        }
    }
}
