using System;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class ScopeTriggerCrossing
    {
        public double Seconds { get; }
        public double BracketStartSeconds { get; }
        public double BracketEndSeconds { get; }
        public double BracketDurationSeconds { get { return BracketEndSeconds-BracketStartSeconds; } }
        public double LevelVolts { get; }
        public ScopeTriggerSlope Slope { get; }
        public int RightSampleIndex { get; }
        public double RequiredWindowStartSeconds { get; }
        public double RequiredWindowEndSeconds { get; }

        internal ScopeTriggerCrossing(double seconds,double bracketStart,double bracketEnd,double level,ScopeTriggerSlope slope,
            int rightIndex,double windowStart,double windowEnd)
        {
            Seconds=seconds;
            BracketStartSeconds=bracketStart;
            BracketEndSeconds=bracketEnd;
            LevelVolts=level;
            Slope=slope;
            RightSampleIndex=rightIndex;
            RequiredWindowStartSeconds=windowStart;
            RequiredWindowEndSeconds=windowEnd;
        }
    }

    /// <summary>Raw neighbouring-sample edge search. Completeness uses physical
    /// floating-point endpoint resolution, not a fixed absolute time allowance.
    /// The crossing bracket remains evidence of finite time resolution.</summary>
    public static class ScopeTriggerSearch
    {
        public static ScopeTriggerCrossing Find(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,double levelVolts,
            ScopeTriggerSlope slope,double windowSeconds,double pretriggerFraction,bool latest=false)
        {
            ScopeRawRecordStatistics.Validate(time,voltage);
            if(!double.IsFinite(levelVolts)||!double.IsFinite(windowSeconds)||windowSeconds<=0
                ||!double.IsFinite(pretriggerFraction)||pretriggerFraction<0||pretriggerFraction>1
                ||!Enum.IsDefined(typeof(ScopeTriggerSlope),slope))
                throw new ArgumentException("Trigger search needs finite level/window, valid slope and pretrigger fraction.");
            double before=windowSeconds*pretriggerFraction;
            double after=windowSeconds-before;
            ScopeTriggerCrossing selected=null;
            for(int i=1;i<voltage.Length;i++)
            {
                double a=voltage[i-1];
                double b=voltage[i];
                bool crossed=slope==ScopeTriggerSlope.Rising?a<levelVolts&&b>=levelVolts:a>levelVolts&&b<=levelVolts;
                if(!crossed) continue;
                double scale=Math.Max(Math.Abs(levelVolts),Math.Max(Math.Abs(a),Math.Abs(b)));
                double fraction=(levelVolts/scale-a/scale)/(b/scale-a/scale);
                double trigger=time[i-1]+(time[i]-time[i-1])*Math.Clamp(fraction,0,1);
                double start=trigger-before;
                double end=trigger+after;
                if(!double.IsFinite(start)||!double.IsFinite(end)) continue;
                if(!ScopePhysicalTime.AtOrAfter(start,time[0])||!ScopePhysicalTime.AtOrBefore(end,time[time.Length-1])) continue;
                selected=new ScopeTriggerCrossing(trigger,time[i-1],time[i],levelVolts,slope,i,start,end);
                if(!latest) break;
            }
            return selected;
        }
    }
}
