using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerTransportRow
    {
        public int Index { get; }
        public double Start { get; }
        public double End { get; }
        public double EmittedWatts { get; }
        public double PreviousJoules { get; }
        public double ActualJoules { get; }
        public double BackwardEulerJoules { get; }
        public double HeldEmissionReferenceJoules { get; }
        public double AbsorbedJoules { get; }
        public double EscapedJoules { get; }
        public double RecurrenceResidual => ActualJoules-BackwardEulerJoules;
        public double HeldReferenceDifference => ActualJoules-HeldEmissionReferenceJoules;
        public double Closure => ActualJoules-PreviousJoules-(End-Start)*EmittedWatts+AbsorbedJoules+EscapedJoules;
        internal OpticalCouplerTransportRow(int index,OpticalCouplerInterval p,double previous,double tau,double heldReference)
        {
            Index=index;
            Start=p.Start;
            End=p.End;
            EmittedWatts=p.Emitted;
            PreviousJoules=previous;
            ActualJoules=p.OpticalEnergy;
            BackwardEulerJoules=(previous+(End-Start)*EmittedWatts)/(1+(End-Start)/tau);
            HeldEmissionReferenceJoules=heldReference;
            AbsorbedJoules=(End-Start)*p.Absorbed;
            EscapedJoules=(End-Start)*p.Escaped;
        }
    }
    public sealed class OpticalCouplerTransportReview
    {
        public double InitialJoules { get; }
        public double FinalJoules { get; }
        public double EmittedJoules { get; }
        public double AbsorbedJoules { get; }
        public double EscapedJoules { get; }
        public double ResidenceSeconds { get; }
        public IReadOnlyList<OpticalCouplerTransportRow> Rows { get; }
        public double Closure => FinalJoules-InitialJoules-EmittedJoules+AbsorbedJoules+EscapedJoules;
        public OpticalCouplerTransportReview(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty retained optical transport window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.OpticalCoupler??throw new ArgumentException("Actual joule-valued optical reservoir required.");
            ResidenceSeconds=m.V("opticalSeconds");
            InitialJoules=run.Samples[first].State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            double reference=InitialJoules,emitted=0,absorbed=0,escaped=0;
            var rows=new List<OpticalCouplerTransportRow>();
            for(int index=first+1;index<=end;index++)
            {
                var p=new OpticalCouplerInterval(run,component,index);
                double previous=run.Samples[index-1].State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
                double decay=Math.Exp(-p.Step/ResidenceSeconds);
                reference=reference*decay+p.Emitted*ResidenceSeconds*(1-decay);
                rows.Add(new OpticalCouplerTransportRow(index,p,previous,ResidenceSeconds,reference));
                emitted+=p.Step*p.Emitted;
                absorbed+=p.Step*p.Absorbed;
                escaped+=p.Step*p.Escaped;
            }
            FinalJoules=run.Samples[end].State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            EmittedJoules=emitted;
            AbsorbedJoules=absorbed;
            EscapedJoules=escaped;
            Rows=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual optical inventory / drain / recurrence reconstruction\n");
            text.AppendLine("Residence coefficient "+N(ResidenceSeconds)+" s; initial/final inventory "+N(InitialJoules)+" / "+N(FinalJoules)+" J");
            text.AppendLine("Actual emitted/absorbed/escaped energy "+N(EmittedJoules)+" / "+N(AbsorbedJoules)+" / "+N(EscapedJoules)+" J; transport closure "+N(Closure)+" J");
            text.AppendLine("Maximum independent BE recurrence residual "+N(Rows.Max(p=>Math.Abs(p.RecurrenceResidual)))+" J; maximum difference from separately held-emission exponential reference "+N(Rows.Max(p=>Math.Abs(p.HeldReferenceDifference)))+" J");
            text.AppendLine("Actual recurrence Unew=(Uold+dt*Pemitted)/(1+dt/tau) preserves nonnegative inventory for nonnegative emitted power. Detector absorption and escaped light sum to Unew/tau and are not duplicated energy losses. The exponential witness holds each ACTUAL endpoint emission constant over its preceding interval; it is not a re-solved electrical/thermal trajectory, a finer coupled solution or evidence of exact physical propagation. Initial light can feed absorption after an unpowered LED; its energy is declared at the start, never supplied for free.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,start_s,end_s,emitted_W,previous_J,actual_J,BE_recurrence_J,held_emission_exponential_J,absorbed_J,escaped_J,recurrence_residual_J,held_reference_difference_J,closure_J\n");
            foreach(var row in Rows)
                text.AppendLine(string.Join(",",row.Index,N(row.Start),N(row.End),N(row.EmittedWatts),N(row.PreviousJoules),N(row.ActualJoules),N(row.BackwardEulerJoules),N(row.HeldEmissionReferenceJoules),N(row.AbsorbedJoules),N(row.EscapedJoules),N(row.RecurrenceResidual),N(row.HeldReferenceDifference),N(row.Closure)));
            return text.ToString();
        }
    }
}
