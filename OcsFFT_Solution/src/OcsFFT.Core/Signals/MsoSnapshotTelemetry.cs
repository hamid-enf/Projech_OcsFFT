// Bounded process-lifetime telemetry for MSO Scope Tap snapshot attempts.
// Counters are diagnostic observations, not evidence of complete capture or
// physical synchronization. Reads across counters are not an atomic census.
using System;
using System.Globalization;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The logical position copied by one accepted Scope Tap
    /// snapshot. It is not a hardware timestamp or a physical clock.</summary>
    public sealed class MsoSnapshotStamp
    {
        public long RunId { get; private set; }
        public long EndWritten { get; private set; }
        public bool SourceRunning { get; private set; }
        public void Set(long runId, long endWritten, bool sourceRunning)
        { RunId = runId; EndWritten = endWritten; SourceRunning = sourceRunning; }
    }

    public sealed class MsoSnapshotCounters
    {
        public long Accepted, Rejected, InFlight, PeakInFlight;
        public long Empty, Invalid, Provenance, Header, Subscription, ChannelChanged,
            Position, Triggered, Shape, Exception, Other;
        public string LastRefusal;

        public string Describe()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "Scope Tap attempts (all MSO windows; retries included): {0} accepted, {1} rejected; in flight {2}, peak {3}. "
                + "Rejected: empty {4}, invalid {5}, provenance {6}, header {7}, subscription {8}, channel changed {9}, "
                + "position {10}, triggered window {11}, channel shape {12}, exception {13}, other {14}. Last: {15}",
                Accepted, Rejected, InFlight, PeakInFlight, Empty, Invalid, Provenance, Header, Subscription,
                ChannelChanged, Position, Triggered, Shape, Exception, Other, LastRefusal ?? "none");
        }
    }

    public static class MsoSnapshotTelemetry
    {
        private static long _accepted, _rejected, _inFlight, _peak;
        private static long _empty, _invalid, _provenance, _header, _subscription, _channelChanged,
            _position, _triggered, _shape, _exception, _other;
        private static string _lastRefusal;

        /// <summary>Call exactly once per raw attempt, even if it later throws.</summary>
        public static void Begin()
        {
            long now = Interlocked.Increment(ref _inFlight);
            long seen = Interlocked.Read(ref _peak);
            while (now > seen)
            {
                long prior = Interlocked.CompareExchange(ref _peak, now, seen);
                if (prior == seen) break;
                seen = prior;
            }
        }

        /// <summary>Finish a raw attempt once. Post-snapshot planning,
        /// alignment and retry identity refusals are outside these counters.</summary>
        public static void Complete(bool accepted, string reason, bool threw)
        {
            try
            {
                if (accepted) { Interlocked.Increment(ref _accepted); return; }
                Interlocked.Increment(ref _rejected);
                string last = threw ? "snapshot exception" : (reason ?? "no Scope Tap samples/run");
                Interlocked.Exchange(ref _lastRefusal, last);
                if (threw) Interlocked.Increment(ref _exception);
                else if (reason == null) Interlocked.Increment(ref _empty);
                else if (reason.IndexOf("provenance", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _provenance);
                else if (reason.IndexOf("header", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _header);
                else if (reason.IndexOf("subscription", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _subscription);
                else if (reason.IndexOf("channel state changed", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _channelChanged);
                else if (reason.IndexOf("feed positions differ", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _position);
                else if (reason.IndexOf("triggered windows", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _triggered);
                else if (reason.IndexOf("sparse channels", StringComparison.Ordinal) >= 0
                    || reason.IndexOf("snapshot lengths differ", StringComparison.Ordinal) >= 0
                    || reason.IndexOf("more than 4 analog", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _shape);
                else if (reason.IndexOf("depth", StringComparison.Ordinal) >= 0
                    || reason.IndexOf("sample rate", StringComparison.Ordinal) >= 0) Interlocked.Increment(ref _invalid);
                else Interlocked.Increment(ref _other);
            }
            finally { Interlocked.Decrement(ref _inFlight); }
        }

        public static MsoSnapshotCounters Read()
        {
            return new MsoSnapshotCounters
            {
                Accepted = Interlocked.Read(ref _accepted), Rejected = Interlocked.Read(ref _rejected),
                InFlight = Interlocked.Read(ref _inFlight), PeakInFlight = Interlocked.Read(ref _peak),
                Empty = Interlocked.Read(ref _empty), Invalid = Interlocked.Read(ref _invalid),
                Provenance = Interlocked.Read(ref _provenance), Header = Interlocked.Read(ref _header),
                Subscription = Interlocked.Read(ref _subscription), ChannelChanged = Interlocked.Read(ref _channelChanged),
                Position = Interlocked.Read(ref _position), Triggered = Interlocked.Read(ref _triggered),
                Shape = Interlocked.Read(ref _shape), Exception = Interlocked.Read(ref _exception),
                Other = Interlocked.Read(ref _other), LastRefusal = Interlocked.CompareExchange(ref _lastRefusal, null, null)
            };
        }
    }

    /// <summary>Tracks only successfully applied views and repeated logical
    /// tap ends. Host-observed elapsed time is a lower bound on how long a
    /// tail has appeared unchanged, NOT sample age or an acquisition clock.</summary>
    public sealed class MsoViewFreshness
    {
        private object _view;
        private long _appliedAt, _tapChangedAt, _runId, _endWritten;
        private bool _hasTap, _hasTapIdentity;

        public void Applied(object view, MsoSnapshotStamp stamp, long now)
        {
            if (view == null) throw new ArgumentNullException("view");
            _view = view; _appliedAt = now;
            _hasTap = stamp != null;
            if (stamp == null) { _hasTapIdentity = false; return; }
            if (!_hasTapIdentity || _runId != stamp.RunId || _endWritten != stamp.EndWritten)
            {
                _tapChangedAt = now;
                _runId = stamp.RunId; _endWritten = stamp.EndWritten;
                _hasTapIdentity = true;
            }
        }

        public string Describe(object currentView, bool liveRequested, long now, long frequency,
            bool currentSourceRunning, long currentSourceRunId)
        {
            string state = liveRequested ? "Live requested" : "Live stopped";
            if (_view == null) return state + "; no successfully applied view yet.";
            string applied = Elapsed(now, _appliedAt, frequency);
            string text = state + "; last view applied " + applied + " ago";
            if (!object.ReferenceEquals(_view, currentView)) text += " (current view update incomplete)";
            if (!_hasTap) return text + "; displayed view has no Scope Tap snapshot. This is not a sample timestamp.";
            string unchanged = Elapsed(now, _tapChangedAt, frequency);
            string source = currentSourceRunId != _runId ? "source run changed"
                : currentSourceRunning ? "source reports running" : "source stopped";
            return text + "; displayed Scope Tap end " + _endWritten.ToString(CultureInfo.InvariantCulture)
                + " unchanged for at least " + unchanged + " since first observed (" + source
                + "). This host observation is not sample age or proof of continuity/synchronization.";
        }

        private static string Elapsed(long now, long then, long frequency)
        {
            if (frequency <= 0 || now < then) return "unknown time";
            double seconds = (now - (double)then) / frequency;
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "unknown time";
            return seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
        }
    }
}
