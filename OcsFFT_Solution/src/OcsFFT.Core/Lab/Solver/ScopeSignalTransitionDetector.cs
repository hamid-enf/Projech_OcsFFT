using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Hysteretic, complete-excursion edge detector. Partial start/end
    /// excursions do not become complete pulses. An excursion that retreats to
    /// its departure rail before reaching the other rail is discarded.</summary>
    public static class ScopeSignalTransitionDetector
    {
        public static IReadOnlyList<ScopeSignalTransition> Detect(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,
            double lowerVolts,double middleVolts,double upperVolts)
        {
            ScopeRawRecordStatistics.Validate(time,voltage);
            if(!double.IsFinite(lowerVolts)||!double.IsFinite(middleVolts)||!double.IsFinite(upperVolts)
                ||lowerVolts>=middleVolts||middleVolts>=upperVolts)
                throw new ArgumentException("Transition voltage thresholds must be finite and strictly increasing.");
            var transitions=new List<ScopeSignalTransition>();
            int rail=voltage[0]<=lowerVolts?-1:voltage[0]>=upperVolts?1:0;
            ScopeSignalCrossing? departure=null;
            ScopeSignalCrossing? middle=null;
            for(int i=1;i<voltage.Length;i++)
            {
                double before=voltage[i-1];
                double after=voltage[i];
                if(rail==0)
                {
                    if(after<=lowerVolts) rail=-1;
                    else if(after>=upperVolts) rail=1;
                    // No departure rail was observed: crossing this initial
                    // partial edge does not establish its low/high rise time.
                    continue;
                }
                if(rail<0)
                {
                    if(CrossesUp(before,after,lowerVolts))
                        departure=Crossing(time,voltage,i,lowerVolts);
                    if(departure.HasValue&&CrossesUp(before,after,middleVolts))
                        middle=Crossing(time,voltage,i,middleVolts);
                    if(departure.HasValue&&middle.HasValue&&CrossesUp(before,after,upperVolts))
                    {
                        transitions.Add(new ScopeSignalTransition(ScopeSignalDirection.Rising,departure.Value,middle.Value,
                            Crossing(time,voltage,i,upperVolts)));
                        departure=null;
                        middle=null;
                        rail=1;
                    }
                    else if(after<=lowerVolts)
                    {
                        departure=null;
                        middle=null;
                    }
                }
                else
                {
                    if(CrossesDown(before,after,upperVolts))
                        departure=Crossing(time,voltage,i,upperVolts);
                    if(departure.HasValue&&CrossesDown(before,after,middleVolts))
                        middle=Crossing(time,voltage,i,middleVolts);
                    if(departure.HasValue&&middle.HasValue&&CrossesDown(before,after,lowerVolts))
                    {
                        transitions.Add(new ScopeSignalTransition(ScopeSignalDirection.Falling,departure.Value,middle.Value,
                            Crossing(time,voltage,i,lowerVolts)));
                        departure=null;
                        middle=null;
                        rail=-1;
                    }
                    else if(after>=upperVolts)
                    {
                        departure=null;
                        middle=null;
                    }
                }
            }
            return transitions.AsReadOnly();
        }

        private static bool CrossesUp(double before,double after,double threshold)
        { return before<=threshold&&after>=threshold&&after>before; }

        private static bool CrossesDown(double before,double after,double threshold)
        { return before>=threshold&&after<=threshold&&after<before; }

        private static ScopeSignalCrossing Crossing(ReadOnlySpan<double> time,ReadOnlySpan<double> voltage,int right,double threshold)
        {
            double before=voltage[right-1];
            double after=voltage[right];
            double scale=Math.Max(Math.Abs(before),Math.Max(Math.Abs(after),Math.Abs(threshold)));
            double numerator=threshold/scale-before/scale;
            double denominator=after/scale-before/scale;
            double fraction=Math.Clamp(numerator/denominator,0,1);
            double at=time[right-1]+(time[right]-time[right-1])*fraction;
            return new ScopeSignalCrossing(at,time[right-1],time[right],right);
        }
    }
}
