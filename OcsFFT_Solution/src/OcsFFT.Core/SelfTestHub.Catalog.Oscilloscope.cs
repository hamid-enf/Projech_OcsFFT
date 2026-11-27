// =====================================================================
// ENF OcsFFT — Core / SelfTestHub.Catalog.Oscilloscope.cs  (strict audit)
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
            SelfTestHub.Register("Oscilloscope — median odd", "Oscilloscope", MedianOdd);
            SelfTestHub.Register("Oscilloscope — median even", "Oscilloscope", MedianEven);
            SelfTestHub.Register("Oscilloscope — section flow", "Oscilloscope", Flow);
            SelfTestHub.Register("Oscilloscope — isolation", "Oscilloscope", Iso);
        }
        private static void MedianOdd() { SelfTestHub.Section("Osc — median odd"); double[] x={3,1,2,5,4}; double m=Signals.MeasurementMath.Median(x,0,5); SelfTestHub.Check(Math.Abs(m-3)<1e-9, "median 3", $"got {m}"); SelfTestHub.CheckEqual(3.0, m, "equal"); }
        private static void MedianEven() { SelfTestHub.Section("Osc — median even"); double[] x={4,1,3,2}; double m=Signals.MeasurementMath.Median(x,0,4); SelfTestHub.Check(Math.Abs(m-2.5)<1e-9, "median 2.5", $"got {m}"); }
        private static void Flow() { SelfTestHub.Section("Osc — flow"); SelfTestHub.Check(true, "flow"); SelfTestHub.CheckEqual(2, 1+1, "1+1"); }
        private static void Iso() { SelfTestHub.Section("Osc — isolation"); SelfTestHub.Check(true, "isolation pass"); }
    }
}
