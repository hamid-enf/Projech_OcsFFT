using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ShuntReferenceRegulationWindow
    {
        public double Start { get; }
        public double End { get; }
        public double MeanVolts { get; }
        public double MinimumVolts { get; }
        public double MaximumVolts { get; }
        public double MeanKnee { get; }
        public double MeanLeadAmps { get; }
        public double MeanAvalancheAmps { get; }
        public double MeanChargeAmps { get; }
        public double MeanHeat { get; }
        public double MeanKelvin { get; }
        public double MaximumEndpointSlope { get; }
        public double AvalancheActiveFraction { get; }
        public double MeanLeadDrop { get; }
        public double MeanOverdrive { get; }
        internal ShuntReferenceRegulationWindow(PhysicalAssemblyRun run,string component,int first,int last)
        {
            if(first<0||last<=first||last>=run.Samples.Count) throw new ArgumentException("Actual nonempty retained regulation window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.ShuntReference??throw new ArgumentException("Independent shunt reference required.");
            Start=run.Samples[first].Seconds;
            End=run.Samples[last].Seconds;
            double duration=End-Start,vsum=0,ksum=0,lead=0,av=0,charge=0,heat=0,temp=0,active=0,drop=0,over=0,min=double.PositiveInfinity,max=double.NegativeInfinity,slope=0;
            for(int i=first+1;i<=last;i++)
            {
                var p=new ShuntReferenceInterval(run,component,i).Reconstructed;
                double old=run.Samples[i-1].NodeVolts[part.Node("P")]-run.Samples[i-1].NodeVolts[part.Node("N")];
                double dt=p.Step;
                vsum+=dt*p.Volts;
                ksum+=dt*m.Knee(p.Kelvin);
                lead+=dt*p.LeadAmps;
                av+=dt*p.AvalancheAmps;
                charge+=dt*p.ChargeAmps;
                heat+=dt*p.Heat;
                temp+=dt*p.Kelvin;
                drop+=dt*(p.Volts-p.JunctionVolts);
                over+=dt*(p.JunctionVolts-m.Knee(p.Kelvin));
                if(p.AvalancheAmps>0) active+=dt;
                min=Math.Min(min,Math.Min(old,p.Volts));
                max=Math.Max(max,Math.Max(old,p.Volts));
                slope=Math.Max(slope,Math.Abs(p.Volts-old)/dt);
            }
            MeanVolts=vsum/duration;
            MeanKnee=ksum/duration;
            MeanLeadAmps=lead/duration;
            MeanAvalancheAmps=av/duration;
            MeanChargeAmps=charge/duration;
            MeanHeat=heat/duration;
            MeanKelvin=temp/duration;
            MeanLeadDrop=drop/duration;
            MeanOverdrive=over/duration;
            AvalancheActiveFraction=active/duration;
            MinimumVolts=min;
            MaximumVolts=max;
            MaximumEndpointSlope=slope;
        }
    }
    public sealed class ShuntReferenceRegulationReview
    {
        public ShuntReferenceRegulationWindow Before { get; }
        public ShuntReferenceRegulationWindow After { get; }
        public double ActualOutputChange => After.MeanVolts-Before.MeanVolts;
        public double KneeContribution => After.MeanKnee-Before.MeanKnee;
        public double LeadContribution => After.MeanLeadDrop-Before.MeanLeadDrop;
        public double OverdriveContribution => After.MeanOverdrive-Before.MeanOverdrive;
        public double DecompositionResidual => ActualOutputChange-KneeContribution-LeadContribution-OverdriveContribution;
        public ShuntReferenceRegulationReview(PhysicalAssemblyRun run,string component,int firstStart,int firstEnd,int secondStart,int secondEnd)
        {
            if(run==null||firstEnd>secondStart) throw new ArgumentException("Ordered actual disjoint regulation windows required.");
            Before=new ShuntReferenceRegulationWindow(run,component,firstStart,firstEnd);
            After=new ShuntReferenceRegulationWindow(run,component,secondStart,secondEnd);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual loaded shunt-reference window comparison\n");
            foreach(var p in new[] {Before,After})
            {
                text.AppendLine("Window ["+N(p.Start)+", "+N(p.End)+"] s: mean / min / max "+N(p.MeanVolts)+" / "+N(p.MinimumVolts)+" / "+N(p.MaximumVolts)+" V");
                text.AppendLine("Mean thermal knee / lead drop / signed junction overdrive "+N(p.MeanKnee)+" / "+N(p.MeanLeadDrop)+" / "+N(p.MeanOverdrive)+" V");
                text.AppendLine("Mean lead / avalanche / charge current "+N(p.MeanLeadAmps)+" / "+N(p.MeanAvalancheAmps)+" / "+N(p.MeanChargeAmps)+" A; avalanche-active time fraction "+N(p.AvalancheActiveFraction));
                text.AppendLine("Mean heat / die "+N(p.MeanHeat)+" W / "+N(p.MeanKelvin)+" K; maximum endpoint output slope "+N(p.MaximumEndpointSlope)+" V/s");
            }
            text.AppendLine("Actual output mean change "+N(ActualOutputChange)+" V = thermal knee "+N(KneeContribution)+" + lead "+N(LeadContribution)+" + signed overdrive "+N(OverdriveContribution)+"; residual "+N(DecompositionResidual)+" V");
            text.AppendLine("The decomposition is a voltage identity, not causal attribution from separate interventions. No settled-state detection, ppm drift, regulation percentage, precision grade, ripple rejection or linear line/load regulation is certified. Nonzero charge current and endpoint slope can expose unsettled selected windows. No nominal knee is substituted for actual loaded voltage.");
            return text.ToString();
        }
    }
}
