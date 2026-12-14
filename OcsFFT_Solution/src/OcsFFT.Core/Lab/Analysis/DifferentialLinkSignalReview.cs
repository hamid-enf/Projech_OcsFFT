using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkCrossing
    {
        public int BeforeIndex { get; }
        public int AfterIndex { get; }
        public double BeforeSeconds { get; }
        public double AfterSeconds { get; }
        public double BeforeVolts { get; }
        public double AfterVolts { get; }
        public bool Rising { get; }
        public double Width => AfterSeconds-BeforeSeconds;
        internal DifferentialLinkCrossing(int before,int after,double beforeSeconds,double afterSeconds,double beforeVolts,double afterVolts,bool rising)
        {
            BeforeIndex=before;
            AfterIndex=after;
            BeforeSeconds=beforeSeconds;
            AfterSeconds=afterSeconds;
            BeforeVolts=beforeVolts;
            AfterVolts=afterVolts;
            Rising=rising;
        }
    }
    public sealed class DifferentialLinkSignalReview
    {
        public string Component { get; }
        public double Threshold { get; }
        public double Band { get; }
        public double MinimumDifferential { get; }
        public double MaximumDifferential { get; }
        public double MinimumCommonMode { get; }
        public double MaximumCommonMode { get; }
        public int PositiveEndpoints { get; }
        public int NegativeEndpoints { get; }
        public int IndeterminateEndpoints { get; }
        public double PositiveDuration { get; }
        public double NegativeDuration { get; }
        public double IndeterminateDuration { get; }
        public IReadOnlyList<DifferentialLinkCrossing> Crossings { get; }
        public DifferentialLinkSignalReview(PhysicalAssemblyRun run,string component,double threshold,double band,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual sampled differential signal window required.");
            if(!double.IsFinite(threshold)||!double.IsFinite(band)||band<=0) throw new ArgumentException("Explicit signed measurement threshold and positive measurement band required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            if(part.Analog?.DifferentialLink==null) throw new ArgumentException("Actual link bus pins required.");
            Component=component;
            Threshold=threshold;
            Band=band;
            double D(int index) => run.Samples[index].NodeVolts[part.Node("A")]-run.Samples[index].NodeVolts[part.Node("B")];
            double C(int index) => (run.Samples[index].NodeVolts[part.Node("A")]+run.Samples[index].NodeVolts[part.Node("B")])*.5-run.Samples[index].NodeVolts[part.Node("VSS")];
            double min=double.PositiveInfinity,max=double.NegativeInfinity,minCommon=double.PositiveInfinity,maxCommon=double.NegativeInfinity;
            int positive=0,negative=0,gray=0;
            double positiveTime=0,negativeTime=0,grayTime=0;
            var crossings=new List<DifferentialLinkCrossing>();
            for(int index=first;index<=end;index++)
            {
                double actual=D(index),common=C(index),dt=index>first?run.Samples[index].Seconds-run.Samples[index-1].Seconds:0;
                min=Math.Min(min,actual);
                max=Math.Max(max,actual);
                minCommon=Math.Min(minCommon,common);
                maxCommon=Math.Max(maxCommon,common);
                if(actual>=threshold+band*.5) {positive++;positiveTime+=dt;}
                else if(actual<=threshold-band*.5) {negative++;negativeTime+=dt;}
                else {gray++;grayTime+=dt;}
                if(index==first) continue;
                double before=D(index-1);
                bool rising=before<threshold&&actual>=threshold,falling=before>threshold&&actual<=threshold;
                if(rising||falling)
                    crossings.Add(new DifferentialLinkCrossing(index-1,index,run.Samples[index-1].Seconds,run.Samples[index].Seconds,before,actual,rising));
            }
            MinimumDifferential=min;
            MaximumDifferential=max;
            MinimumCommonMode=minCommon;
            MaximumCommonMode=maxCommon;
            PositiveEndpoints=positive;
            NegativeEndpoints=negative;
            IndeterminateEndpoints=gray;
            PositiveDuration=positiveTime;
            NegativeDuration=negativeTime;
            IndeterminateDuration=grayTime;
            Crossings=crossings.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual endpoint differential-signal measurement\n");
            text.AppendLine("User measurement threshold "+N(Threshold)+" V; full measurement band "+N(Band)+" V. These do not alter receiver law or drive the bus.");
            text.AppendLine("Retained A-B extrema "+N(MinimumDifferential)+" / "+N(MaximumDifferential)+" V; own-return common-mode extrema "+N(MinimumCommonMode)+" / "+N(MaximumCommonMode)+" V");
            text.AppendLine("Above/below/inside-band endpoint counts "+PositiveEndpoints+" / "+NegativeEndpoints+" / "+IndeterminateEndpoints);
            text.AppendLine("Right-endpoint classified duration above/below/inside "+N(PositiveDuration)+" / "+N(NegativeDuration)+" / "+N(IndeterminateDuration)+" s");
            foreach(var crossing in Crossings)
                text.AppendLine((crossing.Rising?"Rising":"Falling")+" actual threshold arrival bracket ["+N(crossing.BeforeSeconds)+", "+N(crossing.AfterSeconds)+"] s; voltages "+N(crossing.BeforeVolts)+" -> "+N(crossing.AfterVolts)+" V; resolution "+N(crossing.Width)+" s");
            text.AppendLine("Brackets are measurements between consecutive retained endpoints, NOT linearly interpolated crossing times. Hidden excursions or multiple crossings inside an interval are unknown. Classified duration is a right-endpoint quadrature, not exact time spent inside a band. No eye-mask, bit-error-rate, rise-time standard or protocol compliance is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("before_endpoint,after_endpoint,before_s,after_s,before_V,after_V,rising,bracket_width_s\n");
            foreach(var p in Crossings)
                text.AppendLine(string.Join(",",p.BeforeIndex,p.AfterIndex,N(p.BeforeSeconds),N(p.AfterSeconds),N(p.BeforeVolts),N(p.AfterVolts),p.Rising?"1":"0",N(p.Width)));
            return text.ToString();
        }
    }
}
