// =====================================================================
// ENF OcsFFT — Core / Signals / SignalRecipe.cs
// ---------------------------------------------------------------------------
// The standardized signal definition ("Create Signal"). A recipe fully and
// reproducibly describes a signal: kind + parameters + sample rate + seed.
// Recipes round-trip through JSON (ConfigStore patterns), so a signal built
// in the UI is stored, shared and regenerated bit-identically later —
// the standardized-create requirement from the ENF brief.
//
// SignalFactory turns a validated recipe into a live ISampleSource (or a
// PwmGenerator for the digital PWM kind — also an ISampleSource).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>What kind of source a recipe describes.</summary>
    public enum SignalRecipeKind
    {
        /// <summary>Sum of shaped tones + noise + DC (SignalGenerator).</summary>
        Tones,
        /// <summary>Frequency sweep / chirp (SweepGenerator).</summary>
        Sweep,
        /// <summary>Sample table playback (ArbitrarySignal).</summary>
        Arbitrary,
        /// <summary>Amplitude modulation of a carrier by a sub-recipe.</summary>
        Am,
        /// <summary>Frequency modulation of a carrier by a sub-recipe.</summary>
        Fm,
        /// <summary>Digital 0/1 PWM train (PwmGenerator).</summary>
        Pwm
    }

    public static class SignalRecipeKindExtensions
    {
        public static string ConfigValue(this SignalRecipeKind value)
        {
            switch (value)
            {
                case SignalRecipeKind.Sweep: return "sweep";
                case SignalRecipeKind.Arbitrary: return "arbitrary";
                case SignalRecipeKind.Am: return "am";
                case SignalRecipeKind.Fm: return "fm";
                case SignalRecipeKind.Pwm: return "pwm";
                default: return "tones";
            }
        }

        public static string Label(this SignalRecipeKind value)
        {
            switch (value)
            {
                case SignalRecipeKind.Sweep: return "Sweep";
                case SignalRecipeKind.Arbitrary: return "Arbitrary";
                case SignalRecipeKind.Am: return "AM";
                case SignalRecipeKind.Fm: return "FM";
                case SignalRecipeKind.Pwm: return "PWM";
                default: return "Tones";
            }
        }

        public static SignalRecipeKind Coerce(object raw, SignalRecipeKind fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    public static class WaveShapeExtensions
    {
        public static string ConfigValue(this WaveShape value)
        {
            switch (value)
            {
                case WaveShape.Square: return "square";
                case WaveShape.Triangle: return "triangle";
                case WaveShape.Sawtooth: return "sawtooth";
                default: return "sine";
            }
        }

        public static string Label(this WaveShape value)
        {
            switch (value)
            {
                case WaveShape.Square: return "Square";
                case WaveShape.Triangle: return "Triangle";
                case WaveShape.Sawtooth: return "Sawtooth";
                default: return "Sine";
            }
        }

        public static WaveShape Coerce(object raw, WaveShape fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    public static class SweepModeExtensions
    {
        public static string ConfigValue(this SweepMode value)
        {
            return value == SweepMode.Exponential ? "exponential" : "linear";
        }

        public static string Label(this SweepMode value)
        {
            return value == SweepMode.Exponential ? "Exponential" : "Linear";
        }

        public static SweepMode Coerce(object raw, SweepMode fallback)
        {
            return EnumCoercion.Coerce(raw, fallback, ConfigValue, Label);
        }
    }

    /// <summary>One tone of a Tones recipe.</summary>
    public sealed class ToneRecipe
    {
        public double FrequencyHz;
        public double Amplitude;
        public double PhaseDeg;
        public WaveShape Shape;
        public double Duty;

        public ToneRecipe()
        {
            Shape = WaveShape.Sine;
            Duty = 0.5;
        }

        public Dictionary<string, object> ToDict()
        {
            return new Dictionary<string, object>
            {
                { "frequency_hz", FrequencyHz },
                { "amplitude", Amplitude },
                { "phase_deg", PhaseDeg },
                { "shape", Shape.ConfigValue() },
                { "duty", Duty }
            };
        }

        public static ToneRecipe FromDict(object raw)
        {
            var tone = new ToneRecipe();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return tone;
            tone.FrequencyHz = Dicts.AsDouble(dict, "frequency_hz", 0);
            tone.Amplitude = Dicts.AsDouble(dict, "amplitude", 0);
            tone.PhaseDeg = Dicts.AsDouble(dict, "phase_deg", 0);
            tone.Shape = WaveShapeExtensions.Coerce(Dicts.Get(dict, "shape"), WaveShape.Sine);
            tone.Duty = Dicts.AsDouble(dict, "duty", 0.5);
            return tone;
        }
    }

    /// <summary>A standardized, serializable signal definition.</summary>
    public sealed class SignalRecipe
    {
        public SignalRecipeKind Kind;
        public double SampleRateHz;
        public int Seed;

        // Tones
        public double DcOffset;
        public double NoiseRms;
        public List<ToneRecipe> Tones;

        // Sweep
        public double SweepStartHz;
        public double SweepEndHz;
        public double SweepPeriodSec;
        public SweepMode SweepMode;

        // Arbitrary
        public double[] Table;

        // AM / FM
        public double CarrierHz;
        public double CarrierAmplitude;
        public SignalRecipe Modulator;
        public double Depth;        // AM
        public double DeviationHz;  // FM

        // PWM
        public double PwmFrequencyHz;
        public double PwmDuty;

        public SignalRecipe()
        {
            Kind = SignalRecipeKind.Tones;
            SampleRateHz = 48000;
            Seed = 1;
            Tones = new List<ToneRecipe>();
            SweepMode = SweepMode.Linear;
            Table = new double[0];
        }

        // ------------------------------------------------------------------
        // Serialization (repair-not-reject, like every persisted model)
        // ------------------------------------------------------------------
        public Dictionary<string, object> ToDict()
        {
            var tones = new List<object>();
            if (Tones != null)
            {
                foreach (ToneRecipe t in Tones) tones.Add(t.ToDict());
            }
            var table = new List<object>();
            if (Table != null)
            {
                foreach (double v in Table) table.Add(v);
            }

            var dict = new Dictionary<string, object>
            {
                { "kind", Kind.ConfigValue() },
                { "sample_rate_hz", SampleRateHz },
                { "seed", Seed },
                { "dc_offset", DcOffset },
                { "noise_rms", NoiseRms },
                { "tones", tones },
                { "sweep_start_hz", SweepStartHz },
                { "sweep_end_hz", SweepEndHz },
                { "sweep_period_sec", SweepPeriodSec },
                { "sweep_mode", SweepMode.ConfigValue() },
                { "table", table },
                { "carrier_hz", CarrierHz },
                { "carrier_amplitude", CarrierAmplitude },
                { "depth", Depth },
                { "deviation_hz", DeviationHz },
                { "pwm_frequency_hz", PwmFrequencyHz },
                { "pwm_duty", PwmDuty }
            };
            if (Modulator != null) dict["modulator"] = Modulator.ToDict();
            return dict;
        }

        public static SignalRecipe FromDict(object raw)
        {
            var recipe = new SignalRecipe();
            var dict = raw as IDictionary<string, object>;
            if (dict == null) return recipe;

            recipe.Kind = SignalRecipeKindExtensions.Coerce(Dicts.Get(dict, "kind"), SignalRecipeKind.Tones);
            recipe.SampleRateHz = Dicts.AsDouble(dict, "sample_rate_hz", 48000);
            recipe.Seed = Dicts.AsInt(dict, "seed", 1);
            recipe.DcOffset = Dicts.AsDouble(dict, "dc_offset", 0);
            recipe.NoiseRms = Dicts.AsDouble(dict, "noise_rms", 0);
            recipe.SweepStartHz = Dicts.AsDouble(dict, "sweep_start_hz", 0);
            recipe.SweepEndHz = Dicts.AsDouble(dict, "sweep_end_hz", 0);
            recipe.SweepPeriodSec = Dicts.AsDouble(dict, "sweep_period_sec", 0);
            recipe.SweepMode = SweepModeExtensions.Coerce(Dicts.Get(dict, "sweep_mode"), SweepMode.Linear);
            recipe.CarrierHz = Dicts.AsDouble(dict, "carrier_hz", 0);
            recipe.CarrierAmplitude = Dicts.AsDouble(dict, "carrier_amplitude", 0);
            recipe.Depth = Dicts.AsDouble(dict, "depth", 0);
            recipe.DeviationHz = Dicts.AsDouble(dict, "deviation_hz", 0);
            recipe.PwmFrequencyHz = Dicts.AsDouble(dict, "pwm_frequency_hz", 0);
            recipe.PwmDuty = Dicts.AsDouble(dict, "pwm_duty", 0.5);

            var tones = Dicts.Get(dict, "tones") as System.Collections.IList;
            if (tones != null)
            {
                foreach (object t in tones) recipe.Tones.Add(ToneRecipe.FromDict(t));
            }
            var table = Dicts.Get(dict, "table") as System.Collections.IList;
            if (table != null)
            {
                var values = new List<double>();
                foreach (object v in table)
                {
                    if (v is double) values.Add((double)v);
                    else if (v is int) values.Add((int)v);
                    else if (v is long) values.Add((long)v);
                    else if (v is decimal) values.Add((double)(decimal)v); // defense-in-depth (Json.Read already normalizes)
                    else if (v is string)
                    {
                        double parsed;
                        if (double.TryParse((string)v, out parsed)) values.Add(parsed);
                    }
                }
                recipe.Table = values.ToArray();
            }
            object modulator = Dicts.Get(dict, "modulator");
            if (modulator is IDictionary<string, object>)
            {
                recipe.Modulator = FromDict(modulator);
            }
            return recipe;
        }

        /// <summary>Human-readable one-liner for lists and logs.</summary>
        public string Describe()
        {
            switch (Kind)
            {
                case SignalRecipeKind.Sweep:
                    return "Sweep " + SweepStartHz.ToString("0.###") + "→" + SweepEndHz.ToString("0.###") +
                           " Hz (" + SweepMode.Label() + ", " + SweepPeriodSec.ToString("0.###") + " s) @ " +
                           SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Arbitrary:
                    return "Arbitrary " + Table.Length + " samples @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Am:
                    return "AM " + CarrierHz.ToString("0.###") + " Hz carrier, depth " + Depth.ToString("0.##") +
                           " @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Fm:
                    return "FM " + CarrierHz.ToString("0.###") + " Hz carrier, ±" + DeviationHz.ToString("0.##") +
                           " Hz @ " + SampleRateHz.ToString("0.##") + " Hz";
                case SignalRecipeKind.Pwm:
                    return "PWM " + PwmFrequencyHz.ToString("0.###") + " Hz @ " + (PwmDuty * 100).ToString("0.#") +
                           "% duty";
                default:
                    string tones = Tones == null || Tones.Count == 0
                        ? "DC " + DcOffset.ToString("0.###")
                        : Tones.Count + " tone" + (Tones.Count == 1 ? "" : "s");
                    return "Tones: " + tones + " @ " + SampleRateHz.ToString("0.##") + " Hz";
            }
        }

        /// <summary>
        /// Full validation. Returns null when the recipe is buildable,
        /// otherwise a plain-language error (shown directly in the UI).
        /// </summary>
        public string Validate()
        {
            if (SampleRateHz <= 0) return "Sample rate must be positive.";
            double nyquist = SampleRateHz / 2;

            switch (Kind)
            {
                case SignalRecipeKind.Sweep:
                    if (SweepPeriodSec <= 0) return "Sweep period must be positive.";
                    if (SweepStartHz <= 0 || SweepStartHz >= nyquist) return "Sweep start must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (SweepEndHz <= 0 || SweepEndHz >= nyquist) return "Sweep end must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    return null;

                case SignalRecipeKind.Arbitrary:
                    if (Table == null || Table.Length == 0) return "Arbitrary signal needs at least one sample.";
                    return null;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                    if (CarrierHz <= 0 || CarrierHz >= nyquist) return "Carrier must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (Modulator == null) return "AM/FM needs a modulator signal.";
                    if (Modulator.SampleRateHz != SampleRateHz) return "Modulator sample rate must match the carrier sample rate.";
                    return Modulator.Validate();

                case SignalRecipeKind.Pwm:
                    if (PwmFrequencyHz <= 0 || PwmFrequencyHz >= nyquist) return "PWM frequency must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                    if (PwmDuty <= 0 || PwmDuty >= 1) return "PWM duty must be between 0 and 1 (exclusive).";
                    return null;

                default:
                    if (NoiseRms < 0) return "Noise RMS cannot be negative.";
                    if (Tones == null) return "Tone list missing.";
                    // Zero tones is legitimate: DC offset + optional noise.
                    foreach (ToneRecipe t in Tones)
                    {
                        if (t == null) return "Tone list contains an empty entry.";
                        if (t.FrequencyHz <= 0 || t.FrequencyHz >= nyquist)
                            return "Tone frequency must be > 0 and below Nyquist (" + nyquist.ToString("0.##") + " Hz).";
                        if (t.Duty <= 0 || t.Duty >= 1) return "Square duty must be between 0 and 1 (exclusive).";
                    }
                    return null;
            }
        }
    }

    /// <summary>Builds a live source from a validated recipe.</summary>
    public static class SignalFactory
    {
        /// <summary>Create the source. Throws InvalidOperationException with a
        /// plain-language message when the recipe is invalid.</summary>
        public static ISampleSource Create(SignalRecipe recipe)
        {
            if (recipe == null) throw new ArgumentNullException("recipe");
            string error = recipe.Validate();
            if (error != null) throw new InvalidOperationException("Invalid signal recipe: " + error);

            switch (recipe.Kind)
            {
                case SignalRecipeKind.Sweep:
                    return new SweepGenerator(recipe.SampleRateHz, recipe.SweepStartHz, recipe.SweepEndHz,
                                              recipe.SweepPeriodSec, 1.0, recipe.DcOffset, recipe.SweepMode);

                case SignalRecipeKind.Arbitrary:
                    return new ArbitrarySignal(recipe.Table, recipe.SampleRateHz, true);

                case SignalRecipeKind.Am:
                    return ModulatedSignal.Am(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                              Create(recipe.Modulator), recipe.Depth);

                case SignalRecipeKind.Fm:
                    return ModulatedSignal.Fm(recipe.SampleRateHz, recipe.CarrierHz, recipe.CarrierAmplitude,
                                              Create(recipe.Modulator), recipe.DeviationHz);

                case SignalRecipeKind.Pwm:
                    return new PwmGenerator(recipe.SampleRateHz, recipe.PwmFrequencyHz, recipe.PwmDuty);

                default:
                    var tones = new Tone[recipe.Tones.Count];
                    for (int i = 0; i < tones.Length; i++)
                    {
                        ToneRecipe t = recipe.Tones[i];
                        tones[i] = new Tone(t.FrequencyHz, t.Amplitude, t.PhaseDeg, t.Shape, t.Duty);
                    }
                    return new SignalGenerator(recipe.SampleRateHz, tones, recipe.NoiseRms, recipe.DcOffset, recipe.Seed);
            }
        }
    }
}
