using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>
    /// Conservative time-in-voltage-band evidence. A compressed bucket crossing
    /// a limit cannot reveal dwell time: its full duration remains uncertain.
    /// An uncompressed linear interval can be integrated exactly. These are
    /// receiver-trajectory bounds, not proof of analogue intersample behaviour.
    /// </summary>
    public sealed class ScopeHistoryRangeOccupancy
    {
        public int Channel { get; }
        public double LowerVolts { get; }
        public double UpperVolts { get; }
        public double StartSeconds { get; }
        public double EndSeconds { get; }
        public double DurationSeconds { get { return EndSeconds-StartSeconds; } }
        public double MinimumInsideSeconds { get; }
        public double MaximumInsideSeconds { get; }
        public double MinimumBelowSeconds { get; }
        public double MaximumBelowSeconds { get; }
        public double MinimumAboveSeconds { get; }
        public double MaximumAboveSeconds { get; }
        public double UncertainInsideSeconds { get { return Math.Max(0,MaximumInsideSeconds-MinimumInsideSeconds); } }
        public double MinimumClippedSeconds { get; }
        public double MaximumClippedSeconds { get; }
        public bool HasClippedSamples { get; }
        public bool HasUnknownDwellTime { get { return MaximumClippedSeconds>MinimumClippedSeconds; } }
        public int AmbiguousBucketCount { get; }
        public double MinimumClippedFraction { get { return Math.Clamp(MinimumClippedSeconds/DurationSeconds,0,1); } }
        public double MaximumClippedFraction { get { return Math.Clamp(MaximumClippedSeconds/DurationSeconds,0,1); } }

        public ScopeHistoryRangeOccupancy(ScopeHistoryWindow window,int channel,double lowerVolts,double upperVolts)
        {
            if(window==null||!window.HasData) throw new ArgumentException("A nonempty retained window is required.");
            if(!window.Statistics.ContainsKey(channel)) throw new ArgumentException("The retained receiver channel does not exist.");
            if(!double.IsFinite(lowerVolts)||!double.IsFinite(upperVolts)||upperVolts<=lowerVolts)
                throw new ArgumentException("Voltage limits must be finite and strictly increasing.");
            Channel=channel;
            LowerVolts=lowerVolts;
            UpperVolts=upperVolts;
            StartSeconds=window.StartSeconds;
            EndSeconds=window.EndSeconds;
            double minimumInside=0;
            double maximumInside=0;
            double minimumBelow=0;
            double maximumBelow=0;
            double minimumAbove=0;
            double maximumAbove=0;
            int ambiguous=0;
            bool clipped=false;
            foreach(var bucket in window.Buckets)
            {
                var summary=bucket.Channels[channel];
                double duration=summary.DurationSeconds;
                bool below=summary.MinimumVolts<lowerVolts;
                bool above=summary.MaximumVolts>upperVolts;
                clipped|=below||above;
                if(summary.IntervalCount==1)
                {
                    double fractionBelow=FractionBelow(summary.FirstVolts,summary.LastVolts,lowerVolts);
                    double fractionAbove=FractionAbove(summary.FirstVolts,summary.LastVolts,upperVolts);
                    double belowTime=duration*fractionBelow;
                    double aboveTime=duration*fractionAbove;
                    double insideTime=Math.Max(0,duration-belowTime-aboveTime);
                    minimumBelow+=belowTime;
                    maximumBelow+=belowTime;
                    minimumAbove+=aboveTime;
                    maximumAbove+=aboveTime;
                    minimumInside+=insideTime;
                    maximumInside+=insideTime;
                }
                else if(summary.MaximumVolts<lowerVolts)
                {
                    minimumBelow+=duration;
                    maximumBelow+=duration;
                }
                else if(summary.MinimumVolts>upperVolts)
                {
                    minimumAbove+=duration;
                    maximumAbove+=duration;
                }
                else if(!below&&!above)
                {
                    minimumInside+=duration;
                    maximumInside+=duration;
                }
                else
                {
                    ambiguous++;
                    maximumInside+=duration;
                    if(below) maximumBelow+=duration;
                    if(above) maximumAbove+=duration;
                }
            }
            MinimumInsideSeconds=ClampDuration(minimumInside);
            MaximumInsideSeconds=ClampDuration(maximumInside);
            MinimumBelowSeconds=ClampDuration(minimumBelow);
            MaximumBelowSeconds=ClampDuration(maximumBelow);
            MinimumAboveSeconds=ClampDuration(minimumAbove);
            MaximumAboveSeconds=ClampDuration(maximumAbove);
            MinimumClippedSeconds=ClampDuration(DurationSeconds-MaximumInsideSeconds);
            MaximumClippedSeconds=ClampDuration(DurationSeconds-MinimumInsideSeconds);
            HasClippedSamples=clipped;
            AmbiguousBucketCount=ambiguous;
        }

        private double ClampDuration(double duration)
        {
            return Math.Clamp(duration,0,DurationSeconds);
        }

        private static double FractionBelow(double first,double last,double threshold)
        {
            double low=Math.Min(first,last);
            double high=Math.Max(first,last);
            if(high<threshold) return 1;
            if(low>=threshold) return 0;
            if(low==high) return low<threshold?1:0;
            return Fraction(low,high,threshold);
        }

        private static double FractionAbove(double first,double last,double threshold)
        {
            double low=Math.Min(first,last);
            double high=Math.Max(first,last);
            if(low>threshold) return 1;
            if(high<=threshold) return 0;
            if(low==high) return high>threshold?1:0;
            return Math.Clamp(1-Fraction(low,high,threshold),0,1);
        }

        private static double Fraction(double low,double high,double threshold)
        {
            // Scale before subtraction: finite opposite-sign voltages can
            // otherwise overflow even though their crossing fraction is finite.
            double scale=Math.Max(Math.Abs(low),Math.Max(Math.Abs(high),Math.Abs(threshold)));
            if(scale==0) return 0;
            double numerator=threshold/scale-low/scale;
            double denominator=high/scale-low/scale;
            return Math.Clamp(numerator/denominator,0,1);
        }
    }
}
