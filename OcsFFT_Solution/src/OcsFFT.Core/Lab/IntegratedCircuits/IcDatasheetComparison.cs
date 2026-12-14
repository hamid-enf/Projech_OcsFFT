using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public enum IcComparisonOutcome { Unknown,Unsupported,TypicalOnly,WithinQuotedLimits,OutsideQuotedLimits }
    public sealed class IcMeasuredValue
    {
        public string Id { get; }
        public string PartId { get; }
        public string ModelId { get; }
        public string PinoutId { get; }
        public string Specification { get; }
        public string Variant { get; }
        public string Unit { get; }
        public double Value { get; }
        public string Conditions { get; }
        public string MeasurementMethod { get; }
        public string RunIdentity { get; }
        public bool ActuallyExecuted { get; }
        public IcMeasuredValue(string id,string partId,string modelId,string pinoutId,string specification,string variant,string unit,double value,string conditions,string method,string runIdentity,bool executed)
        {
            foreach(string key in new[] {id,partId,modelId,pinoutId,specification}) IcGuard.Id(key);
            IcGuard.Text(variant,200,false);
            IcGuard.Text(unit,80,false);
            IcGuard.Text(conditions,4000,false);
            IcGuard.Text(method,3000,false);
            IcGuard.Text(runIdentity,300,false);
            IcGuard.Finite(value);
            Id=id;
            PartId=partId;
            ModelId=modelId;
            PinoutId=pinoutId;
            Specification=specification;
            Variant=variant;
            Unit=unit;
            Value=value;
            Conditions=conditions;
            MeasurementMethod=method;
            RunIdentity=runIdentity;
            ActuallyExecuted=executed;
        }
    }
    public sealed class IcDatasheetComparison
    {
        public IcMeasuredValue Measurement { get; }
        public IcSpecification Specification { get; }
        public IcComparisonOutcome Outcome { get; }
        public string Explanation { get; }
        public double? SignedTypicalDifference { get; }
        public double? LowerMargin { get; }
        public double? UpperMargin { get; }
        public IcDatasheetComparison(IcLibrary library,IcMeasuredValue measurement)
        {
            Measurement=measurement??throw new ArgumentNullException(nameof(measurement));
            var part=library?.Parts.SingleOrDefault(p=>p.Id==measurement.PartId)??throw new ArgumentException("Actual retained part identity required.");
            var spec=part.Specifications.SingleOrDefault(s=>s.Key==measurement.Specification&&s.Variant==measurement.Variant)??throw new ArgumentException("Exact original specification/ordering variant required for comparison.");
            Specification=spec;
            if(measurement.Unit!=spec.Unit) throw new ArgumentException("Measurement must preserve the exact original dimension even when execution is deferred.");
            IcGuard.Id(measurement.RunIdentity);
            if(!measurement.ActuallyExecuted)
            {
                Outcome=IcComparisonOutcome.Unknown;
                Explanation="Measurement was not executed; a source-only inspection or planned case cannot become a validation pass.";
                return;
            }
            if(!part.ModelIds.Contains(measurement.ModelId,StringComparer.Ordinal)||!part.PinoutIds.Contains(measurement.PinoutId,StringComparer.Ordinal)) throw new ArgumentException("Measurement model/package binding is absent from the exact selected part.");
            if(measurement.Unit!=spec.Unit) throw new ArgumentException("Comparison requires matching original dimensions; no implicit unit conversion is applied.");
            if(spec.State==IcEvidenceState.NotApplicable)
            {
                Outcome=IcComparisonOutcome.Unsupported;
                Explanation="This original specification is explicitly marked not applicable; it cannot validate a different behavior by name similarity.";
                return;
            }
            if(spec.State!=IcEvidenceState.ManufacturerVerified||spec.Citation==null)
            {
                Outcome=IcComparisonOutcome.Unknown;
                Explanation="No original manufacturer-verified specification is retained; educational estimates are not datasheet acceptance limits.";
                return;
            }
            if(measurement.Conditions!=spec.Citation.Conditions)
            {
                Outcome=IcComparisonOutcome.Unsupported;
                Explanation="Actual measurement conditions do not exactly match the retained original test conditions; no load/temperature/frequency interpolation is invented.";
                return;
            }
            SignedTypicalDifference=spec.Typical.HasValue?measurement.Value-spec.Typical.Value:null;
            LowerMargin=spec.Minimum.HasValue?measurement.Value-spec.Minimum.Value:null;
            UpperMargin=spec.Maximum.HasValue?spec.Maximum.Value-measurement.Value:null;
            if(!spec.Minimum.HasValue&&!spec.Maximum.HasValue)
            {
                Outcome=IcComparisonOutcome.TypicalOnly;
                Explanation="Only a typical value exists at these conditions. Signed difference is descriptive and is NOT a pass/fail limit or manufacturer guarantee.";
                return;
            }
            bool outside=LowerMargin.HasValue&&LowerMargin.Value<0||UpperMargin.HasValue&&UpperMargin.Value<0;
            Outcome=outside?IcComparisonOutcome.OutsideQuotedLimits:IcComparisonOutcome.WithinQuotedLimits;
            Explanation="Exact quoted available limits only, no inferred missing bound, typical-as-limit substitution or arbitrary percentage tolerance. This scalar comparison is not whole-device validation, stability, safety or manufacturer endorsement.";
        }
        public string Describe()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unknown";
            var text=new StringBuilder("Exact-condition manufacturer scalar comparison / "+Measurement.Id+"\n");
            text.AppendLine("Part / model / package-specific pinout = "+Measurement.PartId+" / "+Measurement.ModelId+" / "+Measurement.PinoutId);
            text.AppendLine("Run = "+Measurement.RunIdentity+"; actually executed = "+Measurement.ActuallyExecuted);
            text.AppendLine("Method: "+Measurement.MeasurementMethod);
            text.AppendLine("Conditions: "+Measurement.Conditions);
            text.AppendLine("Measurement = "+N(Measurement.Value)+" "+Measurement.Unit+"; original min / typ / max = "+N(Specification.Minimum)+" / "+N(Specification.Typical)+" / "+N(Specification.Maximum));
            text.AppendLine("Outcome = "+Outcome+"; signed typical difference = "+N(SignedTypicalDifference)+"; lower / upper margin = "+N(LowerMargin)+" / "+N(UpperMargin));
            text.AppendLine(Explanation);
            return text.ToString();
        }
        public static string Csv(IEnumerable<IcDatasheetComparison> comparisons)
        {
            string Q(string value) => "\""+(value??"").Replace("\"","\"\"")+"\"";
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unknown";
            var values=IcGuard.Inventory(comparisons,16000,p=>p.Measurement.Id);
            var text=new StringBuilder("id,part,model,pinout,specification,variant,unit,measured,minimum,typical,maximum,executed,outcome,typical_difference,lower_margin,upper_margin,conditions,method,run_identity,explanation\n");
            foreach(var p in values)
                text.AppendLine(string.Join(",",new[] {p.Measurement.Id,p.Measurement.PartId,p.Measurement.ModelId,p.Measurement.PinoutId,p.Measurement.Specification,p.Measurement.Variant,p.Measurement.Unit,N(p.Measurement.Value),N(p.Specification.Minimum),N(p.Specification.Typical),N(p.Specification.Maximum),p.Measurement.ActuallyExecuted.ToString(),p.Outcome.ToString(),N(p.SignedTypicalDifference),N(p.LowerMargin),N(p.UpperMargin),p.Measurement.Conditions,p.Measurement.MeasurementMethod,p.Measurement.RunIdentity,p.Explanation}.Select(Q)));
            return text.ToString();
        }
    }
}
