// Conservative bounds for one edited Signal Lab recipe panel. This is not a
// DAC rail, physical measurement, sampled peak, RMS or power calculation.
using System;

namespace Enf.OcsFFT.Core.Signals
{
    public static class SignalLevelBound
    {
        private static bool Finite(double value)
        { return !double.IsNaN(value) && !double.IsInfinity(value); }

        private static bool Plain(SignalRecipe recipe)
        {
            return recipe != null && recipe.BaseEnabled && recipe.ChannelB == null
                && (recipe.Layers == null || recipe.Layers.Count == 0)
                && recipe.NoiseSigmaVolts == 0.0 && recipe.DroopPercentPerSecond == 0.0
                && recipe.RuntEveryNPulses == 0;
        }

        // Round each positive arithmetic result outward. Zero inputs stay
        // exact; a positive product that underflows to zero becomes epsilon.
        private static double NextUp(double value)
        {
            if (value == 0.0) return double.Epsilon;
            return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(value) + 1);
        }
        private static bool Add(double a, double b, out double result)
        {
            result = a + b;
            if (!Finite(result)) return false;
            if (a != 0.0 && b != 0.0) result = NextUp(result);
            return Finite(result);
        }
        private static bool Multiply(double a, double b, out double result)
        {
            result = a * b;
            if (!Finite(result)) return false;
            if (a != 0.0 && b != 0.0) result = NextUp(result);
            return Finite(result);
        }

        // Restrict the modulator to known finite tone/table sources. Other
        // recipes, noise or a stacked/imperfected source are not assumed ±1.
        private static bool TrySimpleMagnitude(SignalRecipe recipe, out double magnitude)
        {
            magnitude = 0.0;
            if (!Plain(recipe)) return false;
            if (recipe.Kind == SignalRecipeKind.Tones)
            {
                if (recipe.NoiseRms != 0.0 || !Finite(recipe.DcOffset) || recipe.Tones == null) return false;
                magnitude = Math.Abs(recipe.DcOffset);
                foreach (ToneRecipe tone in recipe.Tones)
                {
                    if (tone == null || !Finite(tone.Amplitude) || !Finite(tone.PhaseDeg)
                        || !Finite(tone.FrequencyHz) || !Finite(tone.Duty)) return false;
                    if (!Add(magnitude, Math.Abs(tone.Amplitude), out magnitude)) return false;
                }
                return true;
            }
            if (recipe.Kind == SignalRecipeKind.Arbitrary)
            {
                if (recipe.Table == null || recipe.Table.Length == 0 || recipe.Table.Length > 1000000) return false;
                foreach (double value in recipe.Table)
                {
                    if (!Finite(value)) return false;
                    magnitude = Math.Max(magnitude, Math.Abs(value));
                }
                return true;
            }
            return false;
        }

        /// <summary>Returns a conservative absolute magnitude bound in the
        /// panel's signal units, for one plain recipe only. It may be loose and
        /// does not establish an actual peak, Vpp, RMS, output pin or load.
        /// Unknown sources and unbounded noise return false.</summary>
        public static bool TryPanelBound(SignalRecipe recipe, out double bound)
        {
            bound = 0.0;
            if (!Plain(recipe)) return false;
            if (recipe.Kind == SignalRecipeKind.Tones || recipe.Kind == SignalRecipeKind.Arbitrary)
                return TrySimpleMagnitude(recipe, out bound);
            if (recipe.Kind == SignalRecipeKind.Sweep)
            {
                if (!Finite(recipe.DcOffset) || !Finite(recipe.SweepAmplitudeStart)) return false;
                double peak = Math.Abs(recipe.SweepAmplitudeStart);
                if (recipe.SweepTarget != SweepTarget.Frequency)
                {
                    if (!Finite(recipe.SweepAmplitudeEnd)
                        || !Finite(recipe.SweepAmplitudeEnd - recipe.SweepAmplitudeStart)) return false;
                    peak = Math.Max(peak, Math.Abs(recipe.SweepAmplitudeEnd));
                    // Interpolation uses two floating operations. Account for
                    // their rounding instead of asserting an exact endpoint.
                    if (recipe.SweepAmplitudeEnd != recipe.SweepAmplitudeStart && peak != 0.0)
                    { peak = NextUp(peak); if (Finite(peak)) peak = NextUp(peak); }
                    if (!Finite(peak)) return false;
                }
                return Add(Math.Abs(recipe.DcOffset), peak, out bound);
            }
            if (!Finite(recipe.CarrierAmplitude) || recipe.Modulator == null) return false;
            double carrier = Math.Abs(recipe.CarrierAmplitude), mod, weighted;
            switch (recipe.Kind)
            {
                case SignalRecipeKind.Am:
                    if (!Finite(recipe.Depth) || !TrySimpleMagnitude(recipe.Modulator, out mod)) return false;
                    if (!Multiply(Math.Abs(recipe.Depth), mod, out weighted) || !Add(1.0, weighted, out weighted)) return false;
                    return Multiply(carrier, weighted, out bound);
                case SignalRecipeKind.DsbSc:
                    if (!TrySimpleMagnitude(recipe.Modulator, out mod)) return false;
                    return Multiply(carrier, mod, out bound);
                case SignalRecipeKind.Sum:
                    if (!Finite(recipe.SumWeight) || !TrySimpleMagnitude(recipe.Modulator, out mod)) return false;
                    if (!Multiply(Math.Abs(recipe.SumWeight), mod, out weighted)) return false;
                    return Add(carrier, weighted, out bound);
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.MultiFsk:
                case SignalRecipeKind.Qpsk:
                    // This is only a bound for any successfully generated
                    // finite sample, not proof that the child can generate.
                    if (recipe.Kind == SignalRecipeKind.Ask
                        && (!Finite(recipe.Depth) || recipe.Depth < 0.0 || recipe.Depth > 1.0)) return false;
                    bound = carrier;
                    return true;
                default:
                    return false;
            }
        }
    }
}
