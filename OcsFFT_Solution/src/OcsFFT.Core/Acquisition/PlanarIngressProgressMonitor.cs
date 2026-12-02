using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// UI-owned monotonic progress observation. It detects absence of newly
    /// ingested planar frames, not the location or cause of a data loss.
    /// The caller must supply a monotonic time in milliseconds and a distinct
    /// owner identity per run. The conservative batch allowance reduces false
    /// warnings for slowly delivered samples; it is not a device guarantee.
    /// </summary>
    public sealed class PlanarIngressProgressMonitor
    {
        private object _owner;
        private long _frames;
        private long _lastProgressMs;
        private long _lastObservedMs;

        public bool Observe(object owner, long frames, long nowMs, double sampleRateHz, out double ageSeconds)
        {
            ageSeconds = 0.0;
            if (owner == null || frames < 0)
            {
                _owner = null;
                return false;
            }
            if (!object.ReferenceEquals(_owner, owner) || frames != _frames || nowMs < _lastObservedMs)
            {
                _owner = owner;
                _frames = frames;
                _lastProgressMs = nowMs;
                _lastObservedMs = nowMs;
                return false;
            }
            _lastObservedMs = nowMs;
            double elapsedMs = (double)nowMs - _lastProgressMs;
            ageSeconds = elapsedMs / 1000.0;
            double thresholdMs = 10000.0;
            if (sampleRateHz > 0 && !double.IsInfinity(sampleRateHz))
                thresholdMs = Math.Max(3000.0, 8192000.0 / sampleRateHz);
            return elapsedMs >= thresholdMs;
        }
    }
}
