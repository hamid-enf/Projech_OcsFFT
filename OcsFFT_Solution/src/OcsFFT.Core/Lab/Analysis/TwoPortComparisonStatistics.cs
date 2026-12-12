using System;
using System.Collections.Generic;
using System.Numerics;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TwoPortEntryStatistics
    {
        public string Entry { get; internal set; }
        public int Compared { get; internal set; }
        public int Outside { get; internal set; }
        public int Interpolated { get; internal set; }
        public int UndefinedNormalizedErrors { get; internal set; }
        public double? MeanAbsoluteError { get; internal set; }
        public double? RootMeanSquaredComplexError { get; internal set; }
        public Complex? MeanComplexDifference { get; internal set; }
        public double? MaximumToleranceRatio { get; internal set; }
        public double? WorstFrequencyHz { get; internal set; }
    }
    public static class TwoPortComparisonStatistics
    {
        public static IReadOnlyList<TwoPortEntryStatistics> Summarize(TwoPortReferenceComparisonReport report)
        {
            if(report==null||report.Points==null)
                throw new ArgumentNullException(nameof(report));
            var result=new List<TwoPortEntryStatistics>();
            foreach(string name in new[]{"S11","S12","S21","S22"})
            {
                var row=new TwoPortEntryStatistics {Entry=name};
                double mean=0,meanReal=0,meanImaginary=0,scale=0,squares=0;
                foreach(var point in report.Points)
                {
                    if(point.Entries==null)
                        continue;
                    foreach(var entry in point.Entries)
                    {
                        if(entry.Entry!=name)
                            continue;
                        row.Compared++;
                        if(!entry.WithinTolerance)
                            row.Outside++;
                        if(point.Match.Interpolated)
                            row.Interpolated++;
                        double error=entry.AbsoluteComplexError;
                        mean+=(error-mean)/row.Compared;
                        var difference=entry.Model-entry.Reference;
                        meanReal+=(difference.Real-meanReal)/row.Compared;
                        meanImaginary+=(difference.Imaginary-meanImaginary)/row.Compared;
                        // Scaled sum of squares avoids overflowing error^2 before averaging.
                        if(error>0)
                        {
                            if(error>scale)
                            {
                                double ratio=scale/error;
                                squares=1+squares*ratio*ratio;
                                scale=error;
                            }
                            else
                            {
                                double ratio=error/scale;
                                squares+=ratio*ratio;
                            }
                        }
                        double? normalized=entry.AllowedComplexError>0?error/entry.AllowedComplexError:error==0?0:(double?)null;
                        if(normalized.HasValue&&!double.IsFinite(normalized.Value))
                            normalized=null;
                        if(normalized.HasValue)
                        {
                            if(!row.MaximumToleranceRatio.HasValue||normalized.Value>row.MaximumToleranceRatio.Value)
                            {
                                row.MaximumToleranceRatio=normalized;
                                row.WorstFrequencyHz=point.FrequencyHz;
                            }
                        }
                        else
                            row.UndefinedNormalizedErrors++;
                    }
                }
                if(row.Compared>0)
                {
                    double rms=scale==0?0:scale*Math.Sqrt(squares/row.Compared);
                    if(!double.IsFinite(rms)||!double.IsFinite(mean)||!double.IsFinite(meanReal)||!double.IsFinite(meanImaginary))
                        throw new ArgumentException("Reference summary accumulation exceeds finite numeric support.");
                    row.MeanAbsoluteError=mean;
                    row.RootMeanSquaredComplexError=rms;
                    row.MeanComplexDifference=new Complex(meanReal,meanImaginary);
                }
                result.Add(row);
            }
            return result.AsReadOnly();
        }
    }
}
