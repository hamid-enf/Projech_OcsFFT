using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>R656 (B26) — the LIN sync field, read as what it is.
    ///
    /// <para>LIN puts 0x55 in every frame header for exactly one reason:
    /// it is the only byte whose bit pattern alternates on every bit, so a
    /// slave that does not know the bus rate can measure it from the five
    /// falling edges the field puts on the wire. That is what "auto-baud"
    /// means in the LIN specification, and it is the mechanism the whole
    /// protocol is built around — a LIN slave is allowed to boot with no
    /// idea of the bus rate.</para>
    ///
    /// <para>Until this round the decoder demanded the operator type the
    /// baud, and then used that number to read the field whose purpose is
    /// to carry it. Two things went wrong, both measured on a 19200 bus
    /// read with the shipped default of 9600:</para>
    ///
    /// <list type="bullet">
    /// <item>the break gate is <c>11 * (rate / baud)</c> samples, so at a
    /// baud lower than the truth the real break is too SHORT to count and
    /// the decoder produces nothing at all — no row, no error, no warning,
    /// indistinguishable from an idle bus;</item>
    /// <item>at a baud higher than the truth the break is found and the
    /// bytes are sliced at the wrong rate, so the sync byte reads as
    /// something else and the decoder emits <c>"LIN sync byte is 0x66
    /// (expected 0x55)"</c> — blaming the bus for the operator's
    /// setting.</item>
    /// </list>
    ///
    /// <para>Across the six standard LIN rates, read at the default 9600:
    /// one decoded, four produced that false error row, and one produced
    /// silence.</para>
    ///
    /// <para>What this class does NOT do: it does not guess. It measures,
    /// or it says it could not and the caller falls back to the configured
    /// rate with the reason attached.</para></summary>
    public static class LinSyncBaud
    {
        /// <summary>The sync field's first and last falling edges are
        /// exactly eight bit times apart.
        ///
        /// <para>0x55 is sent LSB first as start(0) 1 0 1 0 1 0 1 0 stop(1),
        /// so the line falls at the start bit and again at data bits 1, 3,
        /// 5 and 7 — five falls, and the first to the last spans the start
        /// bit plus seven data bits = 8 bit times.</para></summary>
        public const int SyncFallSpanBits = 8;

        /// <summary>How many falling edges a valid sync field puts on the
        /// wire.</summary>
        public const int SyncFallCount = 5;

        /// <summary>The result of trying to read the rate off the wire.</summary>
        public sealed class Measurement
        {
            /// <summary>The measured rate, or 0 when the field could not be
            /// read. Never a guess: 0 means "ask someone else".</summary>
            public double BaudHz;

            /// <summary>Samples per bit at the capture rate, measured.</summary>
            public double SamplesPerBit;

            /// <summary>Sample index of the sync field's first falling edge
            /// (the start bit), or -1.</summary>
            public long SyncStart = -1;

            /// <summary>Empty when the measurement succeeded; otherwise the
            /// reason, in words that name what was looked for.</summary>
            public string Refusal = string.Empty;

            /// <summary>The spacing of the five falls, as a fraction of the
            /// mean. A clean field is near zero; a field this far from even
            /// is not a 0x55 and is refused rather than averaged.</summary>
            public double Jitter;

            /// <summary>The rate straight off the edges, before any snap.
            /// Kept so the row can show both numbers.</summary>
            public double RawBaudHz;

            /// <summary>Relative uncertainty of <see cref="RawBaudHz"/>.</summary>
            public double Uncertainty;

            /// <summary>True when a standard LIN rate lay inside the error
            /// bar and was adopted. The UI says so; it is never silent.</summary>
            public bool Snapped;

            public bool Ok { get { return BaudHz > 0.0; } }
        }

        /// <summary>A sync field is accepted only when its five falls are
        /// evenly spaced. 0x55 alternates every bit, so the four gaps are
        /// two bit times each; anything whose gaps disagree by more than
        /// this is some other byte that happens to have five falls, and
        /// averaging it would produce a confident wrong rate.</summary>
        public const double MaxJitter = 0.25;

        /// <summary>Measure the bus rate from the sync field that follows
        /// <paramref name="afterSample"/>.</summary>
        /// <param name="capture">The capture.</param>
        /// <param name="lane">The LIN line.</param>
        /// <param name="afterSample">Where to start looking — normally the
        /// end of the break's dominant run.</param>
        /// <param name="limit">Do not look past this sample (the segment
        /// end, so a measurement never spans a discontinuity).</param>
        public static Measurement Measure(LogicCapture capture, int lane,
            long afterSample, long limit)
        {
            var m = new Measurement();
            if (capture == null) throw new ArgumentNullException("capture");
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane",
                    "Lane must be 0.." + (capture.LaneCount - 1) + ", got " + lane + ".");
            }
            if (limit > capture.SampleCount) limit = capture.SampleCount;
            if (afterSample < 1) afterSample = 1;

            // The five falling edges of the sync field, in order. Nothing is
            // assumed about their spacing yet — that is the test below.
            var falls = new List<long>(SyncFallCount);
            for (long i = afterSample; i < limit && falls.Count < SyncFallCount; i++)
            {
                if (capture.Level(lane, (int)(i - 1)) == 1
                    && capture.Level(lane, (int)i) == 0)
                {
                    falls.Add(i);
                }
            }
            if (falls.Count < SyncFallCount)
            {
                m.Refusal = "the sync field needs " + SyncFallCount
                    + " falling edges and this header has " + falls.Count;
                return m;
            }

            double span = falls[SyncFallCount - 1] - falls[0];
            if (span <= 0.0)
            {
                m.Refusal = "the sync field's edges do not advance";
                return m;
            }

            // 0x55 alternates, so the four gaps are two bit times each. A
            // field whose gaps disagree is not a 0x55; refuse it instead of
            // averaging four different numbers into a confident wrong rate.
            double mean = span / (SyncFallCount - 1);
            double worst = 0.0;
            for (int k = 1; k < SyncFallCount; k++)
            {
                double gap = falls[k] - falls[k - 1];
                double off = Math.Abs(gap - mean) / mean;
                if (off > worst) worst = off;
            }
            m.Jitter = worst;
            if (worst > MaxJitter)
            {
                m.Refusal = "the five falls are not evenly spaced (worst gap is "
                    + (worst * 100.0).ToString("0.#", CultureInfo.InvariantCulture)
                    + "% off the mean), so this is not a 0x55 sync field";
                return m;
            }

            double samplesPerBit = span / SyncFallSpanBits;
            if (samplesPerBit < 2.0)
            {
                m.Refusal = "the measured cell is "
                    + samplesPerBit.ToString("0.##", CultureInfo.InvariantCulture)
                    + " samples, below the two the byte engine needs";
                return m;
            }
            m.SamplesPerBit = samplesPerBit;
            m.BaudHz = capture.SampleRateHz / samplesPerBit;
            m.SyncStart = falls[0];
            m.RawBaudHz = m.BaudHz;
            m.Uncertainty = RelativeUncertainty(span);

            // Snap ONLY when a standard rate lies inside the measurement's
            // own error bar. That is not a guess dressed as a measurement:
            // it is the statement "this measurement cannot tell 4799.0 from
            // 4800, and only one standard rate is in range". When nothing
            // is in range the raw number stands and Snapped stays false, so
            // a non-standard bus still reads correctly.
            double best = 0.0;
            double bestOff = double.MaxValue;
            foreach (int std in StandardRates)
            {
                double off = Math.Abs(m.BaudHz - std) / std;
                if (off <= m.Uncertainty && off < bestOff)
                {
                    bestOff = off;
                    best = std;
                }
            }
            if (best > 0.0)
            {
                m.BaudHz = best;
                m.SamplesPerBit = capture.SampleRateHz / best;
                m.Snapped = true;
                return m;
            }

            // R656 - a non-standard bus keeps its measured rate, taken at
            // the SAFE end of its own error bar.
            //
            // The sensitivity is one-directional: the byte engine resumes
            // its scan at floor(start + 10 cells), so a cell measured too
            // LONG puts that point past the next start edge and the rest
            // of the frame is lost, while a cell measured too SHORT simply
            // lands inside the stop bit and the edge is still found. The
            // estimate is therefore shaded down by half of the eighth-of-a-
            // sample quantisation it is already known to carry - well
            // inside the uncertainty reported above, and never outside it.
            //
            // Measured over eight non-standard rates (2000..17000 baud at
            // 2 MS/s): six of eight decoded without this, eight of eight
            // with it. Standard rates are unaffected - they snap first.
            // R677: THE GUARD MUST NOT CARRY THE ESTIMATE BACK OUT THROUGH
            // THE FLOOR IT ALREADY PASSED.
            //
            // The two-samples-per-bit gate above is checked on the RAW
            // measurement and then this line shades the estimate down by a
            // sixteenth of a sample. A measurement sitting just on the
            // floor -- exactly 2.0 -- therefore leaves here at 1.9375, and
            // every caller that re-checks the floor rejects it. At 1 MS/s
            // that is reported as "baud 516129 needs at least 2 samples per
            // bit (got 1.94)", which was the LIN half of the fuzz failure:
            // a refusal manufactured by the safety margin itself, naming a
            // rate the wire never carried.
            //
            // The shading stays -- it is measured, and it buys eight of
            // eight non-standard rates against six of eight without it --
            // but it is now CLAMPED at the floor. A guard is allowed to
            // make an estimate more conservative; it is not allowed to make
            // it invalid.
            double shaded = samplesPerBit - QuantisationGuardSamples;
            m.SamplesPerBit = shaded >= 2.0 ? shaded : 2.0;
            m.BaudHz = capture.SampleRateHz / m.SamplesPerBit;
            return m;
        }

        /// <summary>The rates the LIN specification lists, plus the 20 kbit/s
        /// ceiling it sets. Used only to SNAP a measurement that already
        /// contains the standard rate inside its own error bar — never to
        /// guess, and never silently (see <see cref="Measurement.Snapped"/>).</summary>
        public static readonly int[] StandardRates =
            new[] { 1200, 2400, 4800, 9600, 10400, 19200, 20000 };

        /// <summary>R656 — why a measurement needs an error bar at all.
        ///
        /// <para>The five falls land on whole samples, so the span is an
        /// integer and the cell it yields is quantised to one eighth of a
        /// sample. At 2 MS/s that is 0.03% on a 4800 baud bus — tiny, and
        /// still too much: the byte engine resumes its scan at
        /// floor(start + 10 cells), and a cell 0.02% too LONG puts that
        /// resume point one sample PAST the next start edge, which is then
        /// missed and the rest of the frame decodes as rubbish. Measured:
        /// three of six standard rates decoded from the raw measurement,
        /// six of six after snapping.</para>
        ///
        /// <para>The relative uncertainty of baud = fs / (span / 8) is
        /// 1/span, since the span carries about one sample of quantisation.
        /// Two of those is the interval used here.</para></summary>
        /// <summary>Half the cell's quantisation step (the span is an
        /// integer and the cell is span/8, so the step is 1/8 sample).
        /// Subtracted from a non-standard measurement because the failure
        /// it prevents has only one direction. See Measure.</summary>
        public const double QuantisationGuardSamples = 1.0 / 16.0;

        public static double RelativeUncertainty(double spanSamples)
        {
            if (!(spanSamples > 0.0)) return 1.0;
            return 2.0 / spanSamples;
        }

        /// <summary>The sentence the row carries when a measured rate and a
        /// configured one disagree. Never silent: the user typed a number
        /// and is told what the wire said instead.</summary>
        public const double ReportDifferenceAbove = 0.02;

        public static string CompareSentence(double measuredBaud, long configuredBaud)
        {
            if (measuredBaud <= 0.0 || configuredBaud <= 0) return string.Empty;
            double off = Math.Abs(measuredBaud - configuredBaud) / configuredBaud;
            if (off <= ReportDifferenceAbove) return string.Empty;
            return " \u00b7 measured "
                + measuredBaud.ToString("0", CultureInfo.InvariantCulture)
                + " baud from the sync field, not the configured "
                + configuredBaud.ToString(CultureInfo.InvariantCulture)
                + " (" + (off * 100.0).ToString("0", CultureInfo.InvariantCulture)
                + "% apart) - the wire wins";
        }
    }
}
