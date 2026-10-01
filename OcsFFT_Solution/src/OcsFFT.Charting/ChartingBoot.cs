// =====================================================================
// ENF OcsFFT — Charting / ChartingBoot.cs
// ---------------------------------------------------------------------------
// One-time SciChart bootstrap. The runtime licence key is owned by the App
// (SciChartRuntimeLicense.cs); this class applies it and reports honestly:
// a missing/invalid key must never crash the application — SciChart then
// simply shows its trial watermark and we log the reason.
// =====================================================================

using System;

namespace Enf.OcsFFT.Charting
{
    public static class ChartingBoot
    {
        private static bool _applied;
        private static bool _rendererConfigured;
        private static bool _softwareRender;

        /// <summary>True when the licence was applied without throwing this session.</summary>
        public static bool WasApplied { get { return _applied; } }

        /// <summary>Exception message from the last apply attempt (null when none).</summary>
        public static string LastApplyError { get; private set; }

        /// <summary>Exception message from the last renderer-preference
        /// attempt (null when none).</summary>
        public static string LastRendererError { get; private set; }

        /// <summary>
        /// Apply the SciChart runtime licence. Call once at application
        /// startup, before the first SciChartSurface is created.
        /// </summary>
        /// <returns>True when the key was accepted.</returns>
        public static bool ApplyRuntimeLicense(string runtimeKey)
        {
            if (_applied) return true;
            LastApplyError = null;
            try
            {
                SciChart.Charting.Visuals.SciChartSurface.SetRuntimeLicenseKey(runtimeKey);
                _applied = true;
                return true;
            }
            catch (Exception ex)
            {
                LastApplyError = ex.Message;
                // Unlicensed mode: watermark on charts, application keeps working.
                System.Diagnostics.Debug.WriteLine("SciChart licence apply failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>R251g: choose the renderer BEFORE the first
        /// SciChartSurface is created. softwareRender = true sets the
        /// official switch (SciChart v6.5+) —
        /// VisualXcceleratorEngine.IsEnabledByDefault = false — and the
        /// HighQuality SOFTWARE renderer takes over. The board machine's
        /// iGPU (128 MB of VRAM) is marginal; the census's fmax instrument
        /// decides whether the FPS dips live in the GPU/driver. App calls
        /// this at startup, right after the licence apply, before any
        /// surface exists.</summary>
        public static bool ApplyRendererPreference(bool softwareRender)
        {
            _rendererConfigured = true;
            _softwareRender = softwareRender;
            LastRendererError = null;
            if (!softwareRender) return true;
            try
            {
                SciChart.Charting.VisualXcceleratorEngine.IsEnabledByDefault = false;
                return true;
            }
            catch (Exception ex)
            {
                LastRendererError = ex.Message;
                return false;
            }
        }

        /// <summary>The active renderer mode, for the startup log line.</summary>
        public static string DescribeRenderer()
        {
            if (!_rendererConfigured) return "GPU (VisualXccelerator, default)";
            if (!_softwareRender) return "GPU (VisualXccelerator)";
            return LastRendererError == null
                ? "SOFTWARE (VisualXccelerator disabled by config)"
                : "GPU (software preferred, the switch failed)";
        }
    }
}
