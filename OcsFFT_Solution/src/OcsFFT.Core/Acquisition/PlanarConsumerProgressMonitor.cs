using System;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Detects one consumer frontier not advancing while ingress
    /// is actively advancing. Caller owns the instance and eligibility policy.
    /// It does not establish rendered pixels or diagnose other consumers.</summary>
    public sealed class PlanarConsumerProgressMonitor
    {
        private object _owner;
        private long _ingress, _consumer, _lastInputMs, _lastConsumerMs, _lastMs;

        public bool Observe(object owner, long ingress, long consumer, long nowMs, long thresholdMs, out double ageSeconds)
        {
            ageSeconds = 0;
            if (owner == null || ingress < 0 || thresholdMs <= 0)
            {
                _owner = null;
                return false;
            }
            if (!object.ReferenceEquals(owner, _owner) || nowMs < _lastMs || ingress < _ingress || consumer < _consumer)
            {
                _owner = owner; _ingress = ingress; _consumer = consumer;
                _lastInputMs = _lastConsumerMs = _lastMs = nowMs;
                return false;
            }
            _lastMs = nowMs;
            if (ingress != _ingress)
            {
                // A fresh burst after an ingress outage gets a full grace
                // period; no consumer can advance while input is absent.
                if ((double)nowMs - _lastInputMs >= thresholdMs) _lastConsumerMs = nowMs;
                _ingress = ingress; _lastInputMs = nowMs;
            }
            if (consumer != _consumer) { _consumer = consumer; _lastConsumerMs = nowMs; }
            ageSeconds = ((double)nowMs - _lastConsumerMs) / 1000.0;
            return (double)nowMs - _lastConsumerMs >= thresholdMs
                && (double)nowMs - _lastInputMs < thresholdMs;
        }
    }
}
