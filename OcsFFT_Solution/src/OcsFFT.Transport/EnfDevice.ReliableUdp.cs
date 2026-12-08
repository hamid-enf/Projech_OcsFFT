// Bounded, opt-in, byte-exact RAW ENFS packet replay over the selected stream.
// The receive plane never waits for a serial command: a worker requests
// missing dseqs while later packets wait in a bounded FIFO. Failure is
// explicit; a cache miss or sustained outrun is not a complete acquisition.
// UdpReplayPolicy keeps its historical name for source compatibility.
using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Devices;

namespace Enf.OcsFFT.Transport
{
    /// <summary>RAW ENF packet replay policy for the next START. Auto preserves the
    /// archive's required replay and requests best-effort replay for planar
    /// subscribers. It is not a guarantee of a lossless acquisition.</summary>
    public enum UdpReplayPolicy { Auto, Disabled, BestEffort, Required }

    public sealed partial class EnfDevice
    {
        private UdpReplayPolicy _udpReplayPolicy = UdpReplayPolicy.Auto;
        private string _replaySetupStatus = "not-started";
        /// <summary>May only be changed while no START/STOP is in progress.</summary>
        public UdpReplayPolicy ReplayPolicy
        {
            get { lock (_gate) return _udpReplayPolicy; }
            set
            {
                if (!Enum.IsDefined(typeof(UdpReplayPolicy), value)) throw new ArgumentOutOfRangeException("value");
                lock (_gate)
                {
                    if (_starting || _stopping || _state == DeviceState.Streaming)
                        throw new InvalidOperationException("Replay policy cannot change during an acquisition.");
                    _udpReplayPolicy = value;
                }
            }
        }
        /// <summary>Negotiation outcome for the most recent START attempt;
        /// enabled does not mean replay succeeded or the run is complete.</summary>
        public string ReplaySetupStatus { get { lock (_gate) return _replaySetupStatus; } }

        private sealed class HeldUdp
        {
            public byte[] Bytes;
            public bool Counted; // START shadow queue already counted its arrivals
        }

        private readonly object _repairGate = new object();
        private readonly Dictionary<uint, HeldUdp> _repairPending = new Dictionary<uint, HeldUdp>();
        private long _repairPendingBytes;
        private volatile bool _repairActive;
        private bool _repairWorkerRunning, _repairTerminal, _repairHole;
        private volatile byte _repairSid;
        private uint _repairNext;
        // Session-only feed witness: SID-0 control responses run concurrently
        // with repairs and may replace the parser's LastAccepted afterwards.
        private bool _lastOrderedFeedAccepted;
        private byte _lastOrderedFeedSid;
        private uint _lastOrderedFeedDseq;
        private int _repairGeneration;
        private int _repairRequests, _repairedPackets, _repairFailures, _repairPendingHighWater;
        private uint _repairSpanHighWater;
        // R700: the highest dseq this session has actually SEEN. Replay
        // abandonment could say `next` (where the hole is) and `spanHigh`
        // (how far ahead the farthest packet ever was), but not where the
        // stream had got to by then. On 2026-12-05 that gap forced me to
        // subtract an INGRESS counter from a dseq -- two different things --
        // and I concluded a 12,634-packet lag that the span figure flatly
        // contradicted. The number was never in the log. Now it is.
        private uint _repairHighestSeen;
        private string _repairFailureDetail = "none";
        // Per-current-hole timing, protected by _repairGate. These are
        // observations on the host, not board cache age or network timestamps.
        private bool _repairDiagValid;
        private uint _repairDiagNext;
        private long _repairDiagDetectedTicks, _repairDiagFirstCommandTicks, _repairDiagLastCommandTicks;
        private int _repairDiagFirstPending;
        public int ReplayRequests { get { lock (_repairGate) return _repairRequests; } }
        /// <summary>Largest held datagram count observed in this run.</summary>
        public int ReplayPendingHighWater { get { lock (_repairGate) return _repairPendingHighWater; } }
        /// <summary>Bytes currently held by the reorder window.</summary>
        public long ReplayPendingBytes { get { lock (_repairGate) return _repairPendingBytes; } }
        /// <summary>Maximum forward dseq distance observed before recovery or abandonment.</summary>
        public uint ReplaySpanHighWater { get { lock (_repairGate) return _repairSpanHighWater; } }
        /// <summary>R700: the highest session dseq seen since StartOrderedRecovery.
        /// Recorded so an abandonment can report how far the stream had really
        /// advanced, instead of leaving the reader to infer it from an ingress
        /// counter that also counts replay replies.</summary>
        public uint ReplayHighestSeenDseq { get { lock (_repairGate) return _repairHighestSeen; } }
        /// <summary>First recovery failure and its last observed command outcome;
        /// an ORDER response does not distinguish expiry from other board state.</summary>
        public string ReplayFailureDetail { get { lock (_repairGate) return _repairFailureDetail; } }
        /// <summary>Expected sequence positions filled while a hole/suffix was
        /// held. A late original is indistinguishable from a replay on wire;
        /// this is not proof that every filled position was retransmitted.</summary>
        public int RecoveredUdpDatagrams { get { lock (_repairGate) return _repairedPackets; } }
        public int ReplayFailures { get { lock (_repairGate) return _repairFailures; } }
        // Host holding capacity and firmware retention are different limits.
        // Keep a bounded extra cushion for a replay/late original already in
        // flight while newer packets are queued. This does NOT extend the
        // board's finite cache or make an evicted packet recoverable; older
        // firmware has fewer slots than this host window.
        // R282/Opus follow-up: 8192 datagrams did not cover one second of
        // nominal 3-channel 3 MS/s traffic once a stall bursts and holes
        // open; 65536 does (with the 256 MiB byte budget below holding
        // the true memory bound, since payload size is the cost).
        // Raise deliberately, never by silently clamping at runtime.
        public const int ReplayHostWindowDatagrams = 65536;
        private const int RepairWindow = ReplayHostWindowDatagrams;
        /// <summary>Hard byte budget across held reorder datagrams. The
        /// datagram count is a protocol-level cushion; memory is bounded
        /// here. When it is exceeded the pending suffix is abandoned
        /// into the same explicit failure path (never a silent drop).</summary>
        public const long ReplayPendingBudgetBytes = 256L * 1024 * 1024;

        private void StartOrderedRecovery(bool enabled, byte sid)
        {
            lock (_repairGate)
            {
                _repairPending.Clear();
                _repairPendingBytes = 0;
                _repairRequests = _repairedPackets = _repairFailures = _repairPendingHighWater = 0;
                _repairSpanHighWater = 0;
                _repairHighestSeen = 0u;
                _repairFailureDetail = "none";
                _repairDiagValid = false;
                _repairDiagDetectedTicks = _repairDiagFirstCommandTicks = _repairDiagLastCommandTicks = 0;
                _repairDiagFirstPending = 0;
                _repairGeneration++;
                _repairSid = sid;
                _repairTerminal = _repairHole = false;
                _repairNext = 0u; // firmware START resets ses_dseq to zero
                _repairActive = enabled;
                // A worker from an older Run must see the new SID before it
                // can submit another serial command. It will exit on change.
                Monitor.PulseAll(_repairGate);
            }
        }

        private static bool TrySessionHeader(byte[] packet, int length, out byte sid, out uint dseq)
        {
            sid = 0;
            dseq = 0;
            if (packet == null || length < 12 || length > packet.Length
                || packet[0] != 'E' || packet[1] != 'N'
                || packet[2] != 'F' || packet[3] != 'S'
                || packet[4] != EnfProtocol.ProtoVer) return false;
            sid = packet[5];
            dseq = (uint)(packet[8] | (packet[9] << 8)
                | (packet[10] << 16) | (packet[11] << 24));
            return sid != 0;
        }

        private void CountHeldArrival(byte[] packet)
        {
            lock (_gate)
            {
                _datagramsReceived++;
                _bytesReceived += packet.Length;
            }
            Action<string>[] tap = _wireHandlerSnapshot;
            if (tap.Length != 0) PublishWireLine(tap, DescribeDatagram(packet, packet.Length));
        }

        private void EnsureRepairDiagnosticLocked()
        {
            if (_repairDiagValid && _repairDiagNext == _repairNext) return;
            _repairDiagValid = true;
            _repairDiagNext = _repairNext;
            _repairDiagDetectedTicks = System.Diagnostics.Stopwatch.GetTimestamp();
            _repairDiagFirstCommandTicks = _repairDiagLastCommandTicks = 0;
            _repairDiagFirstPending = 0;
        }

        private static long RepairElapsedMs(long from, long to)
        {
            if (from == 0 || to == 0 || to < from) return -1;
            return (long)((to - from) * (1000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        private void RequestRepairLocked()
        {
            if (!_repairActive || (_repairPending.Count == 0 && !_repairTerminal && !_repairHole)) return;
            EnsureRepairDiagnosticLocked();
            if (_repairWorkerRunning) return;
            _repairWorkerRunning = true;
            byte sid = _repairSid;
            int generation = _repairGeneration;
            ThreadPool.QueueUserWorkItem(delegate { RepairWorker(sid, generation); });
        }

        private void CommitOrderedLocked(byte[] packet, int length, bool alreadyCounted,
                                         byte sid, uint dseq, bool synchronousOutput)
        {
            OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
            if (!_lastOrderedFeedAccepted || _lastOrderedFeedSid != sid
                || _lastOrderedFeedDseq != dseq)
            {
                // A malformed replacement did not advance the parser's
                // ledger. Even with no later datagram, fetch this same dseq;
                // a pending-map-only trigger would silently strand the tail.
                _repairHole = true;
                RequestRepairLocked();
                return;
            }
            if (_repairPending.Count != 0 || _repairHole || _repairTerminal) _repairedPackets++;
            _repairHole = false;
            _repairNext++;
            EnfEndOfSession terminal = ParsedEndOfSession;
            if (terminal != null && terminal.Sid == sid) _repairTerminal = false;
            HeldUdp held;
            while (_repairPending.TryGetValue(_repairNext, out held))
            {
                uint next = _repairNext;
                _repairPending.Remove(next);
                _repairPendingBytes -= held.Bytes.Length;
                OnDatagramCore(held.Bytes, held.Bytes.Length, held.Counted, synchronousOutput);
                if (!_lastOrderedFeedAccepted || _lastOrderedFeedSid != sid
                    || _lastOrderedFeedDseq != next)
                {
                    _repairHole = true;
                    RequestRepairLocked();
                    break;
                }
                _repairNext++;
                terminal = ParsedEndOfSession;
                if (terminal != null && terminal.Sid == sid) _repairTerminal = false;
            }
            Monitor.PulseAll(_repairGate);
        }

        private void OnOrderedSessionDatagram(byte[] packet, int length, bool alreadyCounted,
                                              bool synchronousOutput = false)
        {
            if (!_repairActive)
            {
                OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
                return; // normal mode keeps its original socket hot path
            }
            byte sid;
            uint dseq;
            if (!TrySessionHeader(packet, length, out sid, out dseq))
            {
                OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
                return;
            }
            if (!_repairActive || sid != _repairSid)
            {
                OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
                return; // ordinary acquisition pays no reorder lock/copy
            }
            bool exhausted = false;
            int exhaustedGeneration = 0;
            uint exhaustedNext = 0, exhaustedAhead = 0;
            string exhaustedReason = null;
            lock (_repairGate)
            {
                if (!_repairActive || sid != _repairSid)
                {
                    OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
                    return;
                }
                uint ahead = dseq - _repairNext; // serial arithmetic, wraps at u32
                if (ahead < 0x80000000u && ahead > _repairSpanHighWater)
                    _repairSpanHighWater = ahead;
                // Serial "is this newer than what we have seen": both the
                // forward gap and the newest dseq are measured from the same
                // origin, so one comparison keeps them consistent.
                if (ahead < 0x80000000u && (dseq - _repairHighestSeen) < 0x80000000u)
                    _repairHighestSeen = dseq;
                if (ahead == 0)
                {
                    CommitOrderedLocked(packet, length, alreadyCounted, sid, dseq, synchronousOutput);
                    return;
                }
                if (ahead < 0x80000000u && ahead <= RepairWindow)
                {
                    bool duplicate = _repairPending.ContainsKey(dseq);
                    // A duplicate consumes no extra holding capacity. In
                    // particular, it must not abort recovery at a full map.
                    bool byteBudgetExhausted = !duplicate
                        && _repairPendingBytes + length > ReplayPendingBudgetBytes;
                    if (!byteBudgetExhausted && (duplicate || _repairPending.Count < RepairWindow))
                    {
                        if (!alreadyCounted) CountHeldArrival(packet);
                        if (!duplicate)
                        {
                            var bytes = new byte[length];
                            Buffer.BlockCopy(packet, 0, bytes, 0, length);
                            _repairPending.Add(dseq, new HeldUdp { Bytes = bytes, Counted = true });
                            _repairPendingBytes += length;
                            if (_repairPending.Count > _repairPendingHighWater)
                                _repairPendingHighWater = _repairPending.Count;
                        }
                        RequestRepairLocked();
                        return;
                    }
                    if (byteBudgetExhausted)
                    {
                        exhausted = true;
                        exhaustedGeneration = _repairGeneration;
                        exhaustedNext = _repairNext;
                        exhaustedAhead = ahead;
                        exhaustedReason = "RAW UDP host reorder byte budget exceeded: received=" + dseq
                            + " heldBytes=" + _repairPendingBytes + " budgetBytes=" + ReplayPendingBudgetBytes;
                    }
                }
                if (ahead >= 0x80000000u)
                {
                    // An old duplicate belongs to the parser's ordinary
                    // rejection ledger. Never submit it again to the archive.
                    OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
                    return;
                }
                if (exhaustedReason == null)
                {
                    exhausted = true;
                    exhaustedGeneration = _repairGeneration;
                    exhaustedNext = _repairNext;
                    exhaustedAhead = ahead;
                }
            }
            if (exhausted && !AbandonRecovery(sid, exhaustedGeneration,
                exhaustedReason
                ?? "RAW UDP host reorder window exceeded: received=" + dseq + " expected=" + exhaustedNext
                + " ahead=" + exhaustedAhead + " hostWindow=" + RepairWindow, exhaustedNext))
            {
                // The missing original may have advanced the ledger while we
                // released the gate. Re-evaluate this packet against the new
                // window rather than publishing it out of order.
                OnOrderedSessionDatagram(packet, length, alreadyCounted, synchronousOutput);
                return;
            }
            OnDatagramCore(packet, length, alreadyCounted, synchronousOutput);
        }

        private void RequestTerminalRecovery(byte sid)
        {
            // EOS is the last datagram: without a later dseq there is no
            // passive way to discover that it was lost. Probe the next
            // sequence after STOP ACK on a separate command worker. First
            // check parser-accepted EOS WITHOUT holding the reorder gate.
            EnfEndOfSession observed = ParsedEndOfSession;
            if (observed != null && observed.Sid == sid) return;
            lock (_repairGate)
            {
                if (!_repairActive || _repairSid != sid) return;
                observed = ParsedEndOfSession; // close the check-to-arm race
                if (observed != null && observed.Sid == sid) return;
                _repairTerminal = true;
                RequestRepairLocked();
            }
        }

        private void RepairWorker(byte sid, int generation)
        {
            try
            {
                while (true)
                {
                    uint missing;
                    bool terminalProbe;
                    lock (_repairGate)
                    {
                        if (!_repairActive || _repairSid != sid || _repairGeneration != generation
                            || (_repairPending.Count == 0 && !_repairTerminal && !_repairHole)) return;
                        missing = _repairNext;
                        EnsureRepairDiagnosticLocked();
                        terminalProbe = _repairTerminal && _repairPending.Count == 0;
                    }
                    byte[] ask = BuildReplayRequest(sid, missing);
                    bool recovered = false;
                    int attempts = 0;
                    string lastOutcome = "no-response";
                    for (int attempt = 0; attempt < (terminalProbe ? 12 : 3); attempt++)
                    {
                        lock (_repairGate)
                        {
                            if (!_repairActive || _repairSid != sid || _repairGeneration != generation) return;
                            if (_repairNext != missing) { recovered = true; break; }
                            _repairRequests++;
                            attempts++;
                            if (_repairDiagNext == missing && _repairDiagFirstCommandTicks == 0)
                            {
                                _repairDiagFirstCommandTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                                _repairDiagFirstPending = _repairPending.Count;
                            }
                        }
                        EnfCtlResponse response = null;
                        long commandStartTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                        try { response = SendCommand(EnfProtocol.CmdReplayGet, ask,
                            _options.CommandTimeoutMs, 1); }
                        catch (TimeoutException) { /* the UDP copy may still have arrived */ }
                        long commandElapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - commandStartTicks;
                        lastOutcome = response == null ? "timeout-or-no-response"
                            : "status-0x" + response.Status.ToString("X2");
                        if (response != null && response.Status == EnfProtocol.StOk
                            && (response.Body == null || response.Body.Length != 5
                                || response.Body[0] != sid || EnfProtocol.ReadU32(response.Body, 1) != missing))
                            lastOutcome = "ok-invalid-ack";
                        lock (_repairGate)
                        {
                            if (!_repairActive || _repairSid != sid || _repairGeneration != generation) return;
                            if (_repairNext != missing) { recovered = true; break; }
                            if (_repairDiagValid && _repairDiagNext == missing)
                                _repairDiagLastCommandTicks = commandElapsedTicks;
                            if (response != null && response.Status == EnfProtocol.StOk
                                && response.Body != null && response.Body.Length == 5
                                && response.Body[0] == sid
                                && EnfProtocol.ReadU32(response.Body, 1) == missing)
                            {
                                lastOutcome = "ok-ack-copy-not-observed";
                                Monitor.Wait(_repairGate, 150); // UDP may follow ACK
                                if (_repairNext != missing) { recovered = true; break; }
                            }
                            else if (response != null && response.Status == EnfProtocol.StOrder
                                && _repairTerminal && _repairPending.Count == 0)
                                Monitor.Wait(_repairGate, 100); // EOS may not have been emitted yet
                            else if (response != null && response.Status != EnfProtocol.StBusy)
                                break; // expired/unsupported: cannot manufacture codes
                        }
                    }
                    if (!recovered)
                    {
                        if (AbandonRecovery(sid, generation, "RAW UDP packet " + missing + " on SID " + sid
                            + " was unavailable or could not be recovered; attempts=" + attempts + " last=" + lastOutcome
                            + " terminalProbe=" + terminalProbe, missing)) return;
                        // A late original may have arrived between the last
                        // response check and failure publication. A subsequent
                        // hole still belongs to this worker and must be handled.
                        continue;
                    }
                }
            }
            catch (Exception ex)
            {
                AbandonRecovery(sid, generation, "RAW UDP retransmission command failed: " + ex.Message);
            }
            finally
            {
                lock (_repairGate)
                {
                    _repairWorkerRunning = false;
                    RequestRepairLocked(); // a new Run/gap may have arrived meanwhile
                }
            }
        }

        private static byte[] BuildReplayRequest(byte sid, uint dseq)
        {
            return new byte[] { sid, (byte)dseq, (byte)(dseq >> 8),
                (byte)(dseq >> 16), (byte)(dseq >> 24) };
        }

        private bool AbandonRecovery(byte sid, int generation, string reason, uint? expectedMissing = null,
                                     bool requirePending = false)
        {
            bool wasActive;
            string failureDetail = null;
            lock (_repairGate)
            {
                if (_repairSid != sid || _repairGeneration != generation || !_repairActive
                    || (expectedMissing.HasValue && _repairNext != expectedMissing.Value)
                    || (requirePending && _repairPending.Count == 0 && !_repairTerminal && !_repairHole)) return false;
                wasActive = _repairActive;
                if (wasActive)
                {
                    // Mark the axis BEFORE releasing any held suffix. Its
                    // PendingFrame captures this flag inside OnDatagramCore;
                    // setting it afterwards could publish that very suffix as
                    // verified even though replay has already failed. This
                    // lock order is also used by CountHeldArrival and ordered
                    // OnDatagramCore calls under _repairGate.
                    lock (_gate) { _wireAxisEstimated = true; }
                    _repairFailures++;
                    long failedTicks = System.Diagnostics.Stopwatch.GetTimestamp();
                    bool diagCurrent = _repairDiagValid && _repairDiagNext == _repairNext;
                    failureDetail = reason + " pending=" + _repairPending.Count
                        + " pendingBytes=" + _repairPendingBytes
                        + " pendingHigh=" + _repairPendingHighWater + " spanHigh=" + _repairSpanHighWater
                        + " next=" + _repairNext
                        + " highestSeen=" + _repairHighestSeen
                        + " streamLag=" + (_repairHighestSeen - _repairNext)
                        + " hole_age_ms=" + (diagCurrent ? RepairElapsedMs(_repairDiagDetectedTicks, failedTicks) : -1)
                        + " first_request_delay_ms=" + (diagCurrent ? RepairElapsedMs(_repairDiagDetectedTicks, _repairDiagFirstCommandTicks) : -1)
                        + " first_request_pending=" + (diagCurrent && _repairDiagFirstCommandTicks != 0 ? _repairDiagFirstPending : -1)
                        + " last_command_ms=" + (diagCurrent && _repairDiagLastCommandTicks > 0
                            ? (long)(_repairDiagLastCommandTicks * (1000.0 / System.Diagnostics.Stopwatch.Frequency)) : -1);
                    _repairFailureDetail = failureDetail;
                }
                // GPT-R283 (his bench 2026-12-06, build e3d5353, log
                // ocsfft-2026-12-4.log): an abandoned hole is lost for good,
                // but the stream BEHIND it must stay repairable. Freezing
                // the worker here stranded every later shallow hole for the
                // rest of the session (gaps 8226 -> 25155 dseq positions over
                // 84 s, replayReq frozen at 5397 — none of them ever
                // requested). Re-arm at the frontier: the abandoned dseq and
                // everything before it are behind us and are never
                // re-requested; only NEW holes ahead of the frontier are
                // reordered and replayed. A position that was never
                // received and never held simply does not exist as far as
                // the frontier is concerned. The axis stays estimated and
                // the run stays degraded either way; the wire-loss notice
                // above still classifies this as ContinueDegraded.
                uint first = _repairNext; // the abandoned frontier — every held key is >= it
                unchecked
                {
                    _repairNext = _repairHighestSeen + 1u;
                }
                _repairActive = true;
                var order = new List<uint>(_repairPending.Keys);
                order.Sort(delegate(uint a, uint b)
                { return (a - first).CompareTo(b - first); });
                foreach (uint seq in order)
                {
                    HeldUdp held = _repairPending[seq];
                    OnDatagramCore(held.Bytes, held.Bytes.Length, held.Counted);
                }
                _repairPending.Clear();
                _repairPendingBytes = 0;
                _repairHole = _repairTerminal = false;
                Monitor.PulseAll(_repairGate);
            }
            if (wasActive)
            {
                // Error events are forwarded to UI and may stop the run, but
                // are not necessarily persisted by any observer. Always keep
                // the causal outcome in the application log, outside locks.
                Enf.OcsFFT.Core.Log.Warn("ENF stream replay abandoned: " + failureDetail);
                Action<string> observer = RunIntegrityFaultObserved;
                if (observer != null)
                    foreach (Action<string> callback in observer.GetInvocationList())
                        try { callback(reason); }
                        catch (Exception ex) { Enf.OcsFFT.Core.Log.Error("ENF stream-replay fault observer failed", ex); }
                PublishError(reason + "; acquisition is incomplete.", null);
            }
            return wasActive;
        }

        private void StopOrderedRecovery()
        {
            bool pending;
            byte sid;
            int generation;
            lock (_repairGate)
            {
                pending = _repairActive && (_repairPending.Count != 0 || _repairTerminal || _repairHole);
                sid = _repairSid;
                generation = _repairGeneration;
            }
            if (pending) AbandonRecovery(sid, generation,
                "RAW UDP recovery did not finish before STOP retired the session", null, true);
            lock (_repairGate)
            {
                if (_repairGeneration == generation)
                {
                    _repairActive = false;
                    _repairPending.Clear();
                    _repairPendingBytes = 0;
                    _repairHole = _repairTerminal = false;
                    _repairGeneration++;
                    Monitor.PulseAll(_repairGate);
                }
            }
        }
    }
}
