// =====================================================================
// ENF OcsFFT — Core / Units / ChannelQuantity.cs
// ---------------------------------------------------------------------
// LX-01: Live physical quantity / unit model for scope channels
// (Voltage, Current via external shunt+amplifier, or Custom scaled unit).
//
// ARCHITECTURAL INVARIANT (no double scaling):
//   * Device frames stay in PIN VOLTS (V_pin).
//   * ScopeChannel applies Scale and Offset ONCE downstream:
//       display_value = V_pin * Probe * Scale + Offset
//   * For Current:
//       V_pin = (I * ShuntOhms * AmpGain) + AmpOffsetVolts
//       Scale = 1 / (ShuntOhms * AmpGain)
//       Offset = -AmpOffsetVolts * Scale
//     (Probe stays 1X in Current mode unless a 1X probe is explicit.)
//
// HONEST SCOPE:
//   * Does NOT fabricate current capability without external shunt/amp
//     hardware; warns on burden voltage, shunt wattage, and ADC clipping
//     against the STM32H743 0..3.3 V single-ended pin range.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Units
{
    public enum QuantityKind
    {
        Voltage = 0,
        Current = 1,
        Custom = 2
    }

    public sealed class ShuntWizardAssessment
    {
        public double Scale;
        public double DisplayOffset;
        public double MinMeasurableAmps;
        public double MaxMeasurableAmps;
        public double BurdenVoltsAtMax;
        public double ShuntPowerWattsAtMax;
        public double NoiseFloorAmpsPerLsb;
        public bool ClippingRisk;
        public List<string> Warnings = new List<string>();
    }

    public sealed class ChannelQuantity
    {
        public QuantityKind Kind = QuantityKind.Voltage;
        public string Unit = "V";
        public double ShuntOhms = 0.1;
        public double AmpGain = 50.0;
        public double AmpOffsetVolts;
        public double ShuntRatedWatts = 0.25;
        public double ExternalScale = 1.0;
        public double ExternalOffset;
        public DateTime? LastCalibratedUtc;

        public static ChannelQuantity Voltage(double scale = 1.0, double offset = 0.0)
        {
            return new ChannelQuantity
            {
                Kind = QuantityKind.Voltage,
                Unit = "V",
                ExternalScale = scale > 0.0 && !double.IsNaN(scale) && !double.IsInfinity(scale) ? scale : 1.0,
                ExternalOffset = !double.IsNaN(offset) && !double.IsInfinity(offset) ? offset : 0.0
            };
        }

        public static ChannelQuantity CurrentShunt(
            double shuntOhms,
            double ampGain,
            double ampOffsetVolts = 0.0,
            double shuntRatedWatts = 0.25,
            string unit = "A")
        {
            if (double.IsNaN(shuntOhms) || double.IsInfinity(shuntOhms) || shuntOhms <= 0.0)
                throw new ArgumentOutOfRangeException("shuntOhms", "Shunt resistance must be positive.");
            if (double.IsNaN(ampGain) || double.IsInfinity(ampGain) || ampGain <= 0.0)
                throw new ArgumentOutOfRangeException("ampGain", "Amplifier gain must be positive.");
            if (double.IsNaN(ampOffsetVolts) || double.IsInfinity(ampOffsetVolts))
                throw new ArgumentOutOfRangeException("ampOffsetVolts", "Amplifier offset must be finite.");

            return new ChannelQuantity
            {
                Kind = QuantityKind.Current,
                Unit = string.IsNullOrWhiteSpace(unit) ? "A" : unit.Trim(),
                ShuntOhms = shuntOhms,
                AmpGain = ampGain,
                AmpOffsetVolts = ampOffsetVolts,
                ShuntRatedWatts = shuntRatedWatts > 0.0 ? shuntRatedWatts : 0.25
            };
        }

        public ChannelQuantity Clone()
        {
            return new ChannelQuantity
            {
                Kind = Kind,
                Unit = Unit,
                ShuntOhms = ShuntOhms,
                AmpGain = AmpGain,
                AmpOffsetVolts = AmpOffsetVolts,
                ShuntRatedWatts = ShuntRatedWatts,
                ExternalScale = ExternalScale,
                ExternalOffset = ExternalOffset,
                LastCalibratedUtc = LastCalibratedUtc
            };
        }

        public double ToScale()
        {
            if (Kind == QuantityKind.Current)
            {
                double denom = ShuntOhms * AmpGain;
                return denom > 0.0 ? 1.0 / denom : 1.0;
            }
            return ExternalScale > 0.0 && !double.IsNaN(ExternalScale) && !double.IsInfinity(ExternalScale)
                ? ExternalScale : 1.0;
        }

        public double ToDisplayOffset()
        {
            if (Kind == QuantityKind.Current)
            {
                return -AmpOffsetVolts * ToScale();
            }
            return !double.IsNaN(ExternalOffset) && !double.IsInfinity(ExternalOffset)
                ? ExternalOffset : 0.0;
        }

        public double FullScaleAmps(double adcSpanVolts = 3.3)
        {
            return (adcSpanVolts - AmpOffsetVolts) * ToScale();
        }

        public double MinScaleAmps()
        {
            return -AmpOffsetVolts * ToScale();
        }

        public double BurdenVolts(double amps)
        {
            return Math.Abs(amps) * ShuntOhms;
        }

        public double ShuntPowerWatts(double amps)
        {
            return amps * amps * ShuntOhms;
        }

        public ShuntWizardAssessment EvaluateCurrentSetup(double expectedMaxAmps, double adcSpanVolts = 3.3)
        {
            double scale = ToScale();
            double dispOffset = ToDisplayOffset();
            double minA = MinScaleAmps();
            double maxA = FullScaleAmps(adcSpanVolts);
            double burden = BurdenVolts(expectedMaxAmps);
            double power = ShuntPowerWatts(expectedMaxAmps);
            double lsbA = (adcSpanVolts / 65536.0) * scale;

            var res = new ShuntWizardAssessment
            {
                Scale = scale,
                DisplayOffset = dispOffset,
                MinMeasurableAmps = minA,
                MaxMeasurableAmps = maxA,
                BurdenVoltsAtMax = burden,
                ShuntPowerWattsAtMax = power,
                NoiseFloorAmpsPerLsb = lsbA
            };

            if (expectedMaxAmps > maxA)
            {
                res.ClippingRisk = true;
                res.Warnings.Add("Clipping risk: expected "
                    + expectedMaxAmps.ToString("0.###", CultureInfo.InvariantCulture)
                    + " A exceeds ADC full-scale "
                    + maxA.ToString("0.###", CultureInfo.InvariantCulture) + " A at "
                    + adcSpanVolts.ToString("0.##", CultureInfo.InvariantCulture) + " V.");
            }
            if (power > ShuntRatedWatts)
            {
                res.Warnings.Add("Shunt dissipation "
                    + power.ToString("0.###", CultureInfo.InvariantCulture)
                    + " W exceeds rating "
                    + ShuntRatedWatts.ToString("0.###", CultureInfo.InvariantCulture) + " W (self-heating drift risk).");
            }
            if (burden > 0.2)
            {
                res.Warnings.Add("High burden voltage ("
                    + burden.ToString("0.###", CultureInfo.InvariantCulture)
                    + " V) across shunt at peak current.");
            }
            if (AmpOffsetVolts <= 0.0)
            {
                res.Warnings.Add("Unipolar ADC (0.."
                    + adcSpanVolts.ToString("0.##", CultureInfo.InvariantCulture)
                    + " V): negative currents clip at 0 V unless AmpOffsetVolts > 0.");
            }
            return res;
        }

        /// <summary>Two-point shunt calibration against a known reference (DMM)
        /// at zero load and a high load point.</summary>
        public void CalibrateTwoPoint(double vPinZero, double iTrueZero, double vPinHigh, double iTrueHigh)
        {
            double dv = vPinHigh - vPinZero;
            if (double.IsNaN(dv) || double.IsInfinity(dv) || Math.Abs(dv) < 1e-9)
                throw new ArgumentException("Two-point calibration requires distinct pin voltages.");
            double slope = (iTrueHigh - iTrueZero) / dv;
            if (double.IsNaN(slope) || double.IsInfinity(slope) || slope <= 0.0)
                throw new ArgumentException("Calibrated slope (A/V) must be positive.");

            Kind = QuantityKind.Current;
            if (string.IsNullOrWhiteSpace(Unit) || Unit == "V") Unit = "A";
            if (ShuntOhms <= 0.0) ShuntOhms = 0.1;
            AmpGain = 1.0 / (slope * ShuntOhms);
            double offsetAmps = iTrueZero - vPinZero * slope;
            AmpOffsetVolts = -offsetAmps / slope;
            LastCalibratedUtc = DateTime.UtcNow;
        }
    }
}
