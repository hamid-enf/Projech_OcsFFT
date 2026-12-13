using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>A retained voltage range over an entire physical interval.
    /// Neither the rectangle corners nor its centre are waveform samples.</summary>
    public sealed class ScopeHistoryBand
    {
        public int Channel { get; }
        public double StartAbsoluteSeconds { get; }
        public double EndAbsoluteSeconds { get; }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public long AcceptedIntervalCount { get; }
        public bool IsCoarsened { get { return AcceptedIntervalCount>1; } }

        internal ScopeHistoryBand(int channel,ScopeHistoryStatistics summary)
        {
            Channel=channel;
            StartAbsoluteSeconds=summary.StartSeconds;
            EndAbsoluteSeconds=summary.EndSeconds;
            MinimumVolts=summary.MinimumVolts;
            MaximumVolts=summary.MaximumVolts;
            AcceptedIntervalCount=summary.IntervalCount;
        }

        /// <summary>Clip in physical coordinates before subtracting large
        /// values or projecting. Outputs are normalized viewport coordinates,
        /// not invented sample times/values at a compressed bucket boundary.</summary>
        public bool TryProject(double startSeconds,double endSeconds,double lowerVolts,double upperVolts,
            out ScopeHistoryBandProjection projection)
        {
            projection=null;
            RequireRange(startSeconds,endSeconds,"physical time");
            RequireRange(lowerVolts,upperVolts,"voltage");
            if(EndAbsoluteSeconds<=startSeconds||StartAbsoluteSeconds>=endSeconds
                ||MaximumVolts<lowerVolts||MinimumVolts>upperVolts) return false;
            double left=Math.Max(startSeconds,StartAbsoluteSeconds);
            double right=Math.Min(endSeconds,EndAbsoluteSeconds);
            double low=Math.Max(lowerVolts,MinimumVolts);
            double high=Math.Min(upperVolts,MaximumVolts);
            projection=new ScopeHistoryBandProjection(
                Fraction(left,startSeconds,endSeconds),Fraction(right,startSeconds,endSeconds),
                Fraction(low,lowerVolts,upperVolts),Fraction(high,lowerVolts,upperVolts),
                left!=StartAbsoluteSeconds||right!=EndAbsoluteSeconds,
                low!=MinimumVolts||high!=MaximumVolts);
            return true;
        }

        internal static void RequireRange(double lower,double upper,string name)
        {
            if(!double.IsFinite(lower)||!double.IsFinite(upper)||upper<=lower)
                throw new ArgumentException("History band "+name+" range must be finite and increasing.");
        }

        internal static double Fraction(double value,double lower,double upper)
        {
            double span=upper-lower;
            // Opposite finite endpoints can have an infinite difference.
            // Scaling all three values preserves their relative geometry.
            double result=double.IsFinite(span)?(value-lower)/span
                :(value*.5-lower*.5)/(upper*.5-lower*.5);
            return Math.Clamp(result,0,1);
        }
    }

    public sealed class ScopeHistoryBandProjection
    {
        public double LeftFraction { get; }
        public double RightFraction { get; }
        public double LowerFraction { get; }
        public double UpperFraction { get; }
        public bool TimeClipped { get; }
        public bool VoltageClipped { get; }
        internal ScopeHistoryBandProjection(double left,double right,double lower,double upper,bool timeClipped,bool voltageClipped)
        {
            LeftFraction=left;
            RightFraction=right;
            LowerFraction=lower;
            UpperFraction=upper;
            TimeClipped=timeClipped;
            VoltageClipped=voltageClipped;
        }
    }

    /// <summary>Bounded shared geometry for 2D, equipment texture and export.
    /// Does not depend on a mutable display anchor or channel front-panel scale.</summary>
    public sealed class ScopeHistoryBands
    {
        public IReadOnlyList<ScopeHistoryBand> Bands { get; }
        public int Channel { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public string Meaning { get; }="Independent complete-bucket voltage range bands; not a reconstructed waveform, confidence interval, interpolation, ADC sample grid or guarantee about unsolved physical intersample behaviour.";

        public ScopeHistoryBands(ScopeHistoryWindow window,int channel)
        {
            if(window==null||!window.HasData||!window.Statistics.ContainsKey(channel))
                throw new ArgumentException("History bands need a retained receiver channel.");
            Channel=channel;
            StartSeconds=window.StartSeconds;
            EndSeconds=window.EndSeconds;
            MinimumVolts=window.Statistics[channel].MinimumVolts;
            MaximumVolts=window.Statistics[channel].MaximumVolts;
            var bands=new List<ScopeHistoryBand>(window.Buckets.Count);
            foreach(var bucket in window.Buckets) bands.Add(new ScopeHistoryBand(channel,bucket.Channels[channel]));
            Bands=bands.AsReadOnly();
        }
    }
}
