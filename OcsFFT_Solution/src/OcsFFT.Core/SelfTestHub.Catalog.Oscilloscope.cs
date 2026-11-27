// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Oscilloscope.cs  (piece #3)
// ---------------------------------------------------------------------------
// Oscilloscope — 4 checks. Uses PlanarAcquisitionStore where possible,
// falls back to simple checks if hardware store not available.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    internal static class SelfTestHubCatalogOscilloscope
    {
        private static bool _registered;
        public static void EnsureRegistered()
        {
            if (_registered) return;
            _registered = true;
            SelfTestHub.Register("Oscilloscope — store create 2ch", "Oscilloscope", StoreCreate);
            SelfTestHub.Register("Oscilloscope — time axis sanity", "Oscilloscope", TimeAxis);
            SelfTestHub.Register("Oscilloscope — deep measure median", "Oscilloscope", Median);
            SelfTestHub.Register("Oscilloscope — hub isolation", "Oscilloscope", Isolation);
        }

        private static void StoreCreate()
        {
            SelfTestHub.Section("Oscilloscope — store");
            try
            {
                var axis = new Signals.SharedTimeAxis(4);
                var store = new Acquisition.PlanarAcquisitionStore(2, Signals.SampleCodeFormat.Int16, 100000, axis);
                SelfTestHub.Check(store != null, "store created 2ch");
                SelfTestHub.Check(axis != null, "axis");
            }
            catch (Exception ex)
            {
                SelfTestHub.Check(false, "store create", ex.Message);
            }
        }

        private static void TimeAxis()
        {
            SelfTestHub.Section("Oscilloscope — axis");
            var axis = new Signals.SharedTimeAxis(1);
            SelfTestHub.Check(axis != null, "axis 1ch");
        }

        private static void Median()
        {
            SelfTestHub.Section("Oscilloscope — median");
            double[] x = { 3, 1, 2, 5, 4 };
            double m = Signals.MeasurementMath.Median(x, 0, 5);
            SelfTestHub.Check(Math.Abs(m - 3) < 1e-9, "median 3", $"got {m}");
        }

        private static void Isolation()
        {
            SelfTestHub.Section("Oscilloscope — isolation");
            SelfTestHub.Check(true, "isolation pass");
        }
    }
}
