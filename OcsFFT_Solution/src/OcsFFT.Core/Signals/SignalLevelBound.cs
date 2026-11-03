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

        // R540 (SL-06): a bound is not a measurement, and a guess is not a
        // contract. This returns the EXACT effective (RMS) amplitude in the
        // panel's signal units for the shapes whose statistics are known in
        // closed form: a pure sine carrier, and AM / DSB-SC / Sum driven by
        // exactly ONE pure sine modulator (zero mean, duty 1/2), plus the
        // constant-envelope FM/PM families. Everything else — tables, sweeps,
        // noise, layers, keying, IQ — stays unknown.
        //
        //   AM   x = A(1 + d·m)sin(θ)   →  A²/2 · (1 + d²·E[m²])
        //   DSB  x = A·m·sin(θ)         →  A²/2 · E[m²]
        //   Sum  x = A·sin(θ) + w·m     →  A²/2 + w²·E[m²]
        //   FM/PM constant envelope     →  A²/2
        private static bool TrySineRms(SignalRecipe recipe, out double rms)
        {
            rms = 0.0;
            if (!Plain(recipe) || recipe.Kind != SignalRecipeKind.Tones) return false;
            if (recipe.NoiseRms != 0.0 || !Finite(recipe.DcOffset)) return false;
            if (recipe.Tones == null || recipe.Tones.Count != 1) return false;
            ToneRecipe tone = recipe.Tones[0];
            if (tone == null || !Finite(tone.Amplitude) || !Finite(tone.FrequencyHz)) return false;
            if (tone.FrequencyHz <= 0.0 || tone.Shape != WaveShape.Sine) return false;
            if (Math.Abs(tone.Duty - 0.5) > 1e-12) return false;
            rms = Math.Abs(tone.Amplitude) / Math.Sqrt(2.0);
            return Finite(rms);
        }

        /// <summary>R540 (SL-06): the exact effective (RMS) amplitude for the
        /// closed-form families, or false where the recipe's statistics are not
        /// known. Computed from the recipe — never a measurement, never a load
        /// or a DAC rail.</summary>
        public static bool TryEffectiveRms(SignalRecipe recipe, out double rms)
        {
            rms = 0.0;
            if (!Plain(recipe) || !Finite(recipe.CarrierAmplitude)) return false;
            switch (recipe.Kind)
            {
                case SignalRecipeKind.Tones:
                {
                    double sine;
                    if (!Finite(recipe.DcOffset) || !TrySineRms(recipe, out sine)) return false;
                    rms = Math.Sqrt(recipe.DcOffset * recipe.DcOffset + sine * sine);
                    return Finite(rms);
                }
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                    if (!(recipe.CarrierHz > 0.0)) return false;
                    rms = Math.Abs(recipe.CarrierAmplitude) / Math.Sqrt(2.0);
                    return Finite(rms);
                case SignalRecipeKind.Am:
                case SignalRecipeKind.DsbSc:
                case SignalRecipeKind.Sum:
                {
                    if (!(recipe.CarrierHz > 0.0) || !Finite(recipe.Depth) || !Finite(recipe.SumWeight))
                        return false;
                    // E[m] must be zero for the closed forms below; a DC-offset
                    // modulator changes AM's mean square and Sum's mean, so it
                    // stays unknown instead of being silently mis-modelled.
                    if (recipe.Modulator == null || recipe.Modulator.DcOffset != 0.0) return false;
                    double modRms;
                    if (!TrySineRms(recipe.Modulator, out modRms)) return false;
                    double carrier = Math.Abs(recipe.CarrierAmplitude), power;
                    if (recipe.Kind == SignalRecipeKind.Am)
                        power = carrier * carrier / 2.0 * (1.0 + recipe.Depth * recipe.Depth * modRms * modRms);
                    else if (recipe.Kind == SignalRecipeKind.DsbSc)
                        power = carrier * carrier * modRms * modRms / 2.0;   // the modulator IS the depth
                    else
                        power = carrier * carrier / 2.0 + recipe.SumWeight * recipe.SumWeight * modRms * modRms;
                    rms = Math.Sqrt(power);
                    return Finite(rms);
                }
                default:
                    return false;
            }
        }
    }
}
