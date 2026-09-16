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

        /// <summary>True when the licence was applied without throwing this session.</summary>
        public static bool WasApplied { get { return _applied; } }

        /// <summary>Exception message from the last apply attempt (null when none).</summary>
        public static string LastApplyError { get; private set; }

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
    }
}
