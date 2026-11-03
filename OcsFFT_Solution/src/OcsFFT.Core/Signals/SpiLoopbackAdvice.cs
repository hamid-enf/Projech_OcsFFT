// Advice for a planned SPI output, not a measurement of a wire or board.
using System;
using System.Globalization;
namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Sample-rate guidance for correlating an SPI encoder DMA plan
    /// with a Logic Analyzer capture. Does not configure the LA.</summary>
    public static class SpiLoopbackAdvice
    {
        public static string Describe(CompiledProtocolPlan plan)
        {
            if (plan == null || plan.Protocol != EncoderProtocolKind.Spi || plan.Clock == null || plan.Clock.Refused)
                return string.Empty;
            double words = plan.Clock.Fout;
            if (double.IsNaN(words) || double.IsInfinity(words) || words <= 0.0)
                return "SPI plan: DMA word rate is unavailable; no LA rate can be recommended.";
            if (words > double.MaxValue / 10.0)
                return "SPI plan: the 8x-10x LA target exceeds representable range and may exceed device limits.";
            // Fout is the DMA word-update clock, not SCLK. The current SPI
            // plan uses four words per SCLK: 250 kHz -> 1 MHz -> 8/10 MS/s.
            // The target is conservative guidance, never a measurement.
            string word = words.ToString("0.########", CultureInfo.InvariantCulture);
            string min = Math.Ceiling(words * 8.0).ToString("0", CultureInfo.InvariantCulture);
            string preferred = Math.Ceiling(words * 10.0).ToString("0", CultureInfo.InvariantCulture);
            return "SPI plan DMA word rate " + word + " S/s; for LA consider at least " + min
                + " S/s (8x) and preferably " + preferred + " S/s (10x). Coherent clocks can hide transitions. "
                + "This is a plan, not a measured pin waveform or selected LA rate; the target may exceed device limits "
                + "and does not guarantee complete capture. Higher rates may increase loss; verify continuity.";
        }
    }
}
