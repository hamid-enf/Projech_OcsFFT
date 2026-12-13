using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public enum ScopeSignalDirection { Rising, Falling }

    /// <summary>A complete low-to-high or high-to-low receiver excursion.
    /// Crossing times interpolate raw neighbouring samples only. Brackets are
    /// retained to disclose temporal resolution rather than imply exact edges.</summary>
    public sealed class ScopeSignalTransition
    {
        public ScopeSignalDirection Direction { get; }
        public double DepartureSeconds { get; }
        public double MiddleSeconds { get; }
        public double ArrivalSeconds { get; }
        public double DurationSeconds { get { return ArrivalSeconds-DepartureSeconds; } }
        public double MiddleBracketStartSeconds { get; }
        public double MiddleBracketEndSeconds { get; }
        public double MaximumCrossingBracketSeconds { get; }
        public int FirstSampleIndex { get; }
        public int LastSampleIndex { get; }
        public bool HasResolvedDuration { get { return DurationSeconds>=2*MaximumCrossingBracketSeconds; } }

        internal ScopeSignalTransition(ScopeSignalDirection direction,ScopeSignalCrossing departure,
            ScopeSignalCrossing middle,ScopeSignalCrossing arrival)
        {
            if(departure.Time>middle.Time||middle.Time>arrival.Time)
                throw new ArgumentException("Transition crossings must follow physical time order.");
            Direction=direction;
            DepartureSeconds=departure.Time;
            MiddleSeconds=middle.Time;
            ArrivalSeconds=arrival.Time;
            MiddleBracketStartSeconds=middle.BracketStart;
            MiddleBracketEndSeconds=middle.BracketEnd;
            MaximumCrossingBracketSeconds=Math.Max(departure.BracketDuration,Math.Max(middle.BracketDuration,arrival.BracketDuration));
            FirstSampleIndex=departure.RightIndex-1;
            LastSampleIndex=arrival.RightIndex;
        }
    }

    internal readonly struct ScopeSignalCrossing
    {
        internal double Time { get; }
        internal double BracketStart { get; }
        internal double BracketEnd { get; }
        internal int RightIndex { get; }
        internal double BracketDuration { get { return BracketEnd-BracketStart; } }
        internal ScopeSignalCrossing(double time,double bracketStart,double bracketEnd,int rightIndex)
        {
            Time=time;
            BracketStart=bracketStart;
            BracketEnd=bracketEnd;
            RightIndex=rightIndex;
        }
    }
}
