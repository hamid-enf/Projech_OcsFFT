// Conservative bounds for one edited Signal Lab recipe panel. This is not a
// DAC rail, physical measurement, sampled peak, RMS or power calculation.
using System;
using System.Globalization;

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
        // =================================================================
        // R668 (SL-06): THE SIDEBAND THAT FOLDS ONTO ITS OWN CARRIER.
        //
        // R537 made the FM/PM instantaneous frequency refuse Nyquist.
        // AM, DSB-SC and Sum were never checked, and they are the ones
        // that fail quietly, because their highest component is NOT the
        // carrier — it is carrier + modulator, and the UI only ever shows
        // the carrier.
        //
        // The measured case, and it is not a corner: fs = 1 MS/s,
        // carrier 490 kHz, modulator 20 kHz, depth 0.80. The carrier is
        // 10 kHz under Nyquist, so every existing check passes. The
        // upper sideband sits at 510 kHz, 10 kHz OVER, and folds to
        // |1000 - 510| = 490 kHz — exactly onto the carrier. The lower
        // sideband survives alone.
        //
        // What leaves the DAC is no longer AM. An envelope detector
        // recovers a depth of 0.3705 against the 0.80 that was asked
        // for, and the closed-form RMS above still agrees with the
        // samples to twelve digits, because folding moves power without
        // destroying it. Every number the app could check was right and
        // the signal was wrong.
        //
        // The alias map: a component at f lands at |f - fs*round(f/fs)|.
        // Reported, never silently corrected — the operator may know
        // exactly what he is doing, and this is a generator.
        // =================================================================

        /// <summary>R668 (SL-06): where a component at f actually lands
        /// once sampled at fs. Equal to f below Nyquist.</summary>
        public static double AliasOf(double hz, double sampleRateHz)
        {
            if (!Finite(hz) || !Finite(sampleRateHz) || sampleRateHz <= 0.0) return double.NaN;
            double folded = Math.Abs(hz - sampleRateHz * Math.Round(hz / sampleRateHz));
            return folded;
        }

        /// <summary>R668 (SL-06): the spectral lines this recipe asks
        /// for, in Hz — the carrier and its sidebands for AM/DSB-SC/Sum,
        /// the tones themselves for Tones. Returns false for the kinds
        /// whose spectrum is not a short line list (FM/PM/sweep/arb/
        /// noise), which keep R537's instantaneous-frequency rule
        /// instead of acquiring a wrong one here.</summary>
        public static bool TryComponentLines(SignalRecipe recipe, out double[] linesHz)
        {
            linesHz = null;
            if (!Plain(recipe)) return false;
            var list = new System.Collections.Generic.List<double>();
            if (recipe.Kind == SignalRecipeKind.Tones)
            {
                if (recipe.Tones == null || recipe.Tones.Count == 0) return false;
                for (int i = 0; i < recipe.Tones.Count; i++)
                {
                    ToneRecipe t = recipe.Tones[i];
                    if (t == null || !Finite(t.FrequencyHz) || t.FrequencyHz < 0.0) return false;
                    // Only a SINE is one line. A square or a ramp is an
                    // infinite harmonic series and its aliasing is a
                    // different question this method will not pretend to
                    // answer.
                    if (t.Shape != WaveShape.Sine) return false;
                    list.Add(t.FrequencyHz);
                }
                linesHz = list.ToArray();
                return true;
            }
            if (recipe.Kind != SignalRecipeKind.Am && recipe.Kind != SignalRecipeKind.DsbSc
                && recipe.Kind != SignalRecipeKind.Sum) return false;
            if (!Finite(recipe.CarrierHz) || recipe.CarrierHz <= 0.0) return false;
            SignalRecipe m = recipe.Modulator;
            if (m == null || m.Kind != SignalRecipeKind.Tones
                || m.Tones == null || m.Tones.Count == 0) return false;
            // AM and DSB-SC multiply: each modulator tone produces a PAIR
            // at carrier +- fm. Sum only adds, so the modulator's tones
            // stand where they are.
            bool multiplies = recipe.Kind != SignalRecipeKind.Sum;
            if (recipe.Kind != SignalRecipeKind.DsbSc) list.Add(recipe.CarrierHz);
            else list.Add(recipe.CarrierHz);   // the suppressed carrier is still the centre
            for (int i = 0; i < m.Tones.Count; i++)
            {
                ToneRecipe t = m.Tones[i];
                if (t == null || !Finite(t.FrequencyHz) || t.FrequencyHz <= 0.0) return false;
                if (t.Shape != WaveShape.Sine) return false;
                if (multiplies)
                {
                    list.Add(recipe.CarrierHz + t.FrequencyHz);
                    double lower = recipe.CarrierHz - t.FrequencyHz;
                    list.Add(lower < 0.0 ? -lower : lower);
                }
                else list.Add(t.FrequencyHz);
            }
            linesHz = list.ToArray();
            return true;
        }

        /// <summary>R668 (SL-06): the sideband-fold verdict. Returns true
        /// when at least one component of the recipe sits above Nyquist
        /// for the given rate; `note` then names the component, where it
        /// lands, and whether it lands ON another component — the worst
        /// case, because two lines at one frequency are one line and the
        /// modulation is gone rather than merely displaced.</summary>
        public static bool TrySidebandFold(SignalRecipe recipe, double sampleRateHz,
            out double highestHz, out double foldedToHz, out string note)
        {
            highestHz = double.NaN;
            foldedToHz = double.NaN;
            note = null;
            double[] lines;
            if (!Finite(sampleRateHz) || sampleRateHz <= 0.0) return false;
            if (!TryComponentLines(recipe, out lines) || lines == null || lines.Length == 0) return false;
            double nyquist = 0.5 * sampleRateHz;
            double worst = double.NaN;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] <= nyquist) continue;
                if (double.IsNaN(worst) || lines[i] > worst) worst = lines[i];
            }
            if (double.IsNaN(worst)) return false;
            highestHz = worst;
            foldedToHz = AliasOf(worst, sampleRateHz);
            // Does it land on a line that is already there? Within a tenth
            // of a percent of the rate, which is far tighter than any
            // generator's own frequency resolution and far looser than
            // double-precision equality.
            double tol = 0.001 * sampleRateHz;
            string collision = null;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i] > nyquist) continue;
                if (Math.Abs(lines[i] - foldedToHz) <= tol)
                {
                    collision = lines[i].ToString("0.###", CultureInfo.InvariantCulture);
                    break;
                }
            }
            note = "SIDEBAND ALIASED: a component at "
                + worst.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz is above Nyquist (" + nyquist.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz) and folds to " + foldedToHz.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz"
                + (collision != null
                    ? (" \u2014 ONTO the existing component at " + collision
                        + " Hz, so the two become one line and the modulation this "
                        + "recipe describes is not what the DAC will emit")
                    : " \u2014 the emitted spectrum is not the one described above")
                + ". The RMS figure stays correct: folding moves power, it does not "
                + "destroy it, so no level check can detect this.";
            return true;
        }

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
