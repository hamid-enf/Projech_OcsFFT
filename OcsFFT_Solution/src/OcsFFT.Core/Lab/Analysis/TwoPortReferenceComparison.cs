using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class TwoPortComparisonOptions
    {
        public double AbsoluteTolerance { get; }
        public double RelativeTolerance { get; }
        public bool AllowInterpolation { get; }
        public double MaximumBracketRatio { get; }
        public double RelativeFrequencyTolerance { get; }
        public double PhaseFloor { get; }
        public TwoPortComparisonOptions(double absoluteTolerance,double relativeTolerance,bool interpolate=false,double maximumBracketRatio=2,
            double relativeFrequencyTolerance=1e-9,double phaseFloor=1e-12)
        {
            if(!double.IsFinite(absoluteTolerance)||absoluteTolerance<0||absoluteTolerance>1e6||
                !double.IsFinite(relativeTolerance)||relativeTolerance<0||relativeTolerance>1e6||
                !double.IsFinite(maximumBracketRatio)||maximumBracketRatio<=1||maximumBracketRatio>100||
                !double.IsFinite(relativeFrequencyTolerance)||relativeFrequencyTolerance<0||relativeFrequencyTolerance>1e-3||
                !double.IsFinite(phaseFloor)||phaseFloor<0)
                throw new ArgumentException("Comparison tolerances/floor must be finite nonnegative; bracket ratio (1,100], frequency tolerance <=1e-3.");
            AbsoluteTolerance=absoluteTolerance; RelativeTolerance=relativeTolerance;
            AllowInterpolation=interpolate; MaximumBracketRatio=maximumBracketRatio;
            RelativeFrequencyTolerance=relativeFrequencyTolerance; PhaseFloor=phaseFloor;
        }
    }
    public sealed class TwoPortReferenceMatch
    {
        public TouchstoneTwoPortPoint Value { get; internal set; }
        public bool Interpolated { get; internal set; }
        public double LowerHz { get; internal set; }
        public double UpperHz { get; internal set; }
        public string Failure { get; internal set; }
    }
    public static class TwoPortReferenceMatcher
    {
        private static bool Finite(Complex value)=>double.IsFinite(value.Real)&&double.IsFinite(value.Imaginary)&&double.IsFinite(value.Magnitude);
        internal static void Validate(TouchstoneTwoPortData reference)
        {
            if(reference==null||reference.Points==null||reference.Points.Count<2||reference.Points.Count>513||
                !double.IsFinite(reference.Reference1Ohms)||!double.IsFinite(reference.Reference2Ohms)||reference.Reference1Ohms<=0||reference.Reference2Ohms<=0)
                throw new ArgumentException("Comparison needs a bounded two-port reference with positive real resistances.");
            double previous=0;
            foreach(var point in reference.Points)
            {
                if(point==null||!double.IsFinite(point.FrequencyHz)||point.FrequencyHz<=previous||
                    !Finite(point.S11)||!Finite(point.S12)||!Finite(point.S21)||!Finite(point.S22))
                    throw new ArgumentException("Reference contains unordered, inconsistent or nonfinite data.");
                previous=point.FrequencyHz;
            }
        }
        internal static TwoPortReferenceMatch Match(TouchstoneTwoPortData reference,double frequency,TwoPortComparisonOptions options)
        {
            int nearest=-1;
            double nearestDistance=double.PositiveInfinity;
            for(int i=0;i<reference.Points.Count;i++)
            {
                double f=reference.Points[i].FrequencyHz;
                double distance=Math.Abs(f-frequency)/Math.Max(f,frequency);
                if(distance<=options.RelativeFrequencyTolerance&&distance<nearestDistance)
                {
                    nearest=i;
                    nearestDistance=distance;
                }
            }
            if(nearest>=0)
            {
                var point=reference.Points[nearest];
                return new TwoPortReferenceMatch {Value=point,LowerHz=point.FrequencyHz,UpperHz=point.FrequencyHz};
            }
            if(!options.AllowInterpolation)
                return new TwoPortReferenceMatch {Failure="No reference frequency within explicit relative matching tolerance; interpolation disabled."};
            for(int i=1;i<reference.Points.Count;i++)
            {
                var a=reference.Points[i-1];
                var b=reference.Points[i];
                if(frequency<=a.FrequencyHz||frequency>=b.FrequencyHz)
                    continue;
                if(b.FrequencyHz/a.FrequencyHz>options.MaximumBracketRatio)
                    return new TwoPortReferenceMatch {LowerHz=a.FrequencyHz,UpperHz=b.FrequencyHz,Failure="Reference bracket exceeds allowed frequency ratio; no interpolation across sparse gap."};
                double t=(Math.Log(frequency)-Math.Log(a.FrequencyHz))/(Math.Log(b.FrequencyHz)-Math.Log(a.FrequencyHz));
                Complex Interpolate(Complex x,Complex y)=>(1-t)*x+t*y;
                var value=new TouchstoneTwoPortPoint
                {
                    FrequencyHz=frequency,S11=Interpolate(a.S11,b.S11),S12=Interpolate(a.S12,b.S12),
                    S21=Interpolate(a.S21,b.S21),S22=Interpolate(a.S22,b.S22)
                };
                if(!Finite(value.S11)||!Finite(value.S12)||!Finite(value.S21)||!Finite(value.S22))
                    return new TwoPortReferenceMatch {Failure="Complex reference interpolation exceeds finite numeric support."};
                return new TwoPortReferenceMatch {Value=value,LowerHz=a.FrequencyHz,UpperHz=b.FrequencyHz,Interpolated=true};
            }
            return new TwoPortReferenceMatch {Failure="Frequency outside reference coverage; extrapolation refused."};
        }
    }
    public sealed class TwoPortEntryComparison
    {
        public string Entry { get; internal set; }
        public Complex Model { get; internal set; }
        public Complex Reference { get; internal set; }
        public double AbsoluteComplexError { get; internal set; }
        public double AllowedComplexError { get; internal set; }
        public double? RelativeComplexError { get; internal set; }
        public double? MagnitudeDifferenceDb { get; internal set; }
        public double? WrappedPhaseDifferenceDegrees { get; internal set; }
        public bool WithinTolerance { get; internal set; }
    }
    public sealed class TwoPortFrequencyComparison
    {
        public double FrequencyHz { get; internal set; }
        public TwoPortReferenceMatch Match { get; internal set; }
        public IReadOnlyList<TwoPortEntryComparison> Entries { get; internal set; }
        public string Failure { get; internal set; }
        public string Status { get; internal set; }
    }
    public sealed partial class TwoPortReferenceComparisonReport
    {
        public TwoPortComparisonOptions Options { get; internal set; }
        public string ReferenceLabel { get; internal set; }
        public AcPort Port1 { get; internal set; }
        public AcPort Port2 { get; internal set; }
        public IReadOnlyList<TwoPortFrequencyComparison> Points { get; internal set; }
        public int Within { get; internal set; }
        public int Outside { get; internal set; }
        public int Indeterminate { get; internal set; }
        public int Interpolated { get; internal set; }
        public double? MaximumComplexError { get; internal set; }
        public string MaximumErrorEntry { get; internal set; }
        public double? MaximumErrorFrequencyHz { get; internal set; }
    }
    public static class TwoPortReferenceComparison
    {
        private static TwoPortEntryComparison Entry(string name,Complex model,Complex reference,TwoPortComparisonOptions options)
        {
            double error=(model-reference).Magnitude;
            double allowed=options.AbsoluteTolerance+options.RelativeTolerance*reference.Magnitude;
            if(!double.IsFinite(error)||!double.IsFinite(allowed)||!double.IsFinite(model.Magnitude))
                throw new ArgumentException("Comparison error/tolerance outside finite numeric support.");
            var row=new TwoPortEntryComparison {Entry=name,Model=model,Reference=reference,AbsoluteComplexError=error,
                AllowedComplexError=allowed,WithinTolerance=error<=allowed};
            if(reference.Magnitude>0&&double.IsFinite(error/reference.Magnitude))
                row.RelativeComplexError=error/reference.Magnitude;
            if(model.Magnitude>options.PhaseFloor&&reference.Magnitude>options.PhaseFloor)
            {
                double delta=Math.Atan2(model.Imaginary,model.Real)-Math.Atan2(reference.Imaginary,reference.Real);
                while(delta>Math.PI) delta-=2*Math.PI;
                while(delta< -Math.PI) delta+=2*Math.PI;
                row.WrappedPhaseDifferenceDegrees=delta*180/Math.PI;
                row.MagnitudeDifferenceDb=20*(Math.Log10(model.Magnitude)-Math.Log10(reference.Magnitude));
            }
            return row;
        }
        public static TwoPortReferenceComparisonReport Compare(AcTwoPortSweepReport model,TouchstoneTwoPortData reference,
            TwoPortComparisonOptions options,string referenceLabel,CancellationToken cancellation=default(CancellationToken))
        {
            if(model==null||model.Points==null||model.Points.Count<2||model.Points.Count>513||options==null||
                string.IsNullOrWhiteSpace(referenceLabel)||referenceLabel.Length>512)
                throw new ArgumentException("Comparison requires bounded model/reference records, explicit options and a reference label.");
            TwoPortReferenceMatcher.Validate(reference);
            if(model.Port1.ReferenceOhms!=reference.Reference1Ohms||model.Port2.ReferenceOhms!=reference.Reference2Ohms)
                throw new ArgumentException("Reference resistances differ; automatic renormalization is NOT applied.");
            var result=new TwoPortReferenceComparisonReport {Options=options,ReferenceLabel=referenceLabel,Port1=model.Port1,Port2=model.Port2};
            var points=new List<TwoPortFrequencyComparison>();
            foreach(var point in model.Points)
            {
                cancellation.ThrowIfCancellationRequested();
                var row=new TwoPortFrequencyComparison {FrequencyHz=point.FrequencyHz,Status="indeterminate"};
                try
                {
                    var network=point.Network;
                    if(network==null||!network.S11.HasValue||!network.S12.HasValue||!network.S21.HasValue||!network.S22.HasValue)
                        throw new ArgumentException("Model S missing/refused: "+point.Failure);
                    row.Match=TwoPortReferenceMatcher.Match(reference,point.FrequencyHz,options);
                    if(row.Match.Failure!=null)
                        throw new ArgumentException(row.Match.Failure);
                    var r=row.Match.Value;
                    var entries=new List<TwoPortEntryComparison>
                    {
                        Entry("S11",network.S11.Value,r.S11,options),Entry("S12",network.S12.Value,r.S12,options),
                        Entry("S21",network.S21.Value,r.S21,options),Entry("S22",network.S22.Value,r.S22,options)
                    };
                    bool within=true;
                    foreach(var entry in entries)
                    {
                        within&=entry.WithinTolerance;
                        if(!result.MaximumComplexError.HasValue||entry.AbsoluteComplexError>result.MaximumComplexError.Value)
                        {
                            result.MaximumComplexError=entry.AbsoluteComplexError;
                            result.MaximumErrorEntry=entry.Entry;
                            result.MaximumErrorFrequencyHz=point.FrequencyHz;
                        }
                    }
                    row.Entries=entries.AsReadOnly();
                    row.Status=within?"within declared tolerances":"outside declared tolerances";
                    if(within) result.Within++; else result.Outside++;
                    if(row.Match.Interpolated) result.Interpolated++;
                }
                catch(ArgumentException ex)
                {
                    row.Failure=ex.Message;
                    result.Indeterminate++;
                }
                points.Add(row);
            }
            cancellation.ThrowIfCancellationRequested();
            result.Points=points.AsReadOnly();
            return result;
        }
    }
}
