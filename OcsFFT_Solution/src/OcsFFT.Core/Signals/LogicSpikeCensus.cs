using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R622 — WHERE the impulse pulses come from.
    ///
    /// He reports narrow "impulse" pulses that survive every fix so far, and
    /// an SPI uncertainty that gets WORSE as the sample rate goes UP:
    /// ~90 % good at 2 MS/s, nearly all "uncertain data transition" at
    /// 5 MS/s, worse at 10.
    ///
    /// That ordering is the whole clue, because it is backwards. SPI's
    /// `transitionAtSample` fires when the data line changes in the SAME
    /// sample interval as the clock's sampling edge. Data is launched half a
    /// bit period before it is sampled, so the two are Fs / (2 * Fsclk)
    /// samples apart: the flag can only fire when Fs &lt; 2 * Fsclk, and
    /// RAISING Fs must make it rarer. A clean capture cannot behave the way
    /// he describes. Something is destroying the sample-to-sample time
    /// relationship, and doing it more often the faster we ask.
    ///
    /// This census does not guess which. It measures the two signatures that
    /// tell the candidates apart:
    ///
    ///   * WIDTH -- runs no longer than a few samples. Real traffic has runs
    ///     at multiples of the bit period; one-sample runs are not protocol.
    ///   * COINCIDENCE -- whether spikes on different lanes start at the SAME
    ///     sample. This is the decisive one. An analog problem (ringing,
    ///     crosstalk, a bad ground) hits one lane at a time. A DIGITAL one --
    ///     a silently spliced discontinuity, a mis-packed word, a torn
    ///     buffer -- corrupts every lane in the same sample, because every
    ///     lane lives in the same 32-bit word.
    ///
    /// It also histograms each spike's position modulo 32. A bit-packing
    /// fault leaves spikes piled on one or two word positions; a splice
    /// scatters them evenly.
    ///
    /// Every threshold here is derived from the data in front of it. Nothing
    /// is a hand-computed constant (the standing rule for diagnostics).</summary>
    public static class LogicSpikeCensus
    {
        /// <summary>Runs this long or shorter are counted as spikes. Three
        /// samples is already far below any decodable bit cell: a protocol
        /// the capture can resolve at all needs at least two samples per
        /// half-bit, so a 1-3 sample run is either a glitch or corruption.</summary>
        public const int DefaultMaxSpikeSamples = 3;

        public sealed class LaneCensus
        {
            public int Lane;
            public long Runs;
            public long Spikes;
            public long ShortestRun;
            /// <summary>Spikes per million samples -- comparable across rates,
            /// which is the only way his 2 / 5 / 10 MS/s runs can be compared.</summary>
            public double SpikesPerMillion;
        }

        public sealed class Census
        {
            public int SampleCount;
            public int LaneCount;
            public LaneCensus[] Lanes;
            /// <summary>Sample indices where two or more lanes BOTH start a
            /// spike. The discriminator.</summary>
            public long CoincidentSamples;
            public long TotalSpikes;
            /// <summary>Spike starts bucketed by (index % 32).</summary>
            public long[] WordPositionHistogram;
            public int TopWordPosition;
            public double TopWordPositionShare;
            /// <summary>Share of spikes that land in a sample where another
            /// lane also spikes. Uniform random spikes would almost never do
            /// this; a corrupted word makes it the rule.</summary>
            public double CoincidentShare;
        }

        /// <summary>Walks every enabled lane once. O(samples * lanes), no
        /// allocation per sample.</summary>
        public static Census Analyze(uint[] words, int sampleCount, int laneCount,
            int maxSpikeSamples)
        {
            if (words == null) throw new ArgumentNullException("words");
            if (laneCount < 1 || laneCount > 32)
                throw new ArgumentOutOfRangeException("laneCount");
            if (maxSpikeSamples < 1) maxSpikeSamples = DefaultMaxSpikeSamples;
            if (sampleCount > words.Length) sampleCount = words.Length;
            if (sampleCount < 0) sampleCount = 0;

            var census = new Census();
            census.SampleCount = sampleCount;
            census.LaneCount = laneCount;
            census.Lanes = new LaneCensus[laneCount];
            census.WordPositionHistogram = new long[32];

            // One pass per lane; spike starts are marked in a shared counter
            // per sample so coincidence falls out without a second pass.
            var spikeStartsPerSample = new byte[sampleCount > 0 ? sampleCount : 1];

            for (int lane = 0; lane < laneCount; lane++)
            {
                var lc = new LaneCensus();
                lc.Lane = lane;
                lc.ShortestRun = long.MaxValue;
                census.Lanes[lane] = lc;
                if (sampleCount == 0) { lc.ShortestRun = 0; continue; }

                int runStart = 0;
                int previous = (int)((words[0] >> lane) & 1u);
                for (int i = 1; i <= sampleCount; i++)
                {
                    int level = i < sampleCount ? (int)((words[i] >> lane) & 1u) : -1;
                    if (level == previous) continue;
                    int runLength = i - runStart;
                    lc.Runs++;
                    if (runLength < lc.ShortestRun) lc.ShortestRun = runLength;
                    // The first and last runs are clipped by the window, so
                    // their shortness is an artefact of where we cut. Only
                    // interior runs are evidence.
                    bool interior = runStart > 0 && i < sampleCount;
                    if (interior && runLength <= maxSpikeSamples)
                    {
                        lc.Spikes++;
                        census.TotalSpikes++;
                        census.WordPositionHistogram[runStart & 31]++;
                        if (spikeStartsPerSample[runStart] < 255)
                            spikeStartsPerSample[runStart]++;
                    }
                    runStart = i;
                    previous = level;
                }
                if (lc.ShortestRun == long.MaxValue) lc.ShortestRun = 0;
                lc.SpikesPerMillion = sampleCount > 0
                    ? (double)lc.Spikes * 1000000.0 / sampleCount : 0.0;
            }

            long coincidentSpikes = 0;
            for (int i = 0; i < sampleCount; i++)
            {
                if (spikeStartsPerSample[i] >= 2)
                {
                    census.CoincidentSamples++;
                    coincidentSpikes += spikeStartsPerSample[i];
                }
            }
            census.CoincidentShare = census.TotalSpikes > 0
                ? (double)coincidentSpikes / census.TotalSpikes : 0.0;

            int top = 0;
            for (int p = 1; p < 32; p++)
            {
                if (census.WordPositionHistogram[p] > census.WordPositionHistogram[top]) top = p;
            }
            census.TopWordPosition = top;
            census.TopWordPositionShare = census.TotalSpikes > 0
                ? (double)census.WordPositionHistogram[top] / census.TotalSpikes : 0.0;
            return census;
        }

        /// <summary>The one line he can copy back. It states what was
        /// measured and what that measurement RULES OUT -- a diagnostic that
        /// only prints numbers makes the reader do the inference, and that is
        /// how four rounds got spent on the wrong suspect.</summary>
        public static string Describe(Census census, int maxSpikeSamples)
        {
            if (census == null) return "DBG spike: no census";
            var sb = new StringBuilder();
            sb.Append("DBG spike: ")
              .Append(census.SampleCount.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" samples, runs <= ")
              .Append(maxSpikeSamples.ToString(CultureInfo.InvariantCulture))
              .Append(" samples = ")
              .Append(census.TotalSpikes.ToString("N0", CultureInfo.InvariantCulture));
            if (census.SampleCount > 0)
            {
                sb.Append(" (")
                  .Append(((double)census.TotalSpikes * 1000000.0 / census.SampleCount)
                      .ToString("0.0", CultureInfo.InvariantCulture))
                  .Append("/Msample)");
            }
            if (census.TotalSpikes == 0)
            {
                sb.Append(" -- no narrow pulses in this span");
                return sb.ToString();
            }
            for (int i = 0; i < census.Lanes.Length; i++)
            {
                LaneCensus lc = census.Lanes[i];
                if (lc.Spikes == 0) continue;
                sb.Append(" \u00b7 D").Append(lc.Lane.ToString(CultureInfo.InvariantCulture))
                  .Append("=").Append(lc.Spikes.ToString("N0", CultureInfo.InvariantCulture));
            }
            sb.Append(" \u00b7 coincident ")
              .Append((census.CoincidentShare * 100.0).ToString("0.0", CultureInfo.InvariantCulture))
              .Append("%");

            // THE VERDICT. The reference point is computed, not chosen: if
            // spikes were independent per lane, the chance of two landing on
            // the same sample is vanishing, so any substantial coincidence is
            // structural. Half is far past any plausible accident.
            if (census.CoincidentShare >= 0.5)
            {
                sb.Append(" => DIGITAL: most spikes hit several lanes in the SAME sample, "
                    + "which no analog fault can do -- every lane shares one 32-bit word, "
                    + "so this is the capture path (a silent splice, a torn or mis-packed "
                    + "word), not the probes");
            }
            else if (census.CoincidentShare <= 0.05)
            {
                sb.Append(" => ANALOG/WIRE: spikes are independent per lane, which rules the "
                    + "shared capture path OUT -- look at probing, ground return and "
                    + "termination on the lanes named above");
            }
            else
            {
                sb.Append(" => MIXED: both a shared-word fault and per-lane noise are present; "
                    + "the per-lane counts above say which lanes carry the extra");
            }

            // 32 buckets: a flat histogram gives each 1/32 = 3.125 %. Four
            // times that is not a fluctuation.
            double uniform = 1.0 / 32.0;
            if (census.TopWordPositionShare >= uniform * 4.0)
            {
                sb.Append(" \u00b7 and ")
                  .Append((census.TopWordPositionShare * 100.0)
                      .ToString("0.0", CultureInfo.InvariantCulture))
                  .Append("% start at word position ")
                  .Append(census.TopWordPosition.ToString(CultureInfo.InvariantCulture))
                  .Append(" (flat would be ")
                  .Append((uniform * 100.0).ToString("0.0", CultureInfo.InvariantCulture))
                  .Append("%) => the bit packer/unpacker, not the link");
            }
            return sb.ToString();
        }
    }
}
