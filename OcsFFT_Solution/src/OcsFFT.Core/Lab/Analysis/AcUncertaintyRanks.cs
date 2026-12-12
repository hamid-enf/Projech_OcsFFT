using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed class AcRankAssociation
    {
        public string ParameterKey { get; internal set; }
        public string Group { get; internal set; }
        public int Used { get; internal set; }
        public int Refused { get; internal set; }
        public double? MagnitudeSpearman { get; internal set; }
        public double? RealSpearman { get; internal set; }
        public double? ImaginarySpearman { get; internal set; }
        public double? FailureSpearman { get; internal set; }
        public string Qualification { get; internal set; }
    }
    public sealed class AcRankDiagnostics
    {
        public IReadOnlyList<AcRankAssociation> Associations { get; internal set; }
        public int Successful { get; internal set; }
        public int Refused { get; internal set; }
        public double? MagnitudeMedianAbsoluteDeviation { get; internal set; }
        public double? MagnitudeInterquartileRange { get; internal set; }
        public int DistinctMagnitudes { get; internal set; }
        public string SamplingQualification { get; internal set; }
    }
    public static class AcUncertaintyRanks
    {
        private sealed class Ranked
        {
            public double Value;
            public int Index;
        }
        private static double[] Ranks(IList<double> values)
        {
            var sorted=new List<Ranked>();
            for(int i=0;i<values.Count;i++)
            {
                if(!double.IsFinite(values[i]))
                    throw new ArgumentException("Nonfinite value cannot be ranked.");
                sorted.Add(new Ranked {Value=values[i],Index=i});
            }
            sorted.Sort((a,b)=>a.Value.CompareTo(b.Value));
            var result=new double[values.Count];
            int start=0;
            while(start<sorted.Count)
            {
                int end=start+1;
                while(end<sorted.Count&&sorted[end].Value==sorted[start].Value)
                    end++;
                double average=.5*(start+end-1)+1;
                for(int i=start;i<end;i++)
                    result[sorted[i].Index]=average;
                start=end;
            }
            return result;
        }
        internal static double? Spearman(IList<double> x,IList<double> y)
        {
            if(x.Count!=y.Count)
                throw new ArgumentException("Rank vectors have different lengths.");
            if(x.Count<3)
                return null;
            var a=Ranks(x);
            var b=Ranks(y);
            double ma=0,mb=0;
            for(int i=0;i<a.Length;i++)
            {
                ma+=a[i]/a.Length;
                mb+=b[i]/b.Length;
            }
            double cross=0,aa=0,bb=0;
            for(int i=0;i<a.Length;i++)
            {
                double da=a[i]-ma,db=b[i]-mb;
                cross+=da*db;
                aa+=da*da;
                bb+=db*db;
            }
            if(aa==0||bb==0)
                return null;
            return Math.Max(-1,Math.Min(1,cross/Math.Sqrt(aa*bb)));
        }
        private static double Quantile(List<double> sorted,double fraction)
        {
            double location=(sorted.Count-1)*fraction;
            int lower=(int)location;
            int upper=Math.Min(sorted.Count-1,lower+1);
            double t=location-lower;
            return (1-t)*sorted[lower]+t*sorted[upper];
        }
        public static AcRankDiagnostics Analyze(AcUncertaintyReport report)
        {
            if(report==null||report.Runs==null||report.Parameters==null||report.Design==null)
                throw new ArgumentNullException(nameof(report));
            var result=new AcRankDiagnostics();
            var magnitudes=new List<double>();
            var distinct=new HashSet<double>();
            foreach(var run in report.Runs)
            {
                if(run.Response.HasValue)
                {
                    double magnitude=run.Response.Value.Magnitude;
                    if(!double.IsFinite(magnitude))
                        throw new ArgumentException("Nonfinite response in rank report.");
                    magnitudes.Add(magnitude);
                    distinct.Add(magnitude);
                }
            }
            result.Successful=magnitudes.Count;
            result.Refused=report.Runs.Count-magnitudes.Count;
            result.DistinctMagnitudes=distinct.Count;
            magnitudes.Sort();
            if(magnitudes.Count>0)
            {
                double median=Quantile(magnitudes,.5);
                var deviations=new List<double>();
                foreach(double value in magnitudes)
                    deviations.Add(Math.Abs(value-median));
                deviations.Sort();
                result.MagnitudeMedianAbsoluteDeviation=Quantile(deviations,.5);
                result.MagnitudeInterquartileRange=Quantile(magnitudes,.75)-Quantile(magnitudes,.25);
            }
            var groupSizes=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var pair in report.Design.ParameterGroups)
            {
                int count;
                groupSizes.TryGetValue(pair.Value,out count);
                groupSizes[pair.Value]=count+1;
            }
            var rows=new List<AcRankAssociation>();
            foreach(var parameter in report.Parameters)
            {
                var input=new List<double>();
                var magnitude=new List<double>();
                var real=new List<double>();
                var imaginary=new List<double>();
                var allInput=new List<double>();
                var failure=new List<double>();
                foreach(var run in report.Runs)
                {
                    double value;
                    if(!run.Assignments.TryGetValue(parameter.Key,out value)||!double.IsFinite(value))
                        throw new ArgumentException("Missing/nonfinite sampled rank input: "+parameter.Key);
                    allInput.Add(value);
                    failure.Add(run.Response.HasValue?0:1);
                    if(!run.Response.HasValue)
                        continue;
                    input.Add(value);
                    magnitude.Add(run.Response.Value.Magnitude);
                    real.Add(run.Response.Value.Real);
                    imaginary.Add(run.Response.Value.Imaginary);
                }
                string group=report.Design.ParameterGroups[parameter.Key];
                var row=new AcRankAssociation
                {
                    ParameterKey=parameter.Key,
                    Group=group,
                    Used=input.Count,
                    Refused=result.Refused,
                    MagnitudeSpearman=Spearman(input,magnitude),
                    RealSpearman=Spearman(input,real),
                    ImaginarySpearman=Spearman(input,imaginary),
                    FailureSpearman=Spearman(allInput,failure)
                };
                var warnings=new List<string>();
                if(groupSizes[group]>1)
                    warnings.Add("Shared quantile group: member effects cannot be separated by this sample set.");
                if(result.Refused>0)
                    warnings.Add("Response ranks are conditional on successes; failure association uses ALL draws.");
                if(input.Count<12)
                    warnings.Add("Fewer than 12 successful samples: very sparse descriptive ranking.");
                if(!row.MagnitudeSpearman.HasValue)
                    warnings.Add("Magnitude association undefined: fewer than three pairs or a constant ranked vector.");
                warnings.Add("Association is not causation, variance share, significance or a guaranteed sensitivity bound.");
                row.Qualification=string.Join(" ",warnings);
                rows.Add(row);
            }
            rows.Sort((a,b)=>
            {
                int order=(b.MagnitudeSpearman.HasValue?Math.Abs(b.MagnitudeSpearman.Value):-1)
                    .CompareTo(a.MagnitudeSpearman.HasValue?Math.Abs(a.MagnitudeSpearman.Value):-1);
                return order!=0?order:string.CompareOrdinal(a.ParameterKey,b.ParameterKey);
            });
            result.Associations=rows.AsReadOnly();
            result.SamplingQualification=report.Design.Mode==AcUncertaintySampling.JointEndpoints
                ?"Deterministic endpoint rank summary only; no probability or p-value interpretation. Interior effects may be missed."
                :"Descriptive Spearman associations under the campaign's assumed uniform sampling law; no p-values, confidence intervals or causal attribution.";
            return result;
        }
    }
}
