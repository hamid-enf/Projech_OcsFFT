using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TrackHoldAbsorptionRow
    {
        public int Endpoint { get; }
        public double Seconds { get; }
        public double Hold { get; }
        public double Absorption { get; }
        public double ConditionalAbsorption { get; }
        public double CurrentIntoDielectric { get; }
        public double ResistorHeat { get; }
        public double FieldIncrement { get; }
        public double Defect { get; }
        public double KclCharge { get; }
        public double ConditionalError => Absorption-ConditionalAbsorption;
        internal TrackHoldAbsorptionRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog.TrackHold;
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            double dt=point.Seconds-previous.Seconds;
            Endpoint=endpoint;
            Seconds=point.Seconds;
            Hold=point.NodeVolts[part.Node("H")]-point.NodeVolts[part.Node("VSS")];
            Absorption=point.State(run.Layout,part,TrackHoldModel.Absorption);
            double old=previous.State(run.Layout,part,TrackHoldModel.Absorption),c=m.V("absorptionFarads"),r=m.V("absorptionOhms");
            ConditionalAbsorption=(c*old+dt*Hold/r)/(c+dt/r);
            CurrentIntoDielectric=(Hold-Absorption)/r;
            ResistorHeat=dt*(Hold-Absorption)*CurrentIntoDielectric;
            FieldIncrement=.5*c*(Absorption*Absorption-old*old);
            Defect=.5*c*(Absorption-old)*(Absorption-old);
            KclCharge=c*(Absorption-old)-dt*CurrentIntoDielectric;
        }
    }
    public sealed class TrackHoldAbsorptionReview
    {
        public IReadOnlyList<TrackHoldAbsorptionRow> Rows { get; }
        public TrackHoldAbsorptionReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty dielectric-memory window required.");
            if(run.Document.Components.Single(p=>p.Id==component).Analog?.TrackHold==null) throw new ArgumentException("Independent track/hold required.");
            Rows=Array.AsReadOnly(Enumerable.Range(first+1,end-first).Select(i=>new TrackHoldAbsorptionRow(run,component,i)).ToArray());
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual dielectric-memory equation and rebound source\n");
            text.AppendLine("Maximum actual minus conditional scalar DA voltage "+N(Rows.Max(p=>Math.Abs(p.ConditionalError)))+" V; maximum DA charge KCL "+N(Rows.Max(p=>Math.Abs(p.KclCharge)))+" C");
            text.AppendLine("Physical DA resistor heat "+N(Rows.Sum(p=>p.ResistorHeat))+" J; DA field increment "+N(Rows.Sum(p=>p.FieldIncrement))+" J; numerical DA BE defect "+N(Rows.Sum(p=>p.Defect))+" J");
            text.AppendLine("Conditional formula holds actual H fixed: vDA=(C*vOld+dt*H/R)/(C+dt/R). The actual coupled H solve is not replaced. Negative current means stored dielectric field returns charge to H and can cause rebound; no ideal restoration pulse is injected. One R-C branch is an explicit educational Debye-like approximation, not a measured distributed dielectric relaxation spectrum, soakage percentage or manufacturer hold-step qualification. Initial DA field can differ from H by declared assumption.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,H_V,DA_V,conditional_DA_V,H_to_DA_A,resistor_heat_J,DA_increment_J,DA_BE_J,DA_KCL_C\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",p.Endpoint,N(p.Seconds),N(p.Hold),N(p.Absorption),N(p.ConditionalAbsorption),N(p.CurrentIntoDielectric),N(p.ResistorHeat),N(p.FieldIncrement),N(p.Defect),N(p.KclCharge)));
            return text.ToString();
        }
    }
}
