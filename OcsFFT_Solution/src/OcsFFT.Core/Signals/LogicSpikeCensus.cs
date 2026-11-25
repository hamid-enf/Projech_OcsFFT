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
            /// <summary>R624: the spikes that actually coincided. A share is
            /// not evidence on its own -- "50 %" out of four events and
            /// "50 %" out of four thousand are different claims.</summary>
            public long CoincidentSpikes;
            /// <summary>R624: how many coincidences independent spikes would
            /// have produced here by luck. Computed from THIS capture's own
            /// spike count and length, so the verdict carries its own null
            /// hypothesis instead of asking the reader to trust a word.</summary>
            public double ExpectedCoincidencesByChance;
            /// <summary>R624: run lengths bucketed by power of two
            /// (0:1, 1:2-3, 2:4-7, 3:8-15 ...). The census was blind to
            /// anything wider than the spike bound, which is exactly how a
            /// real glitch could sit in the capture and be reported as
            /// "no narrow pulses".</summary>
            public long[] RunWidthHistogram;
            /// <summary>R624: shortest INTERIOR run on any lane -- the honest
            /// answer to "how narrow does this capture actually get".</summary>
            public long ShortestInteriorRun;
        }

        /// <summary>Walks every enabled lane once. O(samples * lanes), no
        /// allocation per sample.</summary>
        public static Census Analyze(uint[] words, int sampleCount, int laneCount,
            int maxSpikeSamples, int[] seams = null)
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
            census.RunWidthHistogram = new long[24];
            census.ShortestInteriorRun = long.MaxValue;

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
                int segmentStart = 0;
                int seamAt = 0;
                int previous = (int)((words[0] >> lane) & 1u);
                for (int i = 1; i <= sampleCount; i++)
                {
                    bool seam = seams != null && seamAt < seams.Length && i == seams[seamAt];
                    int level = i < sampleCount ? (int)((words[i] >> lane) & 1u) : -1;
                    if (level == previous && !seam) continue;
                    int runLength = i - runStart;
                    lc.Runs++;
                    if (runLength < lc.ShortestRun) lc.ShortestRun = runLength;
                    // The first and last runs are clipped by the window, so
                    // their shortness is an artefact of where we cut. Only
                    // interior runs are evidence.
                    bool interior = runStart > segmentStart && i < sampleCount && !seam;
                    if (interior)
                    {
                        if (runLength < census.ShortestInteriorRun)
                            census.ShortestInteriorRun = runLength;
                        int bucket = 0;
                        int span = runLength;
                        while (span > 1 && bucket < census.RunWidthHistogram.Length - 1)
                        { span >>= 1; bucket++; }
                        census.RunWidthHistogram[bucket]++;
                    }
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
                    if (seam) { segmentStart = i; seamAt++; }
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
            if (census.ShortestInteriorRun == long.MaxValue) census.ShortestInteriorRun = 0;
            census.CoincidentSpikes = coincidentSpikes;
            census.CoincidentShare = census.TotalSpikes > 0
                ? (double)coincidentSpikes / census.TotalSpikes : 0.0;
            // The null hypothesis, computed rather than asserted: if every
            // spike were independent, a given PAIR would share a sample with
            // probability 1/sampleCount, and there are S(S-1)/2 pairs.
            double pairs = (double)census.TotalSpikes * (census.TotalSpikes - 1) / 2.0;
            census.ExpectedCoincidencesByChance = sampleCount > 0 ? pairs / sampleCount : 0.0;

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
            // R624: say how narrow this capture actually gets, ALWAYS. The
            // first version printed only a count of runs under the bound, so
            // a capture full of 6-sample glitches reported "no narrow
            // pulses" -- the census was blind to the very thing it was
            // written to find, and said nothing about being blind.
            sb.Append(" \u00b7 narrowest run ")
              .Append(census.ShortestInteriorRun.ToString("N0", CultureInfo.InvariantCulture))
              .Append(census.ShortestInteriorRun == 1 ? " sample" : " samples");
            if (census.RunWidthHistogram != null)
            {
                sb.Append(" \u00b7 widths");
                for (int b = 0; b < census.RunWidthHistogram.Length; b++)
                {
                    if (census.RunWidthHistogram[b] == 0) continue;
                    long lo = 1L << b;
                    long hi = (1L << (b + 1)) - 1L;
                    sb.Append(' ').Append(lo.ToString(CultureInfo.InvariantCulture));
                    if (hi > lo) sb.Append('-').Append(hi.ToString(CultureInfo.InvariantCulture));
                    sb.Append('=').Append(census.RunWidthHistogram[b]
                        .ToString("N0", CultureInfo.InvariantCulture));
                }
            }
            if (census.TotalSpikes == 0)
            {
                sb.Append(" -- nothing at or under the ")
                  .Append(maxSpikeSamples.ToString(CultureInfo.InvariantCulture))
                  .Append("-sample bound. If the pulses you SEE are wider than that, "
                        + "they are in the width list above, not here");
                return sb.ToString();
            }
            for (int i = 0; i < census.Lanes.Length; i++)
            {
                LaneCensus lc = census.Lanes[i];
                if (lc.Spikes == 0) continue;
                sb.Append(" \u00b7 D").Append(lc.Lane.ToString(CultureInfo.InvariantCulture))
                  .Append("=").Append(lc.Spikes.ToString("N0", CultureInfo.InvariantCulture));
            }
            // R624: the share AND the counts behind it. "50 %" out of four
            // events and "50 %" out of four thousand are different claims,
            // and the first version printed only the share.
            sb.Append(" \u00b7 coincident ")
              .Append(census.CoincidentSpikes.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" of ")
              .Append(census.TotalSpikes.ToString("N0", CultureInfo.InvariantCulture))
              .Append(" (")
              .Append((census.CoincidentShare * 100.0).ToString("0.0", CultureInfo.InvariantCulture))
              .Append("%, chance would give ")
              .Append(census.ExpectedCoincidencesByChance.ToString("0.####", CultureInfo.InvariantCulture))
              .Append(")");

            // THE VERDICT, and it must carry its own null hypothesis. A
            // coincidence rate means nothing until you know how many
            // coincidences luck alone would have produced in a capture this
            // long with this many spikes -- that number is computed above
            // from the capture itself. Two coincidences against an
            // expectation of 0.000001 is decisive even when the total is
            // four; a share alone could never have told you that.
            // The test is a COMPARISON, not a fixed ceiling. An earlier
            // draft asked for the chance expectation to be below 0.05 in
            // absolute terms; that answered "MIXED" for 3,800 coincidences
            // against an expectation of 1.6, which is overwhelming evidence.
            // What matters is how far observation runs ahead of luck.
            if (census.CoincidentSpikes >= 2
                && census.CoincidentSpikes > census.ExpectedCoincidencesByChance * 20.0
                && census.CoincidentShare >= 0.5)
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

            // R624 -- WITHDRAWN AS A VERDICT, kept as an observation.
            //
            // The first version announced "the bit packer/unpacker" when one
            // mod-32 bucket held four times its flat share. Two faults:
            //
            //  (1) STATISTICS. With four spikes in thirty-two buckets a
            //      two-item pile-up happens by luck about 18 % of the time --
            //      the birthday problem. It said "the bit packer" from
            //      evidence that was ordinary. A 32-bucket histogram cannot
            //      be read at all until it holds at least one expected count
            //      per bucket, so that is now the gate, and it is derived
            //      from the bucket count itself.
            //
            //  (2) MEANING. In this capture format one sample IS one 32-bit
            //      word and the lanes are bits INSIDE it, so a sample index
            //      modulo 32 has nothing to do with packing. The position
            //      only carries that meaning where the transport packs 32
            //      samples per word. So it is reported as what it is -- a
            //      position -- and the inference is left to someone who
            //      knows which format produced the data.
            double uniform = 1.0 / 32.0;
            double sigma = Math.Sqrt(census.TotalSpikes * uniform * (1.0 - uniform));
            double threeSigmaCount = census.TotalSpikes * uniform + 3.0 * sigma;
            if (census.TotalSpikes >= census.WordPositionHistogram.Length
                && census.WordPositionHistogram[census.TopWordPosition] > threeSigmaCount
                && census.TopWordPositionShare >= uniform * 4.0)
            {
                sb.Append(" \u00b7 and ")
                  .Append((census.TopWordPositionShare * 100.0)
                      .ToString("0.0", CultureInfo.InvariantCulture))
                  .Append("% start at word position ")
                  .Append(census.TopWordPosition.ToString(CultureInfo.InvariantCulture))
                  .Append(" (flat would be ")
                  .Append((uniform * 100.0).ToString("0.0", CultureInfo.InvariantCulture))
                  .Append("%, 3-sigma would be ")
                  .Append(threeSigmaCount.ToString("0.0", CultureInfo.InvariantCulture))
                  .Append(") -- if THIS capture came over the packed transport "
                        + "that points at the bit packer; if one sample is one word "
                        + "it is only a position and means nothing on its own");
            }
            return sb.ToString();
        }
    }
}
