// Adapt raw pin samples to the comparator's increasing display orientation.
// This changes only trigger input signs; acquisition samples are never modified.
using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Wrap a trigger so its clock and, when paired, data inputs can
    /// independently follow a channel's last-stage invert. It does not apply
    /// AC, GND, bandwidth filtering or calibration, and does not claim their
    /// filtered display waveforms are statically invertible.</summary>
    public static class ScopeTriggerInput
    {
        public static IStreamTrigger Orient(IStreamTrigger inner, bool invertClock, bool invertData)
        {
            if (inner == null) throw new ArgumentNullException("inner");
            var paired = inner as IPairedStreamTrigger;
            if (paired != null)
                return invertClock || invertData ? new Paired(paired, invertClock, invertData) : inner;
            return invertClock ? new Single(inner) : inner;
        }

        private sealed class Single : IStreamTrigger
        {
            private readonly IStreamTrigger _inner;
            internal Single(IStreamTrigger inner) { _inner = inner; }
            public long Feed(long index, double clock) { return _inner.Feed(index, -clock); }
            public void Reset() { _inner.Reset(); }
        }

        private sealed class Paired : IPairedStreamTrigger
        {
            private readonly IPairedStreamTrigger _inner;
            private readonly bool _invertClock, _invertData;
            internal Paired(IPairedStreamTrigger inner, bool invertClock, bool invertData)
            { _inner = inner; _invertClock = invertClock; _invertData = invertData; }
            public void SetData(double data) { _inner.SetData(_invertData ? -data : data); }
            public long Feed(long index, double clock) { return _inner.Feed(index, _invertClock ? -clock : clock); }
            public void Reset() { _inner.Reset(); }
        }
    }
}
