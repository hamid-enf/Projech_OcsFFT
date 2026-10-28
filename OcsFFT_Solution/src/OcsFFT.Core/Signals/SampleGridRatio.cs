using System;
using System.Numerics;

namespace Enf.OcsFFT.Core.Signals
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
