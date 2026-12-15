using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkSupportRow
    {
        public int Index { get; }
        public double Seconds { get; }
        public string Constraint { get; }
        public string Unit { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double Margin => Math.Min(Actual-Lower,Upper-Actual);
        public bool Inside => Margin>=0;
        internal DifferentialLinkSupportRow(int index,double seconds,string constraint,string unit,double actual,double lower,double upper)
        {
            Index=index;
            Seconds=seconds;
            Constraint=constraint;
            Unit=unit;
            Actual=actual;
            Lower=lower;
            Upper=upper;
        }
    }
    public sealed class DifferentialLinkSupportReview
    {
        public IReadOnlyList<DifferentialLinkSupportRow> LimitingRows { get; }
        public int Endpoints { get; }
        public int IntervalReceipts { get; }
        public bool AllInside => LimitingRows.All(p=>p.Inside);
        public DifferentialLinkSupportReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained support window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Independent actual differential link required.");
            var limits=new Dictionary<string,DifferentialLinkSupportRow>(StringComparer.Ordinal);
            void Record(int index,string constraint,string unit,double actual,double lower,double upper)
            {
                if(!double.IsFinite(actual)) throw new ArgumentException("Finite retained support value required.");
                var row=new DifferentialLinkSupportRow(index,run.Samples[index].Seconds,constraint,unit,actual,lower,upper);
                if(!limits.TryGetValue(constraint,out var prior)||row.Margin<prior.Margin) limits[constraint]=row;
            }
            int receipts=0;
            for(int index=first;index<=end;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                Record(index,"positive-supply","V",V("VDD"),0,model.V("maximumSupply"));
                Record(index,"junction","K",point.State(run.Layout,part,DifferentialLinkModel.Temperature),model.V("minimumKelvin"),model.V("maximumKelvin"));
                Record(index,"driver-weight","1",point.State(run.Layout,part,DifferentialLinkModel.Drive),-1,1);
                foreach(string pin in DifferentialLinkModel.Pins.Where(p=>p!="VDD"&&p!="VSS"))
                    Record(index,"voltage."+pin,"V",V(pin),-model.V("terminalMagnitude"),model.V("terminalMagnitude"));
                if(index==0) continue;
                receipts++;
                double step=point.Seconds-run.Samples[index-1].Seconds;
                Record(index,"accepted-step","s",step,0,model.V("maximumStep")*(1+1e-10));
                foreach(string pin in DifferentialLinkModel.Pins)
                    Record(index,"current."+pin,"A",point.TerminalCurrents[component+":"+pin],-model.V("maximumPinAmps"),model.V("maximumPinAmps"));
                double ambient=part.Environment.At((point.Seconds+run.Samples[index-1].Seconds)*.5);
                Record(index,"prescribed-ambient","K",ambient,model.V("minimumKelvin"),model.V("maximumKelvin"));
                // Commit checks common mode only when the next receiver is enabled.
                if(DifferentialLinkHybrid.Bit(point.NextMemory,component,"receiver-enabled"))
                    Record(index,"enabled-receiver-common-mode","V",(V("A")+V("B"))*.5,model.V("commonModeLow"),model.V("commonModeHigh"));
            }
            Endpoints=end-first+1;
            IntervalReceipts=receipts;
            LimitingRows=Array.AsReadOnly(limits.Values.OrderBy(p=>p.Constraint,StringComparer.Ordinal).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual retained differential-link constitutive-support margins\n");
            text.AppendLine("Endpoints "+Endpoints+"; noninitial interval receipts "+IntervalReceipts+"; all inspected support margins nonnegative "+AllInside);
            foreach(var row in LimitingRows)
                text.AppendLine(row.Constraint+" ["+row.Unit+"] | actual "+N(row.Actual)+" in ["+N(row.Lower)+", "+N(row.Upper)+"] | nearest bound margin "+N(row.Margin)+" at "+N(row.Seconds)+" s");
            text.AppendLine("These are independent declared educational model-domain margins, NOT operating ratings, guaranteed noise margins, thermal safety or compliance. Disabled receiver common-mode margin is deliberately absent. Current bounds are refusal boundaries, not physical current clamps. No absent damage/clamp/backpower law is invented by a positive margin. Unobserved between-endpoint peaks remain unknown.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("constraint,unit,endpoint,seconds,actual,lower,upper,nearest_bound_margin,inside\n");
            foreach(var row in LimitingRows)
                text.AppendLine(string.Join(",",row.Constraint,row.Unit,row.Index,N(row.Seconds),N(row.Actual),N(row.Lower),N(row.Upper),N(row.Margin),row.Inside?"1":"0"));
            return text.ToString();
        }
    }
}
