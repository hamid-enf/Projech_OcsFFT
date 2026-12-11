// =====================================================================
// ENF OcsFFT — Transport / SimulatedEnfBoard.cs
// ---------------------------------------------------------------------------
// R286 — THE ROLE OF THE ENF BOARD AND ITS ETHERNET LINK, PLAYED IN PROCESS.
//
// His idea, in his words: instead of a second instrument that generates its own
// data and feeds the scope some other way, put a simulator AT THE POINT WHERE
// THE ETHERNET WOULD HAVE BEEN. The scope then connects to it exactly as it
// connects to the board — same EnfDevice, same parser, same planar store, same
// chart — and the only thing that changed is who answers.
//
// That property is what makes the test worth anything at 30 MS/s, where there
// is no hardware to compare against. A bypass would prove the chart can draw;
// this proves the PIPELINE can carry the bytes.
//
// WHAT IS EMULATED, AND HOW FAITHFULLY:
//   * the control protocol (PING / GET_INFO / GET_CONFIG / SET_ACQ_CONFIG /
//     START / STOP), including the RESOLVED rate echo and the TCP window TLV, so
//     the host's handshake takes its real branches — it is not allowed to skip
//     the checks the board would have answered;
//   * the stream format (ENFS headers, per-channel chunks, timestamps, dseq),
//     byte-exact against firmware/enf/enf_stream.c;
//   * the sample generation (see SimulatedEnfSignal) for three channels;
//   * the RATE: windows are emitted on a wall-clock schedule derived from the
//     configured rate, so the host sees the arrival cadence a real link would
//     produce — 30 MS/s really does mean ~20,000 datagrams per second here.
//
// WHAT IS DELIBERATELY NOT EMULATED, because pretending would be worse:
//   * flow control. TCP's window and UDP's socket buffer are what the real link
//     contributes; this class pushes as fast as the schedule says and the host's
//     own queue/backpressure law is what it is. That is the point: if the host
//     cannot absorb 30 MS/s, we want to SEE it, not have the simulator politely
//     slow down and hide it.
//   * analog behaviour. There is no front end here; the codes are arithmetic.
//     A clean 1 MHz sine is a KNOWN input, not a measurement of the board.
//
// SCHEDULING HONESTY (the one thing that is easy to get wrong):
// windows are placed by absolute dead-line (window n is due at n*count/rate)
// and the code catches up by emitting as many windows as the clock says are
// due. A naive `Thread.Sleep(msPerWindow)` drifts by the sum of every wake-up
// overshoot and would make a 30 MS/s run report a rate a few percent low with
// nothing wrong in the pipeline. Absolute deadlines keep the simulated ADC
// clock independent of the operating system's scheduler.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Transport
{
    /// <summary>R286: an in-process ENF board. Give it to <see cref="EnfDevice"/>
    /// as both the command plane and the stream plane, and the whole application
    /// runs against it with no socket, no board and no Ethernet.
    ///
    /// THIS TYPE DOES NOT IMPLEMENT <c>IDisposable</c>, ON PURPOSE. The session
    /// retires a board exactly one way — by disposing the DEVICE that owns it —
    /// and a second disposal path on the board would let a half-disposed board
    /// outlive the device that still holds a subscription to it. The sender
    /// thread is a background thread that ends on its own when the device stops
    /// the run; that is the only teardown it needs.</summary>
    public sealed class SimulatedEnfBoard : ITransport, IEnfDatagramSource,
        IEnfDatagramDiagnostics, IEnfRunIngressDiagnostics
    {
        // ---- identity / capability answers ---------------------------------
        private const string BoardId = "ENF-SIM";
        private const string BoardModel = "SIMULATED 3-CHANNEL (R286)";
        private const string Firmware = "R286-sim";
        private const byte SessionId = 1;
        /// <summary>The replay protocol revision this board confirms (enf.h
        /// ENF_REPLAY_VERSION = 1u). It is echoed in the SETUP ACK because the
        /// host treats an unconfirmed version as a refused start.</summary>
        private const byte EnfReplayVersion = 1;

        private readonly object _gate = new object();
        private readonly SimulatedEnfSignalOptions _signalOptions;
        private readonly int _bits;
        private readonly int _bytesPerSample;
        private readonly int _channelCount;

        /// <summary>R288: does this device produce its own samples, or digitise
        /// pins with a timer? It is the difference between "the rate you asked
        /// for" and "the rung your request lands on", and it is the fact that
        /// was applied to the CEILING in R286q but never to the QUANTISER --
        /// which is why every dial above 240 MS/s ran at 240 MS/s.
        ///
        /// True here by definition, and stated once so the echo, the ladder and
        /// the host's twin cannot each decide differently.</summary>
        internal const bool SynthesisesItsSamples = true;

        // ---- command plane -------------------------------------------------
        /// <summary>Answers built under <see cref="_gate"/> and raised on the
        /// stream plane after the lock is released.</summary>
        private readonly List<byte[]> PendingResponses = new List<byte[]>();
        private bool _open;
        private byte _dseq;                  // control datagram sequence
        private uint _streamDseq;            // data datagram sequence
        private long _t0Micros;
        private uint _rateHz;
        private int _resolution = 8;
        private volatile bool _streaming;
        private bool _acqConfigured;
        private bool _runRequested;        // START accepted; sender begins after its ACK
        private bool _stopSenderRequested; // STOP accepted; the join happens outside _gate
        private int _format = EnfProtocol.FmtI8;
        private int _channelsMask;
        private int _activeChannels;      // channels the host actually enabled

        // ---- stream plane --------------------------------------------------
        private Thread _sender;
        private volatile bool _senderStop;
        private readonly Stopwatch _clock = new Stopwatch();
        private double _firstWindowAtSeconds = -1.0;
        private double _lastWindowMicros;
        // WHERE THE WINDOW TIME GOES. Two counters, because "the rate is low"
        // has two completely different meanings: the SIMULATOR is too slow to
        // build a datagram, or the CONSUMER is too slow to accept one. Without
        // this split every shortfall is blamed on the wrong side -- and the
        // receiver here parses synchronously on this very thread, so a slow host
        // looks exactly like a slow sender from the outside.
        private long _encodeTicks;
        private long _publishTicks;
        // Split of _encodeTicks: the sample loop (EncodeInto, 3 channels) vs
        // the datagram builder (SimulatedEnfWire.Encode). They are different
        // optimisations, so a single 'encode' number cannot say which to fix.
        private long _signalTicks;
        private long _wireTicks;
        private long _wireBytes;
        private long _timedWindows;
        private long _windowsSent;
        private long _bytesSent;
        private long _handlerFaults;

        /// <summary>R288: set when the operator changed a setting that the WIRE
        /// cannot carry mid-run (the channel mask). The sender ends the run
        /// honestly at the next window boundary instead of lying about the frame.</summary>
        private bool _restartRequested;

        /// <summary>R288 (HIS ORDER): retune the live source, or unplug a channel.
        ///
        /// `channels` is the whole panel, not a delta: the window reads its
        /// controls and hands over the truth it is showing. A delta would need
        /// this class to keep a second copy of the operator's settings, and two
        /// copies of one truth is the defect every round of this project has
        /// closed at least once.
        ///
        /// Returns what actually happened, so the caller can say it out loud
        /// rather than assume:
        ///   "retuned"  -- the running generator took the new physics at the next
        ///                 sample; frequency, shape, amplitude, offset, noise and a
        ///                 channel being switched ON all travel this way.
        ///   "restart"  -- the set of live channels changed, which the wire cannot
        ///                 represent mid-run; the run was ended at a boundary and
        ///                 the next start carries the new mask.
        ///   "idle"     -- no run; the next start will use these settings anyway.
        /// </summary>
        public string ApplyLive(SimulatedChannelOptions[] channels, int commonNoiseCodes)
        {
            if (channels == null) return "idle";
            // R294: RECORD FIRST, BEFORE ANY EARLY RETURN.
            //
            // The recording used to sit at the bottom of the live path, so an
            // edit made while the run was STOPPED returned "idle" without being
            // remembered -- and the next Start came up on the session's opening
            // values. That is the same "Start goes back to defaults" bug in its
            // other half: he can change a field while stopped and the change has
            // to survive the Start that follows. Where the value is stored and
            // where it is applied are different questions.
            _appliedChannels = CloneChannelSet(channels);
            lock (_gate) _appliedCommonNoiseCodes = commonNoiseCodes;
            SimulatedEnfSignal live = _liveSignal;
            bool running;
            lock (_gate) running = _streaming;
            if (live == null || !running) return "idle";
            live.Retune(channels, commonNoiseCodes);
            // R294 (HIS BUG, AND IT WAS A RUN-STOPPING ONE): AN UNPLUGGED INPUT
            // IS NOT A SHORTER FRAME.
            //
            // This block used to derive the mask from each channel's `Enabled`
            // flag and, when that disagreed with the running mask, end the run:
            //
            //     SIM: the channel mask changed while the run was live -- the run
            //     was ended at a window boundary ...
            //
            // His log shows exactly that at 23:47:10.448, the instant after he
            // un-ticked "Input connected" on one channel. From then on the scope's
            // counters froze at 184025088 samples while the board kept producing,
            // and the host reported "no new acquisition frames for 10.4 s"
            // (PlanarIngressWedgedAutoStopSuppressed) -- his page stopped updating,
            // which is precisely what he described.
            //
            // The derived mask was also simply WRONG: the wire's channel count is
            // the channel-count control, set once at START, and `_channelsMask`
            // already holds it. Nothing about pulling a BNC changes how many
            // channels a datagram carries -- a real board keeps the slot and
            // digitises an open input. So an unplug is ANALOGUE: it travels with
            // the very next sample like frequency, gain or offset, and the frame
            // is untouched.
            //
            // Mask changes still end the run honestly when they are real ones --
            // that decision now lives only where the mask is actually set (a new
            // START with a different channel count), not in a per-sample field.
            return "retuned";
        }

        /// <summary>R294: the channel set the next START must build from -- the
        /// last thing ApplyLive accepted, or the session's own options if nothing
        /// has been applied yet.</summary>
        private SimulatedChannelOptions[] _appliedChannels;
        private int _appliedCommonNoiseCodes = int.MinValue;

        /// <summary>R294: what the NEXT start will build from. Public so a test --
        /// and his own panel -- can ask the board instead of guessing, which is
        /// the only way "Start does not revert" is checkable at all.</summary>
        public SimulatedChannelOptions[] EffectiveChannelsSnapshot()
        {
            return EffectiveChannels();
        }

        private SimulatedChannelOptions[] EffectiveChannels()
        {
            SimulatedChannelOptions[] applied = _appliedChannels;
            if (applied != null) return CloneChannelSet(applied);
            return _signalOptions.Channels;
        }

        private int EffectiveCommonNoiseCodes()
        {
            int applied;
            lock (_gate) applied = _appliedCommonNoiseCodes;
            return applied == int.MinValue ? _signalOptions.CommonNoiseCodes : applied;
        }

        /// <summary>A copy, because the panel re-reads its own objects on every
        /// keystroke and the sender must not be encoding from an array the UI
        /// thread is rewriting (the same copy-on-write law the kernels use).</summary>
        private static SimulatedChannelOptions[] CloneChannelSet(SimulatedChannelOptions[] src)
        {
            if (src == null) return null;
            var copy = new SimulatedChannelOptions[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                SimulatedChannelOptions c = src[i];
                if (c == null) { copy[i] = null; continue; }
                copy[i] = new SimulatedChannelOptions
                {
                    Index = c.Index,
                    Enabled = c.Enabled,
                    FrequencyHz = c.FrequencyHz,
                    AmplitudeVolts = c.AmplitudeVolts,
                    OffsetVolts = c.OffsetVolts,
                    PhaseDegrees = c.PhaseDegrees,
                    GainErrorPercent = c.GainErrorPercent,
                    OffsetErrorMillivolts = c.OffsetErrorMillivolts,
                    NoiseCodes = c.NoiseCodes,
                    DriftCodes = c.DriftCodes,
                    Waveform = c.Waveform
                };
            }
            return copy;
        }

        /// <summary>R288: the generator the sender thread is currently running.
        /// Held so a retune reaches the SAME instance the loop is encoding from --
        /// building a second generator would produce a second board.</summary>
        private volatile SimulatedEnfSignal _liveSignal;

        /// <summary>
        /// R290: swap the RF impairment chain on a run, present or future.
        ///
        /// Same live contract as every other analogue field: if a run is in
        /// progress the chain changes from the next block, and if not, the stored
        /// one is what the next start uses. It is deliberately the board's method
        /// rather than the window reaching into the generator: the window must not
        /// need to know whether a generator exists, and this way a run started
        /// later still gets the chain the operator set.
        /// </summary>
        public void SetImpairments(SimulatedImpairments chain)
        {
            _pendingImpairments = chain != null && !chain.IsTransparent ? chain.Clone() : null;
            SimulatedEnfSignal live = _liveSignal;
            if (live != null) live.SetImpairments(_pendingImpairments);
        }

        /// <summary>R290: the chain the next (or current) run is using.</summary>
        private SimulatedImpairments _pendingImpairments;

        private void RequestRestartNow()
        {
            // Inside _gate: the flag and the stop are one decision. Outside it,
            // StopSender JOINS the sender -- joining while holding the lock the
            // sender takes per window is a deadlock, which is the kind of fix
            // that turns a live-retune into an application hang.
            bool stop;
            lock (_gate)
            {
                stop = _restartRequested;
                _restartRequested = false;
                if (stop) _streaming = false;
            }
            if (stop)
            {
                StopSender();
                Enf.OcsFFT.Core.Log.Warn(
                    "SIM: the channel mask changed while the run was live -- the run was "
                    + "ended at a window boundary, because a datagram cannot change its "
                    + "channel count mid-stream. Start again to run the new mask; this is "
                    + "what a real bench does with a pulled BNC, not a fault.");
            }
        }

        // ---- ingress diagnostics (the lines the host prints at STOP) --------
        private long _diagDatagrams, _diagBytes;
        private long _diagQueueHigh;

        // ---- rate truth, so a test can compare what it asked for with what ran
        /// <summary>Grid samples per channel actually emitted since START. The
        /// host's counters come through the parser; this one is the simulator's
        /// own, so a mismatch is a pipeline bug rather than a measurement.</summary>
        public long EmittedSamples { get { lock (_gate) return _emittedGrid; } }
        private long _emittedGrid;

        /// <summary>Wall-clock seconds the sender actually ran. Rate = EmittedSamples
        /// / ElapsedSeconds, and that is the number a >10 MS/s bench is about.</summary>
        public double ElapsedSeconds { get { return _clock.Elapsed.TotalSeconds; } }

        /// <summary>Datagrams emitted since START.</summary>
        public long WindowsSent { get { lock (_gate) return _windowsSent; } }

        /// <summary>Seconds of PACED transmission: from the FIRST emitted
        /// window to now, i.e. with the JIT/thread-start transient excluded.
        ///
        /// WHY THIS NUMBER EXISTS: at 30 MS/s a window is due every 15.9 us, so
        /// a 200-window run lasts 3.2 ms of DIAL time and ~24 ms of wall clock —
        /// the first windows pay for thread start and JIT, and dividing total
        /// samples by total wall clock then reports a third of the dial on a
        /// machine that is keeping up perfectly. His run measured 4.8, then
        /// 7.7 MS/s on a 30 MS/s dial for exactly that reason. A rate is a
        /// STEADY-STATE statement; measuring it across the startup transient
        /// says something about the CLR, not about the instrument.</summary>
        public double PacedSeconds
        {
            get
            {
                double first;
                long windows;
                lock (_gate) { first = _firstWindowAtSeconds; windows = _windowsSent; }
                if (first < 0.0) return 0.0;
                double elapsed = Math.Max(0.0, _clock.Elapsed.TotalSeconds - first);
                // THE PACED WINDOW MUST ITSELF BE LONG ENOUGH TO MEAN SOMETHING.
                // Window k is due (k-1) x microsPerWindow after window 1, so the
                // span covering N windows is (N-1) x window time. With a short
                // run that span is a few milliseconds, and anything the runtime
                // does inside it -- a GC, a contention spike -- is measured as if
                // it were the instrument's rate. His run said 2.6 MS/s on 10 and
                // its wall clock was six times the dial time it was asked for.
                // Rather than invent a floor here (a floor would be a number no
                // one can justify), expose the SPAN so the caller can demand a
                // run long enough to be a measurement -- see PacedWindowSeconds.
                return elapsed;
            }
        }

        /// <summary>The paced span the last run actually covered, in DIAL time:
        /// (windows - 1) x window time. This is the shortest honest interval a
        /// rate may be divided by, and it is what <see cref="PacedSeconds"/>
        /// must be compared against before anyone calls the difference a
        /// defect.</summary>
        public double PacedWindowSeconds
        {
            get
            {
                long windows;
                lock (_gate) windows = _windowsSent;
                if (windows < 2 || _lastWindowMicros <= 0.0) return 0.0;
                return (windows - 1) * _lastWindowMicros / 1000000.0;
            }
        }

        /// <summary>Mean milliseconds per window in the SAMPLE LOOP alone.</summary>
        public double SignalMsPerWindow
        {
            get
            {
                long ticks, n;
                lock (_gate) { ticks = _signalTicks; n = _timedWindows; }
                return n == 0 ? 0.0 : ticks * 1000.0 / Stopwatch.Frequency / n;
            }
        }

        /// <summary>Mean milliseconds per window in the DATAGRAM BUILDER alone.</summary>
        public double WireMsPerWindow
        {
            get
            {
                long ticks, n;
                lock (_gate) { ticks = _wireTicks; n = _timedWindows; }
                return n == 0 ? 0.0 : ticks * 1000.0 / Stopwatch.Frequency / n;
            }
        }

        /// <summary>Mean milliseconds this board spent BUILDING one datagram.</summary>
        public double EncodeMsPerWindow
        {
            get
            {
                long ticks, n;
                lock (_gate) { ticks = _encodeTicks; n = _timedWindows; }
                return n == 0 ? 0.0 : ticks * 1000.0 / Stopwatch.Frequency / n;
            }
        }

        /// <summary>Mean milliseconds the CONSUMER took to accept one datagram
        /// (the host's synchronous parse runs inside this call).</summary>
        public double WireBytesPerWindow
        {
            get { lock (_gate) return _timedWindows == 0 ? 0.0 : (double)_wireBytes / _timedWindows; }
        }

        public double PublishMsPerWindow
        {
            get
            {
                long ticks, n;
                lock (_gate) { ticks = _publishTicks; n = _timedWindows; }
                return n == 0 ? 0.0 : ticks * 1000.0 / Stopwatch.Frequency / n;
            }
        }

        /// <summary>Payload bytes emitted since START (the link's real load).</summary>
        public long BytesSent { get { lock (_gate) return _bytesSent; } }

        /// <summary>How long the LAST send burst took, in milliseconds. When this
        /// approaches the window period the HOST, not the simulator, is the
        /// bottleneck — reported so the diagnosis is in the log, not in a guess.</summary>
        public double LastEmitBurstMs { get; private set; }

        /// <summary>True between a START the host was ACKed for and the STOP.
        /// The sender honours it every window (see <see cref="RunActive"/>), so a
        /// stop cannot be overtaken by a window the sender had already decided to
        /// emit — the host would otherwise see samples arriving after the ACK
        /// that ended the run.</summary>
        public bool IsStreaming { get { return _streaming; } }

        /// <summary>Set by a test (or the workbench) to make the simulator push
        /// every window without pacing. Use it to measure raw throughput; the
        /// resulting rate is NOT the dial and the log says so.</summary>
        public bool Unpaced;

        /// <summary>Optional: the exact datagrams produced, for byte-level tests.
        /// Off by default — at 30 MS/s it would be the largest allocation in the
        /// process, which is precisely what this simulator must not do.</summary>
        public bool CaptureDatagrams;

        private readonly List<byte[]> _captured = new List<byte[]>();

        /// <summary>A snapshot of captured datagrams (empty unless
        /// <see cref="CaptureDatagrams"/> was on).</summary>
        public byte[][] CapturedDatagrams
        {
            get { lock (_gate) return _captured.ToArray(); }
        }

        public SimulatedEnfBoard(SimulatedEnfSignalOptions signalOptions, int bits)
        {
            if (signalOptions == null) throw new ArgumentNullException("signalOptions");
            // R287: 8/10/12/14/16, the H7's own set. 10/12/14 ride packed RAW;
            // 8 and 16 keep the legacy signed formats they always used.
            if (!SimulatedEnfSignalOptions.IsLegalWidth(bits))
                throw new ArgumentOutOfRangeException("bits",
                    "8, 10, 12, 14 or 16 (the H7's native converter widths)");
            _signalOptions = signalOptions;
            _bits = bits;
            _bytesPerSample = bits == 8 ? 1 : 2;
            _channelCount = signalOptions.ChannelCount;
        }

        /// <summary>Convenience: three channels at <paramref name="rateHz"/>, 8-bit,
        /// which is the bench's RAW configuration.</summary>
        public static SimulatedEnfBoard Create(uint rateHz, int channelCount = 3, int bits = 8)
        {
            var options = new SimulatedEnfSignalOptions
            {
                RateHz = rateHz,
                ChannelCount = channelCount
            };
            return new SimulatedEnfBoard(options, bits);
        }

        // =====================================================================
        // ITransport — the command plane
        // =====================================================================

        public string Description { get { return "SIMULATED ENF board — no socket, no hardware (R286)"; } }

        public bool IsOpen { get { lock (_gate) return _open; } }

        /// <summary>Bytes waiting on the COMMAND plane. Always 0 for this board:
        /// answers ride the stream plane (see <see cref="Read"/>). Reported
        /// honestly rather than as a queue depth that nothing ever reads.</summary>
        public int BytesAvailable { get { return 0; } }

        public void Open()
        {
            lock (_gate)
            {
                if (_open) return;
                _open = true;
                PendingResponses.Clear();
                _dseq = 0;
            }
        }

        public void Close()
        {
            StopSender();
            lock (_gate)
            {
                _open = false;
                _streaming = false;
                _acqConfigured = false;
                PendingResponses.Clear();
            }
        }

        /// <summary>
        /// The COMMAND plane carries no data back, and that is not a stub.
        ///
        /// On the real board the serial link is a debug console: the answers to
        /// PING/GET_CONFIG/START arrive as ENFS datagrams on the STREAM plane
        /// (ChCtlResponse chunks), which is why FakeEnfBoard answers every
        /// command through its datagram source and never through Read. A
        /// simulator that answered on the command plane instead would take a
        /// path the hardware does not have — the host's response mailbox would
        /// still work, so nothing would LOOK broken, and the test would have
        /// measured a protocol that does not exist.
        ///
        /// Returning 0 always is correct for this shape: "nothing arrived in
        /// this read window", which is exactly what a quiet console says.
        /// </summary>
        public int Read(byte[] buffer, int offset, int count)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (offset < 0 || count < 0 || offset > buffer.Length - count)
                throw new ArgumentOutOfRangeException("offset");
            return 0;
        }

        /// <summary>Serial-only modem lines. There is no UART here; the props
        /// exist because ITransport is one contract for every transport, and a
        /// setter that did nothing silently would be worse than one that says so.</summary>
        public bool Dtr { get; set; }
        public bool Rts { get; set; }

        /// <summary>Drop anything queued for the console. The board has none
        /// (see <see cref="Read"/>), so this is the honest no-op.</summary>
        public void PurgeBuffers() { }

        /// <summary>The host writes a command frame; the board answers by raising
        /// that answer as an ENFS DATAGRAM on the stream plane.</summary>
        public void Write(byte[] buffer, int offset, int count)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (count <= 0) return;
            byte[] frame = new byte[count];
            Buffer.BlockCopy(buffer, offset, frame, 0, count);
            // NO _open GATE HERE, deliberately.
            //
            // The host subscribes to DatagramReceived and THEN calls
            // ITransport.Open -- and its first act after Open is PING, the
            // command that proves the board is alive. A board that ignored a
            // command written before its own Open() returned would answer the
            // handshake with silence, which the host reads (correctly) as a
            // dead link: the simulator would fail at the first command, before
            // a single sample, looking exactly like a hardware fault.
            //
            // Opening is a property of the HOST's session here; there is no
            // handle to acquire, so the command plane is always ready.
            DispatchCommand(frame);
            // ACK first, samples after. START's answer carries the session id
            // every data datagram must bear, and the host refuses data from a
            // session it has not been told the id of — so a sender that started
            // before the ACK left would produce a burst of datagrams the host
            // must (rightly) discard, and the run would open with a phantom
            // "unknown sid" count. The real board cannot reorder these: its ACK
            // is queued before the first packet is built.
            //
            // The same rule decides STOP, in the other direction: its ACK leaves
            // BEFORE the join, so the host is never told the run has stopped
            // while the answer is still sitting in the queue. Both joins happen
            // here, outside _gate, because StopSender waits for the sender and
            // the sender takes _gate to publish its counters.
            FlushResponses();
            if (_stopSenderRequested)
            {
                _stopSenderRequested = false;
                StopSender();
            }
            BeginRunIfRequested();
        }

        /// <summary>Start the sender once START's ACK has actually left.</summary>
        private void BeginRunIfRequested()
        {
            bool begin;
            lock (_gate)
            {
                begin = _runRequested;
                _runRequested = false;
            }
            if (begin) StartSender();
        }

        /// <summary>Raise every queued answer on the stream plane, in the order
        /// the board would have sent them, OUTSIDE the lock.</summary>
        private void FlushResponses()
        {
            byte[][] answers;
            lock (_gate)
            {
                if (PendingResponses.Count == 0) return;
                answers = PendingResponses.ToArray();
                PendingResponses.Clear();
            }
            for (int i = 0; i < answers.Length; i++) RaiseDatagram(answers[i]);
        }

        /// <summary>The ITransport half of the contract: closing the command
        /// plane ends the run. Deliberately does NOT tear down the stream
        /// source underneath — <see cref="IEnfDatagramSource.Dispose"/> is the
        /// one that owns that, and <see cref="EnfDevice.Dispose"/> calls both in
        /// that order.</summary>
        public void Dispose()
        {
            StopSender();
            Close();
        }

        /// <summary>The IEnfDatagramSource half: stop the sender and refuse
        /// further receives. A no-op on an already-closed board, so the
        /// device's teardown order cannot fault here.</summary>
        void IDisposable.Dispose()
        {
            StopSender();
            lock (_gate)
            {
                _streaming = false;
                DatagramReceived = null;
            }
        }

        // =====================================================================
        // Command dispatch
        // =====================================================================

        private void DispatchCommand(byte[] frame)
        {
            byte cmd, seq;
            byte[] payload;
            if (!EnfProtocol.TryDecodeFrame(frame, out cmd, out seq, out payload)) return;
            switch (cmd)
            {
                case EnfProtocol.CmdPing:
                    Respond(cmd, seq, EnfProtocol.StOk, AsciiBytes(Firmware));
                    break;
                case EnfProtocol.CmdGetInfo:
                    Respond(cmd, seq, EnfProtocol.StOk, BuildInfoBody());
                    break;
                case EnfProtocol.CmdGetConfig:
                    Respond(cmd, seq, EnfProtocol.StOk, BuildConfigBody());
                    break;
                case EnfProtocol.CmdSetAcqConfig:
                    HandleSetAcqConfig(cmd, seq, payload);
                    break;
                case EnfProtocol.CmdStart:
                    HandleStart(cmd, seq);
                    break;
                case EnfProtocol.CmdStop:
                    // StopSender joins, and the sender takes _gate to publish
                    // its counters — so the flag is cleared FIRST and the join
                    // happens AFTER the lock is released. Doing it the other way
                    // is a deadlock that only shows up once a run is long enough
                    // for the sender to be inside _gate when STOP lands.
                    lock (_gate) { _streaming = false; _runRequested = false; }
                    Respond(cmd, seq, EnfProtocol.StOk, new byte[0]);
                    lock (_gate) { _stopSenderRequested = true; }
                    break;
                case EnfProtocol.CmdSetStreamTransport:
                    // Accept and echo: the host enables this on its own Open, and
                    // refusing would make the simulator's differences from TCP
                    // look like a bug in the host.
                    Respond(cmd, seq, EnfProtocol.StOk,
                        payload != null && payload.Length > 0 ? payload : new byte[0]);
                    break;
                case EnfProtocol.CmdReplaySetup:
                    // The ACK body is the CONFIRMED VERSION, not empty: the host
                    // refuses to start acquisition unless it reads back the byte
                    // it asked for (EnfDevice.Start: "replay version was not
                    // confirmed"). An empty StOk therefore read as a broken board
                    // and the R286 end-to-end case died before its first sample.
                    // Firmware law, enf_ctl.c ENF_CMD_REPLAY_SETUP: exactly one
                    // payload byte, equal to ENF_REPLAY_VERSION, else BAD_LEN.
                    if (payload == null || payload.Length != 1 || payload[0] != EnfReplayVersion)
                        Respond(cmd, seq, EnfProtocol.StBadLen, new byte[0]);
                    else
                        Respond(cmd, seq, EnfProtocol.StOk, new[] { EnfReplayVersion });
                    break;
                default:
                    // An unimplemented command is answered honestly as
                    // UNSUPPORTED, exactly as a real board without that engine
                    // does — never silence, which the host would read as a
                    // timeout and (rightly) treat as a fault.
                    Respond(cmd, seq, EnfProtocol.StUnsupported, new byte[0]);
                    break;
            }
        }

        /// <summary>R286u: THE ONE CEILING THIS NODE ANNOUNCES, used by the INFO
        /// body AND by the rate ladder, so the number the host verifies against
        /// and the cap the device resolves with cannot drift apart.
        ///
        /// The configured ceiling is raised to the WIRE grid only when the ordered
        /// range is in play (a GS/s dial whose rate/K is above the bench default),
        /// because a device that will stream faster than it announced would be
        /// refused by the host for exceeding its own claim.</summary>
        /// <summary>R287: THE ANNOUNCED CEILING IS A CAPABILITY, STATED ONCE.
        ///
        /// Three shapes have now been tried and only this one is not a lie:
        ///   1. the 40 MS/s bench default  — a 10 GS/s order was refused by a
        ///      40 MS/s announcement (his bug 1, R286u);
        ///   2. the selected rung's wire grid — a session opened at 10 MS/s
        ///      announced 10 MS/s and refused every later 20/30/40 MS/s request
        ///      (his 2026-12-10 log, line 7: "40.00 MS/s ... exceeds the board's
        ///      acquisition ceiling (10.00 MS/s)");
        ///   3. this: the top of the range the engine can produce, independent
        ///      of the dial, so every request is gated on its own merits.
        ///
        /// Note what is NOT done here any more: the ceiling is not silently
        /// raised to whichever grid is busiest. That was a derivation of the
        /// number that the device never published.
        /// </summary>
        private double AnnouncedCeilingHzExact()
        {
            // ONE derivation, on the options, so the window, the ladder and the
            // INFO body cannot each decide differently which field wins.
            if (_signalOptions == null) return 0.0;
            // R287c: a caller who stated nothing gets the engine's own top, not
            // 0. Announcing 0 here would tell the host "this device has no
            // converter", and the host would then fall back to its conservative
            // STM32 constant -- refusing the rates the simulator exists for.
            // The option's AnnouncedCeilingHz is still the single place that
            // decides WHICH field wins; this only supplies the missing default,
            // and it is the same constant the ladder and the window use.
            if (!(_signalOptions.AnnouncedCeilingHz > 0.0))
                return SimulatedEnfSignalOptions.AdvertisedCeilingHzTop;
            return _signalOptions.AnnouncedCeilingHz;
        }

        private uint AnnouncedCeilingHz()
        {
            // R286q: the ladder cap is the ANNOUNCED ceiling, and there must be
            // only ONE of it. R287c found the second gate this method used to
            // carry (`&& !(_signalOptions.AdvertisedCeilingHz > 0) -> return 0`):
            // with the u32 default now meaning "said nothing", that gate made
            // this method return 0 while AnnouncedCeilingHzExact returned the
            // engine's 10 GS/s. INFO would have announced 10 GS/s and the rate
            // ladder would have resolved against the conservative 24 MS/s
            // constant -- HIS R286q BUG ("dial 40.00 M - grid 24.00 M"), one
            // layer down. So this is now nothing but a saturation: the exact
            // figure, made to fit the u32 tag. 0 still means "no device".
            double exact = AnnouncedCeilingHzExact();
            if (!(exact > 0.0)) return 0u;
            return exact >= uint.MaxValue ? uint.MaxValue : (uint)Math.Round(exact);
        }

        private void HandleSetAcqConfig(byte cmd, byte seq, byte[] payload)
        {
            uint requestedRate = 0;
            int resolution = 8;
            int channels = 0;
            byte transfer = EnfProtocol.TmRaw;
            if (payload != null)
            {
                int off = 0;
                while (off + 2 <= payload.Length)
                {
                    byte tag = payload[off];
                    int len = payload[off + 1];
                    if (off + 2 + len > payload.Length) break;
                    int v = off + 2;
                    switch (tag)
                    {
                        case EnfProtocol.TagRate:
                            if (len >= 4) requestedRate = EnfProtocol.ReadU32(payload, v);
                            break;
                        case EnfProtocol.TagResolution:
                            if (len >= 1) resolution = payload[v];
                            break;
                        case EnfProtocol.TagChannels:
                            if (len >= 1) channels = payload[v];
                            break;
                        case EnfProtocol.TagTransfer:
                            if (len >= 1) transfer = payload[v];
                            break;
                        case EnfProtocol.TagDecimK:
                            // Read and IGNORED on purpose: the only transfer mode
                            // this board implements is RAW, where K is meaningless
                            // (the firmware forces k=1 too). Consuming it keeps the
                            // TLV walk honest for a caller that sends it anyway.
                            break;
                    }
                    off += 2 + len;
                }
            }
            if (requestedRate == 0) requestedRate = _signalOptions.RateHz;
            if (resolution != 8 && resolution != 16)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            // The board acquires CH1..CH3 and nothing else; a mask outside that
            // is a bad parameter, exactly as the firmware answers it.
            if (channels == 0) channels = (1 << _channelCount) - 1;
            if ((channels & ~((1 << _channelCount) - 1)) != 0)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            if (transfer != EnfProtocol.TmRaw)
            {
                // The simulator, like any honest board, refuses what it does
                // not implement rather than silently running RAW while the
                // host believes it asked for MINMAX.
                Respond(cmd, seq, EnfProtocol.StUnsupported, new byte[0]);
                return;
            }
            // THE LADDER, NOT THE REQUEST -- but THE LADDER'S CAP IS THIS
            // DEVICE'S OWN, NOT THE STM32'S.
            //
            // R286q (found in HIS log, not in any test): `Run start ... dial
            // 40.00 M · grid 24.00 M`. The host admitted 40 MS/s, the device
            // echoed 24 MS/s, and the run proceeded at 24 with the operator
            // believing it was at 40. The cause was this line: it resolved
            // against AcqMode0CapHz -- the 24 MS/s cap of the STM32's 240 MHz
            // timer. That cap is a property of a piece of silicon this device
            // is not; it synthesises its samples and has no timer to be capped
            // by. The class comment at AdvertisedCeilingHz says exactly this,
            // and this call site contradicted it.
            //
            // What survives is the part that is genuinely shared: the 240 MHz
            // LADDER QUANTISATION (110 kHz still echoes 109 991, because the
            // host's twin applies the same integer law). What changes is only
            // the CAP the ladder is searched against. A device that announced
            // 40 MS/s must be able to run 40 MS/s, or its announcement is the
            // lie -- and then the host's echo check reports what it always
            // should have: a request the device could not honour.
            // R286u: THE LADDER CAP IS THE CEILING THIS NODE ACTUALLY ANNOUNCES.
            //
            // These were two separate derivations and that is how they drift: the
            // INFO body announced a ceiling that could be raised to the wire grid
            // (see BuildInfoBody), while this call site resolved against the bare
            // AdvertisedCeilingHz field. A request between the two would be
            // resolved against a cap the device never published, and the host --
            // verifying against what WAS published -- would see a ladder rate it
            // did not expect and call the correct echo stale.
            //
            // One derivation, used by both, is the only shape that cannot drift.
            uint ladderCap = AnnouncedCeilingHz();
            if (ladderCap == 0) ladderCap = EnfStreamLimits.AcqMode0CapHz;
            // R288 (HIS 2026-12-7 REPORT): THE 240 MHz LADDER IS THE STM32'S
            // TIMER, AND THIS DEVICE HAS NO TIMER.
            //
            // His log, 25 runs: `dial 800.00 M - grid 240.00 M`. Every rate he
            // dialled above 240 MS/s ran at exactly 240 MS/s, so from 300 MS/s
            // to 1.3 GS/s the waveform did not change by one sample -- "from
            // 500 MS/s up I see no improvement". At 10 GS/s it ran at 240 MS/s
            // too: a 2.4 % lie, and 40 GS/s the same.
            //
            // The cause is the one this file's own comment keeps promising to
            // avoid and then doing anyway: ResolveRateHz quantises onto
            // floor(240 MHz / div), so the cap is irrelevant -- ANY request
            // above 240 MHz lands on 240 MHz. The ladder belongs to the 240 MHz
            // timer (ENF_TIM_CLK) of the silicon this instrument is not. R286q
            // removed the 24 MS/s CAP and left the ladder underneath it, which
            // is why the bug survived three rounds of ceiling fixes: the
            // ceiling was fixed and the quantiser was never touched.
            //
            // A synthesised device emits the rate it was ASKED for. The host
            // verifies the echo against its own twin, so that twin must agree --
            // see EnfDevice's echo verifier, which applies the same rule.
            if (SynthesisesItsSamples)
            {
                if (requestedRate < 1u) requestedRate = 1u;
                // The u32 rate field is the only real limit here, and the window
                // already keeps the ORDERED rate inside it by decimating (K).
                if (requestedRate > ladderCap) requestedRate = ladderCap;
            }
            uint resolvedRate = SynthesisesItsSamples
                ? requestedRate
                : EnfStreamLimits.ResolveRateHz(requestedRate, ladderCap);
            if (resolvedRate == 0)
            {
                Respond(cmd, seq, EnfProtocol.StParam, new byte[0]);
                return;
            }
            lock (_gate)
            {
                _rateHz = resolvedRate;
                _resolution = resolution;
                // R287: the WIDTH decides the format, exactly as the firmware
                // does. 8 and 16 ride the legacy signed formats they always
                // used; 10/12/14 ride packed RAW, because the firmware has no
                // legacy 12-bit format and a board that "supported 12 bits"
                // through a 16-bit container would be rounding in the transport
                // -- the kind of quiet lie this simulator exists to expose.
                _format = resolution == 8 ? EnfProtocol.FmtI8
                    : SimulatedEnfSignalOptions.UsesPackedRaw(resolution)
                        ? EnfProtocol.FmtPackedRaw
                        : EnfProtocol.FmtI16;
                _channelsMask = channels;
                _activeChannels = CountBits(channels);
                _acqConfigured = true;
            }
            Respond(cmd, seq, EnfProtocol.StOk, BuildConfigBody());
        }

        private void HandleStart(byte cmd, byte seq)
        {
            lock (_gate)
            {
                if (!_acqConfigured)
                {
                    // Honest refusal, same as the board: START before a config.
                    RespondLocked(cmd, seq, EnfProtocol.StOrder, new byte[0]);
                    return;
                }
                _streaming = true;
                _windowsSent = 0;
                _emittedGrid = 0;
                _bytesSent = 0;
                _diagDatagrams = 0; _diagBytes = 0; _diagQueueHigh = 0;
                _streamDseq = 0;
                // A run's grid starts at 0, every time. The host keys its
                // planar frames, its gap ledger and its replay cache on the
                // wire's sample index, so a second run that continued the first
                // one's numbering would look to the host like one long run with
                // a hole where the stop happened -- fabricated loss, reported by
                // a healthy board. Zero is not an arbitrary reset; it is the
                // claim that this run began at its own first sample.
                _t0Micros = 0;
                if (CaptureDatagrams) _captured.Clear();
                // START's ACK carries the SESSION ID, not an empty body: the
                // host reads body[0] as the sid every data datagram must carry
                // and refuses a zero or missing one. A simulator that answered
                // with an empty body would be refused before a byte of data,
                // which would look like a simulator failure and is really the
                // protocol doing its job.
                RespondLocked(cmd, seq, EnfProtocol.StOk, new[] { SessionId });
            }
            _runRequested = true;
        }

        // =====================================================================
        // Responses
        // =====================================================================

        private void Respond(byte cmd, byte seq, byte status, byte[] body)
        {
            lock (_gate) RespondLocked(cmd, seq, status, body);
        }

        /// <summary>
        /// Raise one CTL response the way the board does: as an ENFS datagram
        /// on the STREAM plane, [stream header 12 B][ChCtlResponse chunk].
        ///
        /// THIS IS THE WHOLE SEAM IN ONE METHOD. Everything the host reads
        /// during Open (PING, GET_INFO, the SET echo, START's sid) arrives
        /// through the same DatagramReceived event as the sample data, goes
        /// through the same bounded dispatch queue, and is picked apart by the
        /// same EnfStreamParser. Control-plane delivery through a side channel
        /// would have been the shortcut his order ruled out — and the first
        /// casualty would have been the parser's own response handling, which
        /// this instrument exists to exercise at rates the bench cannot reach.
        ///
        /// Called under _gate only to make the datagram sequence monotonic; the
        /// handler is raised outside it so a slow consumer cannot deadlock a
        /// command write against the stream.
        /// </summary>
        private void RespondLocked(byte cmd, byte seq, byte status, byte[] body)
        {
            // No _open gate: see Write(). The command plane is always ready
            // because there is no handle to acquire; a dropped answer here would
            // surface as a handshake timeout.
            byte[] header = EnfProtocol.StreamHeader(0, 0, _dseq++);
            byte[] chunk = EnfProtocol.CtlResponseChunk((byte)(cmd | 0x80), seq, status, body);
            byte[] dg = new byte[header.Length + chunk.Length];
            Buffer.BlockCopy(header, 0, dg, 0, header.Length);
            Buffer.BlockCopy(chunk, 0, dg, header.Length, chunk.Length);
            PendingResponses.Add(dg);
        }

        private byte[] BuildInfoBody()
        {
            var body = new List<byte>();
            Append(body, EnfProtocol.Tlv(EnfProtocol.TagBoardId, AsciiBytes(BoardId)));
            Append(body, EnfProtocol.Tlv(EnfProtocol.TagFwVersion, AsciiBytes(Firmware)));
            Append(body, EnfProtocol.Tlv(EnfProtocol.TagModelName, AsciiBytes(BoardModel)));
            Append(body, EnfProtocol.TlvU8(EnfProtocol.TagAdcCount, (byte)_channelCount));
            Append(body, EnfProtocol.TlvU16(EnfProtocol.TagHwCaps, 0x0000));
            // R286b: the two numbers that decide every rate this device is
            // allowed to run, both announced rather than inherited.
            //
            // The BUDGET is what the host's admission gate enforces. It is not
            // the real board's 10,000,000 B/s, because the Ethernet is the one
            // thing this instrument removes: charging the run for a link that
            // is not in it would refuse exactly the rates the instrument was
            // built to test. The figure announced is the budget of a link that
            // COULD carry the dial — see SimulatedEnfSignalOptions.
            //
            // The CEILING is the converter the host believes is behind the
            // protocol, and it is read AT FACE VALUE -- no clamp to the host's
            // 24 MS/s mode-0 ladder cap. Announcing 40 MS/s is what lets the
            // host admit a 30 MS/s request at all; without the tag, the
            // board-ID string would say "not an H743" and the 24 MS/s default
            // would apply by accident rather than by statement. A clamp would
            // put that same accidental 24 back, which is why it is forbidden
            // (static_checks pins the absence).
            // ANNOUNCED EXACTLY AS CONFIGURED. R286t's first draft inflated this
            // to whatever the wire needed; two core self-tests caught it (the
            // operator's 125 became 126, and a deliberate 10 MB/s budget could
            // no longer refuse anything), so the inflation is gone. The budget
            // is the operator's number and the host enforces that number.
            long budget = _signalOptions.LinkBudgetBytesPerSecond;
            if (budget < 100000L) budget = 100000L;
            // R286t: the tag is u32, so the announced figure saturates at 4.29
            // GB/s rather than wrapping to a small number that would refuse every
            // high-rate run. The session's own log prints the untruncated figure,
            // which is where a >4.29 GB/s claim is auditable.
            Append(body, EnfProtocol.TlvU32(EnfProtocol.TagLinkBudgetBps,
                (uint)Math.Min(budget, (long)uint.MaxValue)));
            // R294: AND THE TRUE FIGURE, AS u64 -- exactly as 0x6C does for the
            // ceiling. Without this, a 100 Gbit link (12.5 GB/s) announced
            // 4.29 GB/s, the host enforced the announcement, and 2 GS/s x 3 ch
            // was refused by a link that could carry twice it. The saturation is
            // a FIELD limit, and a field limit must never become a capability.
            if (budget > (long)uint.MaxValue)
            {
                Append(body, EnfProtocol.TlvU64(EnfProtocol.TagLinkBudgetBps64, (ulong)budget));
            }
            // R286t: THE CEILING MUST COVER THE DIAL, INCLUDING THE ORDERED RANGE.
            //
            // AdvertisedCeilingHz defaults to 40 MS/s, which is right for the
            // bench and wrong for the ordered range: a 10 GS/s session would
            // announce a 40 MS/s converter and the host would refuse its own
            // device for exceeding a ceiling the simulator itself wrote. The
            // tag is a u32, so a GS/s ordered rate cannot be announced raw --
            // the announced ceiling is the ceiling of the WIRE grid (rate/K),
            // which is the rate the protocol actually carries and the rate the
            // analyser's decimated grid is built on.
            uint announcedCeiling = AnnouncedCeilingHz();
            // The u32 tag cannot express a GS/s ceiling either (it can: u32 holds
            // 4.29 G, so a 4.29 GS/s wire grid fits exactly). Beyond that the
            // ceiling saturates and the log says so rather than wrapping to a
            // small number that would refuse every run.
            Append(body, EnfProtocol.TlvU32(EnfProtocol.TagAdcCeilingHz, announcedCeiling));
            // R287: the true figure, as u64. The u32 tag above saturates at
            // 4.29 GS/s; the simulated converter is stated to 10 GS/s, and a tag
            // that wraps to a small number would refuse every run above it. Old
            // firmware never sends 0x6C and the host treats absence as "no wider
            // figure", so this is additive on the wire.
            double exactCeiling = AnnouncedCeilingHzExact();
            if (exactCeiling > 0.0)
            {
                Append(body, EnfProtocol.TlvU64(EnfProtocol.TagAdcCeilingHz64,
                    exactCeiling >= 1.8446744e19 ? ulong.MaxValue : (ulong)Math.Round(exactCeiling)));
            }
            // The two lwIP knobs, so the R285 boot line has something to print
            // and a >10 MS/s run proves the host reads it. 32768 is what the
            // board would be flashed with after docs/ETH_BRINGUP.md step 2b.
            var window = new byte[8];
            PutU32(window, 0, 32768u);
            PutU32(window, 4, 32768u);
            Append(body, EnfProtocol.Tlv(EnfProtocol.TagTcpWindow, window));
            Append(body, EnfProtocol.TlvU32(EnfProtocol.TagAdcRevision, 0x1003u));
            Append(body, EnfProtocol.TlvU32(EnfProtocol.TagSdramBytes, 32u * 1024u * 1024u));
            // R287: DECLARE THE PACKED WIDTHS, OR 10/12/14 BITS CAN NEVER BE USED.
            //
            // EnfDevice only chooses FmtPackedRaw when TagPackedRawCaps says the
            // width is available (_packedRawWidths & widthFlag). This board never
            // sent the tag, so it announced three ADCs that could only ever be 8
            // or 16 bits wide -- and the host was right to refuse the rest. The
            // tag is [version][width mask] with bits 0/1/2 = 10/12/14, exactly as
            // ReadPackedRawWidths parses it. 16-bit packed remains the lossless
            // escape the parser already understands.
            Append(body, EnfProtocol.Tlv(EnfProtocol.TagPackedRawCaps,
                new byte[] { EnfProtocol.PackedRawVersion, 0x07 }));
            Append(body, EnfProtocol.TlvU32(EnfProtocol.TagVrefUv,
                (uint)Math.Round(_signalOptions.VrefVolts * 1000000.0)));
            return body.ToArray();
        }

        /// <summary>The GET_CONFIG / SET_ACQ_CONFIG echo: [crc16 LE][TLVs].
        ///
        /// THE CHECKSUM IS NOT DECORATION. <see cref="EnfProtocol.TryVerifyConfigEcho"/>
        /// verifies it before it reads a single value, and the device calls
        /// that verifier on every Configure — so an echo without its CRC is
        /// not a weaker answer, it is a REFUSED one ("checksum mismatch (echo
        /// corrupt or stale)"). Building the body without it would have made
        /// the simulator fail at the first SET, in the host, looking like a
        /// host bug. The four required tags (channels / resolution / rate /
        /// transfer) are exactly the four the verifier insists on, plus K,
        /// which the host checks for the aggregate modes.
        /// </summary>
        private byte[] BuildConfigBody()
        {
            uint rate = _rateHz == 0 ? _signalOptions.RateHz : _rateHz;
            int mask = _channelsMask == 0 ? ((1 << _activeChannels) - 1) : _channelsMask;
            var tlvs = new List<byte>();
            Append(tlvs, EnfProtocol.TlvU8(EnfProtocol.TagChannels, (byte)mask));
            Append(tlvs, EnfProtocol.TlvU8(EnfProtocol.TagResolution, (byte)_resolution));
            Append(tlvs, EnfProtocol.TlvU32(EnfProtocol.TagRate, rate));
            // R295: SAY WHICH TIMEBASE THIS IS.
            //
            // His log: "dial 20000.00 M  grid 4294.97 M", 80 of 115 degraded
            // lines with meas=-,-,-. Two different numbers, one word for both,
            // and no way from the outside to tell whether the grid was wrong or
            // the dial was a mirage.
            //
            // The board synthesises at `rate` (SenderLoopCore constructs its
            // generator with it), so `rate` is the generation timebase and the
            // grid is RIGHT to use it. What was missing is that nothing on the
            // wire said so: an operator who dialled 20 GS/s saw 4.29 and had no
            // statement anywhere that the device had decimated by K on purpose.
            //
            // 0x6E states the dial, 0x6F states the grid, and the two are sent
            // ONLY when they differ -- so every session at or below 4.29 GS/s
            // emits exactly the bytes it emitted before this round.
            double orderedRate = _signalOptions.EffectiveOrderedRateHz;
            if (orderedRate > 0.0 && orderedRate > (double)rate * 1.0001)
            {
                Append(tlvs, EnfProtocol.TlvU64(EnfProtocol.TagOrderedRateHz64,
                    (ulong)Math.Round(orderedRate)));
                Append(tlvs, EnfProtocol.TlvU64(EnfProtocol.TagGenerationRateHz64,
                    (ulong)rate));
            }
            Append(tlvs, EnfProtocol.TlvU8(EnfProtocol.TagMode, 0));
            Append(tlvs, EnfProtocol.TlvU8(EnfProtocol.TagTransfer, EnfProtocol.TmRaw));
            Append(tlvs, EnfProtocol.TlvU16(EnfProtocol.TagDecimK, 1));
            byte[] tags = tlvs.ToArray();
            ushort ck = EnfProtocol.Crc16(tags, 0, tags.Length);
            var body = new byte[2 + tags.Length];
            body[0] = (byte)(ck & 0xFF);
            body[1] = (byte)((ck >> 8) & 0xFF);
            Buffer.BlockCopy(tags, 0, body, 2, tags.Length);
            return body;
        }

        private static void Append(List<byte> body, byte[] tlv)
        {
            if (tlv != null && tlv.Length > 0) body.AddRange(tlv);
        }

        // =====================================================================
        // IEnfDatagramSource — the stream plane
        // =====================================================================

        /// <summary>
        /// Stream receive-pump errors. Structurally ZERO for this source, and
        /// that is not a stub: there is no socket to time out on, no buffer to
        /// overrun and no peer to lose. The only thing that can fail on this
        /// path is a CONSUMER throwing, which is counted separately as
        /// <see cref="HandlerFaults"/> and reported through
        /// <see cref="HandlerFault"/> — so folding it in here would double-count
        /// it and leave the host's timeout message blaming a socket that does
        /// not exist.
        ///
        /// (An earlier draft carried a private `_receiveErrors` field for this
        /// and never assigned it: CS0649, i.e. a counter that would have read a
        /// confident zero forever. Deleted — a number nobody can write is worse
        /// than a number the contract says is fixed zero.)
        /// </summary>
        public int ReceiveErrors { get { return 0; } }

        public long ForeignDatagrams { get { return 0; } }

        public event Action<byte[], int> DatagramReceived;

        public void Start()
        {
            // The host calls this when it opens the stream plane; the sender
            // thread belongs to a RUN, not to Open, so there is nothing to do
            // here beyond refusing to lose the subscription.
        }

        public void Stop()
        {
            StopSender();
        }

        public long HandlerFaults { get { return Interlocked.Read(ref _handlerFaults); } }

        public event Action<Exception, Action<byte[], int>, int, uint, long> HandlerFault;
        public event Action<Exception> ReceiveFailed;

        public void BeginAcquisitionDiagnostics()
        {
            lock (_gate)
            {
                _diagDatagrams = 0;
                _diagBytes = 0;
                _diagQueueHigh = 0;
            }
        }

        public string EndAcquisitionDiagnostics(string phase)
        {
            long dg, bytes, high;
            double seconds;
            lock (_gate)
            {
                dg = _diagDatagrams;
                bytes = _diagBytes;
                high = _diagQueueHigh;
                seconds = _clock.Elapsed.TotalSeconds;
            }
            // Same shape as the real ingress lines so a bench can compare a
            // simulated run with a hardware one line for line. It says
            // SIMULATED in the first field, because a log that cannot tell the
            // two apart is worse than no log.
            return "SIM ingress (" + phase + "): link_claim=\"" + _signalOptions.LinkClaim + "\""
                + " datagrams=" + dg
                + " bytes=" + bytes
                + " qhigh=" + high
                + " elapsed_s=" + seconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                + " sent_windows=" + Interlocked.Read(ref _windowsSent)
                + " grid_samples=" + Interlocked.Read(ref _emittedGrid)
                + " (no link, no hardware: this is the simulator's own count)";
        }

        // =====================================================================
        // The sender: one window at a time, on an ABSOLUTE schedule
        // =====================================================================

        private void StartSender()
        {
            // A repeated START (the host retries one that timed out) must not
            // stack senders: two would double the rate and make the log's
            // achieved number meaningless. Stopping first also joins, so the
            // previous sender has genuinely ended before the new one starts.
            StopSender();
            uint rate;
            int perChannel;
            int[] active;
            lock (_gate)
            {
                rate = _rateHz == 0 ? _signalOptions.RateHz : _rateHz;
                // ONLY the channels the host enabled, in mask order. The host
                // validates data against the mask it asked for, so a board that
                // sent all three regardless would produce channels it never
                // requested -- data the host must reject, and a run that looks
                // broken for a reason nothing in the log explains.
                var chosen = new List<int>();
                for (int c = 0; c < _channelCount; c++)
                    if ((_channelsMask & (1 << c)) != 0) chosen.Add(c);
                if (chosen.Count == 0) for (int c = 0; c < _channelCount; c++) chosen.Add(c);
                active = chosen.ToArray();
                // R287: the window size follows the WIDTH, so a 12-bit datagram
                // is as full as an 8-bit one instead of a quarter emptier.
                perChannel = SimulatedEnfWire.MaxSamplesPerDatagramForWidth(active.Length, _bits);
            }
            if (rate == 0 || perChannel <= 0)
            {
                lock (_gate) _streaming = false;
                return;
            }
            _senderStop = false;
            lock (_gate)
            {
                _firstWindowAtSeconds = -1.0;
                _windowsSent = 0; _emittedGrid = 0;
                _encodeTicks = 0; _publishTicks = 0; _timedWindows = 0;
                _signalTicks = 0; _wireTicks = 0; _wireBytes = 0;
            }
            _clock.Restart();
            _sender = new Thread(delegate () { SenderLoop(rate, perChannel, active); });
            _sender.IsBackground = true;
            _sender.Name = "SIM ENF stream (" + (rate / 1000000.0).ToString("0.###") + " MS/s)";
            _sender.Priority = ThreadPriority.AboveNormal;
            _sender.Start();
        }

        /// <summary>The run is live: START was ACKed and no STOP has been seen.
        ///
        /// Read by the sender between windows. `_senderStop` alone is enough to
        /// END the thread, but it is set by the JOIN in StopSender — by which
        /// point the sender may already be inside a burst of catch-up windows.
        /// This flag is cleared by STOP the moment the command is parsed, so the
        /// ACK the host receives is guaranteed to be the last word: no sample
        /// datagram can follow it.</summary>
        private bool RunActive()
        {
            return _streaming && !_senderStop;
        }

        private void StopSender()
        {
            Thread t;
            _senderStop = true;
            // The generator dies with the sender; a retune arriving afterwards
            // must not reach a thread that has ended.
            _liveSignal = null;
            t = _sender;
            _sender = null;
            if (t != null && !object.ReferenceEquals(Thread.CurrentThread, t))
            {
                if (!t.Join(2000))
                {
                    Enf.OcsFFT.Core.Log.Warn("SIM: stream sender did not stop within 2 s; it is a background thread and will exit on its own.");
                }
            }
        }

        /// <summary>
        /// The send loop. Wrapped whole: an exception escaping a thread's entry
        /// point in .NET TERMINATES THE PROCESS on a modern runtime, and a
        /// simulator that can kill the application is worse than one that
        /// stalls. A fault here is reported through <see cref="ReceiveFailed"/>
        /// — the interface's own channel for "the source has died" — so the host
        /// hears about it instead of watching a run freeze with an empty log.
        /// (This is also what makes that event not a subscription nobody raises:
        /// CS0067 was pointing at a hole, not at dead weight.)
        /// </summary>
        private void SenderLoop(uint rate, int samplesPerWindow, int[] active)
        {
            try
            {
                SenderLoopCore(rate, samplesPerWindow, active);
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref _handlerFaults);
                Action<Exception> fail = ReceiveFailed;
                if (fail != null)
                {
                    try { fail(ex); }
                    catch { /* an observer must not take the process down */ }
                }
                Enf.OcsFFT.Core.Log.Error("SIM: the stream sender faulted and has stopped: "
                    + ex.GetType().Name + ": " + ex.Message
                    + " — the run is dead, not slow; this is a SIMULATOR fault, not the board's");
            }
        }

        /// <summary>R287: a reusable 16-bit code window. The generator writes
        /// little-endian int16 into <see cref="Bytes"/>; the packer needs those
        /// same values as shorts. Reinterpreting a byte[] as a short[] would need
        /// an unsafe cast, so the read-back is explicit and allocation-free —
        /// which matters because it runs once per channel per window.
        /// </summary>
        private sealed class CodeBuffer
        {
            public short[] Codes;
            public byte[] Bytes;
            public void ReadBack(int count)
            {
                byte[] b = Bytes;
                short[] c = Codes;
                for (int i = 0, j = 0; i < count; i++, j += 2)
                    c[i] = unchecked((short)(b[j] | (b[j + 1] << 8)));
            }
        }

        private void SenderLoopCore(uint rate, int samplesPerWindow, int[] active)
        {
            // R286u: THE ENGINE RUNS AT THE RATE THIS RUN AGREED ON. The old call
            // passed only the options, so the generator derived its phase step
            // from the rate the simulator was BUILT with while the loop below
            // emitted at `rate` -- and every tone came out multiplied by the
            // ratio. That is his "10 MS/s run, metric says 2.5 MHz": a step built
            // for a 10 MS/s engine, emitted at 40 MS/s, reads 4x high.
            var signal = new SimulatedEnfSignal(_signalOptions, _bits, (double)rate);
            // R294: THE RUN STARTS FROM WHAT THE BOARD IS SET TO NOW, NOT FROM
            // WHAT IT WAS SET TO AT OPEN.
            //
            // Without this, every Start rebuilt the generator from the session's
            // opening options and threw away anything he had changed live -- which
            // is exactly the "it goes back to the simulation board's defaults"
            // he reported. The retune is applied through the SAME entry point the
            // live path uses, so a start and a live change cannot describe
            // different boards.
            SimulatedChannelOptions[] appliedChannels = EffectiveChannels();
            if (_appliedChannels != null)
                signal.Retune(appliedChannels, EffectiveCommonNoiseCodes());
            // R290: the chain the operator set BEFORE pressing Start applies to
            // this run. Without this line the impairment fields would only work
            // during a live run, i.e. the panel would appear to ignore them until
            // it was already started -- the kind of one-way control that reads as
            // a broken feature.
            SimulatedImpairments pending = _pendingImpairments;
            if (pending != null) signal.SetImpairments(pending);
            // R288: THE SENDER'S GENERATOR IS THE ONE A RETUNE REACHES. Published
            // before the first window so a live change can never land on an
            // instance that is not the one emitting.
            _liveSignal = signal;
            var channelIds = new byte[active.Length];
            var blocks = new byte[active.Length][];
            // R287: THE BLOCK IS THE WIDTH'S SIZE, NOT A GUESS. At 10/12/14 bits
            // the wire carries packed samples, so a 478-sample block is ceil(478
            // x 12 / 8) = 717 bytes, not 956. Sizing it from samples x 2 would
            // announce chunk lengths the host then rejects as malformed -- which
            // is exactly how a width that "exists" ends up unusable.
            bool packed = SimulatedEnfSignalOptions.UsesPackedRaw(_bits);
            int blockBytes = packed
                ? EnfPackedAdc.EncodedLength(_bits, samplesPerWindow)
                : samplesPerWindow * _bytesPerSample;
            for (int i = 0; i < active.Length; i++)
            {
                channelIds[i] = (byte)active[i];
                blocks[i] = new byte[blockBytes];
            }
            // The scratch the packer reads: one window of signed 16-bit codes and
            // the byte view of it, allocated ONCE so the hot loop allocates
            // nothing per window. EncodeInto writes little-endian int16, which is
            // exactly the signed value the packer narrows.
            var codes = packed ? new short[samplesPerWindow] : null;
            var codeBytes = packed ? new byte[samplesPerWindow * 2] : null;
            var codeScratch = packed
                ? new CodeBuffer { Codes = codes, Bytes = codeBytes } : null;

            double microsPerWindow = samplesPerWindow * 1000000.0 / rate;
            _lastWindowMicros = microsPerWindow;
            long window = 0;
            var burstClock = new Stopwatch();

            // BOTH conditions, and this is the whole STOP contract in one line.
            // `_senderStop` alone is only set by the join INSIDE StopSender, so a
            // loop guarded by it alone would keep producing between the STOP ACK
            // and the join — samples arriving after the ACK that ended the run.
            // `RunActive()` reads the flag STOP clears the instant the command is
            // parsed, which is what makes "no datagram follows the ACK" true.
            while (RunActive())
            {
                // How many windows SHOULD have been emitted by now? Derived from
                // the absolute deadline so an OS hiccup is caught up, never
                // accumulated. At 30 MS/s with 478-sample windows a window is
                // due every 15.9 us, so most iterations emit several.
                long due = (long)(_clock.Elapsed.TotalMilliseconds * 1000.0 / microsPerWindow);
                // THE CATCH-UP CEILING, AND WHY IT IS 64 AND NOT 1.
                //
                // Unbounded, a host stall long enough to leave the deadline
                // seconds behind turns the next iteration into ONE burst that
                // tries to close the whole gap: his log measured 30 MS/s running
                // at 4.756 -- a sixth -- because a handful of such bursts ate
                // the run.
                //
                // Bounded at ONE window, the other extreme is just as wrong and
                // his next run proved it: 10 MS/s reported 2.604. The first
                // windows after thread start and JIT are slow, and a sender that
                // may only ever close ONE window of debt can never recover that
                // time -- so the whole run inherits the cost of its worst few
                // milliseconds, permanently.
                //
                // 64 windows (30.6k samples at 3 ch / 8 bit, ~3 ms at 10 MS/s)
                // is the debt a short hiccup creates and a healthy sender can
                // genuinely repay. Past that the gap is not a hiccup, and
                // pretending to close it is how a burst manufactures a stall.
                const long MaxCatchUpWindows = 64;
                if (due > window + MaxCatchUpWindows) due = window + MaxCatchUpWindows;
                if (Unpaced) due = window + 1;
                if (due <= window)
                {
                    // Nothing due yet: yield. `Sleep(0)` rather than 1 ms because
                    // at 30 MS/s a window is due every 15.9 us — a 1 ms sleep
                    // would make the SLEEP the thing that sets the rate, and the
                    // achieved number the bench reads would be the operating
                    // system's timer resolution, not the instrument's.
                    Thread.Sleep(0);
                    continue;
                }

                burstClock.Restart();
                while (window < due && !_senderStop && RunActive())
                {
                    long firstSample = window * samplesPerWindow;
                    long stageStart = Stopwatch.GetTimestamp();
                    if (packed)
                    {
                        // The generator writes signed 16-bit codes; the packer
                        // narrows them to the converter's width. Both halves are
                        // the same law EnfPackedAdc.DecodeSegmentInto applies in
                        // reverse on the host, and the self-test asserts the round
                        // trip at every legal width.
                        for (int i = 0; i < active.Length; i++)
                        {
                            signal.EncodeInto(active[i], firstSample, samplesPerWindow,
                                codeScratch.Bytes, 0);
                            codeScratch.ReadBack(samplesPerWindow);
                            EnfPackedAdc.EncodeInto(_bits, codeScratch.Codes, 0,
                                samplesPerWindow, blocks[i], 0);
                        }
                    }
                    else
                    {
                        for (int i = 0; i < active.Length; i++)
                            signal.EncodeInto(active[i], firstSample, samplesPerWindow, blocks[i], 0);
                    }
                    long afterSignal = Stopwatch.GetTimestamp();

                    var simWindow = new SimulatedWindow
                    {
                        FirstSample = firstSample,
                        Count = samplesPerWindow,
                        Blocks = blocks
                    };
                    long stamp = SimulatedEnfWire.GridTimestamp(
                        unchecked((ulong)_t0Micros), unchecked((ulong)firstSample), rate);
                    // dseq is the SESSION datagram sequence, not the window
                    // number: they are equal today because one window is one
                    // datagram, but the wire field is defined as the former and
                    // the host's gap ledger reads it as such (R285/R287). Making
                    // that explicit here is what keeps a future two-datagram
                    // window from silently reporting a gap on every window.
                    byte[] dg = SimulatedEnfWire.Encode(simWindow, SessionId,
                        unchecked((uint)_streamDseq), _format, channelIds, stamp);
                    long afterEncode = Stopwatch.GetTimestamp();

                    Publish(dg);
                    long afterPublish = Stopwatch.GetTimestamp();
                    Interlocked.Add(ref _signalTicks, afterSignal - stageStart);
                    Interlocked.Add(ref _wireTicks, afterEncode - afterSignal);
                    Interlocked.Add(ref _wireBytes, dg.Length);
                    Interlocked.Add(ref _encodeTicks, afterEncode - stageStart);
                    Interlocked.Add(ref _publishTicks, afterPublish - afterEncode);
                    Interlocked.Increment(ref _timedWindows);
                    // AFTER the send, never before: a number spent on a datagram
                    // that never left would show up as a gap in the host's
                    // ledger, i.e. as fabricated sample loss.
                    Interlocked.Increment(ref _streamDseq);
                    window++;
                }
                LastEmitBurstMs = burstClock.Elapsed.TotalMilliseconds;

                lock (_gate)
                {
                    if (_firstWindowAtSeconds < 0.0 && window > 0) _firstWindowAtSeconds = _clock.Elapsed.TotalSeconds;
                    _windowsSent = window;
                    _emittedGrid = window * samplesPerWindow;
                    if (_emittedGrid > _diagQueueHigh) _diagQueueHigh = _emittedGrid;
                }
            }
        }

        /// <summary>One data window: counted, then raised.</summary>
        private void Publish(byte[] dg)
        {
            // R288 (HIS ORDER): A CHANNEL CAN BE UNPLUGGED WHILE THE RUN IS LIVE.
            //
            // The host keeps its mask fixed for the run (it validates every
            // datagram's channel count against it), so changing the mask mid-run
            // would make the two ends disagree about the wire format -- the one
            // thing a real board cannot do either. What a real bench does instead
            // is STOP AND RESTART, and so does this: the request is queued here
            // and the run is ended honestly, with the new mask applied to the
            // next start. The alternative -- silently dropping a channel's
            // datagrams under a fixed mask -- would show up in the host as
            // fabricated loss on a healthy link.
            //
            // R294: NOTHING SETS _restartRequested ANY MORE, AND THAT IS THE
            // POINT. Its only setter was ApplyLive's per-channel mask derivation,
            // which mistook "unplugged an input" for "the frame got shorter" and
            // stopped his run. The machinery stays because a REAL mask change
            // would still need exactly this honest stop; it is now reached only
            // by whoever genuinely changes the frame's channel count.
            bool restart;
            lock (_gate) restart = _restartRequested;
            if (restart)
            {
                RaiseDatagram(dg);
                RequestRestartNow();
                return;
            }
            if (CaptureDatagrams)
            {
                lock (_gate) _captured.Add(dg);
            }
            lock (_gate)
            {
                _diagDatagrams++;
                _diagBytes += dg.Length;
                _bytesSent += dg.Length;
            }
            // dseq is the SESSION datagram sequence and is advanced by the
            // ENCODER's caller for data (below) and by RespondLocked for
            // answers; RaiseDatagram itself deliberately does not touch it, so a
            // retried or re-raised datagram cannot silently skip a number and
            // manufacture a gap in the host's ledger.
            RaiseDatagram(dg);
        }

        /// <summary>
        /// The ONE place a datagram leaves this class — samples and control
        /// answers alike. Keeping it single is the point: if the CTL responses
        /// and the sample windows took different exits, the host would exercise
        /// two paths and a defect in one would hide behind the other.
        ///
        /// The handler is called on the writer/sender thread, which is exactly
        /// what the socket sources do (their receive pump calls it on its own
        /// thread), so the host's dispatch-queue law is under test here too.
        /// </summary>
        private void RaiseDatagram(byte[] dg)
        {
            Action<byte[], int> handler = DatagramReceived;
            if (handler == null) return;
            try
            {
                handler(dg, dg.Length);
            }
            catch (Exception ex)
            {
                // A consumer fault is the HOST's problem and must be counted, not
                // swallowed: the real sources report it the same way and the
                // device raises it once as an error.
                Interlocked.Increment(ref _handlerFaults);
                Action<Exception, Action<byte[], int>, int, uint, long> fault = HandlerFault;
                if (fault != null)
                {
                    try { fault(ex, handler, dg.Length, SessionId, unchecked((uint)_streamDseq)); }
                    catch { /* a fault observer must never take the sender down */ }
                }
            }
        }

        private static byte[] AsciiBytes(string s)
        {
            return System.Text.Encoding.ASCII.GetBytes(s ?? string.Empty);
        }

        private static void PutU32(byte[] b, int off, uint v)
        {
            b[off] = (byte)(v & 0xFF);
            b[off + 1] = (byte)((v >> 8) & 0xFF);
            b[off + 2] = (byte)((v >> 16) & 0xFF);
            b[off + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static int CountBits(int mask)
        {
            int n = 0;
            for (int i = 0; i < 8; i++) if ((mask & (1 << i)) != 0) n++;
            return n;
        }
    }
}
