// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / SpiDecoder.cs
// ---------------------------------------------------------------------------
// Stage 6.4: the SPI protocol decoder over the 6.1 extension point — the
// last protocol decoder of phase 6. Four-wire, master-driven:
//   SCLK  — the clock (idle level = CPOL)
//   MOSI  — master out, slave in (optional)
//   MISO  — master in, slave out (optional; at least ONE of mosi/miso
//           must be mapped)
//   CS    — chip select (optional; active LOW or HIGH — the R104
//           cs-polarity option; without it bytes group continuously
//           from the first sampling edge)
//
//   CPOL 0/1   — clock idle level (leading edge = rising when CPOL=0,
//                falling when CPOL=1)
//   CPHA 0/1   — 0: bits sampled at LEADING edges; 1: at TRAILING edges
//   bit order  — msb (default) or lsb
//
// HONESTY RULES: a byte broken by CS going high is never invented (the
// partial group resets — R104: AT THE SAMPLE, clock or no clock); a
// capture that ends mid-byte keeps only the complete bytes; option/pin
// problems go to DecoderResult.Error before any decoding. R104: an
// idle-clock level that contradicts CPOL is a WARNING (the decode still
// runs) — never a silent garbage decode.
//
// All semantics were verified by the Python mirror (mirror64) BEFORE this
// file existed — all four modes, the phase-negative check, timings, texts
// and the CS-gating paths are mirror-exact.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>
    /// Serial-peripheral-bus decoder: SCLK required, MOSI/MISO optional
    /// (at least one), CS optional and active low.
    /// </summary>
    public sealed class SpiDecoder : IDecoder
    {
        /// <summary>Pin role of the clock line (required).</summary>
        public const string SclkPin = "sclk";
        /// <summary>Pin role of the master-out line (optional).</summary>
        public const string MosiPin = "mosi";
        /// <summary>Pin role of the master-in line (optional).</summary>
        public const string MisoPin = "miso";
        /// <summary>Pin role of the chip-select line (optional, active low).</summary>
        public const string CsPin = "cs";
        /// <summary>Option: clock idle level 0/1 (default "0").</summary>
        public const string CpolOption = "cpol";
        /// <summary>Option: sample on leading (0) or trailing (1) edge (default "0").</summary>
        public const string CphaOption = "cpha";
        /// <summary>Option: bit order msb/lsb (default "msb").</summary>
        public const string BitOrderOption = "bit-order";
        /// <summary>R104 (S17b-03, his V2 audit): the CS active level —
        /// "low" (the classic shape, default) or "high". Some boards
        /// gate their peripheral with an inverted buffer.</summary>
        public const string CsPolarityOption = "cs-polarity";
        /// <summary>R104 (S17b-03, his V2 audit): the word size in bits,
        /// 1..32 (default 8) — 12/16/24-bit sensors are the most common
        /// SPI peripheral class and used to be UNREADABLE.</summary>
        public const string BitsOption = "bits";
        /// <summary>Stable row tag for an observed sampling-clock/data transition
        /// in the same sample interval. Its ordering on the wire is unknown.</summary>
        public const string UncertaintyPrefix = "[uncertain:";
        public const string SamplingUncertaintyTag = "[uncertain: clock/data transition]";
        public const string AlignmentUncertaintyTag = "[uncertain: frame alignment]";
        /// <summary>Stable tag that keeps a non-eight-bit word visible without
        /// promoting it to a byte-pattern match.</summary>
        public const string NonByteWordPrefix = "[non-byte:";

        public string Name { get { return "SPI"; } }
        public string Description
        {
            get { return "Four-wire bus: SCLK + MOSI/MISO + CS (active low or high). CPOL/CPHA modes 0..3, MSB or LSB first, 1..32-bit words. Bits sampled at the mode's clock edges."; }
        }
        public DecoderPin[] Pins
        {
            get
            {
                return new[]
                {
                    new DecoderPin(SclkPin, true),
                    new DecoderPin(MosiPin, false),
                    new DecoderPin(MisoPin, false),
                    new DecoderPin(CsPin, false)
                };
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            return DecodeCore(capture, config, false);
        }

        /// <summary>Decode the same words and timing as <see cref="Decode"/>,
        /// but retain the newest observed bit guides within the per-lane cap.
        /// Intended for a bounded live display, not a complete capture export.
        /// A cap warning identifies omitted earlier guides; no edge is invented.</summary>
        public DecoderResult DecodeWithLatestBitGuides(LogicCapture capture, DecoderConfig config)
        {
            return DecodeCore(capture, config, true);
        }

        private DecoderResult DecodeCore(LogicCapture capture, DecoderConfig config, bool latestBitGuides)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R713 (v2 audit B/M-1): the window that asked for this decode
            // says which samples of the slice it will KEEP. Everything this
            // decoder counts is anchored to a sample and counted only if
            // that sample is owned, so the overlap two windows share is
            // counted once. The default owns everything.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? sclk = config.LaneOf(SclkPin);
            if (sclk == null)
            {
                result.Error = "SPI needs the '" + SclkPin + "' pin mapped to a lane.";
                return result;
            }
            int? mosi = config.LaneOf(MosiPin);
            int? miso = config.LaneOf(MisoPin);
            int? cs = config.LaneOf(CsPin);
            if (mosi == null && miso == null)
            {
                result.Error = "SPI needs at least one of '" + MosiPin + "' or '"
                    + MisoPin + "' mapped to a lane.";
                return result;
            }

            string laneError = CheckLane(capture, SclkPin, sclk.Value)
                ?? CheckLane(capture, MosiPin, mosi) ?? CheckLane(capture, MisoPin, miso)
                ?? CheckLane(capture, CsPin, cs);
            if (laneError != null)
            {
                result.Error = laneError;
                return result;
            }
            string clash = CheckDistinct(SclkPin, sclk, MosiPin, mosi)
                ?? CheckDistinct(SclkPin, sclk, MisoPin, miso)
                ?? CheckDistinct(SclkPin, sclk, CsPin, cs)
                ?? CheckDistinct(MosiPin, mosi, MisoPin, miso)
                ?? CheckDistinct(MosiPin, mosi, CsPin, cs)
                ?? CheckDistinct(MisoPin, miso, CsPin, cs);
            if (clash != null)
            {
                result.Error = clash;
                return result;
            }

            int cpol;
            if (!ParseZeroOne(config, CpolOption, out cpol))
            {
                result.Error = "SPI option '" + CpolOption + "' must be 0 or 1, got '"
                    + config.Option(CpolOption, "0").Trim() + "'.";
                return result;
            }
            int cpha;
            if (!ParseZeroOne(config, CphaOption, out cpha))
            {
                result.Error = "SPI option '" + CphaOption + "' must be 0 or 1, got '"
                    + config.Option(CphaOption, "0").Trim() + "'.";
                return result;
            }
            string bitOrder = config.Option(BitOrderOption, "msb").Trim();
            if (bitOrder != "msb" && bitOrder != "lsb")
            {
                result.Error = "SPI option '" + BitOrderOption + "' must be msb or lsb, got '"
                    + bitOrder + "'.";
                return result;
            }

            // R104 (S17b-03, his V2 audit): the CS polarity and the word
            // size are OPTIONS now — the hard-wired active-low/8-bit shape
            // could not even express a 16-bit sensor read.
            string csPolarity = config.Option(CsPolarityOption, "low").Trim();
            if (csPolarity != "low" && csPolarity != "high")
            {
                result.Error = "SPI option '" + CsPolarityOption + "' must be low or high, got '"
                    + csPolarity + "'.";
                return result;
            }
            int wordBits;
            string bitsText = config.Option(BitsOption, "8").Trim();
            if (!int.TryParse(bitsText, NumberStyles.Integer, CultureInfo.InvariantCulture,
                out wordBits) || wordBits < 1 || wordBits > 32)
            {
                result.Error = "SPI option '" + BitsOption
                    + "' must be a whole number 1..32, got '" + bitsText + "'.";
                return result;
            }
            int csActive = csPolarity == "high" ? 1 : 0;

            // R104 (S17b-03, his V2 audit): THE CPOL SILENCE — the idle
            // clock level was never compared with CPOL; a flipped CPOL
            // decoded garbage without a word. A WARNING, never an Error:
            // the decode still runs and the mismatch is NAMED. The check
            // fires only where the capture PROVABLY idles — CS
            // deselected at that end (no CS mapped: BOTH ends must
            // mismatch; a capture that starts or ends inside a burst
            // cannot prove idle and stays silent).
            int n = capture.SampleCount;
            if (n > 0)
            {
                int idleLevel = capture.Level(sclk.Value, 0);
                bool mismatch0 = (cs == null || capture.Level(cs.Value, 0) != csActive)
                    && idleLevel != cpol;
                bool mismatchEnd = (cs == null || capture.Level(cs.Value, n - 1) != csActive)
                    && capture.Level(sclk.Value, n - 1) != cpol;
                if ((cs != null && (mismatch0 || mismatchEnd))
                    || (cs == null && mismatch0 && mismatchEnd))
                {
                    // The start may match while only the END mismatches.
                    // Report the level and endpoint that actually triggered
                    // the warning, not the unrelated first sample.
                    int observed = mismatch0 ? idleLevel : capture.Level(sclk.Value, n - 1);
                    result.Warnings.Add("SCLK idles "
                        + (observed == 1 ? "high" : "low") + " while CPOL=" + cpol
                        + " — check CPOL=" + (1 - cpol)
                        + " (" + (mismatch0 ? "capture start" : "capture end")
                        + (cs != null ? ", CS deselected" : ", no CS") + ").");
                }
            }

            if (cs == null)
            {
                result.Warnings.Add("SPI without CS: word alignment assumes the first sampled clock "
                    + "belongs to the start of a word. Rows are marked uncertain and cannot be used as verified byte matches.");
            }
            else if (capture.Level(cs.Value, 0) == csActive)
            {
                result.Warnings.Add("SPI capture begins while CS is active: the initial word alignment "
                    + "is unknown. Rows stay uncertain until an observed deselect/reselect; capture the preceding idle and CS assertion to verify it.");
            }

            int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            // R713: a seam inside the guard overlap belongs to one window,
            // not to both. The walk below still RESPECTS every seam in the
            // slice -- only the reported count is ownership-filtered.
            long ownedSeams = 0;
            for (int si = 0; si < seams.Length; si++)
            {
                if (result.CountsSample(seams[si])) ownedSeams++;
            }
            if (ownedSeams > 0)
            {
                result.AddCountedWarning("SPI capture has ", ownedSeams,
                    " discontinuity boundary/boundaries. Partial words are discarded; "
                    + (cs != null
                        ? "if CS is active after a gap, decoding waits for CS to go idle before the next transaction. "
                        : "without CS, word alignment after a gap is unknown and later segments are skipped. ")
                    + "Times after gaps use retained-sample positions; missing duration is not known.");
            }

            double samplesPerClock = EstimateSamplesPerClock(capture, sclk.Value, cs, csActive, seams);
            if (samplesPerClock <= 0.0)
            {
                // R626: TRUE of this capture, and false of the recording it may
                // be a slice of. One 8-bit word already supplies seven periods,
                // so this fires on a window holding no traffic -- and a deep
                // decode splits a sparse capture into many such windows. The
                // finding is therefore retractable: if any sibling window DID
                // measure the clock, the capture has an estimate and this
                // sentence must not be shown as if it described the whole.
                result.AddRetractableWarning(EvidenceForGate(sclk.Value),
                    "SPI has no reliable observed clock-period estimate: too few complete periods. "
                    + "Phase-coherent sampling can hide transitions; unobserved edges and capture quality cannot be verified. "
                    + "Check the planned output rate and the LA rate independently.");
            }
            else if (samplesPerClock < 8.0)
            {
                result.NoteEvidence(EvidenceForGate(sclk.Value));
                // Estimate only from the shortest *observed* full period; a
                // missing/aliased edge, glitch, or actual device limit cannot
                // be recovered from this capture. Divide first so very large
                // finite sample rates are not needlessly overflowed.
                double rateTarget = (capture.SampleRateHz / samplesPerClock) * 8.0;
                // R627: samplesPerClock is the SHORTEST period this window saw.
                // Across merged windows the capture's shortest is the MINIMUM,
                // never the sum -- and rateTarget, being 8*Fs/period, moves the
                // other way, so it takes the MAXIMUM. The two stay consistent
                // because every window shares one SampleRateHz: max(8*Fs/p) is
                // exactly 8*Fs/min(p). The opening text is invariant, the rate
                // of the capture is invariant, and only the two measurements
                // vary -- so they are the only things carried as values.
                string head = "SPI sampling is sparse: the shortest observed SCLK period has about ";
                string middle = " samples per full clock; 8 or more are recommended for edge placement. "
                    + "Increase Logic Analyzer sample rate (the capture rate is "
                    + capture.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture)
                    + " S/s). ";
                string tail = "the target may exceed hardware limits and does not prove timing. "
                    + "A missing warning does not prove unobserved edges or physical timing are correct.";
                if (double.IsInfinity(rateTarget))
                {
                    result.AddMeasuredWarning(
                        new string[] { head, middle
                            + "The 8-samples/observed-clock target exceeds representable range. " + tail },
                        new double[] { samplesPerClock },
                        new MeasurementMerge[] { MeasurementMerge.Min },
                        new string[] { "0.##" });
                }
                else
                {
                    result.AddMeasuredWarning(
                        new string[] { head, middle + "For this observed clock, target at least ",
                            " S/s; " + tail },
                        new double[] { samplesPerClock, rateTarget },
                        new MeasurementMerge[] { MeasurementMerge.Min, MeasurementMerge.Max },
                        new string[] { "0.##", "R" });
                }
            }
            else
            {
                result.NoteEvidence(EvidenceForGate(sclk.Value));
            }

            if (mosi != null)
            {
                DecodeLane(capture, sclk.Value, mosi.Value, "spi-mosi", cs, csActive, cpol,
                    cpha, bitOrder == "msb", wordBits, seams, result, latestBitGuides);
            }
            if (miso != null)
            {
                DecodeLane(capture, sclk.Value, miso.Value, "spi-miso", cs, csActive, cpol,
                    cpha, bitOrder == "msb", wordBits, seams, result, latestBitGuides);
            }
            return result;
        }

        /// <summary>Find the shortest observed full SCLK period inside active
        /// CS windows over the whole capture. At least four periods are needed
        /// for a warning. An aliased or unseen edge can never be ruled out by
        /// this estimate.
        ///
        /// R717 (bench): "a glitch can conservatively trigger a warning" was
        /// written as if a false warning were the safe direction. It is not,
        /// and on real hardware it was the expensive direction. This estimate
        /// took the GLOBAL MINIMUM rise-to-rise period, so ONE spurious narrow
        /// spike anywhere in a multi-megasample capture set the answer for the
        /// whole capture -- and the firmware's own spike census reports exactly
        /// that population (runs of 1-3 samples, independent per lane, i.e.
        /// probing and ground return, not the capture path). Modelled on the
        /// reported bench traces, seven 1-sample spikes make a perfectly
        /// healthy 8-samples/clock capture measure 3, and a 20-samples/clock
        /// capture measure 9. Two consequences, both observed on the bench:
        /// the reported figure stops tracking the sample rate at all (the same
        /// "about 7 samples per full clock" appears at 2 MS/s and at 5 MS/s,
        /// which is impossible for one physical clock), and the advice derived
        /// from it -- 8 * Fs / period -- tells the user to RAISE the sample
        /// rate when the rate was never the problem. Raising it costs real
        /// accuracy once the capture pipeline saturates, so the false warning
        /// did not fail safe: it pointed at the one knob that makes the symptom
        /// worse.
        ///
        /// The fix is to ask for the shortest period that the capture actually
        /// SUPPORTS rather than the shortest it merely contains: the 5th
        /// percentile of the period population. A handful of spikes cannot move
        /// it, a genuinely fast burst (any real clock runs for many periods)
        /// still does, and the recovered value is exact on clean traces at 4, 8
        /// and 20 samples/clock. The histogram is bounded, so a deep capture
        /// cannot turn this into unbounded allocation.</summary>
        /// <summary>R626: names the measurement EstimateSamplesPerClock makes, so
        /// a window that failed to make it can have its complaint withdrawn by a
        /// window that succeeded.</summary>
        public const string ObservedClockPeriodEvidence = "spi.observed-clock-period";

        /// <summary>MIN-1 (LA audit, V2): the previous key was capture-wide, so
        /// one healthy gate could withdraw the "no reliable clock-period
        /// estimate" sentence for a DIFFERENT gate whose SCK never carried four
        /// complete periods — a false negative: the reader was told nothing was
        /// wrong. The key now names the clock line it measured; a window only
        /// withdraws the sentence for the line it actually measured. Per-instance
        /// keys would need instance identity inside the decoder, which it does
        /// not have; the SCK lane is the honest gate proxy (a multi-instance SPI
        /// on ONE clock line still shares the clock, which is the thing being
        /// measured).</summary>
        internal static string EvidenceForGate(int sckLane)
        {
            return ObservedClockPeriodEvidence + ":sck" + sckLane.ToString(CultureInfo.InvariantCulture);
        }

        private static double EstimateSamplesPerClock(LogicCapture capture, int sclk,
            int? cs, int csActive, int[] seams)
        {
            if (capture == null || capture.SampleCount < 4) return 0.0;
            // R717: a bounded period histogram, so the robust low-order
            // statistic costs the same on a 5,000,000-sample capture as on a
            // short one. Periods at or above the cap are already far past any
            // density the warning cares about and only need to be counted.
            int[] periodHistogram = new int[PeriodHistogramMax];
            int periodTotal = 0, overCap = 0;
            int periodCount = 0;
            int lastRise = -1;
            int previous = capture.Level(sclk, 0);
            int seamIndex = 0;
            for (int i = 1; i < capture.SampleCount; i++)
            {
                if (seamIndex < seams.Length && i == seams[seamIndex])
                {
                    seamIndex++;
                    lastRise = -1;
                    previous = capture.Level(sclk, i);
                    continue; // no observed edge or period crosses this boundary
                }
                if (cs != null && capture.Level(cs.Value, i) != csActive)
                {
                    lastRise = -1;
                    previous = capture.Level(sclk, i);
                    continue;
                }
                int level = capture.Level(sclk, i);
                if (previous == 0 && level == 1)
                {
                    if (lastRise >= 0)
                    {
                        int period = i - lastRise;
                        if (period > 0)
                        {
                            if (periodCount < 4) periodCount++;
                            if (period < PeriodHistogramMax) periodHistogram[period]++;
                            else overCap++;
                            periodTotal++;
                        }
                    }
                    lastRise = i;
                }
                previous = level;
            }
            // The four-period floor is unchanged: below it there is no
            // population to take a percentile of, and the caller already says
            // so in its own sentence.
            if (periodCount < 4) return 0.0;
            // The 5th percentile, counted from the short end. At the four-
            // period floor this is still the minimum, which keeps the old
            // behaviour exactly where the old behaviour was all there was.
            int rank = periodTotal / 20;
            int seen = 0;
            for (int period = 1; period < PeriodHistogramMax; period++)
            {
                seen += periodHistogram[period];
                if (seen > rank) return period;
            }
            // Everything at or past the cap: the clock is far slower than the
            // capture rate, which is the case this warning exists to NOT fire
            // on. Report the cap rather than a fabricated period.
            return overCap > 0 ? PeriodHistogramMax : 0.0;
        }

        /// <summary>R717: the period histogram's bound. 4096 samples per SCLK
        /// period is three orders of magnitude past the 8 the warning tests,
        /// so a period that lands here can only mean "amply sampled".</summary>
        private const int PeriodHistogramMax = 4096;

        private static string CheckLane(LogicCapture capture, string role, int? lane)
        {
            if (lane == null) return null;
            if (lane.Value < 0 || lane.Value >= capture.LaneCount)
            {
                return role + " lane " + lane.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
            }
            return null;
        }

        private static string CheckDistinct(string roleA, int? laneA, string roleB, int? laneB)
        {
            if (laneA == null || laneB == null || laneA.Value != laneB.Value) return null;
            return "SPI pins '" + roleA + "' and '" + roleB + "' must sit on two DIFFERENT lanes (both mapped to "
                + laneA.Value + ").";
        }

        private static bool ParseZeroOne(DecoderConfig config, string key, out int value)
        {
            string text = config.Option(key, "0").Trim();
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            {
                return false;
            }
            return value == 0 || value == 1;
        }

        private const int MaxBitCellAnnotationsPerLane = 8192;

        /// <summary>R667 (A-PC-10): the per-lane WORD budget, the cap this
        /// decoder did not have.
        ///
        /// THE DEFECT, and it is an inconsistency inside one file. The
        /// bit-cell chart guides are capped at MaxBitCellAnnotationsPerLane
        /// and the omission is declared in a counted warning - that policy
        /// is correct and has been here since R104. The DECODED WORDS have
        /// no cap at all. Every completed word appends one DecoderRow and
        /// one DecoderAnnotation, each carrying its own formatted string,
        /// for as long as the capture lasts.
        ///
        /// The row asks about a "long SPI chunk", and this is what a long
        /// chunk costs. A 12M-sample deep capture clocked at one eighth of
        /// the sample rate carries about 1.5 million 8-bit words per data
        /// lane; with MOSI and MISO both mapped that is three million row
        /// objects and three million annotation objects, each with a
        /// freshly formatted hex string, built synchronously inside the
        /// decode. Nothing refuses it, nothing warns, and nothing tells
        /// the user why the application stopped responding.
        ///
        /// THE POLICY IS THE ONE ALREADY IN THIS FILE: keep the FIRST
        /// budget-many words, count every one omitted, and say so in a
        /// counted warning. The words that are shown are exactly the words
        /// that would have been shown before - no re-framing, no sampling,
        /// no "every Nth word", because a decimated byte stream is not a
        /// byte stream. 65536 words is eight times the guide budget: large
        /// enough that no ordinary transaction reaches it, small enough
        /// that the worst case is bounded.</summary>
        private const int MaxDecodedWordsPerLane = 65536;

        private struct BitCell
        {
            public int Start, End, Index, Value;
            public bool Uncertain;
        }

        // The ordinary decoder retains the first guides as before. Live can
        // retain the latest guides with a bounded per-lane ring of value
        // records. String/annotation objects are built only for retained
        // cells, so long transactions do not allocate one object per dropped
        // cell. Both paths consume exactly the same observed boundaries.
        private sealed class BitCellCollector
        {
            private readonly DecoderResult _result;
            private readonly int _lane;
            private readonly double _sampleRate;
            private readonly bool _latest;
            private BitCell[] _ring;
            private int _count, _next;
            private long _omitted;

            public BitCellCollector(DecoderResult result, int lane, double sampleRate, bool latest)
            {
                _result = result;
                _lane = lane;
                _sampleRate = sampleRate;
                _latest = latest;
            }

            public void Add(int start, int end, int index, int value, bool uncertain)
            {
                if (end <= start) return;
                if (!_latest)
                {
                    // R713: the omission is a fact about THIS cell, so it is
                    // anchored where the cell starts -- the same sample the
                    // merge would use to decide who owns its guide.
                    if (_count >= MaxBitCellAnnotationsPerLane)
                    {
                        if (_result.CountsSample(start)) _omitted++;
                        return;
                    }
                    Emit(new BitCell { Start = start, End = end, Index = index, Value = value, Uncertain = uncertain });
                    _count++;
                    return;
                }
                if (_ring == null) _ring = new BitCell[MaxBitCellAnnotationsPerLane];
                _ring[_next] = new BitCell { Start = start, End = end, Index = index, Value = value, Uncertain = uncertain };
                _next = (_next + 1) % MaxBitCellAnnotationsPerLane;
                if (_count < MaxBitCellAnnotationsPerLane) _count++;
                else if (_result.CountsSample(start)) _omitted++;   // R713
            }

            private void Emit(BitCell cell)
            {
                string label = "b" + cell.Index.ToString(CultureInfo.InvariantCulture) + "="
                    + cell.Value.ToString(CultureInfo.InvariantCulture) + (cell.Uncertain ? " ?" : "");
                _result.BitAnnotations.Add(new DecoderAnnotation(cell.Start / _sampleRate,
                    cell.End / _sampleRate, _lane, label, 1));
            }

            public void Finish()
            {
                if (_latest && _count > 0)
                {
                    int first = _count == MaxBitCellAnnotationsPerLane ? _next : 0;
                    for (int i = 0; i < _count; i++) Emit(_ring[(first + i) % MaxBitCellAnnotationsPerLane]);
                }
                if (_omitted > 0)
                {
                    // The cap is a CONSTANT and must never be summed across
                    // merged windows, so it stays inside the invariant text;
                    // only _omitted is a count.
                    _result.AddCountedWarning(
                        "SPI D" + _lane.ToString(CultureInfo.InvariantCulture)
                        + ": bit-cell chart guides are capped at the " + (_latest ? "latest " : "first ")
                        + MaxBitCellAnnotationsPerLane.ToString(CultureInfo.InvariantCulture) + "; ",
                        _omitted,
                        (_latest ? " earlier" : " later") + " observed guide(s) omitted. Decoded words are unaffected.");
                }
            }
        }

        /// <summary>Decode one data lane (the mirror64 algorithm, R104-trued:
        /// deselection resets the partial AT THE SAMPLE, and the CS polarity
        /// and the word size ride the options).</summary>
        private static void DecodeLane(LogicCapture capture, int sclk, int lane, string kind,
            int? cs, int csActive, int cpol, int cpha, bool msbFirst, int wordBits,
            int[] seams, DecoderResult result, bool latestBitGuides)
        {
            double fs = capture.SampleRateHz;
            int n = capture.SampleCount;

            int bitCount = 0;
            int value = 0;
            int start = 0;
            int pendingBitStart = -1;
            int pendingBitIndex = 0;
            int pendingBitValue = 0;
            bool pendingBitUncertain = false;
            bool wordUncertain = false;
            bool wordAlignmentUncertain = false;
            bool alignmentUncertain = cs == null || (n > 0 && capture.Level(cs.Value, 0) == csActive);
            int samplingTransitions = 0;
            // R657 (B-3): bits that a mid-word deselection threw away. The
            // firmware's spi_feed emits this partial word with
            // ENF_DEC_FLAG_CS_BREAK; this engine drops it, which R104 fixed
            // as THE LAW and many rows depend on. The row contract is left
            // alone -- what is removed here is the SILENCE, so the same
            // capture cannot read as "nothing happened" on the PC and "a CS
            // break" on the board with nothing telling the user that the
            // two were asked the same question.
            int droppedPartialWords = 0;
            int droppedPartialBits = 0;
            int coincidentCsClock = 0;
            int coincidentDeselectClock = 0;
            int launchStart = -1;
            bool pendingBit = false;
            int omittedBitAnnotations = 0;
            var bitCells = new BitCellCollector(result, lane, fs, latestBitGuides);
            int seamIndex = 0;
            bool waitForCsIdle = false;
            // R621 (§25.4 item 3): how many gaps this capture resumed across
            // with no CS to re-frame on. Reported, never silent.
            int gapResumesWithoutCs = 0;
            // R621b: after a gap with no CS the BIT CELLS are still observed
            // fact, but the word phase is not. Words stop; the walk does not.
            bool wordsUnframed = false;
            int unframedWordsSuppressed = 0;
            // ---- R667 (A-PC-10): the long-chunk accounting -------------
            int wordsEmitted = 0;             // words actually published on this lane
            long wordsOverBudget = 0;         // words the per-lane budget refused
            long transactionWords = 0;        // words in the CS frame being walked
            long longestTransactionWords = 0; // the longest CS-framed chunk seen
            long transactionsSeen = 0;        // CS assertions that framed at least one word
            double? transactionStart = null;
            // R713: the SAMPLE a transaction started on. transactionStart is
            // seconds, for the row; ownership is decided in samples, and a
            // transaction is owned by the window that owns its FIRST sample
            // -- exactly the rule the row merge already uses.
            long transactionStartSample = -1;

            for (int i = 1; i < n; i++)
            {
                if (seamIndex < seams.Length && i == seams[seamIndex])
                {
                    seamIndex++;
                    // There is no observed edge across a gap, and neither a
                    // partial word nor a bit guide may carry over it. CS active
                    // after the gap cannot identify this word's first bit: wait
                    // for a real deselect/reselect. Without CS no such framing
                    // point exists, so do not invent a new byte alignment.
                    bitCount = 0;
                    value = 0;
                    wordUncertain = false;
                    wordAlignmentUncertain = false;
                    if (pendingBit && result.CountsSample(i)) omittedBitAnnotations++;   // R713
                    pendingBit = false;
                    pendingBitStart = -1;
                    launchStart = -1;
                    transactionStart = null; // never carry a CS identity over a gap
                    // Neither the count nor its owner may cross the seam.
                    // F-38: carries the lane and direction so the MOSI and
                    // MISO decodes of the same transaction do not collapse
                    // into one anonymous warning identity (the merge used to
                    // see two identical "SPI: N word(s)..." entries).
                    if (transactionWords > 0 && result.CountsSample(
                            transactionStartSample >= 0 ? transactionStartSample : i - 1))
                        result.AddCountedWarning("SPI D" + lane.ToString(CultureInfo.InvariantCulture)
                            + " (" + kind + "): ", transactionWords,
                            " word(s) in a CS transaction interrupted by a DMA gap; its full length is unknown.");
                    transactionWords = 0;
                    transactionStartSample = -1;
                    // R621 (§25.4 item 3) -- THE SEAM THAT ENDED THE DECODE.
                    //
                    // This used to set a latch, `unalignedWithoutCs`, that was
                    // NEVER cleared, and three lines below it `continue`d on
                    // every remaining sample. So on a capture with no CS
                    // mapped, the FIRST seam silently ended the decode for the
                    // entire rest of the record -- and seams are exactly what
                    // a fast capture is full of.
                    //
                    // The reasoning behind it was right and the remedy was
                    // too broad. Without CS there is no framing point, so the
                    // byte phase after a gap genuinely is unknown. But this
                    // decoder already has the vocabulary for that:
                    // alignmentUncertain, which (line ~453) is set for the
                    // WHOLE capture whenever cs == null and which no code path
                    // can clear while cs is null -- every clearing site is
                    // guarded by `cs != null`. So the words after a gap were
                    // always going to carry the uncertainty tag and the "?"
                    // suffix. Discarding them bought no extra honesty; it only
                    // threw away the data.
                    //
                    // Resume, stay uncertain, and say how many gaps it took.
                    if (cs == null)
                    {
                        // R621b -- CORRECTING R621. R621 let the walk resume
                        // AND emit words again, and his self-test caught it:
                        // "SPI without CS does not invent word alignment after
                        // a capture gap", 2 rows where 0 were owed. The test is
                        // right. An unknown number of bits is missing across a
                        // gap, so bit counting restarted at an arbitrary phase
                        // and produced BIT-ROTATED bytes -- wrong values that
                        // merely looked hedged because they carried a tag.
                        //
                        // But the original complaint stands too: the old latch
                        // skipped every remaining SAMPLE, so the whole
                        // post-seam segment vanished, bit guides included.
                        //
                        // The two are separable. A bit cell is an observed
                        // fact -- this lane was at this level at this clock
                        // edge -- and does not depend on word framing. The
                        // word phase is the only thing the gap destroyed.
                        // So: the walk continues and the bit guides keep
                        // being drawn; WORDS stop until a framing point
                        // exists, which without CS means not again.
                        if (result.CountsSample(i)) gapResumesWithoutCs++;   // R713
                        wordsUnframed = true;
                        alignmentUncertain = true;
                    }
                    else
                    {
                        waitForCsIdle = capture.Level(cs.Value, i) == csActive;
                        // The first post-gap sample itself may already show
                        // deselection. A later observed clean assertion can
                        // then establish a new frame without an extra idle sample.
                        if (!waitForCsIdle) alignmentUncertain = false;
                    }
                    continue;
                }

                // R104 (S17b-03, his V2 audit): THE CS-ABORT HOLE — the old
                // walk reset the partial only at a SAMPLING EDGE while CS
                // was deselected, so a deselection WITHOUT a clock (the
                // master aborts, the lines rest) kept the leftover bits of
                // the aborted transaction and they MIXED INTO the next one.
                // THE LAW: deselection resets the partial AT THE SAMPLE —
                // clock or no clock — and gates all sampling while it sits
                // inactive.
                bool rising = capture.Level(sclk, i - 1) == 0 && capture.Level(sclk, i) == 1;
                bool falling = capture.Level(sclk, i - 1) == 1 && capture.Level(sclk, i) == 0;
                bool leading = cpol == 0 ? rising : falling;
                bool trailing = cpol == 0 ? falling : rising;
                bool sampleEdge = cpha == 0 ? leading : trailing;
                bool launchEdge = cpha == 0 ? trailing : leading;
                // The only transaction identity is a CS assertion actually
                // observed within this contiguous segment. Initial active CS,
                // absent CS and post-gap active CS remain unidentified.
                bool asserted = cs != null && capture.Level(cs.Value, i - 1) != csActive
                    && capture.Level(cs.Value, i) == csActive;
                if (asserted) { transactionStart = i / fs; transactionStartSample = i; }
                // An assertion simultaneous with a clock has unknown order;
                // the frame identity does not make its data trustworthy.
                if (asserted && (rising || falling))
                {
                    alignmentUncertain = true;
                    coincidentCsClock++;
                }

                bool deselectWithClock = cs != null && capture.Level(cs.Value, i - 1) == csActive
                    && capture.Level(cs.Value, i) != csActive && (rising || falling);
                if (deselectWithClock) coincidentDeselectClock++;
                if (cs != null && capture.Level(cs.Value, i) != csActive)
                {
                    waitForCsIdle = false;
                    if (pendingBit)
                    {
                        // A clock launch edge simultaneous with deselection is
                        // still observed. CS by itself is not a clock-cell end.
                        if (launchEdge && pendingBitStart >= 0)
                            bitCells.Add(pendingBitStart, i, pendingBitIndex, pendingBitValue,
                                pendingBitUncertain || deselectWithClock);
                        else if (result.CountsSample(i)) omittedBitAnnotations++;   // R713
                        pendingBit = false;
                    }
                    launchStart = -1;
                    if (bitCount > 0 && result.CountsSample(i))   // R713
                    {
                        droppedPartialWords++;
                        droppedPartialBits += bitCount;
                    }
                    bitCount = 0;   // deselected: drop the partial
                    value = 0;
                    wordUncertain = false;
                    wordAlignmentUncertain = false;
                    alignmentUncertain = false; // a later assertion can establish a new frame
                    transactionStart = null;
                    // R667 (A-PC-10): the chunk ends HERE, at the
                    // deselection, which is the only place SPI says a
                    // transfer is over. Bank its length and start the
                    // next one empty.
                    // R713: banked only by the window that owns where it
                    // BEGAN. A transaction straddling the guard overlap is
                    // decoded whole by both windows and counted by one.
                    if (transactionWords > 0
                        && result.CountsSample(transactionStartSample >= 0 ? transactionStartSample : i))
                    {
                        transactionsSeen++;
                    }
                    transactionWords = 0;
                    transactionStartSample = -1;
                    continue;
                }
                if (waitForCsIdle) continue;

                // CPHA=0 cells use trailing clock edges; CPHA=1 cells use
                // leading clock edges. CS frames the transaction, but it can
                // assert arbitrarily early and is not a clock-cell boundary.
                // When a launch boundary was not observed, omit that guide
                // instead of extending it to CS or predicting it from a period.
                if (launchEdge)
                {
                    if (pendingBit)
                    {
                        if (pendingBitStart >= 0)
                            bitCells.Add(pendingBitStart, i, pendingBitIndex, pendingBitValue, pendingBitUncertain);
                        else if (result.CountsSample(i)) omittedBitAnnotations++;   // R713
                        pendingBit = false;
                    }
                    launchStart = i;
                }
                if (!sampleEdge) continue;

                int bit = capture.Level(lane, i);
                // Both transitions occurred somewhere between samples i-1
                // and i. Their physical order cannot be recovered from the
                // capture, even though the sampled level is retained.
                bool transitionAtSample = capture.Level(lane, i - 1) != bit;
                if (transitionAtSample && result.CountsSample(i)) samplingTransitions++;   // R713
                wordUncertain |= transitionAtSample;
                wordAlignmentUncertain |= alignmentUncertain;
                if (bitCount == 0) start = i;
                pendingBit = true;
                pendingBitStart = launchStart;
                pendingBitIndex = msbFirst ? wordBits - 1 - bitCount : bitCount;
                pendingBitValue = bit;
                pendingBitUncertain = transitionAtSample || alignmentUncertain;
                if (msbFirst)
                {
                    value = (value << 1) | bit;
                }
                else
                {
                    value |= bit << bitCount;
                }
                bitCount++;
                if (bitCount == wordBits)
                {
                    // R104 (S17b-03): the word renders at its OWN hex width
                    // (8 -> X2, 16 -> X4, 24 -> X6, 32 -> X8); the printable
                    // char suffix stays an 8-bit-word courtesy.
                    string hex = "0x" + value.ToString(
                        "X" + ((wordBits + 3) / 4).ToString(CultureInfo.InvariantCulture),
                        CultureInfo.InvariantCulture);
                    string text = hex;
                    if (wordBits == 8 && value >= 0x20 && value <= 0x7E)
                    {
                        text += " '" + (char)value + "'";
                    }
                    // R81 (S17a4-01): the row carries its OWN lane — MOSI and
                    // MISO bytes are simultaneous (same StartSeconds) and the
                    // adapter's time-keyed map collapsed both onto MOSI.
                    string widthTag = wordBits == 8 ? "" : " " + NonByteWordPrefix
                        + " " + wordBits.ToString(CultureInfo.InvariantCulture) + "-bit SPI word]";
                    text += widthTag;
                    if (wordUncertain) text += " " + SamplingUncertaintyTag;
                    if (wordAlignmentUncertain) text += " " + AlignmentUncertaintyTag;
                    // R621b: a word assembled from a phase the gap destroyed
                    // is not a hedged answer, it is a wrong one. Count it and
                    // say so; never show it as a byte.
                    // R713: a WORD's counts are anchored where the word
                    // starts -- the same sample DecodeWindow.Owns() uses for
                    // the row this word would have produced.
                    if (wordsUnframed)
                    {
                        if (result.CountsSample(start)) unframedWordsSuppressed++;
                    }
                    else if (wordsEmitted >= MaxDecodedWordsPerLane)
                    {
                        // R667 (A-PC-10): the budget is spent. Counted, not
                        // silently dropped and not sampled.
                        if (result.CountsSample(start)) wordsOverBudget++;
                    }
                    else
                    {
                        wordsEmitted++;
                        result.Rows.Add(new DecoderRow(start / fs, i / fs, kind, text,
                            lane, null, transactionStart));
                        result.Annotations.Add(new DecoderAnnotation(start / fs, i / fs, lane,
                            hex + widthTag + ((wordUncertain || wordAlignmentUncertain) ? " ?" : "")));
                    }
                    // R667 (A-PC-10): the TRANSACTION length, which nothing
                    // measured. A CS-framed chunk's word count is the one
                    // number that says whether a long transfer decoded
                    // whole, and it is free to keep: the walk already knows
                    // where every assertion and deselection is.
                    if (transactionStart.HasValue)
                    {
                        transactionWords++;
                        if (transactionWords > longestTransactionWords)
                            longestTransactionWords = transactionWords;
                    }
                    bitCount = 0;
                    value = 0;
                    wordUncertain = false;
                    wordAlignmentUncertain = false;
                }
            }
            // R713: the walk ended. A pending guide is anchored where its
            // cell began; a chunk the capture cut short is anchored where
            // the chunk began.
            if (pendingBit && result.CountsSample(pendingBitStart >= 0 ? pendingBitStart : n - 1))
            {
                omittedBitAnnotations++;
            }
            // R667 (A-PC-10): the last chunk has no deselection after it
            // when the capture simply ends mid-transfer. It still happened
            // and it still has a length.
            if (transactionWords > 0
                && result.CountsSample(transactionStartSample >= 0 ? transactionStartSample : n - 1))
            {
                transactionsSeen++;
            }

            // ---- R667 (A-PC-10): the long-chunk verdict ---------------
            if (wordsOverBudget > 0)
            {
                result.AddCountedWarning(
                    "SPI D" + lane.ToString(CultureInfo.InvariantCulture)
                    + ": decoded words are capped at the first "
                    + MaxDecodedWordsPerLane.ToString(CultureInfo.InvariantCulture)
                    + " on this lane; ",
                    wordsOverBudget,
                    " later observed word(s) were decoded but NOT listed. Nothing was "
                    + "sampled or re-framed -- the listed words are the capture's own "
                    + "first words, in order. Narrow the gate to list a later part of "
                    + "the transfer.");
            }
            if (transactionsSeen > 0 && longestTransactionWords > 0)
            {
                // Not a warning: a MEASUREMENT, which this decoder has
                // never reported. "The CS frame held N words" is the only
                // thing that distinguishes a long transfer that decoded
                // whole from one that fell apart halfway, and until now
                // the result carried no number at all for it.
                //
                // R627's law decides HOW it merges, and the two numbers
                // here merge differently, which is the whole reason that
                // law exists. The transaction COUNT adds across decode
                // windows -- each window sees its own transactions and
                // the capture held all of them. The LONGEST does not add:
                // a 200-word transfer sliced across two windows is still
                // one 200-word transfer, and summing the two halves would
                // invent a chunk nobody sent, while reporting whichever
                // slice spoke last would hide the long one. So the count
                // rides a counted warning and the extreme rides a
                // measured one with Max, each in the sentence it belongs
                // to. The word width is a constant and stays INSIDE the
                // invariant text.
                result.AddCountedWarning(
                    "SPI D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                    transactionsSeen,
                    " CS-framed transaction(s) observed. This counts words FRAMED BY "
                    + "AN OBSERVED CS ASSERTION only; words decoded outside an "
                    + "identified frame are not in it.");
                result.AddMeasuredWarning(
                    new string[]
                    {
                        "SPI D" + lane.ToString(CultureInfo.InvariantCulture)
                            + ": the longest CS-framed transaction carried ",
                        " word(s) of "
                            + wordBits.ToString(CultureInfo.InvariantCulture)
                            + " bits. A transaction split across decode windows is "
                            + "still ONE transaction, so this is the largest seen, "
                            + "never a total -- and a window that ends mid-transfer "
                            + "reports what it saw, which is a lower bound for that "
                            + "one."
                    },
                    new double[] { longestTransactionWords },
                    new MeasurementMerge[] { MeasurementMerge.Max },
                    new string[] { "0" });
            }
            if (gapResumesWithoutCs > 0)
            {
                result.AddCountedWarning(
                    new string[]
                    {
                        "SPI D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                        " capture gap(s) crossed with no CS mapped. An unknown number of bits "
                            + "is missing, so the byte phase after a gap cannot be recovered without a "
                            + "deselect/reselect: bit guides continue, but ",
                        " word(s) past the first gap are NOT shown rather than shown "
                            + "bit-rotated -- map CS to get framed words across gaps."
                    },
                    new long[] { gapResumesWithoutCs, unframedWordsSuppressed });
            }
            if (coincidentCsClock > 0)
            {
                result.Warnings.Add("SPI D" + lane.ToString(CultureInfo.InvariantCulture)
                    + ": CS assertion and SCLK changed in the same sample interval; order and frame alignment are unknown until CS is deselected.");
            }
            if (coincidentDeselectClock > 0)
            {
                result.Warnings.Add("SPI D" + lane.ToString(CultureInfo.InvariantCulture)
                    + ": CS deselection and SCLK changed in the same sample interval; physical edge order is unknown. "
                    + "A sampling edge there is omitted and any partial word may be incomplete; coincident ending guides are uncertain.");
            }
            if (droppedPartialWords > 0)
            {
                result.AddCountedWarning(
                    new string[] { "SPI D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                        " transaction(s) ended mid-word; ",
                        " sampled bit(s) were discarded and produce no row. "
                            + "The board's decoder reports these as a CS-break word, "
                            + "so the same capture yields a different row count "
                            + "depending on where it was decoded." },
                    new long[] { droppedPartialWords, droppedPartialBits });
            }
            if (samplingTransitions > 0)
            {
                result.AddCountedWarning(
                    "SPI D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                    samplingTransitions,
                    " sampling edge(s) share a sample interval with a data transition; "
                    + "physical edge order is unknown. Marked words/bits are uncertain; "
                    + "even unmarked data are not a guarantee of setup/hold or capture integrity.");
            }
            if (omittedBitAnnotations > 0)
            {
                result.AddCountedWarning(
                    "SPI D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                    omittedBitAnnotations,
                    " bit-cell guide(s) omitted because a start or end boundary was not observed; "
                    + "decoded words are unaffected.");
            }
            bitCells.Finish();
        }
    }
}
