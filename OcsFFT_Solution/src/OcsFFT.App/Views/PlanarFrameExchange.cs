using System;

namespace Enf.OcsFFT.App.Views
{
    /// <summary>
    /// Per-worker, single-producer/single-UI-reader exchange for mutable frame
    /// slots. The UI pins the current slot atomically with reading its index;
    /// the producer may build only into a slot that is neither ready nor pinned.
    /// A new Run owns a new exchange, so an old worker cannot overwrite it.
    /// </summary>
    internal sealed class PlanarFrameExchange<T> where T : class
    {
        private readonly object _gate = new object();
        private readonly T[] _slots;
        private int _ready = -1, _reading = -1;
        private long _revision;

        public PlanarFrameExchange(T[] slots)
        {
            if (slots == null || slots.Length < 3) throw new ArgumentException("Three slots are required.", "slots");
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] == null) throw new ArgumentException("Slots must be allocated.", "slots");
            _slots = slots;
        }

        // Exactly one producer calls SelectWrite and Publish, in that order.
        // A failed build simply leaves the selected slot unpublished.
        public int SelectWrite(out T slot)
        {
            lock (_gate)
            {
                for (int i = 0; i < _slots.Length; i++)
                    if (i != _ready && i != _reading) { slot = _slots[i]; return i; }
                throw new InvalidOperationException("No writable planar frame slot.");
            }
        }

        public void Publish(int index)
        {
            lock (_gate)
            {
                if (index < 0 || index >= _slots.Length || index == _ready || index == _reading)
                    throw new InvalidOperationException("Cannot publish a slot owned by a reader.");
                _ready = index;
                if (_revision < long.MaxValue) _revision++;
            }
        }

        // Exactly one UI reader may be pinned at a time. The returned slot is
        // immutable until Release, even if the producer publishes newer frames.
        public int Acquire(out T slot, out long revision)
        {
            lock (_gate)
            {
                if (_reading != -1) throw new InvalidOperationException("Planar frame already pinned.");
                int index = _ready;
                revision = _revision;
                slot = index < 0 ? null : _slots[index];
                if (index >= 0) _reading = index;
                return index;
            }
        }

        public void Release(int index)
        {
            lock (_gate)
            {
                if (_reading != index || index < 0) throw new InvalidOperationException("Planar frame pin mismatch.");
                _reading = -1;
            }
        }

        // The builder and the run must describe the same raw grid. Keep this
        // guard strict: accepting a different clock would mislabel the axis.
        internal static bool ClockMatches(double actual, double expected)
        {
            return actual > 0.0 && expected > 0.0
                && !double.IsInfinity(actual) && !double.IsInfinity(expected)
                && Math.Abs(actual - expected) <= Math.Max(1e-6, expected * 1e-6);
        }

        // Display snapshots may be coalesced; never throttle or discard ingest.
        internal static int WaitMilliseconds(long now, long previous, long frequency)
        {
            if (previous <= 0 || now < previous || frequency <= 0) return 0;
            double remainingMs = 16.0 - (now - previous) * 1000.0 / frequency;
            return remainingMs > 0 ? (int)Math.Ceiling(remainingMs) : 0;
        }

        public long ReadyRevision { get { lock (_gate) return _revision; } }
    }
}
