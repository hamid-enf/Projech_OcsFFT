// =====================================================================
// ENF OcsFFT — Core / Signals / SignalPresets.cs
// ---------------------------------------------------------------------------
// Stage 3.8: the multitone/signal PRESET LIBRARY — named, standard test
// signals loadable into the Signal Lab with one click. Every preset is a
// plain SignalRecipe (nothing the editor cannot express and re-edit);
// every one is validated + factory-built by self-test.
//
// Provenance notes:
//   * "Two-tone 1k+3k" is the classic two-tone linearity test;
//   * "FFT demo twin" reproduces the FFT Analyzer's demo signal exactly
//     (1 kHz A1 + 2% H2 + 5% H3 + noise RMS 0.001, seed 0x454E46) so the
//     same known signal can be recorded and analyzed end-to-end;
//   * "Damped 1 kHz" is BUILT by the stage-3.7 expression composer —
//     the arbitrary-table path exercised by a preset.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One named preset: display name, description, recipe.</summary>
    public sealed class SignalPreset
    {
        public string Name;
        public string Description;
        public SignalRecipe Recipe;

        public SignalPreset(string name, string description, SignalRecipe recipe)
        {
            Name = name;
            Description = description;
            Recipe = recipe;
        }
    }

    /// <summary>The built-in preset library (immutable order, unique names).</summary>
    public static class SignalPresets
    {
        private static SignalRecipe Tones(double fs, double dc, double noiseRms, int seed,
            params ToneRecipe[] tones)
        {
            var recipe = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs, DcOffset = dc, NoiseRms = noiseRms, Seed = seed };
            foreach (ToneRecipe tone in tones) recipe.Tones.Add(tone);
            return recipe;
        }

        private static ToneRecipe Tone(double hz, double amplitude, WaveShape shape)
        {
            return new ToneRecipe { FrequencyHz = hz, Amplitude = amplitude, PhaseDeg = 0, Duty = 0.5, Shape = shape };
        }

        private static double[] BuildGlitchPresetTable(int totalPoints, int glitchSamples, double highV, double lowV)
        {
            var t = new double[totalPoints];
            for (int i = 0; i < totalPoints; i++) t[i] = lowV;
            int half = totalPoints / 2;
            for (int i = 0; i < half / 2; i++) t[i] = highV; // normal wide pulse (~25% duty)
            int glitchAt = (int)(totalPoints * 0.75);
            for (int k = 0; k < glitchSamples && glitchAt + k < totalPoints; k++)
            {
                t[glitchAt + k] = highV; // narrow glitch pulse (1% of period = 20 us @ 500 Hz)
            }
            return t;
        }

        /// <summary>The built-in presets, in display order.</summary>
        public static readonly SignalPreset[] All =
        {
            new SignalPreset("Pure sine 1 kHz", "single tone, amplitude 1.0",
                Tones(48000, 0, 0, 1, Tone(1000, 1.0, WaveShape.Sine))),

            new SignalPreset("Two-tone 1k + 3k", "classic two-tone linearity test (0.7 / 0.3)",
                Tones(48000, 0, 0, 1,
                    Tone(1000, 0.7, WaveShape.Sine),
                    Tone(3000, 0.3, WaveShape.Sine))),

            new SignalPreset("Major chord (C4-E4-G4)", "261.63 / 329.63 / 392.00 Hz, 0.5 each",
                Tones(48000, 0, 0, 1,
                    Tone(261.63, 0.5, WaveShape.Sine),
                    Tone(329.63, 0.5, WaveShape.Sine),
                    Tone(392.00, 0.5, WaveShape.Sine))),

            new SignalPreset("DTMF digit 1", "telephone dual-tone: 697 + 1209 Hz, 0.5 each",
                Tones(48000, 0, 0, 1,
                    Tone(697, 0.5, WaveShape.Sine),
                    Tone(1209, 0.5, WaveShape.Sine))),

            new SignalPreset("Square 1 kHz", "odd-harmonic-rich square, duty 50 %",
                Tones(48000, 0, 0, 1, Tone(1000, 1.0, WaveShape.Square))),

            new SignalPreset("Sawtooth 440 Hz", "even+odd harmonic ramp",
                Tones(48000, 0, 0, 1, Tone(440, 0.8, WaveShape.Sawtooth))),

            new SignalPreset("White noise RMS 0.1", "seeded Gaussian noise (seed 42)",
                Tones(48000, 0, 0.1, 42)),

            new SignalPreset("FFT demo twin", "1 kHz A1 + 2 % H2 + 5 % H3 + noise RMS 0.001, seed 0x454E46 — the FFT Analyzer demo signal",
                Tones(48000, 0, 0.001, 0x454E46,
                    Tone(1000, 1.0, WaveShape.Sine),
                    Tone(2000, 0.02, WaveShape.Sine),
                    Tone(3000, 0.05, WaveShape.Sine))),

            new SignalPreset("Sweep 100 Hz - 10 kHz", "linear chirp over 1 s (the STFT demo shape)",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Sweep,
                    SampleRateHz = 48000,
                    SweepStartHz = 100,
                    SweepEndHz = 10000,
                    SweepPeriodSec = 1.0,
                    SweepMode = SweepMode.Linear
                }),

            new SignalPreset("Sweep 20 Hz - 20 kHz (exp)", "full-audio exponential chirp over 2 s",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Sweep,
                    SampleRateHz = 48000,
                    SweepStartHz = 20,
                    SweepEndHz = 20000,
                    SweepPeriodSec = 2.0,
                    SweepMode = SweepMode.Exponential
                }),

            new SignalPreset("AM 1 kHz / 100 Hz / 70 %", "amplitude-modulated carrier (envelope 0.3..1.7)",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Am,
                    SampleRateHz = 48000,
                    CarrierHz = 1000,
                    CarrierAmplitude = 1.0,
                    Depth = 0.7,
                    Modulator = Tones(48000, 0, 0, 1, Tone(100, 1.0, WaveShape.Sine))
                }),

            new SignalPreset("FM 1 kHz / 10 Hz / ±500 Hz", "frequency-modulated carrier",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Fm,
                    SampleRateHz = 48000,
                    CarrierHz = 1000,
                    CarrierAmplitude = 1.0,
                    DeviationHz = 500,
                    Modulator = Tones(48000, 0, 0, 1, Tone(10, 1.0, WaveShape.Sine))
                }),

            new SignalPreset("PWM 1 kHz @ 25 %", "digital 0/1 train, duty 25 %",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Pwm,
                    SampleRateHz = 48000,
                    PwmFrequencyHz = 1000,
                    PwmDuty = 0.25
                }),

            new SignalPreset("Runt pulse train 1 kHz (every 5)", "1 kHz square with every 5th pulse reduced to 45% amplitude — ideal for live Scope Runt trigger testing on STM32H743 DAC",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Tones,
                    SampleRateHz = 48000,
                    Tones = { Tone(1000, 1.0, WaveShape.Square) },
                    RuntEveryNPulses = 5,
                    RuntAmplitudeFraction = 0.45,
                    ImperfectionSeed = 1
                }),

            new SignalPreset("Glitch pulse train 500 Hz + 20 us spike", "500 Hz periodic table with a narrow 20 us positive glitch pulse — ideal for live Scope Glitch trigger testing on STM32H743 DAC",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Arbitrary,
                    SampleRateHz = 500000,
                    Table = BuildGlitchPresetTable(1000, 10, 0.9, -0.9)
                }),

            new SignalPreset("Damped 1 kHz (arb)", "sin(2*pi*1000*t)*exp(-3*t) — 1 s table built by the 3.7 expression composer",
                new SignalRecipe
                {
                    Kind = SignalRecipeKind.Arbitrary,
                    SampleRateHz = 48000,
                    Table = ExpressionEvaluator.Sample("sin(2*pi*1000*t)*exp(-3*t)", 48000, 48000)
                }),
        };

        /// <summary>Find a preset by its exact name (null when unknown).</summary>
        public static SignalPreset Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (SignalPreset preset in All)
            {
                if (preset.Name == name) return preset;
            }
            return null;
        }
    }
}
