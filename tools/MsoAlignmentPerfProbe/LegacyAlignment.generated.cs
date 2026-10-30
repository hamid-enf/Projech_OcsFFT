// Frozen test-only MSO alignment and grid implementation from b04e4e0.
// It is a historical compatibility reference, not a hardware or WPF model.
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Signals;

namespace MsoAlignmentLegacy
{
    internal static class LegacyAlignment
    {
        private const int MaxAnalogChannels = MixedCapture.MaxAnalogChannels;
        private const int MaxLanes = MixedCapture.MaxLanes;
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
                SampleGridRatio.Cursor cursor = slowGrid.Begin();

                var alignedAnalog = new double[aCount][];
                for (int c = 0; c < aCount; c++) alignedAnalog[c] = new double[n];
                var alignedWords = new uint[n];

                for (int i = 0; i < n; i++)
                {
                    int aIdx, dIdx;
                    double frac, unused;
                    if (equalGrids)
                    {
                        aIdx = i;
                        dIdx = i;
                        frac = 0.0;
                    }
                    else if (analogIsFast)
                    {
                        aIdx = i;
                        frac = 0.0;
                        cursor.Next(false, out dIdx, out unused);
                    }
                    else
                    {
                        dIdx = i;
                        cursor.Next(true, out aIdx, out frac);
                    }
                    if (aIdx >= aMinLen - 1) { aIdx = aMinLen - 1; frac = 0.0; }
                    int aNext = aIdx + 1 < aMinLen ? aIdx + 1 : aIdx;
                    for (int c = 0; c < aCount; c++)
                    {
                        double v0 = analogChannels[c][aIdx];
                        double v1 = analogChannels[c][aNext];
                        double delta = v1 - v0;
                        // Finite opposite-sign endpoints can have an infinite
                        // difference. The convex form cannot overflow its sum.
                        alignedAnalog[c][i] = double.IsInfinity(delta)
                            ? v0 * (1.0 - frac) + v1 * frac
                            : v0 + delta * frac;
                    }

                    if (dIdx >= digitalWords.Length) dIdx = digitalWords.Length - 1;
                    alignedWords[i] = digitalWords[dIdx];
                }

                int lanes = Math.Max(1, Math.Min(MaxLanes, laneCount));
                note = "aligned MSO (" + aCount + " analog + " + lanes + " digital)";
                return new MixedCapture(alignedAnalog, alignedWords, commonFs, lanes);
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
                    int offset = analogChannels[c].Length - n;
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
                note = "analog capture + auto-threshold comparator lanes (digital LA idle)";
                return new MixedCapture(trimmedAnalog, compWords, analogSampleRateHz, aCount);
            }

            // Digital-only capture: synthesize 3.3 V logic monitor traces for D0/D1.
            int dn = Math.Min(maxSamples, digitalWords.Length);
            EnsureFiniteTimeSpan(digitalSampleRateHz, dn);
            int dOffset = digitalWords.Length - dn;
            var dSlice = new uint[dn];
            Array.Copy(digitalWords, dOffset, dSlice, 0, dn);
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
            note = "digital LA capture (analog scope tap idle — showing 3.3 V D0/D1 monitor)";
            return new MixedCapture(monAnalog, dSlice, digitalSampleRateHz, dLanes);
        }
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
    }
}

namespace MsoAlignmentLegacy
{
    /// <summary>
    /// Position on one source clock for an integer tick of a no-slower-rate
    /// reference clock. Rates mean their exact binary-double values; this
    /// does not establish a common physical origin or continuous capture.
    /// </summary>
    internal sealed class SampleGridRatio
    {
        private readonly BigInteger _numerator;
        private readonly BigInteger _denominator;
        private readonly ulong _smallNumerator;
        private readonly ulong _smallDenominator;
        private readonly bool _identity;
        private readonly bool _small;
        private readonly int _maxTicks;
        private readonly double _approximate;

        public SampleGridRatio(double sourceRate, double gridRate, int maxTicks)
        {
            if (double.IsNaN(sourceRate) || double.IsInfinity(sourceRate) || sourceRate <= 0.0
                || double.IsNaN(gridRate) || double.IsInfinity(gridRate) || gridRate <= 0.0
                || sourceRate > gridRate || maxTicks < 1)
                throw new ArgumentOutOfRangeException("sourceRate", "Clock rates must be positive, finite and ordered.");

            _identity = sourceRate == gridRate;
            _maxTicks = maxTicks;
            _approximate = sourceRate / gridRate;
            if (_identity)
            {
                _numerator = BigInteger.One;
                _denominator = BigInteger.One;
                return;
            }

            long sourceBits = BitConverter.DoubleToInt64Bits(sourceRate);
            long gridBits = BitConverter.DoubleToInt64Bits(gridRate);
            int sourceExponent = (int)((sourceBits >> 52) & 0x7ff);
            int gridExponent = (int)((gridBits >> 52) & 0x7ff);
            ulong sourceMantissa = (ulong)sourceBits & 0xfffffffffffffUL;
            ulong gridMantissa = (ulong)gridBits & 0xfffffffffffffUL;
            if (sourceExponent != 0) sourceMantissa |= 1UL << 52;
            if (gridExponent != 0) gridMantissa |= 1UL << 52;
            int sourcePower = sourceExponent == 0 ? -1074 : sourceExponent - 1075;
            int gridPower = gridExponent == 0 ? -1074 : gridExponent - 1075;

            BigInteger numerator = new BigInteger(sourceMantissa);
            BigInteger denominator = new BigInteger(gridMantissa);
            int shift = sourcePower - gridPower;
            if (shift > 0) numerator <<= shift;
            else if (shift < 0) denominator <<= -shift;
            BigInteger divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
            _numerator = numerator / divisor;
            _denominator = denominator / divisor;

            // Common hardware rates reduce to a 64-bit ratio. A sequential
            // cursor can step its remainder without multiplying by the tick.
            if (_denominator <= ulong.MaxValue && _numerator <= ulong.MaxValue)
            {
                _small = true;
                _smallNumerator = (ulong)_numerator;
                _smallDenominator = (ulong)_denominator;
            }
        }

        /// <summary>floor(sourceCount / ratio), capped before converting to int.</summary>
        public int AvailableTicks(int sourceCount, int cap)
        {
            if (sourceCount < 1 || cap < 1) throw new ArgumentOutOfRangeException("sourceCount");
            if (_identity) return Math.Min(sourceCount, cap);
            BigInteger span = (BigInteger)sourceCount * _denominator;
            if (span >= (BigInteger)cap * _numerator) return cap;
            return (int)(span / _numerator);
        }

        // Number of source samples needed to cover a reference-grid count,
        // rounded UP on the exact binary-double ratio and capped before an
        // int conversion. This is a relative sample-count calculation, not a
        // claim that the physical streams share an origin or are continuous.
        internal int CoveringSourceSamples(int gridCount, int cap, out bool capped)
        {
            if (gridCount < 1 || cap < 1) throw new ArgumentOutOfRangeException("gridCount");
            return BoundedCeiling((BigInteger)gridCount * _numerator, _denominator, cap, out capped);
        }

        // The inverse projection: reference-grid ticks required to cover a
        // count on this slower source clock.
        internal int CoveringGridTicks(int sourceCount, int cap, out bool capped)
        {
            if (sourceCount < 1 || cap < 1) throw new ArgumentOutOfRangeException("sourceCount");
            return BoundedCeiling((BigInteger)sourceCount * _denominator, _numerator, cap, out capped);
        }

        private static int BoundedCeiling(BigInteger numerator, BigInteger denominator, int cap, out bool capped)
        {
            BigInteger ceiling = (BigInteger)cap * denominator;
            capped = numerator > ceiling;
            if (numerator >= ceiling) return cap;
            // BigInteger avoids both floating intermediate overflow and a
            // one-sample round-down near an integer boundary.
            return (int)((numerator + denominator - BigInteger.One) / denominator);
        }

        /// <summary>Exact floor of tick * sourceRate / gridRate. Fraction is
        /// a rounded floating-point interpolation weight, not a new edge.</summary>
        public void Position(int tick, bool wantFraction, out int index, out double fraction)
        {
            if (tick < 0 || tick >= _maxTicks) throw new ArgumentOutOfRangeException("tick");
            if (_identity)
            {
                index = tick; fraction = 0.0; return;
            }
            if (_small && (ulong)tick <= ulong.MaxValue / _smallNumerator)
            {
                ulong product = (ulong)tick * _smallNumerator;
                index = (int)(product / _smallDenominator);
                fraction = wantFraction ? (double)(product % _smallDenominator) / _smallDenominator : 0.0;
                return;
            }

            double position = tick * _approximate;
            double floor = Math.Floor(position);
            double part = position - floor;
            // Two IEEE-754 roundings, including a possible subnormal ratio,
            // have an absolute error far below 1e-12 * (tick + 1). Outside
            // this deliberately generous bound the floor is unambiguous.
            double guard = ((double)tick + 1.0) * 1e-12;
            if (part > guard && 1.0 - part > guard)
            {
                index = (int)floor;
                fraction = wantFraction ? part : 0.0;
                return;
            }

            BigInteger remainder;
            BigInteger quotient = BigInteger.DivRem((BigInteger)tick * _numerator, _denominator, out remainder);
            index = (int)quotient;
            fraction = wantFraction ? FractionAsDouble(remainder, _denominator) : 0.0;
        }

        public Cursor Begin() { return new Cursor(this); }

        /// <summary>Exact incremental floor/remainder on common 64-bit
        /// clock ratios; larger ratios use Position's guarded fallback.</summary>
        internal sealed class Cursor
        {
            private readonly SampleGridRatio _grid;
            private int _tick, _index;
            private ulong _remainder;

            internal Cursor(SampleGridRatio grid) { _grid = grid; }

            public void Next(bool wantFraction, out int index, out double fraction)
            {
                if (_tick >= _grid._maxTicks) throw new ArgumentOutOfRangeException("tick");
                if (_grid._identity)
                {
                    index = _tick;
                    fraction = 0.0;
                }
                else if (_grid._small)
                {
                    index = _index;
                    fraction = wantFraction ? (double)_remainder / _grid._smallDenominator : 0.0;
                    // Adding the numerator directly could overflow UInt64.
                    ulong remaining = _grid._smallDenominator - _grid._smallNumerator;
                    if (_remainder >= remaining)
                    {
                        _remainder -= remaining;
                        _index++;
                    }
                    else _remainder += _grid._smallNumerator;
                }
                else _grid.Position(_tick, wantFraction, out index, out fraction);
                _tick++;
            }
        }

        private static int BitLength(BigInteger value)
        {
            byte[] bytes = value.ToByteArray();
            int last = bytes.Length - 1;
            while (last > 0 && bytes[last] == 0) last--;
            int bits = last * 8;
            byte top = bytes[last];
            while (top != 0) { bits++; top >>= 1; }
            return bits;
        }

        private static double FractionAsDouble(BigInteger numerator, BigInteger denominator)
        {
            if (numerator.IsZero) return 0.0;
            int numeratorShift = Math.Max(0, BitLength(numerator) - 53);
            int denominatorShift = Math.Max(0, BitLength(denominator) - 53);
            double a = (double)(numerator >> numeratorShift);
            double b = (double)(denominator >> denominatorShift);
            int exponent = numeratorShift - denominatorShift;
            // Split the scaling so a representable subnormal fraction is not
            // lost just because an intermediate power of two underflows.
            if (exponent < -2044) return 0.0;
            int first = Math.Max(exponent, -1022);
            return (a / b * Math.Pow(2.0, first)) * Math.Pow(2.0, exponent - first);
        }
    }
}
