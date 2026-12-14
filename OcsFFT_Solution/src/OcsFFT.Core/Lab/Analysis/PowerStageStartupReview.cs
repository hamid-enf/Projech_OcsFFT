using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageThresholdWitness
    {
        public double Level { get; }
        public double LowerSeconds { get; }
        public double UpperSeconds { get; }
        public double LowerVolts { get; }
        public double UpperVolts { get; }
        internal PowerStageThresholdWitness(double level,double lower,double upper,double before,double after)
        {
            Level=level;
            LowerSeconds=lower;
            UpperSeconds=upper;
            LowerVolts=before;
            UpperVolts=after;
        }
    }
    public sealed class PowerStageStartupReview
    {
        public IReadOnlyList<PowerStageThresholdWitness> FirstCrossings { get; }
        public double Target { get; }
        public double AbsoluteBand { get; }
        public double OriginSeconds { get; }
        public double? RetainedTailInsideBandFrom { get; }
        public double MaximumSignedOvershoot { get; }
        public double MaximumAbsoluteError { get; }
        public int RepresentedBandExits { get; }
        public PowerStageStartupReview(PowerStageReview review,double originSeconds,double target,double absoluteBand)
        {
            if(review==null||!double.IsFinite(originSeconds)||!double.IsFinite(target)||!double.IsFinite(absoluteBand)||absoluteBand<=0||target==0)
                throw new ArgumentException("Actual review, explicit nonzero signed target and positive absolute comparison band required.");
            if(originSeconds>review.Points[0].Start) throw new ArgumentException("Origin must not follow the selected review window start.");
            Target=target;
            AbsoluteBand=absoluteBand;
            OriginSeconds=originSeconds;
            var points=review.Points;
            var start=review.Run.Samples.First(s=>Math.Abs(s.Seconds-points[0].Start)<=1e-14);
            double prior=start.NodeVolts[review.Ports.OutputPositive]-start.NodeVolts[review.Ports.OutputNegative];
            var found=new List<PowerStageThresholdWitness>();
            var levels=new[] {.1*target,.5*target,.9*target,target};
            double direction=Math.Sign(target),maximumError=0,overshoot=0;
            bool beforeInside=Math.Abs(prior-target)<=absoluteBand;
            double? tail=beforeInside?points[0].Start:null;
            int exits=0;
            foreach(var point in points)
            {
                foreach(double level in levels)
                {
                    bool crossed=direction>0?prior<level&&point.OutputVolts>=level:prior>level&&point.OutputVolts<=level;
                    if(crossed&&!found.Any(p=>p.Level==level))
                        found.Add(new PowerStageThresholdWitness(level,point.Start,point.End,prior,point.OutputVolts));
                }
                bool inside=Math.Abs(point.OutputVolts-target)<=absoluteBand;
                if(!inside)
                {
                    if(beforeInside) exits++;
                    tail=null;
                }
                else if(!tail.HasValue) tail=point.End;
                beforeInside=inside;
                maximumError=Math.Max(maximumError,Math.Abs(point.OutputVolts-target));
                overshoot=Math.Max(overshoot,direction*(point.OutputVolts-target));
                prior=point.OutputVolts;
            }
            FirstCrossings=found.AsReadOnly();
            RetainedTailInsideBandFrom=tail;
            MaximumSignedOvershoot=overshoot;
            MaximumAbsoluteError=maximumError;
            RepresentedBandExits=exits;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual represented startup / user comparison target\n");
            text.AppendLine("Explicit signed comparison target = "+N(Target)+" V; absolute band = ±"+N(AbsoluteBand)+" V; time origin = "+N(OriginSeconds)+" s");
            foreach(var p in FirstCrossings)
                text.AppendLine("First represented crossing of "+N(p.Level)+" V in ("+N(p.LowerSeconds)+", "+N(p.UpperSeconds)+"] s, from "+N(p.LowerVolts)+" to "+N(p.UpperVolts)+" V");
            text.AppendLine("Maximum represented directional overshoot = "+N(MaximumSignedOvershoot)+" V; maximum absolute target error = "+N(MaximumAbsoluteError)+" V; represented band exits = "+RepresentedBandExits);
            text.AppendLine("Retained suffix inside band begins at "+(RetainedTailInsideBandFrom.HasValue?N(RetainedTailInsideBandFrom.Value)+" s":"none"));
            text.AppendLine("The requested target is a measurement comparison only, never a hidden voltage clamp or converter feedback setpoint. Crossing times are brackets, not interpolated exact events. An in-band finite suffix is NOT proof of future settling, periodic steady state, closed-loop regulation or manufacturer startup specification. No sample before the actual selected coverage is invented.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("target_V,absolute_band_V,level_V,lower_s,upper_s,lower_V,upper_V\n");
            foreach(var p in FirstCrossings)
                text.AppendLine(string.Join(",",N(Target),N(AbsoluteBand),N(p.Level),N(p.LowerSeconds),N(p.UpperSeconds),N(p.LowerVolts),N(p.UpperVolts)));
            return text.ToString();
        }
    }
}
