using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Scaled signed accumulation for diagnostics. Finite terms may
    /// have an unrepresentable absolute sum; relative closure remains useful
    /// without replacing an overflowed physical quantity by a fake finite one.</summary>
    internal sealed class TransientBalanceSum
    {
        private double _scale;
        private double _sum;
        private double _correction;
        private double _absolute;
        internal long Count { get; private set; }
        internal double? Sum { get { return Represent(_sum); } }
        internal double? SumMagnitudes { get { return Represent(_absolute); } }
        internal double? RelativeResidual { get { return _absolute>0?Math.Clamp(Math.Abs(_sum)/_absolute,0,1):(double?)null; } }

        internal TransientBalanceSum() { }
        internal TransientBalanceSum(TransientBalanceSum source)
        {
            _scale=source._scale;
            _sum=source._sum;
            _correction=source._correction;
            _absolute=source._absolute;
            Count=source.Count;
        }

        internal void Add(double value)
        {
            if(!double.IsFinite(value)) throw new ArgumentException("Balance terms must be finite accepted observables.");
            Count++;
            double magnitude=Math.Abs(value);
            if(magnitude==0) return;
            if(magnitude>_scale)
            {
                double ratio=_scale/magnitude;
                _sum*=ratio;
                _correction*=ratio;
                _absolute*=ratio;
                _scale=magnitude;
            }
            double normalized=value/_scale;
            double corrected=normalized-_correction;
            double total=_sum+corrected;
            _correction=(total-_sum)-corrected;
            _sum=total;
            _absolute+=Math.Abs(normalized);
        }

        private double? Represent(double normalized)
        {
            double value=normalized*_scale;
            return double.IsFinite(value)?value:(double?)null;
        }
    }
}
