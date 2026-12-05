// =====================================================================
// ENF OcsFFT — Core / Power / EfficiencyAnalysis.cs
// ---------------------------------------------------------------------------
// R134 (E4.1, the Power pack): DRIVE EFFICIENCY — the Dewesoft-style
// two-power-meter methods on our own engines:
//   · 2V2I — DC input (V x I mean product) and a 1-phase AC output
//     (PowerAnalysis): the classic inverter/DC-DC test.
//   · 3V3I — a 1-phase AC input (PowerAnalysis) and a 3-phase AC
//     output (PolyPhaseAnalysis totals): the VFD/motor-drive test.
// Efficiency = 100 x Pout / Pin; loss = Pin - Pout. A reading above
// 100 % is REPORTED, not clamped (measurement error or regeneration)
// — the OverUnity flag says so; never a silent cap, never a fake loss.
// Goldens mirrored in Python BEFORE this code (41.6667 % / 75 % / 200 %).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>The efficiency measurement set.</summary>
    public sealed class EfficiencyResult
    {
        /// <summary>"2V2I (DC in, 1-AC out)" or "3V3I (1-AC in, 3-AC out)".</summary>
        public string Mode;
        public double PinW;
        public double PoutW;
        /// <summary>Pin - Pout (negative when the output reads higher).</summary>
        public double LossW;
        public double EfficiencyPercent;
        /// <summary>True when Pout > Pin — impossible physics, probable
        /// sensor/wiring error or regeneration; reported, never clamped.</summary>
        public bool OverUnity;
    }

    /// <summary>The two-power-meter efficiency methods.</summary>
    public static class EfficiencyAnalysis
    {
        /// <summary>2V2I: DC input + 1-phase AC output.</summary>
        public static EfficiencyResult Measure2V2I(double[] vdc, double[] idc,
            double[] vAc, double[] iAc, double sampleRateHz, int maxOrder)
        {
            if (vdc == null || vdc.Length == 0 || idc == null || idc.Length == 0)
            {
                throw new ArgumentException("The DC input channels are empty.");
            }
            if (vdc.Length != idc.Length)
            {
                throw new ArgumentException("The DC input channels must have the same "
                    + "length (got " + vdc.Length + " and " + idc.Length + ").");
            }
            double pin = 0.0;
            for (int i = 0; i < vdc.Length; i++)
            {
                if (!IsFinite(vdc[i]) || !IsFinite(idc[i]))
                    throw new ArgumentException("The DC input holds a non-finite sample at index " + i + ".");
                double product = vdc[i] * idc[i];
                if (!IsFinite(product) || (vdc[i] != 0.0 && idc[i] != 0.0 && product == 0.0))
                    throw new ArgumentException("The DC input product is outside the supported numeric range at index " + i + ".");
                pin += product;
                if (!IsFinite(pin))
                    throw new ArgumentException("The DC input power accumulation is outside the supported numeric range.");
            }
            pin /= vdc.Length;
            double pout = PowerAnalysis.Analyze(vAc, iAc, sampleRateHz, maxOrder).ActiveW;
            return Finish("2V2I (DC in, 1-AC out)", pin, pout);
        }

        /// <summary>3V3I: 1-phase AC input + 3-phase AC output.</summary>
        public static EfficiencyResult Measure3V3I(double[] vIn, double[] iIn,
            double[] vaOut, double[] vbOut, double[] vcOut,
            double[] iaOut, double[] ibOut, double[] icOut,
            double sampleRateHz, int maxOrder)
        {
            double pin = PowerAnalysis.Analyze(vIn, iIn, sampleRateHz, maxOrder).ActiveW;
            double pout = PolyPhaseAnalysis.Analyze(vaOut, vbOut, vcOut,
                iaOut, ibOut, icOut, sampleRateHz, maxOrder).TotalActiveW;
            return Finish("3V3I (1-AC in, 3-AC out)", pin, pout);
        }

        /// <summary>Reuse already-computed input/output metrics from one live window.</summary>
        public static EfficiencyResult Measure3V3I(PowerMetrics input,
            PolyPhaseMetrics output)
        {
            if (input == null) throw new ArgumentNullException("input");
            if (output == null) throw new ArgumentNullException("output");
            return Finish("3V3I (1-AC in, 3-AC out)", input.ActiveW,
                output.TotalActiveW);
        }

        private static EfficiencyResult Finish(string mode, double pin, double pout)
        {
            if (!IsFinite(pin) || pin <= 0 || !IsFinite(pout))
            {
                throw new ArgumentException("The input power must be positive and both powers finite; efficiency is undefined. Check the input wiring/sensors.");
            }
            double ratio = pout / pin;
            double loss = pin - pout;
            double efficiency = 100.0 * ratio;
            if (!IsFinite(ratio) || !IsFinite(loss) || !IsFinite(efficiency)
                || (pout != 0.0 && ratio == 0.0))
                throw new ArgumentException("The efficiency result is outside the supported numeric range.");
            return new EfficiencyResult
            {
                Mode = mode,
                PinW = pin,
                PoutW = pout,
                LossW = loss,
                EfficiencyPercent = efficiency,
                OverUnity = pout > pin
            };
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
