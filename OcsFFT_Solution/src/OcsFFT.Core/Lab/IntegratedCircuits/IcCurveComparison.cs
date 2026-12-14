using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.IntegratedCircuits
{
    public sealed class IcCurveMeasurement
    {
        public double X { get; }
        public double Y { get; }
        public string Conditions { get; }
        public bool Executed { get; }
        public IcCurveMeasurement(double x,double y,string conditions,bool executed)
        {
            IcGuard.Finite(x);
            IcGuard.Finite(y);
            IcGuard.Text(conditions,4000,false);
            X=x;
            Y=y;
            Conditions=conditions;
            Executed=executed;
        }
    }
    public sealed class IcCurveComparisonPoint
    {
        public IcCurveMeasurement Actual { get; }
        public IcCurvePoint Reference { get; }
        public IcComparisonOutcome Outcome { get; }
        public string Reason { get; }
        public double? TypicalDifference { get; }
        internal IcCurveComparisonPoint(IcCurve curve,IcCurveMeasurement actual)
        {
            Actual=actual;
            Reference=curve.Points.SingleOrDefault(p=>p.Abscissa==actual.X);
            if(!actual.Executed)
            {
                Outcome=IcComparisonOutcome.Unknown;
                Reason="No actual execution; a planned curve point is not a validation observation.";
                return;
            }
            if(curve.State!=IcEvidenceState.ManufacturerVerified||curve.Citation==null)
            {
                Outcome=IcComparisonOutcome.Unknown;
                Reason="Original manufacturer-verified curve/conditions unavailable; estimated shape is not a datasheet acceptance envelope.";
                return;
            }
            if(Reference==null||curve.Citation.Conditions!=actual.Conditions)
            {
                Outcome=IcComparisonOutcome.Unsupported;
                Reason="No exact retained abscissa and matching test conditions. No logarithmic/linear interpolation, extrapolation or hidden normalization is applied.";
                return;
            }
            TypicalDifference=Reference.Typical.HasValue?actual.Y-Reference.Typical.Value:null;
            if(!Reference.Minimum.HasValue&&!Reference.Maximum.HasValue)
            {
                Outcome=IcComparisonOutcome.TypicalOnly;
                Reason="Typical graph only, not a guaranteed limit; signed disagreement is descriptive, not pass/fail.";
                return;
            }
            bool outside=Reference.Minimum.HasValue&&actual.Y<Reference.Minimum.Value||Reference.Maximum.HasValue&&actual.Y>Reference.Maximum.Value;
            Outcome=outside?IcComparisonOutcome.OutsideQuotedLimits:IcComparisonOutcome.WithinQuotedLimits;
            Reason="Only explicitly retained available curve limits at exact original test conditions are compared; no missing bound is inferred.";
        }
    }
    public sealed class IcCurveComparison
    {
        public string PartId { get; }
        public string ModelId { get; }
        public string PinoutId { get; }
        public string RunIdentity { get; }
        public IcCurve Curve { get; }
        public IReadOnlyList<IcCurveComparisonPoint> Points { get; }
        public IcCurveComparison(IcLibrary library,string partId,string modelId,string pinoutId,string curveKey,string xUnit,string yUnit,string runIdentity,IEnumerable<IcCurveMeasurement> measurements)
        {
            var part=library?.Parts.SingleOrDefault(p=>p.Id==partId)??throw new ArgumentException("Existing exact IC profile required.");
            IcGuard.Text(runIdentity,300,false);
            if(!part.ModelIds.Contains(modelId,StringComparer.Ordinal)||!part.PinoutIds.Contains(pinoutId,StringComparer.Ordinal)) throw new ArgumentException("Exact part/model/package-specific pinout binding required before curve comparison.");
            var curve=part.Curves.SingleOrDefault(p=>p.Key==curveKey)??throw new ArgumentException("Existing retained original curve required; a scalar PSRR/noise field is not a frequency response.");
            if(curve.XUnit!=xUnit||curve.YUnit!=yUnit) throw new ArgumentException("Original abscissa/ordinate units must match; no implicit Hz/kHz, RMS/peak or dB/ratio conversion is permitted.");
            var values=IcGuard.Inventory(measurements,2048,p=>p.X.ToString("R",CultureInfo.InvariantCulture));
            if(values.Length==0) throw new ArgumentException("At least one explicit measured/NotRun curve point required.");
            PartId=partId;
            ModelId=modelId;
            PinoutId=pinoutId;
            Curve=curve;
            RunIdentity=runIdentity;
            Points=Array.AsReadOnly(values.Select(p=>new IcCurveComparisonPoint(curve,p)).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder("Exact-sample original curve comparison / "+PartId+" / "+Curve.Key+"\n");
            text.AppendLine("Model / pinout / run = "+ModelId+" / "+PinoutId+" / "+RunIdentity);
            text.AppendLine("Original units = "+Curve.XUnit+" → "+Curve.YUnit+"; explicit measurement points = "+Points.Count);
            foreach(var p in Points)
            {
                text.AppendLine(p.Actual.X.ToString("G17",CultureInfo.InvariantCulture)+" "+Curve.XUnit+"; actual = "+p.Actual.Y.ToString("G17",CultureInfo.InvariantCulture)+" "+Curve.YUnit+"; "+p.Outcome);
                text.AppendLine("  "+p.Reason);
            }
            text.AppendLine("A graph's typical trace must not be promoted to minimum/maximum limits. Extracted samples require explicit digitization uncertainty in their source conditions; this comparison does not invent graphical resolution, error bars or a hardware certificate.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"Unknown";
            string Q(string text) => "\""+(text??"").Replace("\"","\"\"")+"\"";
            var result=new StringBuilder("part,model,pinout,run,curve,x_unit,y_unit,x,actual,minimum,typical,maximum,typical_difference,executed,outcome,conditions,reason\n");
            foreach(var p in Points) result.AppendLine(string.Join(",",new[] {PartId,ModelId,PinoutId,RunIdentity,Curve.Key,Curve.XUnit,Curve.YUnit,N(p.Actual.X),N(p.Actual.Y),N(p.Reference?.Minimum),N(p.Reference?.Typical),N(p.Reference?.Maximum),N(p.TypicalDifference),p.Actual.Executed.ToString(),p.Outcome.ToString(),p.Actual.Conditions,p.Reason}.Select(Q)));
            return result.ToString();
        }
    }
}
