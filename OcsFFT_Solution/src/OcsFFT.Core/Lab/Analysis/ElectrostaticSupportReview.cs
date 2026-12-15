using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticSupportRow
    {
        public double Seconds { get; }
        public string Coordinate { get; }
        public string Unit { get; }
        public double Actual { get; }
        public double Lower { get; }
        public double Upper { get; }
        public double FractionalMargin => Math.Min(Actual-Lower,Upper-Actual)/(Upper-Lower);
        public bool Supported => double.IsFinite(Actual)&&Actual>=Lower&&Actual<=Upper;
        internal ElectrostaticSupportRow(double seconds,string coordinate,string unit,double actual,double lower,double upper)
        {
            Seconds=seconds;
            Coordinate=coordinate;
            Unit=unit;
            Actual=actual;
            Lower=lower;
            Upper=upper;
        }
    }
    public sealed class ElectrostaticSupportReview
    {
        public IReadOnlyList<ElectrostaticSupportRow> Rows { get; }
        public bool AllSupported => Rows.All(p=>p.Supported);
        public ElectrostaticSupportReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null) throw new ArgumentNullException(nameof(run));
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Electrostatic??throw new ArgumentException("Independent reciprocal electrostatic required.");
            var rows=new List<ElectrostaticSupportRow>();
            void Add(double t,string key,string unit,double value,double lower,double upper) => rows.Add(new ElectrostaticSupportRow(t,key,unit,value,lower,upper));
            for(int i=0;i<run.Samples.Count;i++)
            {
                var p=run.Samples[i];
                Add(p.Seconds,"terminal voltage","V",p.NodeVolts[part.Node("P")]-p.NodeVolts[part.Node("N")],-m.V("maximumVolts"),m.V("maximumVolts"));
                Add(p.Seconds,"displacement","m",p.State(run.Layout,part,ElectrostaticModel.Position),-m.V("maximumPosition"),m.V("maximumPosition"));
                Add(p.Seconds,"actual electrode gap","m",m.Gap(p.State(run.Layout,part,ElectrostaticModel.Position)),m.V("minimumGap"),m.V("restGap")+m.V("maximumPosition"));
                Add(p.Seconds,"velocity","m/s",p.State(run.Layout,part,ElectrostaticModel.Velocity),-m.V("maximumVelocity"),m.V("maximumVelocity"));
                Add(p.Seconds,"absorption voltage","V",p.State(run.Layout,part,ElectrostaticModel.Absorption),-m.V("maximumVolts"),m.V("maximumVolts"));
                Add(p.Seconds,"internal temperature","K",p.State(run.Layout,part,ElectrostaticModel.Temperature),m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"endpoint chamber","K",part.Environment.At(p.Seconds),m.V("minimumKelvin"),m.V("maximumKelvin"));
                if(i==0) continue;
                var receipt=new ElectrostaticInterval(run,component,i).Reconstructed;
                Add(p.Seconds,"midpoint chamber","K",receipt.Ambient,m.V("minimumKelvin"),m.V("maximumKelvin"));
                Add(p.Seconds,"dielectric current","A",receipt.AbsorptionAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"opposing load force","N",receipt.LoadForce,-m.V("maximumForce"),m.V("maximumForce"));
                Add(p.Seconds,"endpoint opposing force","N",part.Drive.At(p.Seconds),-m.V("maximumForce"),m.V("maximumForce"));
                Add(p.Seconds,"terminal current","A",receipt.TerminalAmps,-m.V("maximumAmps"),m.V("maximumAmps"));
                Add(p.Seconds,"accepted interval","s",receipt.Step,0,m.V("maximumStep")*(1+1e-10));
            }
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual electrostatic constitutive support inventory; all supported: "+AllSupported+"\n");
            foreach(var group in Rows.GroupBy(p=>p.Coordinate))
            {
                var p=group.OrderBy(r=>r.FractionalMargin).First();
                text.AppendLine(group.Key+" ["+p.Unit+"]: range "+N(group.Min(r=>r.Actual))+" .. "+N(group.Max(r=>r.Actual))+"; closest normalized margin "+N(p.FractionalMargin)+" at "+N(p.Seconds)+" s");
            }
            text.AppendLine("Limits are assumption domains, not dielectric breakdown or mechanical stops, thermal protection, safe operating ratings, desurface or damage predictions. Values are refused rather than clipped. Retained endpoint and midpoint boundary checks cannot exclude unsampled trajectory extrema or certify real actuator safety.");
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
