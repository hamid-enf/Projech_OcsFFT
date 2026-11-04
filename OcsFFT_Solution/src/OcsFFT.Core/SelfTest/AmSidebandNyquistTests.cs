// R541: AM/DSB-SC sidebands against Nyquist. Synthesized samples only: this is
// not a DAC, a rail, a load or a board measurement.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class AmSidebandNyquistTests
    {
        private static SignalRecipe Recipe(double carrier, double modHz)
        {
            var r = new SignalRecipe
            {
                Kind = SignalRecipeKind.Am,
                SampleRateHz = 10000.0,
                CarrierHz = carrier,
                CarrierAmplitude = 2.0,
                Depth = 0.5
            };
            r.Modulator = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = 10000.0 };
            r.Modulator.Tones.Add(new ToneRecipe { FrequencyHz = modHz, Amplitude = 1.0 });
            return r;
        }

        // Single-bin projection on the generated grid (integer-Hz bins at N=fs).
        private static double Amplitude(double[] x, double hz, double fs)
        {
            double w = 2.0 * Math.PI * hz / fs, c = 2.0 * Math.Cos(w), s1 = 0.0, s2 = 0.0;
            for (int i = 0; i < x.Length; i++)
            {
                double s0 = x[i] + c * s1 - s2;
                s2 = s1; s1 = s0;
            }
            return 2.0 * Math.Sqrt(s1 * s1 + s2 * s2 - c * s1 * s2) / x.Length;
        }

        public static void Run()
        {
            SelfTest.Section("AM/DSB upper sideband against Nyquist");

            SelfTest.Check(Recipe(1500.0, 1000.0).Validate() == null,
                "R541: an AM sideband below Nyquist is accepted");

            string beyond = Recipe(4500.0, 1000.0).Validate();
            SelfTest.Check(beyond != null
                    && beyond.IndexOf("sideband", StringComparison.OrdinalIgnoreCase) >= 0
                    && beyond.IndexOf("Nyquist", StringComparison.Ordinal) >= 0,
                "R541: carrier 4500 + fm 1000 is refused by name", beyond);

            string edge = Recipe(4000.0, 1000.0).Validate();
            SelfTest.Check(edge != null,
                "R541: a sideband exactly at Nyquist is already an alias", edge);

            var dsb = Recipe(4500.0, 1000.0);
            dsb.Kind = SignalRecipeKind.DsbSc;
            string dsbError = dsb.Validate();
            SelfTest.Check(dsbError != null,
                "R541: the DSB-SC pair carries the same refusal", dsbError);

            var two = Recipe(4500.0, 1000.0);
            two.Modulator.Tones.Add(new ToneRecipe { FrequencyHz = 10.0, Amplitude = 1.0 });
            SelfTest.Check(two.Validate() == null,
                "R541: a two-tone modulator has no known fm, so the rule stays silent");

            // The refusal is not cosmetic: the folded sideband really lands in band.
            var mod = new ArbitrarySignal(new double[] { 0.0, 1.0, 0.0, -1.0 }, 10000.0, true);
            double[] x = ModulatedSignal.Am(10000.0, 3000.0, 2.0, mod, 0.5).Generate(10000);
            double carrier = Amplitude(x, 3000.0, 10000.0);
            double lower = Amplitude(x, 500.0, 10000.0);
            double image = Amplitude(x, 4500.0, 10000.0);
            double clean = Amplitude(x, 5500.0, 10000.0);
            SelfTest.Check(Math.Abs(carrier - 2.0) < 0.02 && Math.Abs(lower - 0.5) < 0.02
                    && Math.Abs(image - 0.5) < 0.02 && clean < 0.02,
                "R541: the beyond-Nyquist sideband folds onto 4500 Hz",
                "carrier " + carrier.ToString("F3") + ", lower " + lower.ToString("F3")
                    + ", image@4500 " + image.ToString("F3") + ", @5500 " + clean.ToString("F3"));
        }
    }
}
