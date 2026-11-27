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
            SelfTestHost.Section("AM/DSB upper sideband against Nyquist");

            SelfTestHost.Check(Recipe(1500.0, 1000.0).Validate() == null,
                "R541: an AM sideband below Nyquist is accepted");

            string beyond = Recipe(4500.0, 1000.0).Validate();
            SelfTestHost.Check(beyond != null
                    && beyond.IndexOf("sideband", StringComparison.OrdinalIgnoreCase) >= 0
                    && beyond.IndexOf("Nyquist", StringComparison.Ordinal) >= 0,
                "R541: carrier 4500 + fm 1000 is refused by name", beyond);

            string edge = Recipe(4000.0, 1000.0).Validate();
            SelfTestHost.Check(edge != null,
                "R541: a sideband exactly at Nyquist is already an alias", edge);

            var dsb = Recipe(4500.0, 1000.0);
            dsb.Kind = SignalRecipeKind.DsbSc;
            string dsbError = dsb.Validate();
            SelfTestHost.Check(dsbError != null,
                "R541: the DSB-SC pair carries the same refusal", dsbError);

            var two = Recipe(4500.0, 1000.0);
            two.Modulator.Tones.Add(new ToneRecipe { FrequencyHz = 10.0, Amplitude = 1.0 });
            SelfTestHost.Check(two.Validate() == null,
                "R541: a two-tone modulator has no known fm, so the rule stays silent");

            // The refusal is not cosmetic: the folded sideband really lands in
            // band. R542 correction (the owner's build caught this): at fs=10000
            // the bins 4500 and 5500 are the SAME bin — fs-5500 = 4500 — so
            // "5500 must be silent" was never a physical statement. The proof is
            // a CONTROL wave whose sidebands sit at 2000/4000: its 4500 bin is
            // silent, while the aliasing wave carries 0.5 there, and the 5500
            // reading reproduces the 4500 reading exactly (the alias identity).
            var foldedMod = new ArbitrarySignal(new double[] { 0.0, 1.0, 0.0, -1.0 }, 10000.0, true);
            double[] folded = ModulatedSignal.Am(10000.0, 3000.0, 2.0, foldedMod, 0.5).Generate(10000);
            double carrier = Amplitude(folded, 3000.0, 10000.0);
            double lower = Amplitude(folded, 500.0, 10000.0);
            double image = Amplitude(folded, 4500.0, 10000.0);
            double aliasTwin = Amplitude(folded, 5500.0, 10000.0);

            var controlMod = new ArbitrarySignal(new double[]
            {
                0.0, 0.5877852522924731, 0.9510565162951535, 0.9510565162951535, 0.5877852522924731,
                0.0, -0.5877852522924731, -0.9510565162951535, -0.9510565162951535, -0.5877852522924731
            }, 10000.0, true);
            double[] control = ModulatedSignal.Am(10000.0, 3000.0, 2.0, controlMod, 0.5).Generate(10000);
            double control4500 = Amplitude(control, 4500.0, 10000.0);
            double control2000 = Amplitude(control, 2000.0, 10000.0);

            SelfTestHost.Check(Math.Abs(carrier - 2.0) < 0.02 && Math.Abs(lower - 0.5) < 0.02
                    && Math.Abs(image - 0.5) < 0.02 && control4500 < 0.02
                    && Math.Abs(control2000 - 0.5) < 0.02
                    && Math.Abs(image - aliasTwin) < 1e-9,
                "R541: the beyond-Nyquist sideband folds onto 4500 Hz",
                "carrier " + carrier.ToString("F3") + ", lower " + lower.ToString("F3")
                    + ", image@4500 " + image.ToString("F3")
                    + ", control@4500 " + control4500.ToString("F3")
                    + ", control@2000 " + control2000.ToString("F3")
                    + ", 5500 reads the same bin " + aliasTwin.ToString("F3"));
        }
    }
}
