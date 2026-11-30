// =====================================================================
// ENF OcsFFT — Charting.Native / NativeRenderPolicy.cs
// ---------------------------------------------------------------------
// Runtime rendering policy for the 100% native WPF / WriteableBitmap
// charting engine (SciChart has been completely removed).
// =====================================================================

using System.Diagnostics;
using System.Threading;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>
    /// Shared runtime policy for native chart frame pacing. Controlled from
    /// PerformanceSettings (SettingsDialog -> App startup / apply).
    /// </summary>
    public static class NativeRenderPolicy
    {
        private static double _maxFps;

        /// <summary>
        /// Maximum trace-raster frame rate in FPS (0 = unlimited).
        /// Typical choices are 0 (unlimited), 60, 30, or 20 FPS.
        /// </summary>
        public static double MaxFps
        {
            get { return Volatile.Read(ref _maxFps); }
            set
            {
                double clean = (double.IsNaN(value) || double.IsInfinity(value) || value <= 0.0)
                    ? 0.0 : value;
                Volatile.Write(ref _maxFps, clean);
            }
        }

        /// <summary>
        /// Checks whether at least <see cref="MinFrameIntervalTicks"/> have elapsed since
        /// <paramref name="lastStopwatchTicks"/>. When uncapped (or elapsed), returns true.
        /// </summary>
        public static bool IsFrameIntervalElapsed(ref long lastStopwatchTicks, out long minTicks)
        {
            minTicks = MinFrameIntervalTicks;
            if (minTicks <= 0L) return true;
            long prev = Volatile.Read(ref lastStopwatchTicks);
            long elapsed = Stopwatch.GetTimestamp() - prev;
            return elapsed < 0L || elapsed >= minTicks;
        }

        /// <summary>
        /// Minimum Stopwatch tick interval between paced live trace raster updates
        /// when <see cref="MaxFps"/> &gt; 0; returns 0 when uncapped.
        /// </summary>
        public static long MinFrameIntervalTicks
        {
            get
            {
                double fps = MaxFps;
                if (fps <= 0.0) return 0L;
                return (long)(Stopwatch.Frequency / fps);
            }
        }
    }
}
