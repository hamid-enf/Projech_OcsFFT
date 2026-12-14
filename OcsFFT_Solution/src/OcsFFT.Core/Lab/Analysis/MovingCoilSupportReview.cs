using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class MovingCoilSupportRow
    {
        public string Constraint { get; }
        public string Unit { get; }
        public int Index { get; }
        public double Seconds { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double Margin => Math.Min(Actual-Lower,Upper-Actual);
        internal MovingCoilSupportRow(string key,string unit,int index,double seconds,double actual,double lower,double upper)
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
    public sealed class MovingCoilSupportReview
    {
        public IReadOnlyList<MovingCoilSupportRow> LimitingRows { get; }
        public bool AllInside => LimitingRows.All(p=>p.Margin>=0);
        public MovingCoilSupportReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count) throw new ArgumentException("Actual retained moving-coil support window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.MovingCoil??throw new ArgumentException("Actual independent moving-coil model required.");
            var limits=new Dictionary<string,MovingCoilSupportRow>(StringComparer.Ordinal);
            void Record(int index,string key,string unit,double actual,double lower,double upper)
            {
                var row=new MovingCoilSupportRow(key,unit,index,run.Samples[index].Seconds,actual,lower,upper);
                if(!double.IsFinite(actual)) throw new ArgumentException("Finite actual support quantity required.");
                if(!limits.TryGetValue(key,out var old)||row.Margin<old.Margin) limits[key]=row;
            }
            for(int index=first;index<=end;index++)
            {
                var point=run.Samples[index];
                double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
                Record(index,"terminal-volts","V",volts,-m.V("maximumVolts"),m.V("maximumVolts"));
                Record(index,"coil-temperature","K",point.State(run.Layout,part,MovingCoilModel.Temperature),m.V("minimumKelvin"),m.V("maximumKelvin"));
                Record(index,"position","m",point.State(run.Layout,part,MovingCoilModel.Position),-m.V("maximumPosition"),m.V("maximumPosition"));
                Record(index,"velocity","m/s",point.State(run.Layout,part,MovingCoilModel.Velocity),-m.V("maximumVelocity"),m.V("maximumVelocity"));
                Record(index,"cavity-pressure","Pa",point.State(run.Layout,part,MovingCoilModel.Pressure),-m.V("maximumPressure"),m.V("maximumPressure"));
                Record(index,"branch-current","A",point.State(run.Layout,part,MovingCoilModel.Current),-m.V("maximumAmps"),m.V("maximumAmps"));
                if(index==0) continue;
                Record(index,"step","s",point.Seconds-run.Samples[index-1].Seconds,0,m.V("maximumStep"));
                foreach(string pin in MovingCoilModel.Pins) Record(index,"pin-current."+pin,"A",point.TerminalCurrents[component+":"+pin],-m.V("maximumAmps"),m.V("maximumAmps"));
                double ambient=part.Environment.At((point.Seconds+run.Samples[index-1].Seconds)*.5);
                Record(index,"ambient","K",ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
            }
            LimitingRows=Array.AsReadOnly(limits.Values.OrderBy(p=>p.Constraint,StringComparer.Ordinal).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual moving-coil constitutive support, NOT device ratings\n");
            text.AppendLine("All inspected endpoint margins nonnegative "+AllInside);
            foreach(var row in LimitingRows) text.AppendLine(row.Constraint+" ["+row.Unit+"] | "+N(row.Actual)+" in ["+N(row.Lower)+", "+N(row.Upper)+"] | margin "+N(row.Margin)+" at "+N(row.Seconds)+" s");
            text.AppendLine("These are declared constitutive refusal limits, not clamps, current limiting, acoustic power ratings, solder reliability or a damage law. Travel limits refuse unsupported states and do not add hard-stop forces. Positive margins cover inspected endpoints only, not hidden between-step extrema. Initialization has state inventory but no terminal current receipt.");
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
