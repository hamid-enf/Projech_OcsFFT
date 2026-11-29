// =====================================================================
// Enf.OcsFFT — Core / Signals / MixedCapture.cs
// ---------------------------------------------------------------------------
// R167 (Epoch 4.7, gap L6): the MIXED SIGNAL VIEW's data contract —
// analog scope channels + LA lanes on ONE timebase (what every MSO
// ships). Pinned by mirror_r167.py (19/19, written BEFORE this file).
//
// The architecture: MixedCapture is the ONE-CLOCK container — every
// analog row has EXACTLY the sample count of the words array (sample
// i of the analog channels and bit i of the lanes are the same
// instant; that length equality IS the single-timebase contract,
// enforced in the constructor, never truncated). The view renders
// both charts from the SAME window slice, so they can never drift.
//
//   * MixedCapture — fs > 0; words non-empty; at least ONE analog
//     channel and ONE lane (the MIXED capture — scope-only and
//     LA-only captures are not this class); analog <= 4, lanes 1..16
//     (the ChannelCatalog bench standard); every analog row length ==
//     words length (THE TIMEBASE CONTRACT).
//   * MixedDemo — the coherent demo: CH1 = 0.8*sin(2*pi*777*i/fs)
//     (777 Hz: the period never lands on a sample, so no engine-ulp
//     ambiguity at zero crossings), CH2 = 0.3*sin(2*pi*1554*i/fs)
//     (the second harmonic), D0/D1 = the comparators (>= 0 -> 1),
//     D2/D3 = a 2-bit CYCLE COUNTER derived from the SIGNAL (it
//     increments on every D0 rising edge — an event counter, the MSO
//     classic). The demo SHOWS the single timebase: the CH1 sign flip
//     and the D0 edge are the same sample index.
//   * MixedViewMath.Window(total, zoom, offset) — the shared view
//     window: zoom = the visible fraction (0,1], offset = the left
//     edge as a fraction of total CLAMPED to 1 - zoom; FLOOR
//     semantics everywhere (count = max(1, floor(zoom*total)) — a
//     tiny capture never yields count 0).
// =====================================================================

using System.Runtime.CompilerServices;
using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Analog channels + digital lanes on one sample clock —
    /// the mixed-signal capture.</summary>
    public sealed class MixedCapture
    {
        /// <summary>The bench standard (ChannelCatalog): 4 analog inputs.</summary>
        public const int MaxAnalogChannels = 4;
        /// <summary>The bench standard (ChannelCatalog): 16 digital lanes.</summary>
        public const int MaxLanes = 16;

        /// <summary>Analog channel rows (CH1..CHn). Never null; every
        /// row has exactly SampleCount samples.</summary>
        public readonly double[][] Analog;
        /// <summary>Bus words, one per sample step (bit k = lane k).</summary>
        public readonly uint[] Words;
        /// <summary>Sample rate in Hz (the ONE clock).</summary>
        public readonly double SampleRateHz;
        /// <summary>Active lane count (bit 0..LaneCount-1).</summary>
        public readonly int LaneCount;
        /// <summary>AlignStreams generated these analog rows from digital bits
        /// solely to satisfy the legacy container shape. False does not prove
        /// the source was physical or calibrated.</summary>
        public readonly bool AnalogMonitorIsDerived;
        /// <summary>AlignStreams generated these digital words by thresholding
        /// analog samples, not by observing a digital LA. False does not prove
        /// the source was physical or synchronized.</summary>
        public readonly bool DigitalComparatorIsDerived;

        /// <summary>R668 (MS-10): how the two domains' TIME ORIGINS relate.
        /// Never null. Equal lengths and one SampleRateHz field make the
        /// two rows the same SHAPE; they do not make sample i of the
        /// analog row and sample i of the digital row the same INSTANT.
        /// Only this object answers that, and its default answer is
        /// Unknown — which is the truth for every caller that has not
        /// been taught to state the relation.</summary>
        public readonly TimeAlignment Alignment;
        /// <summary>Positive when the array concatenates separately acquired
        /// bursts. A stride does not supply the missing inter-burst time.</summary>
        public readonly int SegmentLength;

        public MixedCapture(double[][] analog, uint[] words, double sampleRateHz, int laneCount)
            : this(analog, words, sampleRateHz, laneCount, false, false, null)
        {
        }

        /// <summary>R668 (MS-10): the same capture, with the caller's
        /// alignment claim attached. A caller that knows one trigger
        /// armed both domains says so here, and the cross-domain delay
        /// becomes a measurement; a caller that does not, does not.</summary>
        public MixedCapture(double[][] analog, uint[] words, double sampleRateHz, int laneCount,
            TimeAlignment alignment)
            : this(analog, words, sampleRateHz, laneCount, false, false, alignment)
        {
        }

        private MixedCapture(double[][] analog, uint[] words, double sampleRateHz, int laneCount,
            bool analogMonitorIsDerived, bool digitalComparatorIsDerived,
            TimeAlignment alignment, int segmentLength = 0)
        {
            if (analog == null || analog.Length == 0)
                throw new ArgumentException("A mixed capture needs at least one analog channel.");
            if (analog.Length > MaxAnalogChannels)
                throw new ArgumentException("A mixed capture holds at most " + MaxAnalogChannels + " analog channels (got " + analog.Length + ").");
            if (words == null || words.Length == 0)
                throw new ArgumentException("A mixed capture needs at least one sample.");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (laneCount < 1 || laneCount > MaxLanes)
                throw new ArgumentOutOfRangeException("laneCount", "Lane count must be 1.." + MaxLanes + ".");
            for (int ch = 0; ch < analog.Length; ch++)
            {
                if (analog[ch] == null || analog[ch].Length != words.Length)
                {
                    throw new ArgumentException("Channel " + (ch + 1) + " has "
                        + (analog[ch] == null ? "no" : analog[ch].Length.ToString()) + " samples but the capture holds "
                        + words.Length + " - the analog and digital domains share ONE clock (the timebase contract).");
                }
            }
            if (segmentLength < 0) throw new ArgumentOutOfRangeException("segmentLength");
            SegmentLength = segmentLength;
            Analog = analog;
            Words = words;
            SampleRateHz = sampleRateHz;
            LaneCount = laneCount;
            AnalogMonitorIsDerived = analogMonitorIsDerived;
            DigitalComparatorIsDerived = digitalComparatorIsDerived;
            // R668 (MS-10): a capture whose caller said nothing about the
            // two origins gets the honest claim, not a flattering one. A
            // DERIVED row is a special case worth naming: AlignStreams
            // manufactured it from the other domain, so the two rows are
            // the same observation twice and share an origin trivially —
            // but that origin is shared with ITSELF and proves nothing
            // about any physical second probe.
            Alignment = alignment != null ? alignment
                : TimeAlignment.Unknown(analogMonitorIsDerived || digitalComparatorIsDerived
                    ? "one domain was derived from the other; no second physical observation exists"
                    : "the caller supplied two rows and one rate, and stated no relation between their origins");
        }

        /// <summary>Preserve both domain provenance and derived-domain
        /// flags when the acquisition reports separately acquired bursts.</summary>
        public MixedCapture WithSegmentLength(int segmentLength)
        {
            return new MixedCapture(Analog, Words, SampleRateHz, LaneCount,
                AnalogMonitorIsDerived, DigitalComparatorIsDerived, Alignment, segmentLength);
        }

        public int SampleCount { get { return Words.Length; } }
        public int AnalogChannelCount { get { return Analog.Length; } }

        /// <summary>Level (0/1) of a lane at a sample.</summary>
        public int Level(int lane, int sample)
        {
            if (lane < 0 || lane >= LaneCount) throw new ArgumentOutOfRangeException("lane");
            if (sample < 0 || sample >= Words.Length) throw new ArgumentOutOfRangeException("sample");
            return (int)((Words[sample] >> lane) & 1u);
        }

        public sealed class MixedCaptureBuffers
        {
            private readonly double[][] _analog = new double[MaxAnalogChannels][];
            private uint[] _words;

            public double[] RentAnalog(int channel, int length)
            {
                if (channel < 0 || channel >= MaxAnalogChannels || length <= 0)
                    return new double[Math.Max(0, length)];
                double[] buf = _analog[channel];
                if (buf == null || buf.Length != length)
                {
                    buf = new double[length];
                    _analog[channel] = buf;
                }
                return buf;
            }

            public uint[] RentWords(int length)
            {
                if (length <= 0) return new uint[0];
                if (_words == null || _words.Length != length)
                    _words = new uint[length];
                return _words;
            }

            public void Clear()
            {
                for (int i = 0; i < _analog.Length; i++) _analog[i] = null;
                _words = null;
            }
        }

        /// <summary>R177: Align real analog channels (at analogSampleRateHz) and
        /// real packed digital words (at digitalSampleRateHz) onto a single shared
        /// timebase grid (up to maxSamples) using linear interpolation on analog
        /// volts and exact zero-order-hold (ZOH) on digital logic words.</summary>
        public static MixedCapture AlignStreams(
            double[][] analogChannels, double analogSampleRateHz,
            uint[] digitalWords, double digitalSampleRateHz, int laneCount,
            int maxSamples, out string note)
        {
            if (maxSamples < 16) maxSamples = 16;
            bool hasAnalog = analogChannels != null && analogChannels.Length > 0
                && analogChannels[0] != null && analogChannels[0].Length > 0;
            bool hasDigital = digitalWords != null && digitalWords.Length > 0;
            // A supplied stream with an invalid rate must not disappear and
            // be replaced by a synthetic monitor/comparator without warning.
            if (hasAnalog && (!IsFinite(analogSampleRateHz) || analogSampleRateHz <= 0.0))
                throw new ArgumentOutOfRangeException("analogSampleRateHz", "Analog sample rate must be positive and finite.");
            if (hasDigital && (!IsFinite(digitalSampleRateHz) || digitalSampleRateHz <= 0.0))
                throw new ArgumentOutOfRangeException("digitalSampleRateHz", "Digital sample rate must be positive and finite.");

            if (!hasAnalog && !hasDigital)
            {
                throw new InvalidOperationException("Neither analog nor digital samples are available to align.");
            }

            if (hasAnalog && hasDigital)
            {
                int aCount = Math.Min(MaxAnalogChannels, analogChannels.Length);
                int aMinLen = analogChannels[0].Length;
                for (int c = 1; c < aCount; c++)
                {
                    if (analogChannels[c] == null || analogChannels[c].Length == 0)
                    {
                        aCount = c;
                        break;
                    }
                    if (analogChannels[c].Length < aMinLen) aMinLen = analogChannels[c].Length;
                }
                double commonFs = Math.Max(analogSampleRateHz, digitalSampleRateHz);
                bool analogIsFast = analogSampleRateHz == commonFs;
                int fastLength = analogIsFast ? aMinLen : digitalWords.Length;
                int slowLength = analogIsFast ? digitalWords.Length : aMinLen;
                int cap = Math.Min(maxSamples, fastLength);
                var slowGrid = new SampleGridRatio(analogIsFast ? digitalSampleRateHz : analogSampleRateHz,
                    commonFs, cap);
                // Preserve the existing conservative floor-of-span policy,
                // but do not overflow a double duration or an int cast.
                int n = slowGrid.AvailableTicks(slowLength, cap);
                EnsureFiniteTimeSpan(commonFs, n);
                bool equalGrids = analogSampleRateHz == digitalSampleRateHz;
                var alignedAnalog = new double[aCount][];
                for (int c = 0; c < aCount; c++) alignedAnalog[c] = new double[n];
                var alignedWords = new uint[n];

                // Grid relationships are constant for the whole capture. Keep
                // the exact rational slow-grid cursor, but select the mapping
                // once instead of branching for every sample. In the equal
                // grid copy, n is bounded by digitalWords.Length above.
                if (equalGrids)
                {
                    Array.Copy(digitalWords, alignedWords, n);
                    ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);
                }
                else if (analogIsFast)
                {
                    SampleGridRatio.Cursor cursor = slowGrid.Begin();
                    for (int i = 0; i < n; i++)
                    {
                        int dIdx; double unused;
                        cursor.Next(false, out dIdx, out unused);
                        if (dIdx >= digitalWords.Length) dIdx = digitalWords.Length - 1;
                        alignedWords[i] = digitalWords[dIdx];
                    }
                    ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);
                }
                else
                {
                    SampleGridRatio.Cursor cursor = slowGrid.Begin();
                    if (aCount > 4)
                    {
                        // Preserve correctness if the supported channel limit grows.
                        ProjectSlowAnalogMany(analogChannels, alignedAnalog, digitalWords, alignedWords, aMinLen, n, cursor);
                    }
                    else
                    {
                        // The first four channels cover the current MSO maximum.
                        double[] a0 = analogChannels[0], o0 = alignedAnalog[0];
                        double[] a1 = aCount > 1 ? analogChannels[1] : null, o1 = aCount > 1 ? alignedAnalog[1] : null;
                        double[] a2 = aCount > 2 ? analogChannels[2] : null, o2 = aCount > 2 ? alignedAnalog[2] : null;
                        double[] a3 = aCount > 3 ? analogChannels[3] : null, o3 = aCount > 3 ? alignedAnalog[3] : null;
                        for (int i = 0; i < n; i++)
                        {
                            int aIdx; double frac;
                            cursor.Next(true, out aIdx, out frac);
                            if (aIdx >= aMinLen - 1) { aIdx = aMinLen - 1; frac = 0.0; }
                            int aNext = aIdx + 1 < aMinLen ? aIdx + 1 : aIdx;
                            o0[i] = InterpolateAnalog(a0[aIdx], a0[aNext], frac);
                            if (a1 != null) o1[i] = InterpolateAnalog(a1[aIdx], a1[aNext], frac);
                            if (a2 != null) o2[i] = InterpolateAnalog(a2[aIdx], a2[aNext], frac);
                            if (a3 != null) o3[i] = InterpolateAnalog(a3[aIdx], a3[aNext], frac);
                            alignedWords[i] = digitalWords[i];
                        }
                    }
                }

                int lanes = Math.Max(1, Math.Min(MaxLanes, laneCount));
                note = "aligned MSO (" + aCount + " analog + " + lanes + " digital)";
                // R668 (MS-10): THIS is where the lie used to be born.
                // Resampling an analog stream acquired at one rate and a
                // digital stream acquired at another onto a common index
                // grid makes them the same LENGTH. It does not make
                // index i of one the same instant as index i of the
                // other: that would require the two acquisitions to have
                // been armed by one trigger off one clock, which this
                // method is never told and cannot discover. The grid is
                // an interpolation, and an interpolation inherits the
                // provenance of its inputs — it does not improve it.
                return new MixedCapture(alignedAnalog, alignedWords, commonFs, lanes,
                    TimeAlignment.Unknown("two streams resampled onto one grid: "
                        + "a common grid is not a common trigger"));
            }

            if (hasAnalog)
            {
                int aCount = Math.Min(MaxAnalogChannels, analogChannels.Length);
                int aMinLen = analogChannels[0].Length;
                for (int c = 1; c < aCount; c++)
                {
                    if (analogChannels[c] == null || analogChannels[c].Length == 0) { aCount = c; break; }
                    if (analogChannels[c].Length < aMinLen) aMinLen = analogChannels[c].Length;
                }
                int n = Math.Min(maxSamples, aMinLen);
                EnsureFiniteTimeSpan(analogSampleRateHz, n);
                var trimmedAnalog = new double[aCount][];
                var mids = new double[aCount];
                for (int c = 0; c < aCount; c++)
                {
                    trimmedAnalog[c] = new double[n];
                    Array.Copy(analogChannels[c], analogChannels[c].Length - n, trimmedAnalog[c], 0, n);
                    double lo = trimmedAnalog[c][0];
                    double hi = trimmedAnalog[c][0];
                    for (int i = 1; i < n; i++)
                    {
                        double v = trimmedAnalog[c][i];
                        if (v < lo) lo = v;
                        if (v > hi) hi = v;
                    }
                    mids[c] = ComparatorMidpoint(lo, hi);
                }
                var compWords = new uint[n];
                for (int i = 0; i < n; i++)
                {
                    uint w = 0u;
                    for (int c = 0; c < aCount; c++)
                    {
                        if (trimmedAnalog[c][i] >= mids[c]) w |= (1u << c);
                    }
                    compWords[i] = w;
                }
                note = "analog capture (digital LA idle; auto-threshold comparator derived, not displayed as LA)";
                // The words were THRESHOLDED from these very samples, a
                // few lines above: same record, same index, no second
                // acquisition to go wrong.
                return new MixedCapture(trimmedAnalog, compWords, analogSampleRateHz, aCount, false, true,
                    TimeAlignment.SameAcquisition(analogSampleRateHz,
                        "derived comparator: the lane words were thresholded from "
                        + "these analog samples at the same index"));
            }

            // Digital-only capture: synthesize 3.3 V logic monitor traces for D0/D1.
            int dn = Math.Min(maxSamples, digitalWords.Length);
            EnsureFiniteTimeSpan(digitalSampleRateHz, dn);
            var dSlice = new uint[dn];
            Array.Copy(digitalWords, digitalWords.Length - dn, dSlice, 0, dn);
            int dLanes = Math.Max(1, Math.Min(MaxLanes, laneCount));
            int monCount = Math.Min(2, dLanes);
            var monAnalog = new double[monCount][];
            for (int c = 0; c < monCount; c++)
            {
                monAnalog[c] = new double[dn];
                for (int i = 0; i < dn; i++)
                {
                    monAnalog[c][i] = ((dSlice[i] >> c) & 1u) != 0 ? 3.3 : 0.0;
                }
            }
            note = "digital LA capture (analog scope tap idle; 3.3 V D0/D1 monitor derived, not displayed as CH)";
            // Mirror image of the comparator case: the analog monitor
            // traces were synthesized FROM these lane words.
            return new MixedCapture(monAnalog, dSlice, digitalSampleRateHz, dLanes, true, false,
                TimeAlignment.SameAcquisition(digitalSampleRateHz,
                    "derived monitor: the 3.3 V analog traces were synthesized "
                    + "from these lane words at the same index"));
        }

        public static MixedCapture AlignStreamsReusing(
            double[][] analogChannels, double analogSampleRateHz,
            uint[] digitalWords, double digitalSampleRateHz, int laneCount,
            int maxSamples, MixedCaptureBuffers reusable, out string note)
        {
            if (reusable == null)
                return AlignStreams(analogChannels, analogSampleRateHz,
                    digitalWords, digitalSampleRateHz, laneCount, maxSamples, out note);
            if (maxSamples < 16) maxSamples = 16;
            bool hasAnalog = analogChannels != null && analogChannels.Length > 0
                && analogChannels[0] != null && analogChannels[0].Length > 0;
            bool hasDigital = digitalWords != null && digitalWords.Length > 0;
            if (hasAnalog && (!IsFinite(analogSampleRateHz) || analogSampleRateHz <= 0.0))
                throw new ArgumentOutOfRangeException("analogSampleRateHz", "Analog sample rate must be positive and finite.");
            if (hasDigital && (!IsFinite(digitalSampleRateHz) || digitalSampleRateHz <= 0.0))
                throw new ArgumentOutOfRangeException("digitalSampleRateHz", "Digital sample rate must be positive and finite.");

            if (!hasAnalog && !hasDigital)
            {
                throw new InvalidOperationException("Neither analog nor digital samples are available to align.");
            }

            if (hasAnalog && hasDigital)
            {
                int aCount = Math.Min(MaxAnalogChannels, analogChannels.Length);
                int aMinLen = analogChannels[0].Length;
                for (int c = 1; c < aCount; c++)
                {
                    if (analogChannels[c] == null || analogChannels[c].Length == 0)
                    {
                        aCount = c;
                        break;
                    }
                    if (analogChannels[c].Length < aMinLen) aMinLen = analogChannels[c].Length;
                }
                double commonFs = Math.Max(analogSampleRateHz, digitalSampleRateHz);
                bool analogIsFast = analogSampleRateHz == commonFs;
                int fastLength = analogIsFast ? aMinLen : digitalWords.Length;
                int slowLength = analogIsFast ? digitalWords.Length : aMinLen;
                int cap = Math.Min(maxSamples, fastLength);
                var slowGrid = new SampleGridRatio(analogIsFast ? digitalSampleRateHz : analogSampleRateHz,
                    commonFs, cap);
                int n = slowGrid.AvailableTicks(slowLength, cap);
                EnsureFiniteTimeSpan(commonFs, n);
                bool equalGrids = analogSampleRateHz == digitalSampleRateHz;
                var alignedAnalog = new double[aCount][];
                for (int c = 0; c < aCount; c++)
                    alignedAnalog[c] = reusable.RentAnalog(c, n);
                var alignedWords = reusable.RentWords(n);

                if (equalGrids)
                {
                    Array.Copy(digitalWords, alignedWords, n);
                    ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);
                }
                else if (analogIsFast)
                {
                    SampleGridRatio.Cursor cursor = slowGrid.Begin();
                    for (int i = 0; i < n; i++)
                    {
                        int dIdx; double unused;
                        cursor.Next(false, out dIdx, out unused);
                        if (dIdx >= digitalWords.Length) dIdx = digitalWords.Length - 1;
                        alignedWords[i] = digitalWords[dIdx];
                    }
                    ProjectAnalogOnNativeGrid(analogChannels, alignedAnalog, aMinLen, n);
                }
                else
                {
                    SampleGridRatio.Cursor cursor = slowGrid.Begin();
                    if (aCount > 4)
                    {
                        ProjectSlowAnalogMany(analogChannels, alignedAnalog, digitalWords, alignedWords, aMinLen, n, cursor);
                    }
                    else
                    {
                        double[] a0 = analogChannels[0], o0 = alignedAnalog[0];
                        double[] a1 = aCount > 1 ? analogChannels[1] : null, o1 = aCount > 1 ? alignedAnalog[1] : null;
                        double[] a2 = aCount > 2 ? analogChannels[2] : null, o2 = aCount > 2 ? alignedAnalog[2] : null;
                        double[] a3 = aCount > 3 ? analogChannels[3] : null, o3 = aCount > 3 ? alignedAnalog[3] : null;
                        for (int i = 0; i < n; i++)
                        {
                            int aIdx; double frac;
                            cursor.Next(true, out aIdx, out frac);
                            if (aIdx >= aMinLen - 1) { aIdx = aMinLen - 1; frac = 0.0; }
                            int aNext = aIdx + 1 < aMinLen ? aIdx + 1 : aIdx;
                            o0[i] = InterpolateAnalog(a0[aIdx], a0[aNext], frac);
                            if (a1 != null) o1[i] = InterpolateAnalog(a1[aIdx], a1[aNext], frac);
                            if (a2 != null) o2[i] = InterpolateAnalog(a2[aIdx], a2[aNext], frac);
                            if (a3 != null) o3[i] = InterpolateAnalog(a3[aIdx], a3[aNext], frac);
                            alignedWords[i] = digitalWords[i];
                        }
                    }
                }

                int lanes = Math.Max(1, Math.Min(MaxLanes, laneCount));
                note = "aligned MSO (" + aCount + " analog + " + lanes + " digital)";
                return new MixedCapture(alignedAnalog, alignedWords, commonFs, lanes,
                    TimeAlignment.Unknown("two streams resampled onto one grid: "
                        + "a common grid is not a common trigger"));
            }

            if (hasAnalog)
            {
                int aCount = Math.Min(MaxAnalogChannels, analogChannels.Length);
                int aMinLen = analogChannels[0].Length;
                for (int c = 1; c < aCount; c++)
                {
                    if (analogChannels[c] == null || analogChannels[c].Length == 0) { aCount = c; break; }
                    if (analogChannels[c].Length < aMinLen) aMinLen = analogChannels[c].Length;
                }
                int n = Math.Min(maxSamples, aMinLen);
                EnsureFiniteTimeSpan(analogSampleRateHz, n);
                var trimmedAnalog = new double[aCount][];
                var mids = new double[aCount];
                for (int c = 0; c < aCount; c++)
                {
                    trimmedAnalog[c] = reusable.RentAnalog(c, n);
                    int offset = analogChannels[c].Length - n;
                    if (!object.ReferenceEquals(analogChannels[c], trimmedAnalog[c]) || offset != 0)
                        Array.Copy(analogChannels[c], offset, trimmedAnalog[c], 0, n);
                    double lo = trimmedAnalog[c][0];
                    double hi = trimmedAnalog[c][0];
                    for (int i = 1; i < n; i++)
                    {
                        double v = trimmedAnalog[c][i];
                        if (v < lo) lo = v;
                        if (v > hi) hi = v;
                    }
                    mids[c] = ComparatorMidpoint(lo, hi);
                }
                var compWords = reusable.RentWords(n);
                for (int i = 0; i < n; i++)
                {
                    uint w = 0u;
                    for (int c = 0; c < aCount; c++)
                    {
                        if (trimmedAnalog[c][i] >= mids[c]) w |= (1u << c);
                    }
                    compWords[i] = w;
                }
                note = "analog capture (digital LA idle; auto-threshold comparator derived, not displayed as LA)";
                return new MixedCapture(trimmedAnalog, compWords, analogSampleRateHz, aCount, false, true,
                    TimeAlignment.SameAcquisition(analogSampleRateHz,
                        "derived comparator: the lane words were thresholded from "
                        + "these analog samples at the same index"));
            }

            int dn = Math.Min(maxSamples, digitalWords.Length);
            EnsureFiniteTimeSpan(digitalSampleRateHz, dn);
            int dOffset = digitalWords.Length - dn;
            var dSlice = reusable.RentWords(dn);
            if (!object.ReferenceEquals(digitalWords, dSlice) || dOffset != 0)
                Array.Copy(digitalWords, dOffset, dSlice, 0, dn);
            int dLanes = Math.Max(1, Math.Min(MaxLanes, laneCount));
            int monCount = Math.Min(2, dLanes);
            var monAnalog = new double[monCount][];
            for (int c = 0; c < monCount; c++)
            {
                monAnalog[c] = reusable.RentAnalog(c, dn);
                for (int i = 0; i < dn; i++)
                {
                    monAnalog[c][i] = ((dSlice[i] >> c) & 1u) != 0 ? 3.3 : 0.0;
                }
            }
            note = "digital LA capture (analog scope tap idle; 3.3 V D0/D1 monitor derived, not displayed as CH)";
            return new MixedCapture(monAnalog, dSlice, digitalSampleRateHz, dLanes, true, false,
                TimeAlignment.SameAcquisition(digitalSampleRateHz,
                    "derived monitor: the 3.3 V analog traces were synthesized "
                    + "from these lane words at the same index"));
        }

        private static void ProjectSlowAnalogMany(double[][] source, double[][] destination,
            uint[] words, uint[] alignedWords, int minimumLength, int n, SampleGridRatio.Cursor cursor)
        {
            for (int i = 0; i < n; i++)
            {
                int index = 0; double fraction = 0.0;
                cursor.Next(true, out index, out fraction);
                if (index >= minimumLength - 1) { index = minimumLength - 1; fraction = 0.0; }
                int next = index + 1 < minimumLength ? index + 1 : index;
                for (int c = 0; c < destination.Length; c++)
                    destination[c][i] = InterpolateAnalog(source[c][index], source[c][next], fraction);
                alignedWords[i] = words[i];
            }
        }

        // Finite opposite-sign endpoints can overflow the difference.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static double InterpolateAnalog(double v0, double v1, double frac)
        {
            double delta = v1 - v0;
            return double.IsInfinity(delta)
                ? v0 * (1.0 - frac) + v1 * frac
                : v0 + delta * frac;
        }

        // Use the existing interpolation formula at fraction zero, not an
        // Array.Copy: signed zero and overflow at the next source sample can
        // otherwise change. Source rows must remain stable during alignment.
        private static void ProjectAnalogOnNativeGrid(double[][] source, double[][] destination, int minimumLength, int n)
        {
            for (int c = 0; c < destination.Length; c++)
            {
                double[] input = source[c], output = destination[c];
                for (int i = 0; i < n; i++)
                {
                    double v0 = input[i], v1 = input[i + 1 < minimumLength ? i + 1 : i];
                    output[i] = InterpolateAnalog(v0, v1, 0.0);
                }
            }
        }

        // Midpoint for the synthetic analog-only comparator. Keep the
        // original arithmetic for ordinary values; only split the sum when
        // it overflows. If rounding lands on a distinct lower endpoint,
        // use the upper one: no representable double lies between them.
        private static double ComparatorMidpoint(double lo, double hi)
        {
            double sum = lo + hi;
            double mid = double.IsInfinity(sum) ? lo * 0.5 + hi * 0.5 : 0.5 * sum;
            return lo < hi && mid == lo ? hi : mid;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void EnsureFiniteTimeSpan(double sampleRateHz, int sampleCount)
        {
            double span = (double)sampleCount / sampleRateHz;
            if (!IsFinite(span) || span <= 0.0)
                throw new System.IO.InvalidDataException("MSO time span cannot be represented at this sample rate; keep the original capture.");
        }

        private static double[] MsoVoltSamples(Enf.OcsFFT.Core.Capture.AnalogChannel channel)
        {
            double[] samples = channel.Samples;
            double scale = channel.ProbeScale; // validated positive and finite by the caller
            double[] volts = scale == 1.0 ? samples : new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                double raw = samples[i];
                if (!IsFinite(raw))
                    throw new System.IO.InvalidDataException("MSO cannot display non-finite analog samples; keep the original capture.");
                if (scale != 1.0)
                {
                    double value = raw * scale;
                    if (!IsFinite(value))
                        throw new System.IO.InvalidDataException("MSO probe scale overflows an analog sample; keep the original capture.");
                    if (raw != 0.0 && value == 0.0)
                        throw new System.IO.InvalidDataException("MSO probe scale causes analog sample underflow to zero; keep the original capture.");
                    volts[i] = value;
                }
            }
            return volts;
        }

        /// <summary>Build an aligned derived view from a stable unified capture.
        /// The file caller must first use LoadUnifiedForMixedCapture, which
        /// verifies payload checksum and selected descriptor types. Known
        /// integrity that this one-clock view cannot represent is refused for
        /// the entire capture, including groups not selected for display.
        /// Unreported loss and synchronization remain unverified.</summary>
        public static MixedCapture FromUnified(Enf.OcsFFT.Core.Capture.UnifiedCapture unified,
            int maxSamples, out string note)
        {
            if (unified == null) throw new ArgumentNullException("unified");
            Enf.OcsFFT.Core.Capture.DirectAnalysisIntegrity.RequireForMixedCapture(unified);
            int displayedAnalog = Math.Min(MaxAnalogChannels, unified.Analog.Count);
            for (int c = 1; c < displayedAnalog; c++)
            {
                if (unified.Analog[c].SampleRateHz != unified.Analog[0].SampleRateHz)
                    throw new NotSupportedException("MSO cannot align analog channels recorded at different sample rates; keep the original capture.");
            }
            if (unified.Digital.Count > 0 && unified.Digital[0].LaneCount > MaxLanes)
                throw new NotSupportedException("The first digital group has more lanes than this MSO view supports; keep the original capture.");
            // MSO labels and re-exports these channels as V. Reject any
            // other effective unit rather than silently relabelling it.
            for (int c = 0; c < displayedAnalog; c++)
            {
                if (!string.Equals(unified.Analog[c].Unit, "V", StringComparison.Ordinal))
                    throw new NotSupportedException("MSO supports analog unit V only; keep the original capture.");
            }
            double[][] analog = null;
            double analogFs = 0.0;
            if (displayedAnalog > 0)
            {
                analog = new double[displayedAnalog][];
                analogFs = unified.Analog[0].SampleRateHz;
                for (int c = 0; c < displayedAnalog; c++)
                {
                    // Check the entire selected source before any display crop.
                    // Apply ProbeScale even when it is merely close to 1.
                    analog[c] = MsoVoltSamples(unified.Analog[c]);
                }
            }

            uint[] words = null;
            double digitalFs = 0.0;
            int lanes = 1;
            if (unified.Digital != null && unified.Digital.Count > 0)
            {
                Enf.OcsFFT.Core.Capture.DigitalGroup g = unified.Digital[0];
                words = g.Words;
                digitalFs = g.SampleRateHz;
                lanes = g.LaneCount > 0 ? g.LaneCount : 13;
            }

            MixedCapture aligned = AlignStreams(analog, analogFs, words, digitalFs, lanes, maxSamples, out note);
            // The existing correlation report sums up to SampleCount squared
            // voltages. A half-sqrt bound leaves a factor-four margin for that
            // sum, and is intentionally conservative for every displayed row.
            double safeMagnitude = 0.5 * Math.Sqrt(double.MaxValue / aligned.SampleCount);
            for (int c = 0; c < aligned.AnalogChannelCount; c++)
            {
                for (int i = 0; i < aligned.Analog[c].Length; i++)
                {
                    double alignedValue = aligned.Analog[c][i];
                    if (!IsFinite(alignedValue))
                        throw new System.IO.InvalidDataException("MSO alignment produced a non-finite analog sample; keep the original capture.");
                    if (alignedValue > safeMagnitude || alignedValue < -safeMagnitude)
                        throw new System.IO.InvalidDataException("MSO analog magnitude is outside the safe RMS range; keep the original capture.");
                }
            }
            if (analog != null && (analog.Length > 1 || words != null))
                note += " [relative timing assumed; synchronization unverified]";
            if (string.Equals(unified.SourceType, "mso/aligned-view", StringComparison.Ordinal))
            {
                note += " [derived file; analog monitors or digital comparators may be synthetic]";
                object sourceLabel;
                if (unified.SourceParams != null && unified.SourceParams.TryGetValue("mso_view_source", out sourceLabel))
                {
                    string label = sourceLabel as string;
                    if (!string.IsNullOrWhiteSpace(label))
                    {
                        var safeLabel = new System.Text.StringBuilder();
                        foreach (char ch in label.Trim())
                        {
                            if (safeLabel.Length >= 160) { safeLabel.Append("..."); break; }
                            safeLabel.Append(char.IsControl(ch) ? ' ' : ch);
                        }
                        // A saved label is descriptive, not authentication or
                        // evidence that these samples came from hardware.
                        note += " [unverified source label: " + safeLabel + "]";
                    }
                }
            }
            note += " " + Enf.OcsFFT.Core.Capture.DirectAnalysisIntegrity.UnverifiedLabel;
            return aligned;
        }
    }

    /// <summary>The coherent mixed-signal demo — the analog channels and
    /// their derived lanes on one clock.</summary>
    public static class MixedDemo
    {
        /// <summary>777 Hz: the period never lands on a sample — no
        /// engine-ulp ambiguity at the zero crossings.</summary>
        public const double FundamentalHz = 777.0;
        public const double SecondHarmonicHz = 1554.0;
        public const double Amplitude1 = 0.8;
        public const double Amplitude2 = 0.3;

        /// <summary>Generate a depth-sample coherent demo @ fs: CH1/CH2
        /// sines, D0/D1 their comparators, D2/D3 the 2-bit cycle
        /// counter (every D0 rising edge increments it).</summary>
        public static MixedCapture Generate(double sampleRateHz, int depth)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (depth < 1)
                throw new ArgumentOutOfRangeException("depth");
            var ch1 = new double[depth];
            var ch2 = new double[depth];
            var words = new uint[depth];
            int cycle = 0;
            int previousD0 = -1;
            for (int i = 0; i < depth; i++)
            {
                ch1[i] = Amplitude1 * Math.Sin(2.0 * Math.PI * FundamentalHz * i / sampleRateHz);
                ch2[i] = Amplitude2 * Math.Sin(2.0 * Math.PI * SecondHarmonicHz * i / sampleRateHz);
                int d0 = ch1[i] >= 0 ? 1 : 0;
                int d1 = ch2[i] >= 0 ? 1 : 0;
                if (previousD0 >= 0 && d0 == 1 && previousD0 == 0)
                {
                    cycle++;   // the event counter: every D0 rising edge
                }
                previousD0 = d0;
                words[i] = (uint)(d0 | (d1 << 1) | ((cycle & 1) << 2) | (((cycle >> 1) & 1) << 3));
            }
            // R668 (MS-10): this is the one capture in the product whose
            // alignment is not a claim but a construction. words[i] was
            // computed FROM ch1[i] and ch2[i], at the same index, inside
            // the loop above. There is no acquisition, no front end and
            // no trigger to go wrong, so the relation is exact to the
            // grid — which is why the self-test may assert a near-zero
            // cross-domain delay here and nowhere else.
            return new MixedCapture(new double[][] { ch1, ch2 }, words, sampleRateHz, 4,
                TimeAlignment.SameAcquisition(sampleRateHz,
                    "synthetic demo: the digital words are computed from the "
                    + "analog samples at the same index, in one loop"));
        }
    }

    /// <summary>The shared-view window math (both charts render the SAME
    /// slice, so they can never drift apart).</summary>
    // Legacy viewport arithmetic retained for SelfTestCases' compatibility
    // vectors. The active MSO chart has its own native viewport geometry.
    public static class MixedViewMath
    {
        /// <summary>The visible window. zoom = the visible fraction
        /// (0,1]; offset = the left edge as a fraction of total,
        /// CLAMPED to 1 - zoom; floor semantics; count never 0.
        /// Returns i0 (the first sample) and count.</summary>
        public static void Window(int total, double zoom, double offset, out int i0, out int count)
        {
            if (total < 1) throw new ArgumentOutOfRangeException("total");
            if (double.IsNaN(zoom) || zoom <= 0 || zoom > 1)
                throw new ArgumentOutOfRangeException("zoom", "Zoom must be in (0, 1].");
            if (double.IsNaN(offset) || offset < 0)
                throw new ArgumentOutOfRangeException("offset", "Offset must be >= 0.");
            count = Math.Max(1, (int)(zoom * total));
            i0 = (int)(Math.Min(offset, 1.0 - zoom) * total);
        }
    }

    public sealed class MixedCorrelationReport
    {
        public double AnalogVpp;
        public double AnalogVrms;
        public double AnalogMidV;
        public double AnalogFreqHz;
        public double DigitalFreqHz;
        public double DigitalDutyPercent;
        public int DigitalEdgeCount;
        public int SelectedDigitalEdges;
        public int MatchedDelayCount;
        public double MeanDelaySec;
        public double MinDelaySec;
        public double MaxDelaySec;
        public double MeanAnalogAtEdgeV;
        public double MinAnalogAtEdgeV;
        public double MaxAnalogAtEdgeV;
        /// <summary>How many selected digital edges had an analog sample
        /// interval on an evidenced common time axis (may be less than
        /// SelectedDigitalEdges when a measured offset shifts out of view).</summary>
        public int StrobeVoltageCount;

        /// <summary>R668 (MS-10): the capture's own alignment claim,
        /// copied here so a report can be read without the capture.
        /// Never null.</summary>
        public TimeAlignment CaptureAlignment = TimeAlignment.Unknown("no capture was analysed");

        /// <summary>R668 (MS-10): true only when the three delay fields
        /// above are estimates on an evidenced common time axis. False
        /// means the three delay fields are NaN, not physical skew.</summary>
        public bool DelayIsMeasured;

        /// <summary>R668 (MS-10/MM-07): the 1-sigma floor under those
        /// delays. Includes at least half a digital sample interval
        /// for the midpoint estimate. A delay that does not exceed it is not
        /// distinguishable from zero. NaN when no delay may be reported
        /// at all.</summary>
        public double DelayFloorSeconds = double.NaN;

        /// <summary>Selected digital transition lies between two samples.
        /// The midpoint is an estimate, not an observed sub-sample timestamp.</summary>
        public double DigitalEdgeIntervalSeconds = double.NaN;

        /// <summary>R668 (MS-12): digital edges that found NO analog
        /// edge within half a period, or when no analog period exists.
        /// The denominator of the delay
        /// statistics: "mean delay over 12 pairs" means nothing until
        /// you know whether 12 of 12 or 12 of 400 edges paired.</summary>
        public int UnpairedDigitalEdges;

        /// <summary>R668 (MS-12): paired digital edges that LEAD their
        /// analog edge (a negative delay). Before this round the pairing
        /// could not express one, so this count was structurally always
        /// zero — and every one of these edges was being reported as a
        /// delay of nearly a full period instead.</summary>
        public int LeadingDigitalEdges;
    }

    /// <summary>R179: MSO depth-duration conversion + cross-domain analog/digital
    /// timing and strobe-sampled voltage analytics.</summary>
    public static class MixedCorrelationMath
    {
        public static int SamplesForDuration(double durationSeconds, double sampleRateHz, int minSamples, int maxSamples)
        {
            NumericGuard.PositiveFinite(durationSeconds, "durationSeconds");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            double raw = Math.Round(durationSeconds * sampleRateHz, MidpointRounding.AwayFromZero);
            if (raw < minSamples) return minSamples;
            if (raw > maxSamples) return maxSamples;
            return (int)raw;
        }

        /// <summary>Compute statistics on a caller-stable, single-clock capture.
        /// Non-finite or excessive analog samples leave analog and cross-domain
        /// results unknown; digital statistics remain independent. A positive
        /// capture.SegmentLength refuses all statistics because burst seams
        /// lack elapsed-time metadata. Physical synchronization is reported
        /// only via capture.Alignment. The caller must prevent changes to
        /// the input arrays during analysis.</summary>
        public static MixedCorrelationReport Analyze(MixedCapture capture, int analogChannel, int digitalLane, bool risingDigitalEdge)
        {
            var r = new MixedCorrelationReport
            {
                AnalogVpp = double.NaN,
                AnalogVrms = double.NaN,
                AnalogMidV = double.NaN,
                AnalogFreqHz = double.NaN,
                DigitalFreqHz = double.NaN,
                DigitalDutyPercent = double.NaN,
                MeanDelaySec = double.NaN,
                MinDelaySec = double.NaN,
                MaxDelaySec = double.NaN,
                MeanAnalogAtEdgeV = double.NaN,
                MinAnalogAtEdgeV = double.NaN,
                MaxAnalogAtEdgeV = double.NaN
            };
            if (capture != null && capture.SegmentLength > 0)
            {
                r.CaptureAlignment = TimeAlignment.Unknown("multi-burst seams have no elapsed-time metadata");
                return r; // No frequency, duty, voltage, or cross-burst edge estimate.
            }
            if (capture == null || capture.SampleCount < 2 || !(capture.SampleRateHz > 0)) return r;

            double fs = capture.SampleRateHz;
            r.CaptureAlignment = capture.Alignment;
            r.DigitalEdgeIntervalSeconds = 1.0 / fs;
            // Container placeholders are not observed samples from the missing
            // domain; do not report them as analog or digital measurements.
            double[] analog = (!capture.AnalogMonitorIsDerived && analogChannel >= 0 && analogChannel < capture.AnalogChannelCount)
                ? capture.Analog[analogChannel] : null;

            // The constructor accepts mutable arrays from multiple sources.
            // Check in the existing statistics pass: a NaN/Infinity or RMS
            // overflow risk must not be bridged as continuous analog data.
            // Digital-only statistics remain available.
            System.Collections.Generic.List<double> analogRisings = null;
            if (analog != null && analog.Length >= 2)
            {
                double vmin = analog[0], vmax = analog[0], sumSq = 0.0;
                double safeMagnitude = 0.5 * Math.Sqrt(double.MaxValue / analog.Length);
                for (int i = 0; i < analog.Length; i++)
                {
                    double v = analog[i];
                    if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > safeMagnitude)
                    {
                        analog = null;
                        break;
                    }
                    if (v < vmin) vmin = v;
                    if (v > vmax) vmax = v;
                    sumSq += v * v;
                }
                if (analog != null)
                {
                    r.AnalogVpp = vmax - vmin;
                    r.AnalogVrms = Math.Sqrt(sumSq / analog.Length);
                    r.AnalogMidV = 0.5 * (vmin + vmax);

                    if (r.AnalogVpp > 1e-9)
                    {
                        double hyst = 0.08 * r.AnalogVpp;
                        double armLow = r.AnalogMidV - hyst;
                        bool armed = analog[0] <= armLow;
                        analogRisings = new System.Collections.Generic.List<double>();
                        for (int i = 1; i < analog.Length; i++)
                        {
                            if (!armed && analog[i] <= armLow) armed = true;
                            else if (armed && analog[i - 1] < r.AnalogMidV && analog[i] >= r.AnalogMidV)
                            {
                                double dv = analog[i] - analog[i - 1];
                                double frac = dv > 1e-15 ? (r.AnalogMidV - analog[i - 1]) / dv : 0.0;
                                analogRisings.Add((i - 1 + Math.Max(0.0, Math.Min(1.0, frac))) / fs);
                                armed = false;
                            }
                        }
                        if (analogRisings.Count >= 2)
                        {
                            double span = analogRisings[analogRisings.Count - 1] - analogRisings[0];
                            if (span > 0) r.AnalogFreqHz = (analogRisings.Count - 1) / span;
                        }
                    }
                }
            }

            if (!capture.DigitalComparatorIsDerived && capture.Words != null && capture.Words.Length >= 2
                && digitalLane >= 0 && digitalLane < capture.LaneCount)
            {
                uint mask = 1u << digitalLane;
                uint[] words = capture.Words;
                int highs = (words[0] & mask) != 0 ? 1 : 0;
                var digEdgeTimes = new System.Collections.Generic.List<double>();
                var strobeVoltages = new System.Collections.Generic.List<double>();
                bool prev = (words[0] & mask) != 0;
                for (int i = 1; i < words.Length; i++)
                {
                    bool cur = (words[i] & mask) != 0;
                    if (cur) highs++;
                    if (cur != prev)
                    {
                        r.DigitalEdgeCount++;
                        if ((risingDigitalEdge && cur) || (!risingDigitalEdge && !cur))
                        {
                            // Logic only locates the transition in (i-1, i].
                            // Use the midpoint as an explicit estimate, never
                            // pretend analog amplitude reveals the digital instant.
                            digEdgeTimes.Add((i - 0.5) / fs);
                            // B's origin is OffsetSeconds after A's origin.
                            // A voltage at the digital edge requires a proved
                            // A/B relation and analog samples bracketing that
                            // instant; equal array lengths are not evidence.
                            if (analog != null && capture.Alignment.AbsoluteDelayIsMeasurable)
                            {
                                double atA = i - 0.5 + capture.Alignment.OffsetSeconds * fs;
                                if (atA >= 0.0 && atA <= analog.Length - 1.0)
                                {
                                    int lo = (int)atA;
                                    int hi = Math.Min(lo + 1, analog.Length - 1);
                                    double fraction = atA - lo;
                                    strobeVoltages.Add((1.0 - fraction) * analog[lo]
                                        + fraction * analog[hi]);
                                }
                            }
                        }
                        prev = cur;
                    }
                }
                r.SelectedDigitalEdges = digEdgeTimes.Count;
                r.DigitalDutyPercent = 100.0 * highs / words.Length;
                if (digEdgeTimes.Count >= 2)
                {
                    double span = digEdgeTimes[digEdgeTimes.Count - 1] - digEdgeTimes[0];
                    if (span > 0) r.DigitalFreqHz = (digEdgeTimes.Count - 1) / span;
                }
                r.StrobeVoltageCount = strobeVoltages.Count;
                if (strobeVoltages.Count > 0)
                {
                    double sMin = strobeVoltages[0], sMax = strobeVoltages[0], sSum = 0.0;
                    for (int i = 0; i < strobeVoltages.Count; i++)
                    {
                        double v = strobeVoltages[i];
                        if (v < sMin) sMin = v;
                        if (v > sMax) sMax = v;
                        sSum += v;
                    }
                    r.MeanAnalogAtEdgeV = sSum / strobeVoltages.Count;
                    r.MinAnalogAtEdgeV = sMin;
                    r.MaxAnalogAtEdgeV = sMax;
                }
                if (analogRisings == null)
                    r.UnpairedDigitalEdges = digEdgeTimes.Count;
                if (analogRisings != null && digEdgeTimes.Count > 0)
                {
                    // R668 (MS-12): THE PAIRING COULD NOT EXPRESS A
                    // NEGATIVE DELAY.
                    //
                    // The old loop walked to the last analog rise AT OR
                    // BEFORE the digital edge and reported td - analog,
                    // which is non-negative by construction. Two things
                    // followed, both wrong, and both silent:
                    //
                    //  * a digital edge that LEADS its analog edge — the
                    //    ordinary case when the lane is the strobe and
                    //    the analog is the response — was paired with
                    //    the PREVIOUS period's rise. A 1 us lead on a
                    //    1 kHz pair was reported as +999 us: three
                    //    orders of magnitude, and the wrong sign;
                    //  * a digital edge before the FIRST analog rise
                    //    matched nothing and vanished from the
                    //    denominator without being counted anywhere.
                    //
                    // Pair to the nearest AVAILABLE analog rise on either
                    // side and keep the sign. One analog rise is consumed
                    // at most once, even when digital edges are denser. The acceptance
                    // window becomes HALF a period, which is not a
                    // tightening: beyond +-T/2 the other edge is nearer
                    // by definition, so every pair the old window took
                    // at more than T/2 is a pair this one takes with the
                    // opposite sign and a smaller magnitude.
                    // A period needs at least two analog rises. With one
                    // rise, no finite pairing window can be justified.
                    if (!(r.AnalogFreqHz > 0.0) || double.IsInfinity(r.AnalogFreqHz))
                    {
                        r.UnpairedDigitalEdges = digEdgeTimes.Count;
                    }
                    else
                    {
                        double maxPairWindow = 0.5 / r.AnalogFreqHz;
                        var analogEdgeUsed = new bool[analogRisings.Count];
                        int ai = 0;
                        double dMin = double.PositiveInfinity, dMax = double.NegativeInfinity, dSum = 0.0;
                        int dCount = 0, unpaired = 0, leading = 0;
                        for (int di = 0; di < digEdgeTimes.Count; di++)
                        {
                            // Convert the digital clock's local time into A's
                            // frame before searching. Unknown offsets remain
                            // grid arithmetic only and are withheld below.
                            double td = digEdgeTimes[di] + (capture.Alignment.AbsoluteDelayIsMeasurable
                                ? capture.Alignment.OffsetSeconds : 0.0);
                            while (ai + 1 < analogRisings.Count && analogRisings[ai + 1] <= td) ai++;
                            // Two candidates: the rise at or before td (when
                            // there is one) and the next rise after it. The
                            // nearest UNCLAIMED rise in ABSOLUTE time wins;
                            // ties keep the earlier analog edge, so a digital edge exactly
                            // between two rises reports the positive delay
                            // and the convention stays stable.
                            double dt = double.NaN;
                            int candidateIdx = -1;
                            bool haveBefore = analogRisings[ai] <= td;
                            double dBefore = haveBefore ? td - analogRisings[ai] : double.NaN;
                            int nextIdx = haveBefore ? ai + 1 : ai;
                            bool haveAfter = nextIdx < analogRisings.Count;
                            double dAfter = haveAfter ? td - analogRisings[nextIdx] : double.NaN;   // negative
                            if (haveBefore && !analogEdgeUsed[ai]
                                && (!haveAfter || analogEdgeUsed[nextIdx] || dBefore <= -dAfter))
                            { dt = dBefore; candidateIdx = ai; }
                            else if (haveAfter && !analogEdgeUsed[nextIdx])
                            { dt = dAfter; candidateIdx = nextIdx; }
                            else if (haveBefore && !analogEdgeUsed[ai])
                            { dt = dBefore; candidateIdx = ai; }
                            if (candidateIdx >= 0 && Math.Abs(dt) <= maxPairWindow)
                            {
                                analogEdgeUsed[candidateIdx] = true;
                                if (dt < dMin) dMin = dt;
                                if (dt > dMax) dMax = dt;
                                dSum += dt;
                                dCount++;
                                if (dt < 0.0) leading++;
                            }
                            else unpaired++;
                        }
                        r.UnpairedDigitalEdges = unpaired;
                        r.LeadingDigitalEdges = leading;
                        if (dCount > 0)
                        {
                            r.MatchedDelayCount = dCount;
                            r.MeanDelaySec = dSum / dCount;
                            r.MinDelaySec = dMin;
                            r.MaxDelaySec = dMax;
                        }
                    }
                }
            }
            // No physical delay leaves this method without an alignment
            // verdict. Unmeasurable index distances stay NaN (and UI and
            // probe both exercise that contract).
            r.DelayIsMeasured = capture.Alignment.AbsoluteDelayIsMeasurable
                && r.MatchedDelayCount > 0;
            r.DelayFloorSeconds = r.DelayIsMeasured
                ? Math.Max(capture.Alignment.UncertaintySeconds, 0.5 / fs) : double.NaN;
            // Raw grid differences are not physical delays without a
            // measured origin. Do not leak them through metrology fields.
            if (!r.DelayIsMeasured)
                r.MeanDelaySec = r.MinDelaySec = r.MaxDelaySec = double.NaN;
            return r;
        }
    }
}
