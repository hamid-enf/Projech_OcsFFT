// =====================================================================
// ENF OcsFFT — Core / UiStallTrail.cs
// ---------------------------------------------------------------------------
// R282at-B9: the UI thread's stamp trail. The B8 bench left seven stalls
// (0.2-2.4 s) that NO census counter owned — pmax/dmax/utk/rmax measure
// COMPLETED passes, and a pass that never completes is invisible. This
// trail is the cheap omniscient witness: every top-level UI-thread entry
// point marks a preallocated ring (a lock and two writes, ~20 ns — the
// R253-c law: the instrument must not disturb the timing it measures),
// and when the freeze watchdog fires, the WARN dumps the tail — the
// stall names its street.
//
// The B8 freeze-1 signature the trail is built to read: the
// "View: frozen (user zoom/pan)" log landed at 18:20:03.559 INSIDE the
// heartbeat gap 18:20:02.304->18:20:04.470 — one long handler ran with
// the whole dispatcher starved inside it. The trail's last mark before
// such a gap is the handler; the marks that resume after it are the
// recovery. A trail that keeps flowing through a "freeze" (frames and
// beats interleaved) would instead name the dispatcher-priority class —
// the B6 starvation law one level up. Either way: the street, by number.
// =====================================================================

using System;
using System.Diagnostics;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>The UI thread's stamped trail — a ring of the last entry
    /// points, dumped on a freeze WARN.</summary>
    public static class UiStallTrail
    {
        private const int Capacity = 32;   // ~4 s of marks at the busiest cadence
        private static readonly object _gate = new object();
        private static readonly string[] _labels = new string[Capacity];
        private static readonly double[] _timesMs = new double[Capacity];
        private static readonly double _t0 = Stopwatch.GetTimestamp();
        private static int _next;
        private static int _count;

        private static double NowMs()
        {
            return 1000.0 * (Stopwatch.GetTimestamp() - _t0) / Stopwatch.Frequency;
        }

        /// <summary>Stamp the trail (UI thread; ~20 ns, zero alloc — the
        /// labels are interned constants).</summary>
        public static void Mark(string label)
        {
            double now = NowMs();
            lock (_gate)
            {
                _labels[_next] = label;
                _timesMs[_next] = now;
                _next = (_next + 1) % Capacity;
                if (_count < Capacity) _count++;
            }
        }

        /// <summary>The tail of the trail (cold path — the freeze WARN).
        /// Format: "label@ms -> label@ms ...", oldest first, the LAST
        /// entry being the final mark before the dump — where the UI
        /// thread was last seen alive.</summary>
        public static string LastMarks()
        {
            lock (_gate)
            {
                if (_count == 0) return "empty (no marks yet)";
                int take = Math.Min(8, _count);
                var sb = new StringBuilder(take * 24);
                int idx = (_next - take + Capacity) % Capacity;
                for (int i = 0; i < take; i++)
                {
                    if (i > 0) sb.Append(" -> ");
                    sb.Append(_labels[idx]).Append('@')
                      .Append(_timesMs[idx].ToString("F0", System.Globalization.CultureInfo.InvariantCulture))
                      .Append("ms");
                    idx = (idx + 1) % Capacity;
                }
                return sb.ToString();
            }
        }
    }
}
