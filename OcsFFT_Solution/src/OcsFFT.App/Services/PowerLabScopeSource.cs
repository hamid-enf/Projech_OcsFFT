// =====================================================================
// ENF OcsFFT — App / Services / PowerLabScopeSource.cs
// ---------------------------------------------------------------------------
// Round-28 (the owner's probe brief): the Power Lab's CH1..CH3 probes
// resample their sub-step trace to a uniform 20 kHz grid and feed it
// here — the chart-facing twin of the ScopeTapHub feed (the hub feeds
// the spectrum/analyzer sections; this ring feeds the scope WINDOW's
// _sources[], which the AUTO sweep pulls when no hardware source owns
// the channel). One ring per scope channel, newest last, bounded, no
// allocation on the hot path — the ScopeTapHub ring's shape, sized for
// a bench trace instead of a 2^18 FFT block.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>Live Power Lab probe streams as scope ISampleSources.</summary>
    public static class PowerLabScopeSource
    {
        // ---------------------------------------------------------- 
        // The INTERNAL SCOPE SESSION (round-28e) — the Environment
        // dock's settings, the Instrument Studio "Open Session"
        // pattern applied to the bench feed: link, sample rate,
        // ADC width and data length are the session's own facts and
        // every consumer (the feed's resample grid, the hub header,
        // the scope's latch) reads them from here. Session-only UI
        // state, like the scope's dock box — nothing is serialized.
        // ----------------------------------------------------------

        /// <summary>The session's sample rate — the feed resamples
        /// the probe trace onto exactly this grid, the hub header
        /// declares it, and the scope's latch adopts it (auto
        /// TIME/DIV re-selects against it, so the window always
        /// contains real samples). Round-32: the default matches the
        /// session combo's default (1 MS/s). Round-34: this rate is
        /// the SCOPE's ADC grid only — the feed resamples the sim's
        /// true-timestamped trace onto it, the engine never sees
        /// it (no engine↔scope dependency; his architecture rule).</summary>
        public static double RateHz = 1000000.0;

        /// <summary>The session's ADC width in bits — the hub
        /// header's ResolutionBits (the analyzers' quantization
        /// floor / ENOB math reads it; 0 would mean unknown).
        /// Round-32: the combo offers8 and16, default16 — the
        /// honest bench number.</summary>
        public static int SessionBits = 16;

        /// <summary>The Open/Close SESSION latch (round-32, the
        /// owner's key requirement): Open = the bench feed drives
        /// the main scope; Close = the main scope falls back to the
        /// PHYSICAL board while the sim keeps running — "the
        /// board's feed is its own thing".</summary>
        // Round-39 (the owner's default): the session ships CLOSED —
        // the main scope reads the PHYSICAL board until he presses
        // "Open session"; only then does the bench feed own it.
        public static volatile bool SessionOpen = false;

        /// <summary>Round-39: PowerLab Run/Stop asks the main scope
        /// to follow (session-open only — raised on the UI thread,
        /// the scope window subscribes). Pause is deliberately NOT
        /// synced: each side keeps its own pause semantics.</summary>
        public static event Action<bool> RunSyncRequested;

        /// <summary>Raised when the user opens or closes the bench
        /// session.  An active scope must re-latch at this boundary,
        /// not only on its next explicit Run press.</summary>
        public static event Action<bool> SessionOpenChanged;

        public static void SetSessionOpen(bool open)
        {
            if (SessionOpen == open) return;
            SessionOpen = open;
            var handler = SessionOpenChanged;
            if (handler != null) handler(open);
        }

        public static void RequestRunSync(bool run)
        {
            // Starts require an open session.  Stops do not: closing
            // the session must not strand a bench-owned scope run.
            if (run && !SessionOpen) return;
            var handler = RunSyncRequested;
            if (handler != null) handler(run);
        }

        /// <summary>The session's link label — shown in the scope's
        /// hint and the run log, the sim:// analogue for the bench
        /// feed.</summary>
        public static string SessionLink = "bench://powerlab";

        /// <summary>Data length: seconds of trace kept in the ring
        /// (the scrollback the scope can pull).</summary>
        public static double SessionBufferSeconds = 2.0;

        /// <summary>Apply new session settings from the Environment
        /// dock. Rebuilds the rings for the new rate — but never
        /// under a live feed (the running scope keeps its sources);
        /// the rebuild then happens at the next Play.</summary>
        public static string LastSessionError { get; private set; } = "";

        public static bool ApplySession(double rateHz, int bits,
            string link)
        {
            // Validate the whole request atomically.  Silently keeping
            // the old rate/bits/link made a refused edit look applied.
            if (double.IsNaN(rateHz) || double.IsInfinity(rateHz)
                || rateHz < 1000.0 || rateHz > 100e6)
            {
                LastSessionError = "sample rate must be finite and between 1 kHz and 100 MS/s";
                return false;
            }
            if (bits != 8 && bits != 16)
            {
                LastSessionError = "ADC width must be 8 or 16 bits";
                return false;
            }
            if (string.IsNullOrWhiteSpace(link))
            {
                LastSessionError = "session link cannot be empty";
                return false;
            }
            // Round-25 refused rates beyond1 MS/s because the
            // sub-step trace carried <=512 raw points per33 ms
            // tick. Round-32/34: the trace is a true-timestamp
            // linear resample onto THIS rate (the scope's ADC
            // grid — the engine marches on its own accuracy grid
            // and never hears about the rate), so the honest
            // range is1 kHz … 100 MS/s — the owner's board does
            // 60-70 GS/s in hardware; the software must not
            // pretend1 MS/s is the ceiling. Out-of-range rates
            // are refused by name (the R286t law), not clamped
            // silently.
            LastSessionError = "";
            if (_simRunning)
            {
                // Queue a complete settings epoch.  Changing the global
                // RateHz now would make the existing sampler, ring and
                // planar feed disagree about their timebase.
                _pendingRateHz = rateHz;
                _pendingSessionBits = bits;
                _pendingSessionLink = link.Trim();
                _sessionChangePending = true;
                return true;
            }
            RateHz = rateHz;
            SessionBits = bits;
            SessionLink = link.Trim();
            _sessionChangePending = false;
            RebuildRings();
            return true;
        }

        private static volatile bool _rebuildPending;
        private static bool _sessionChangePending;
        private static double _pendingRateHz;
        private static int _pendingSessionBits;
        private static string _pendingSessionLink;

        /// <summary>True when a validated session edit is waiting for
        /// the next fresh simulation run.  The active rate remains the
        /// rate of the existing sampler and rings until then.</summary>
        public static bool SessionChangePending
        {
            get { return _sessionChangePending; }
        }

        private static void CommitPendingSession()
        {
            if (!_sessionChangePending) return;
            RateHz = _pendingRateHz;
            SessionBits = _pendingSessionBits;
            SessionLink = _pendingSessionLink;
            _sessionChangePending = false;
            _rebuildPending = true;
        }

        private static void RebuildRings()
        {
            lock (Channels)
            {
                for (int i = 0; i < Channels.Length; i++)
                    Channels[i] = null;   // recreated on next TryGet
            }
            _rebuildPending = false;
        }

        private static void ResetRings()
        {
            Ring[] snapshot;
            lock (Channels) { snapshot = (Ring[])Channels.Clone(); }
            for (int i = 0; i < snapshot.Length; i++)
                if (snapshot[i] != null) snapshot[i].Reset();
        }

        // A hard allocation ceiling is a memory-safety policy, not a
        // silent change to the requested timebase.  The default 1 MS/s
        // x 2 s session fits; unusually long/high-rate sessions get an
        // explicit warning with their effective retention below.
        private const int MaxRingCapacity = 1 << 22;

        /// <summary>Ring capacity for the current session: rate x
        /// data length.  Low-rate sessions are no longer padded to
        /// 65k samples; the ceiling is reported, never hidden.</summary>
        private static int RingCapacityFor()
        {
            double requested = RateHz * SessionBufferSeconds;
            if (double.IsNaN(requested) || requested <= 0.0) return 1;
            if (requested >= MaxRingCapacity) return MaxRingCapacity;
            long want = (long)Math.Ceiling(requested);
            if (want < 1) want = 1;
            return (int)want;
        }

        /// <summary>Effective seconds retained by the current ring,
        /// including an explicitly reported memory-ceiling clamp.</summary>
        public static double EffectiveBufferSeconds
        {
            get
            {
                return RateHz > 0.0 && !double.IsNaN(RateHz)
                    && !double.IsInfinity(RateHz)
                    ? RingCapacityFor() / RateHz : 0.0;
            }
        }

        /// <summary>Warning for the active or queued session when the
        /// requested rate x buffer duration exceeds the allocation
        /// ceiling.  Empty means the requested duration fits.</summary>
        public static string SessionCapacityWarning
        {
            get
            {
                double rate = _sessionChangePending ? _pendingRateHz : RateHz;
                double requested = rate * SessionBufferSeconds;
                if (double.IsNaN(requested) || double.IsInfinity(requested)
                    || requested <= MaxRingCapacity) return "";
                double effective = MaxRingCapacity / rate;
                return "ring history capped at "
                    + effective.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " s (requested "
                    + SessionBufferSeconds.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " s) to bound memory";
            }
        }

        /// <summary>Round-37: the current ring capacity — the feed
        /// produces at most this many samples per tick (the tail),
        /// since anything past it would be dropped on arrival.</summary>
        public static int RingCapacity
        {
            get { return RingCapacityFor(); }
        }
        private static readonly Ring[] Channels = new Ring[3];

        // The Power Lab window sets this while its simulation feeds
        // (Play..Stop — Pause keeps it true: the bench is attached,
        // just not advancing). The scope's Run latches onto the ring
        // while it is set; when it clears, scope Run goes back to the
        // standard board path.
        private static volatile bool _simRunning;

        /// <summary>True while the Power Lab simulation owns a feed
        /// AND the session latch is open. Round-32: a CLOSED
        /// session hands the main scope back to the physical board
        /// even while the bench sim still runs — the owner's
        /// Open/Close Session button.</summary>
        public static bool IsLive()
        {
            return _simRunning && SessionOpen;
        }

        /// <summary>Play/Stop hook from the Power Lab window.</summary>
        public static void SetSimRunning(bool running)
        {
            if (running && !_simRunning)
            {
                // A queued edit becomes active only at a fresh run
                // boundary, together with the new rings and sampler.
                CommitPendingSession();
                _simRunning = true;
                if (_rebuildPending) RebuildRings();
                else ResetRings();
                return;
            }
            _simRunning = running;
        }

        private sealed class Ring : ISampleSource
        {
            private readonly object _gate = new object();
            private readonly double[] _buf;
            private int _read;
            private int _write;
            private int _count;
            // Total samples produced into this ring since the last
            // reset.  This is deliberately not a Generate/drain count:
            // ISampleSource consumers use it to compare channel epochs.
            private long _emitted;
            // Round-36: samples the reader never saw (consumer behind
            // production for longer than the ring). SIMTICK prints the
            // running total — a dropout shows up here as a number
            // instead of a mystery gap on the chart.
            private long _dropped;

            public Ring() { _buf = new double[RingCapacityFor()]; }

            public double SampleRateHz { get { return RateHz; } }
            public long SamplesEmitted
            {
                get { lock (_gate) { return _emitted; } }
            }

            public long SamplesDropped
            {
                get { lock (_gate) { return _dropped; } }
            }

            public void Write(double[] chunk)
            {
                if (chunk == null || chunk.Length == 0) return;
                lock (_gate)
                {
                    _emitted += chunk.Length;
                    int cap = _buf.Length;
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        _buf[_write] = chunk[i];
                        _write = (_write + 1) % cap;
                        if (_count < cap) _count++;
                        else
                        {
                            _read = (_read + 1) % cap;  // drop oldest
                            _dropped++;
                        }
                    }
                }
            }

            public double[] Generate(int count)
            {
                if (count <= 0) return new double[0];
                lock (_gate)
                {
                    int cap = _buf.Length;
                    int n = count < _count ? count : _count;
                    if (n <= 0) return new double[0];
                    var outv = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        outv[i] = _buf[_read];
                        _read = (_read + 1) % cap;
                    }
                    _count -= n;
                    return outv;
                }
            }

            /// <summary>The newest `count` samples, READ-ONLY: no
            /// cursor moves, so a second observer (the AUTO sweep)
            /// sees the same tail the drain is consuming without
            /// punching a hole in it.</summary>
            public double[] PeekLast(int count)
            {
                lock (_gate)
                {
                    if (count <= 0 || _count == 0) return new double[0];
                    int take = count < _count ? count : _count;
                    int cap = _buf.Length;
                    var outv = new double[take];
                    int src = (_read + _count - take + cap) % cap;
                    for (int i = 0; i < take; i++)
                        outv[i] = _buf[(src + i) % cap];
                    return outv;
                }
            }

            public void Reset()
            {
                lock (_gate)
                {
                    _read = 0;
                    _write = 0;
                    _count = 0;
                    _emitted = 0;
                    _dropped = 0;
                }
            }
        }

        /// <summary>True when the scope's source IS this bench ring.
        /// The ring has exactly ONE consuming cursor — the rolling
        /// drain. AutoSweep must therefore peek instead of pull, or
        /// its per-second window steals samples from the 60 Hz
        /// display pull (the two readers fight and the chart goes
        /// ragged).</summary>
        public static bool IsBenchSource(ISampleSource source)
        {
            return source is Ring;
        }

        /// <summary>The LAST count samples of the channel's ring
        /// WITHOUT consuming them — the non-destructive read for a
        /// second observer (the AUTO sweep's window, the meters).</summary>
        public static double[] Peek(int channel, int count)
        {
            if (channel < 0 || channel > 2 || count <= 0)
                return new double[0];
            Ring ring;
            lock (Channels) { ring = Channels[channel]; }
            return ring == null ? new double[0] : ring.PeekLast(count);
        }

        /// <summary>The chart-facing source for scope channel 0..2
        /// (created on first attach); null for other channels.</summary>
        public static ISampleSource TryGet(int channel)
        {
            if (channel < 0 || channel > 2) return null;
            // Publish the ring only after its constructor finishes.  A
            // single lock also prevents two creators from replacing one
            // another's live cursor while a rebuild is in progress.
            lock (Channels)
            {
                Ring ring = Channels[channel];
                if (ring == null)
                {
                    ring = new Ring();
                    Channels[channel] = ring;
                }
                return ring;
            }
        }

        /// <summary>The Power Lab window appends one uniform-grid chunk.</summary>
        // Round-34 (Task-C): the main scope's per-channel coupling.
        // The Power Lab popup mirrors the main scope SCREEN, so it
        // inherits _chanCfg[ch].Coupling through this latch — default
        // AC = the scope's power-on state (XAML SelectedIndex 1).
        private static readonly ChannelCoupling[] _channelCouplings =
            { ChannelCoupling.AC, ChannelCoupling.AC, ChannelCoupling.AC };

        public static ChannelCoupling ChannelCouplingOf(int channel)
        {
            if (channel < 0 || channel > 2) return ChannelCoupling.AC;
            return _channelCouplings[channel];
        }

        public static void SetChannelCoupling(int channel, ChannelCoupling coupling)
        {
            if (channel < 0 || channel > 2) return;
            _channelCouplings[channel] = coupling;
        }

        public static void Write(int channel, double[] chunk)
        {
            if (channel < 0 || channel > 2) return;
            // Keep the exact ring returned by TryGet.  RebuildRings may
            // clear Channels immediately afterwards; dereferencing the
            // array again could then null-dereference or write to a
            // different epoch.
            Ring ring = TryGet(channel) as Ring;
            if (ring != null) ring.Write(chunk);
        }

        /// <summary>Round-36: samples dropped by the rings so far
        /// (reader behind production past the ring depth). SIMTICK
        /// prints this — a chart dropout with drop&gt;0 means the
        /// stream was consumed too slowly, not that the engine
        /// produced a hole.</summary>
        public static long TotalDropped()
        {
            long total = 0;
            Ring[] snapshot;
            lock (Channels) { snapshot = (Ring[])Channels.Clone(); }
            for (int ch = 0; ch < snapshot.Length; ch++)
            {
                Ring ring = snapshot[ch];
                if (ring != null) total += ring.SamplesDropped;
            }
            return total;
        }
    }
}
