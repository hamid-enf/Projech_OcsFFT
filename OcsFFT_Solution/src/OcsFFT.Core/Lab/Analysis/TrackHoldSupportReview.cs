using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldSupportRow
    {
        public string Constraint { get; }
        public string Unit { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double Margin => Math.Min(Actual-Lower,Upper-Actual);
        internal TrackHoldSupportRow(string key,string unit,int index,double seconds,double actual,double lower,double upper)
        {
            Constraint=key;
            Unit=unit;
            Index=index;
            Seconds=seconds;
            Actual=actual;
            Lower=lower;
            Upper=upper;
        }
    }
    public sealed class TrackHoldSupportReview
    {
        public IReadOnlyList<TrackHoldSupportRow> LimitingRows { get; }
        public bool AllInside => LimitingRows.All(p=>p.Margin>=0);
        public TrackHoldSupportReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained track/hold support window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.TrackHold??throw new ArgumentException("Actual independent track/hold model required.");
            var limits=new Dictionary<string,TrackHoldSupportRow>(StringComparer.Ordinal);
            void Record(int index,string key,string unit,double actual,double lower,double upper)
            {
                var row=new TrackHoldSupportRow(key,unit,index,run.Samples[index].Seconds,actual,lower,upper);
                if(!double.IsFinite(actual)) throw new ArgumentException("Finite actual support quantity required.");
                if(!limits.TryGetValue(key,out var old)||row.Margin<old.Margin) limits[key]=row;
            }
            for(int index=first;index<=end;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double supply=V("VDD");
                Record(index,"supply","V",supply,0,m.V("maximumSupply"));
                Record(index,"junction","K",point.State(run.Layout,part,TrackHoldModel.Temperature),m.V("minimumKelvin"),m.V("maximumKelvin"));
                Record(index,"gate","V",point.State(run.Layout,part,TrackHoldModel.Gate),-m.V("maximumGateVolts"),m.V("maximumGateVolts"));
                Record(index,"absorption","V",point.State(run.Layout,part,TrackHoldModel.Absorption),-m.V("maximumGateVolts"),m.V("maximumGateVolts"));
                foreach(string pin in TrackHoldModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) Record(index,"pin-voltage."+pin,"V",V(pin),-m.V("signalUnderVolts"),supply+m.V("signalOverVolts"));
                if(index==0) continue;
                Record(index,"step","s",point.Seconds-run.Samples[index-1].Seconds,0,m.V("maximumStep"));
                foreach(string pin in TrackHoldModel.Pins) Record(index,"pin-current."+pin,"A",point.TerminalCurrents[component+":"+pin],-m.V("maximumPinAmps"),m.V("maximumPinAmps"));
                double ambient=part.Environment.At((point.Seconds+run.Samples[index-1].Seconds)*.5);
                Record(index,"ambient","K",ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
            }
            LimitingRows=Array.AsReadOnly(limits.Values.OrderBy(p=>p.Constraint,StringComparer.Ordinal).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual track/hold constitutive support, NOT device ratings\n");
            text.AppendLine("All inspected endpoint margins nonnegative "+AllInside);
            foreach(var row in LimitingRows) text.AppendLine(row.Constraint+" ["+row.Unit+"] | "+N(row.Actual)+" in ["+N(row.Lower)+", "+N(row.Upper)+"] | margin "+N(row.Margin)+" at "+N(row.Seconds)+" s");
            text.AppendLine("Signal bounds track actual supply and independent declared over/under excursion support. They are not signal clamps, body diodes, backpower models, breakdown or current limiting. Positive endpoint margins do not bound hidden between-step extrema or qualify hardware operation. Initial fields/temperature have no current receipt.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("constraint,unit,endpoint,seconds,actual,lower,upper,margin\n");
            foreach(var row in LimitingRows) text.AppendLine(string.Join(",",row.Constraint,row.Unit,row.Index,N(row.Seconds),N(row.Actual),N(row.Lower),N(row.Upper),N(row.Margin)));
            return text.ToString();
        }
    }
}
