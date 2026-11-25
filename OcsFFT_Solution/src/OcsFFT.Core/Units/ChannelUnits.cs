// =====================================================================
// ENF OcsFFT — Core / Units / ChannelUnits.cs
// ---------------------------------------------------------------------
// LX-01: Single shared formatting service for per-channel axis labels,
// cursor readouts, trigger units, and FFT dB labels so Voltage stays
// byte-identical while Current/Custom channels flow everywhere cleanly.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Units
{
    public static class ChannelUnits
    {
        public static string Normalize(string unit)
        {
            return string.IsNullOrWhiteSpace(unit) ? "V" : unit.Trim();
        }

        public static string Format(double value, string unit)
        {
            return EngineeringFormat.Format(value, Normalize(unit));
        }

        public static string DivLabel(string unit)
        {
            return Normalize(unit) + "/div";
        }

        public static string Suffix(string unit)
        {
            return Normalize(unit);
        }

        public static string SpectrumDbUnit(string unit)
        {
            string u = Normalize(unit);
            if (string.Equals(u, "A", StringComparison.Ordinal)) return "dBA";
            if (string.Equals(u, "V", StringComparison.Ordinal)) return "dBV";
            return "dB(" + u + ")";
        }

        public static string AxisTitle(string name, string unit)
        {
            return name + " (" + Normalize(unit) + ")";
        }
    }
}
