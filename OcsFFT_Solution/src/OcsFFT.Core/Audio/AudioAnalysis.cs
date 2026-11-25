// =====================================================================
// ENF OcsFFT — Core / Audio / AudioAnalysis.cs
// ---------------------------------------------------------------------------
// R148 (E4.5, the Audio pack opens) + R148b (catch #40): the sound-meter
// core.
//   · A/C frequency weighting per IEC 61672-1 (the classic analog
//     realization: f1 20.598997, f2 107.65265, f3 737.86223,
//     f4 12194.217; normalized at 1000 Hz so A(1000) = C(1000) = 0
//     exactly). Validated against the published octave table (the
//     nominal-label differences — e.g. A(31.5) -39.52 vs the table's
//     -39.4 — are the exact-base-10 centers: the table evaluates at
//     31.62 Hz; this engine evaluates at the ACTUAL frequency asked).
//   · Fractional-octave (CPB) analysis per IEC 61260, BASE-10:
//     centers 1000·Gⁿ with G = 10^(3/10) (1/1) or 10^(1/10) (1/3);
//     edges at c·G^(±1/2). Band power = the sum of the ONE-SIDED bins
//     inside [lower, upper) — the LAST band's upper edge inclusive.
//     The spectrum engine's Re/Im hold the FULL N-bin transform (its
//     own header says so: "The result keeps the FULL transform for the
//     editor"); only the prefix 0..N/2 is swept here. Catch #40 (the
//     R148 machine run, 1510/1): the first version swept to
//     Re.Length - 1 and read the conjugate half as POSITIVE
//     frequencies — every tone counted twice (the three-tone total
//     read 1.6008 instead of 1.1180; the 63 Hz mirror landed in the
//     8 kHz band). DC and Nyquist are OUT OF BAND (acoustic bands are
//     AC quantities; an offset is not sound) but REPORTED in
//     OutOfBandRms with the sample-domain (Parseval-exact) power —
//     never silently dropped, so the books always balance:
//     TotalInBandRms² + OutOfBandRms² = the capture's own RMS².
//   · Weighting is applied PER BIN in the frequency domain (the
//     SLM practice on averaged spectra); Rect window (the power pack's
//     convention — window choice trades leakage vs amplitude
//     exactness; documented).
// Levels are reported as RMS in the signal's own unit (dB re 1 V needs
// a mic sensitivity — a UI calibration setting later, not hidden
// here). Goldens mirrored in Python BEFORE the code; the R148b mirror
// models the engine's full-array layout and runs BOTH variants — the
// fixed semantics reproduce every golden, the bug reproduces the
// machine's exact single failure.
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Audio
{
    /// <summary>The sound-meter weighting curves.</summary>
    public enum SoundWeighting
    {
        /// <summary>Z (zero) — no weighting.</summary>
        None,
        /// <summary>A-weighting (IEC 61672-1) — the 40-phon approximation.</summary>
        A,
        /// <summary>C-weighting (IEC 61672-1) — the flat high-level curve.</summary>
        C
    }

    /// <summary>The IEC 61672-1 frequency weightings.</summary>
    public static class AudioWeighting
    {
        private const double F1 = 20.598997;
        private const double F2 = 107.65265;
        private const double F3 = 737.86223;
        private const double F4 = 12194.217;

        private static readonly double Ra1000 = Ra(1000.0);
        private static readonly double Rc1000 = Rc(1000.0);

        /// <summary>The A-weighting gain in dB at one frequency.</summary>
        public static double AGainDb(double frequencyHz)
        {
            CheckFrequency(frequencyHz);
            return 20.0 * Math.Log10(Ra(frequencyHz) / Ra1000);
        }

        /// <summary>The C-weighting gain in dB at one frequency.</summary>
        public static double CGainDb(double frequencyHz)
        {
            CheckFrequency(frequencyHz);
            return 20.0 * Math.Log10(Rc(frequencyHz) / Rc1000);
        }

        /// <summary>The gain of a weighting at one frequency (None = 0).</summary>
        public static double GainDb(SoundWeighting weighting, double frequencyHz)
        {
            switch (weighting)
            {
                case SoundWeighting.None: return 0.0;
                case SoundWeighting.A: return AGainDb(frequencyHz);
                case SoundWeighting.C: return CGainDb(frequencyHz);
                default:
                    throw new ArgumentOutOfRangeException("weighting",
                        "unknown weighting " + weighting + ".");
            }
        }

        private static void CheckFrequency(double frequencyHz)
        {
            if (double.IsNaN(frequencyHz) || double.IsInfinity(frequencyHz) || frequencyHz <= 0)
            {
                throw new ArgumentOutOfRangeException("frequencyHz",
                    "the frequency must be > 0 (got "
                    + frequencyHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
        }

        private static double Ra(double f)
        {
            double f2 = f * f;
            return F4 * F4 * f2 * f2
                / ((f2 + F1 * F1)
                   * Math.Sqrt((f2 + F2 * F2) * (f2 + F3 * F3))
                   * (f2 + F4 * F4));
        }

        private static double Rc(double f)
        {
            double f2 = f * f;
            return F4 * F4 * f2 / ((f2 + F1 * F1) * (f2 + F4 * F4));
        }
    }

    /// <summary>One fractional-octave band's result.</summary>
    public sealed class OctaveBand
    {
        /// <summary>The exact base-10 center frequency.</summary>
        public double CenterHz;
        public double LowerHz;
        public double UpperHz;
        /// <summary>The unweighted band RMS (the signal's own unit).</summary>
        public double Rms;
        /// <summary>The weighted band RMS (equals Rms for None).</summary>
        public double WeightedRms;
    }

    /// <summary>The octave (CPB) analysis result.</summary>
    public sealed class OctaveResult
    {
        /// <summary>1 = octave, 3 = third-octave.</summary>
        public int Fraction;
        public SoundWeighting Weighting;
        public List<OctaveBand> Bands = new List<OctaveBand>();
        /// <summary>Root-sum-square of the band RMS values.</summary>
        public double TotalInBandRms;
        /// <summary>Energy outside every band (DC, Nyquist, beyond the
        /// range) — reported, never dropped.</summary>
        public double OutOfBandRms;
    }

    /// <summary>IEC 61260 base-10 fractional-octave analysis.</summary>
    public static class OctaveAnalysis
    {
        /// <summary>The bands with centers in [minHz, maxHz].</summary>
        public static List<OctaveBand> BuildBands(double minHz, double maxHz,
            int fraction)
        {
            if (fraction != 1 && fraction != 3)
            {
                throw new ArgumentException("fraction must be 1 (octave) or 3 "
                    + "(third-octave) — got " + fraction + ".");
            }
            if (double.IsNaN(minHz) || double.IsNaN(maxHz) || minHz <= 0
                || maxHz <= 0 || minHz > maxHz)
            {
                throw new ArgumentException("the band range must be 0 < min <= max "
                    + "(got " + minHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " .. " + maxHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            double g = Math.Pow(10.0, 3.0 / (10.0 * fraction));
            double halfStep = Math.Sqrt(g);
            var bands = new List<OctaveBand>();
            for (int n = -60; n <= 60; n++)
            {
                double center = 1000.0 * Math.Pow(g, n);
                if (center < minHz) continue;
                if (center > maxHz) break;
                bands.Add(new OctaveBand
                {
                    CenterHz = center,
                    LowerHz = center / halfStep,
                    UpperHz = center * halfStep
                });
            }
            return bands;
        }

        /// <summary>Analyze one capture into fractional-octave bands.</summary>
        public static OctaveResult Analyze(double[] samples, double sampleRateHz,
            double minHz, double maxHz, int fraction, SoundWeighting weighting)
        {
            List<OctaveBand> bands = BuildBands(minHz, maxHz, fraction);
            if (samples == null || samples.Length < 2)
            {
                throw new ArgumentException("the capture is empty.");
            }
            SpectrumResult spectrum = SpectrumAnalyzer.Analyze(samples,
                sampleRateHz, WindowKind.Rect, 1);
            double binWidth = spectrum.BinWidthHz;
            double n = samples.Length;

            // Catch #40 (the R148 machine run, 1510/1): the engine's
            // Re/Im hold the FULL N-bin transform — only the one-sided
            // prefix 0..N/2 is meaningful for a real capture. The first
            // version swept to Re.Length - 1 = N - 1 and read the
            // conjugate half as POSITIVE frequencies: every tone
            // counted twice (the three-tone total read 1.6008 instead
            // of 1.1180). PowerAnalysis reads single harmonic bins;
            // this is the repo's first one-sided SWEEP — pinned by
            // tests, not assumed.
            int half = spectrum.Length / 2;

            double[] unweighted = new double[bands.Count];
            double[] weighted = new double[bands.Count];

            // DC and Nyquist are out of band by contract (acoustic
            // bands are AC quantities; an offset is not sound) — but
            // REPORTED, never dropped, with the sample-domain
            // (Parseval-exact) power: under the Rect window Re[0]/n is
            // the capture's mean. With these, the books balance:
            // TotalInBandRms² + OutOfBandRms² = the capture's RMS².
            double outOfBand = 0.0;
            double dcMean = spectrum.Re[0] / n;
            outOfBand += dcMean * dcMean;
            double nyquistRms = Math.Sqrt(spectrum.Re[half] * spectrum.Re[half]
                + spectrum.Im[half] * spectrum.Im[half]) / n;
            outOfBand += nyquistRms * nyquistRms;

            int last = bands.Count - 1;
            for (int k = 1; k < half; k++)
            {
                double frequency = k * binWidth;
                double magnitude = Math.Sqrt(spectrum.Re[k] * spectrum.Re[k]
                    + spectrum.Im[k] * spectrum.Im[k]);
                double rms = magnitude * 2.0 / n / Math.Sqrt(2.0);
                double power = rms * rms;
                double weightedPower = weighting == SoundWeighting.None
                    ? power
                    : power * Math.Pow(10.0,
                        AudioWeighting.GainDb(weighting, frequency) / 10.0);

                int index = -1;
                for (int j = 0; j < bands.Count; j++)
                {
                    bool inside = frequency >= bands[j].LowerHz
                        && (frequency < bands[j].UpperHz
                            || (j == last && frequency == bands[last].UpperHz));
                    if (inside) { index = j; break; }
                }
                if (index < 0)
                {
                    outOfBand += power;   // AC bins outside the range: honest
                }
                else
                {
                    unweighted[index] += power;
                    weighted[index] += weightedPower;
                }
            }

            var result = new OctaveResult
            {
                Fraction = fraction,
                Weighting = weighting,
                OutOfBandRms = Math.Sqrt(outOfBand)
            };
            double total = 0.0;
            for (int j = 0; j < bands.Count; j++)
            {
                bands[j].Rms = Math.Sqrt(unweighted[j]);
                bands[j].WeightedRms = Math.Sqrt(weighted[j]);
                total += unweighted[j];
                result.Bands.Add(bands[j]);
            }
            result.TotalInBandRms = Math.Sqrt(total);
            return result;
        }
    }
}
