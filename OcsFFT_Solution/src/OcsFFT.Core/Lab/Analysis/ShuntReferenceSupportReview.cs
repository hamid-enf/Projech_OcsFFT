using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceSupportRow
    {
        public double Seconds { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double FractionalMargin => Math.Min(Actual-Lower,Upper-Actual)/(Upper-Lower);
        public bool Supported => double.IsFinite(Actual)&&Actual>=Lower&&Actual<=Upper;
        internal ShuntReferenceSupportRow(double seconds,string coordinate,string unit,double actual,double lower,double upper)
        {
            Seconds=seconds;
            Coordinate=coordinate;
            Unit=unit;
            Actual=actual;
            Lower=lower;
            Upper=upper;
        }
    }
    public sealed class ShuntReferenceSupportReview
    {
        public IReadOnlyList<ShuntReferenceSupportRow> Rows { get; }
        public bool AllSupported => Rows.All(p=>p.Supported);
        public ShuntReferenceSupportReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            var rows=new List<ShuntReferenceSupportRow>();
            void Add(double time,string coordinate,string unit,double value,double lower,double upper) => rows.Add(new ShuntReferenceSupportRow(time,coordinate,unit,value,lower,upper));
            for(int i=0;i<run.Samples.Count;i++)
            {
                var p=run.Samples[i];
                Add(p.Seconds,"terminal voltage","V",p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"));
                Add(p.Seconds,"junction voltage","V",p.State(run.Layout,part,ShuntReferenceModel.Junction),-m.V("maximumForwardVolts"),m.V("maximumReverseVolts"));
                Add(p.Seconds,"die temperature","K",p.State(run.Layout,part,ShuntReferenceModel.Temperature),m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"endpoint chamber","K",part.Environment.At(p.Seconds),m.V("minimumKelvin"),m.V("maximumKelvin"));
                if(i==0) continue;
                var receipt=new ShuntReferenceInterval(run,component,i).Reconstructed;
                Add(p.Seconds,"midpoint chamber","K",receipt.Ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"terminal current","A",receipt.TerminalAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"lead current","A",receipt.LeadAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"junction conductive current","A",receipt.JunctionAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"accepted interval","s",receipt.Step,0,m.V("maximumStep")*(1+1e-10));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual shunt-reference constitutive support inventory\nAll coordinates inside declared support: "+AllSupported+"\n");
            foreach(var group in Rows.GroupBy(p=>p.Coordinate))
            {
                var closest=group.OrderBy(p=>p.FractionalMargin).First();
                text.AppendLine(group.Key+": actual range "+N(group.Min(p=>p.Actual))+" .. "+N(group.Max(p=>p.Actual))+" "+closest.Unit+"; closest normalized margin "+N(closest.FractionalMargin)+" at "+N(closest.Seconds)+" s");
            }
            text.AppendLine("Support is an assumption domain, not an avalanche rating, safe operating area, protection clamp, fuse, thermal shutdown or damage prediction. Values are not clipped. Reconstructs retained endpoints and actual midpoint chamber selection; unsampled nonlinear trajectory extrema are not proven absent.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,coordinate,unit,actual,lower,upper,fractional_margin,supported\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Seconds),p.Coordinate,p.Unit,N(p.Actual),N(p.Lower),N(p.Upper),N(p.FractionalMargin),p.Supported));
            return text.ToString();
        }
    }
}
