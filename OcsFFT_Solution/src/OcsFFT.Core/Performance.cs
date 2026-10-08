// =====================================================================
// ENF OcsFFT — Core / Performance.cs
// ---------------------------------------------------------------------------
// Hardware detection + performance profiles (Low / Balanced / High /
// Maximum / Auto). The whole product — serial console today, oscilloscope
// and FFT from Phase 3 — reads its budgets from here, so one switch tunes
// the machine for anything from a fanless industrial box to a workstation
// without destabilising the system.
//
// Design rules (per the ENF brief):
//   * never fake capability numbers — everything reported is measured or
//     a documented default;
//   * every budget is bounded, so a faster profile can never produce
//     unbounded memory or starve the OS;
//   * Maximum is manual-only: Auto never escalates above High, because a
//     profile that assumes headroom must be a deliberate choice.
// =====================================================================

using System;
using System.Runtime.InteropServices;

namespace Enf.OcsFFT.Core
{
    /// <summary>R282at-B10 (the native-death round): the process's OWN
    /// memory meters — the witness for the address-space wall. The
    /// debugger caught the death as FatalExecutionEngineError (0xc0000005)
    /// at a plain `new double[raw.Length]` on the receive thread — a small
    /// allocation failing at the allocator is the HEAP/ADDRESS-SPACE, not
    /// the line it detonated on. The build is AnyCPU/Prefer32Bit-default on
    /// net472 (a 2 GiB process; the app's own history already named the
    /// "2 GiB rung"), and every death sat at window >= 2 s — exactly where
    /// the mirror (up to 4M samples = 32 MB/line) and the render FIFO
    /// (2M pts = 32 MB/line) retarget with their x2 old+new transient,
    /// next to SciChart's native copies. mem= rides the census and every
    /// timebase-knob line from now on: the last line before the next death
    /// carries the wall's own number.</summary>
    public static class ProcessMemory
    {
        private static readonly System.Diagnostics.Process _self =
            System.Diagnostics.Process.GetCurrentProcess();

        /// <summary>The process's private bytes (committed), measured.</summary>
        public static long PrivateBytes()
        {
            try
            {
                _self.Refresh();
                return _self.PrivateMemorySize64;
            }
            catch (Exception)
            {
                return 0;   // never let the meter kill its host
            }
        }

        /// <summary>The managed GC heap (all generations, no collection).</summary>
        public static long ManagedHeapBytes()
        {
            return GC.GetTotalMemory(false);
        }
    }

    /// <summary>What the app could measure about this machine.</summary>
    public sealed class HardwareCapabilities
    {
        public int ProcessorCount;
        /// <summary>Total physical RAM in bytes; 0 when the query failed.</summary>
        public long TotalMemoryBytes;
        /// <summary>True when the memory query failed and the value is a fallback.</summary>
        public bool MemoryEstimated;

        public double TotalMemoryGb
        {
            get { return TotalMemoryBytes / (1024.0 * 1024.0 * 1024.0); }
        }

        public string Describe()
        {
            string memory = MemoryEstimated
                ? "≥ 4 GB (exact size unavailable)"
                : TotalMemoryGb.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " GB RAM";
            return ProcessorCount + " logical processors · " + memory;
        }

        public static HardwareCapabilities Detect()
        {
            var caps = new HardwareCapabilities
            {
                ProcessorCount = Math.Max(1, Environment.ProcessorCount)
            };

            try
            {
                var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (GlobalMemoryStatusEx(ref status))
                {
                    caps.TotalMemoryBytes = (long)status.ullTotalPhys;
                }
                else
                {
                    caps.TotalMemoryBytes = 4L * 1024 * 1024 * 1024;
                    caps.MemoryEstimated = true;
                }
            }
            catch (Exception)
            {
                caps.TotalMemoryBytes = 4L * 1024 * 1024 * 1024;
                caps.MemoryEstimated = true;
            }
            return caps;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpMemoryBuffer);
    }

    /// <summary>
    /// The concrete budget set a tier resolves to. All values are bounded:
    /// they tune how hard the app works, never whether it stays stable.
    /// </summary>
    public sealed class PerformanceProfile
    {
        public PerformanceTier Tier;

        /// <summary>UI frame tick for the console/service drain (ms).</summary>
        public double FrameIntervalMs;

        /// <summary>Maximum RX bytes handed to the UI per frame.</summary>
        public int SerialMaxBytesPerFrame;

        /// <summary>Target render rate for charts (Phase 3+).</summary>
        public int ScopeTargetFps;

        /// <summary>Maximum data points submitted to a chart render (Phase 3+).</summary>
        public int ScopeMaxPointsPerRender;

        /// <summary>Priority for the serial/transport worker thread.</summary>
        public System.Threading.ThreadPriority WorkerPriority;

        /// <summary>True when DirectX/GPU rendering is preferred (Phase 3+).</summary>
        public bool PreferHardwareRendering;

        public string Describe()
        {
            return "Frame tick " + FrameIntervalMs.ToString("0") + " ms · console drain " +
                   Format.Bytes(SerialMaxBytesPerFrame) + "/frame · charts " + ScopeTargetFps + " FPS @ " +
                   Format.Points(ScopeMaxPointsPerRender) + " points · worker " + WorkerPriority;
        }

        // ------------------------------------------------------------------
        /// <summary>Resolve a tier (Auto consults the hardware) into budgets.</summary>
        public static PerformanceProfile For(PerformanceTier tier, HardwareCapabilities hardware)
        {
            PerformanceTier effective = tier == PerformanceTier.Auto ? ResolveAuto(hardware) : tier;
            switch (effective)
            {
                case PerformanceTier.Low:
                    return new PerformanceProfile
                    {
                        Tier = PerformanceTier.Low,
                        FrameIntervalMs = 50,
                        SerialMaxBytesPerFrame = 128 * 1024,
                        ScopeTargetFps = 20,
                        ScopeMaxPointsPerRender = 50 * 1000,
                        WorkerPriority = System.Threading.ThreadPriority.Normal,
                        PreferHardwareRendering = false,
                    };
                case PerformanceTier.Balanced:
                    return new PerformanceProfile
                    {
                        Tier = PerformanceTier.Balanced,
                        FrameIntervalMs = 33,
                        SerialMaxBytesPerFrame = 256 * 1024,
                        ScopeTargetFps = 30,
                        ScopeMaxPointsPerRender = 200 * 1000,
                        WorkerPriority = System.Threading.ThreadPriority.Normal,
                        PreferHardwareRendering = true,
                    };
                case PerformanceTier.High:
                    return new PerformanceProfile
                    {
                        Tier = PerformanceTier.High,
                        FrameIntervalMs = 16,
                        SerialMaxBytesPerFrame = 512 * 1024,
                        ScopeTargetFps = 60,
                        ScopeMaxPointsPerRender = 500 * 1000,
                        WorkerPriority = System.Threading.ThreadPriority.AboveNormal,
                        PreferHardwareRendering = true,
                    };
                case PerformanceTier.Maximum:
                    return new PerformanceProfile
                    {
                        Tier = PerformanceTier.Maximum,
                        FrameIntervalMs = 8,
                        SerialMaxBytesPerFrame = 1024 * 1024,
                        ScopeTargetFps = 60,
                        ScopeMaxPointsPerRender = 1 * 1000 * 1000,
                        WorkerPriority = System.Threading.ThreadPriority.AboveNormal,
                        PreferHardwareRendering = true,
                    };
                default:
                    goto case PerformanceTier.Balanced;
            }
        }

        /// <summary>
        /// Auto tiering. Deliberately conservative: Auto never returns
        /// Maximum — that profile assumes verified headroom and must be a
        /// deliberate user choice.
        /// </summary>
        public static PerformanceTier ResolveAuto(HardwareCapabilities hardware)
        {
            if (hardware == null) return PerformanceTier.Balanced;

            bool weakCpu = hardware.ProcessorCount <= 2;
            bool weakRam = !hardware.MemoryEstimated && hardware.TotalMemoryBytes < 4L * 1024 * 1024 * 1024;
            if (weakCpu || weakRam) return PerformanceTier.Low;

            bool strongCpu = hardware.ProcessorCount >= 8;
            bool strongRam = hardware.MemoryEstimated || hardware.TotalMemoryBytes >= 8L * 1024 * 1024 * 1024;
            if (strongCpu && strongRam) return PerformanceTier.High;

            return PerformanceTier.Balanced;
        }
    }
}
