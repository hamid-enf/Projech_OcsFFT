using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrochemicalCellSupportRow
    {
        public double Seconds { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double FractionalMargin => Math.Min(Actual-Lower,Upper-Actual)/(Upper-Lower);
        public bool Supported => double.IsFinite(Actual)&&Actual>=Lower&&Actual<=Upper;
        internal ElectrochemicalCellSupportRow(double seconds,string coordinate,string unit,double actual,double lower,double upper)
        {
            Seconds=seconds;
            Coordinate=coordinate;
            Unit=unit;
            Actual=actual;
            Lower=lower;
            Upper=upper;
        }
    }
    public sealed class ElectrochemicalCellSupportReview
    {
        public IReadOnlyList<ElectrochemicalCellSupportRow> Rows { get; }
        public bool AllSupported => Rows.All(p=>p.Supported);
        public ElectrochemicalCellSupportReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.ElectrochemicalCell??throw new ArgumentException("Independent finite-charge cell required.");
            var rows=new List<ElectrochemicalCellSupportRow>();
            void Add(double t,string key,string unit,double value,double lower,double upper) => rows.Add(new ElectrochemicalCellSupportRow(t,key,unit,value,lower,upper));
            for(int i=0;i<run.Samples.Count;i++)
            {
                var p=run.Samples[i];
                Add(p.Seconds,"terminal voltage","V",p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],-m.V("maximumVolts"),m.V("maximumVolts"));
                Add(p.Seconds,"charge fraction","1",p.State(run.Layout,part,ElectrochemicalCellModel.Charge),m.V("minimumFraction"),m.V("maximumFraction"));
                Add(p.Seconds,"fast polarization","V",p.State(run.Layout,part,ElectrochemicalCellModel.Fast),-m.V("maximumPolarization"),m.V("maximumPolarization"));
                Add(p.Seconds,"slow polarization","V",p.State(run.Layout,part,ElectrochemicalCellModel.Slow),-m.V("maximumPolarization"),m.V("maximumPolarization"));
                Add(p.Seconds,"internal temperature","K",p.State(run.Layout,part,ElectrochemicalCellModel.Temperature),m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"endpoint chamber","K",part.Environment.At(p.Seconds),m.V("minimumKelvin"),m.V("maximumKelvin"));
                if(i==0) continue;
                var receipt=new ElectrochemicalCellInterval(run,component,i).Reconstructed;
                Add(p.Seconds,"midpoint chamber","K",receipt.Ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"delivered current","A",receipt.DeliveredAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"terminal current","A",receipt.TerminalAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"accepted interval","s",receipt.Step,0,m.V("maximumStep")*(1+1e-10));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual cell constitutive support inventory; all supported: "+AllSupported+"\n");
            foreach(var group in Rows.GroupBy(p=>p.Coordinate))
            {
                var p=group.OrderBy(r=>r.FractionalMargin).First();
                text.AppendLine(group.Key+" ["+p.Unit+"]: range "+N(group.Min(r=>r.Actual))+" .. "+N(group.Max(r=>r.Actual))+"; closest normalized margin "+N(p.FractionalMargin)+" at "+N(p.Seconds)+" s");
            }
            text.AppendLine("Limits are assumption domains, not BMS charge/discharge cutoffs, thermal protection, safe operating ratings, capacity exhaustion or damage predictions. Values are refused rather than clipped. Retained endpoint and midpoint boundary checks cannot exclude unsampled trajectory extrema or certify real battery safety.");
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
