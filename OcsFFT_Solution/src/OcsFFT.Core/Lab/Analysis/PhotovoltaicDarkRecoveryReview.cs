using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PhotovoltaicDarkRecoveryRow
    {
        public double Start { get; }
        public double End { get; }
        public double OldCharge { get; }
        public double ActualCharge { get; }
        public double ContinuousLocalCharge { get; }
        public double LocalDifference => ActualCharge-ContinuousLocalCharge;
        public double LinearOnlyUpperBound { get; }
        public double CollectionRate { get; }
        public double RecombinationRate { get; }
        public double StoredEnergy { get; }
        internal PhotovoltaicDarkRecoveryRow(PhysicalAssemblyRun run,string component,int endpoint)
        {
            var part=run.Document.Components.Single(c=>c.Id==component);
            var m=part.Analog?.Photovoltaic??throw new ArgumentException("Independent photovoltaic carrier model required.");
            var p=run.Samples[endpoint];
            var old=run.Samples[endpoint-1];
            Start=old.Seconds;
            End=p.Seconds;
            double light=part.Drive.At((Start+End)*.5);
            if(light!=0) throw new ArgumentException("Exact dark midpoint illumination required for dark-recovery receipt.");
            OldCharge=old.State(run.Layout,part,PhotovoltaicModel.Carrier);
            ActualCharge=p.State(run.Layout,part,PhotovoltaicModel.Carrier);
            double a=m.V("bimolecular"),b=1/m.V("collectionSeconds")+1/m.V("recombinationSeconds");
            double decay=Math.Exp(-b*(End-Start));
            ContinuousLocalCharge=OldCharge*decay/(1+a*OldCharge*(1-decay)/b);
            LinearOnlyUpperBound=OldCharge*decay;
            CollectionRate=ActualCharge/m.V("collectionSeconds");
            RecombinationRate=ActualCharge/m.V("recombinationSeconds")+a*ActualCharge*ActualCharge;
            StoredEnergy=m.V("gapEv")*ActualCharge;
        }
    }
    public sealed class PhotovoltaicDarkRecoveryReview
    {
        public IReadOnlyList<PhotovoltaicDarkRecoveryRow> Rows { get; }
        public int ExcludedIlluminatedIntervals { get; }
        public int ExcludedEdgeIntervals { get; }
        public PhotovoltaicDarkRecoveryReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual retained carrier trajectory required.");
            var part=run.Document.Components.Single(c=>c.Id==component);
            if(part.Analog?.Photovoltaic==null) throw new ArgumentException("Independent photovoltaic junction required.");
            var rows=new List<PhotovoltaicDarkRecoveryRow>();
            int lit=0,edgeIntervals=0;
            double resolution=CoupledTimeGrid.Resolution(run.Document.Duration,run.Document.Duration);
            for(int i=1;i<run.Samples.Count;i++)
            {
                double before=run.Samples[i-1].Seconds,after=run.Samples[i].Seconds;
                if(part.Drive.At((before+after)*.5)!=0) {lit++;continue;}
                bool edge=false;
                if(part.Drive.Timeline!=null) edge=part.Drive.Timeline.Edges.Any(e=>e.Seconds>before+resolution&&e.Seconds<after-resolution);
                else if(part.Drive.Before!=part.Drive.During)
                    edge=new[] {part.Drive.On,part.Drive.Off,part.Drive.On+part.Drive.RampSeconds,part.Drive.Off+part.Drive.RampSeconds}.Any(t=>t>before+resolution&&t<after-resolution);
                if(edge) {edgeIntervals++;continue;}
                rows.Add(new PhotovoltaicDarkRecoveryRow(run,component,i));
            }
            Rows=rows.AsReadOnly();
            ExcludedIlluminatedIntervals=lit;
            ExcludedEdgeIntervals=edgeIntervals;
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual dark carrier recovery versus one-interval continuous local solution\n");
            text.AppendLine("Dark accepted intervals "+Rows.Count+"; excluded illuminated / edge-straddling intervals "+ExcludedIlluminatedIntervals+" / "+ExcludedEdgeIntervals);
            if(Rows.Count>0)
            {
                text.AppendLine("Maximum actual-BE versus local continuous-charge difference "+N(Rows.Max(p=>Math.Abs(p.LocalDifference)))+" C");
                text.AppendLine("Remaining excess-pair energy at last selected dark endpoint "+N(Rows.Last().StoredEnergy)+" J");
            }
            text.AppendLine("For qdot=-b*q-a*q², the continuous local solution is q0*exp(-b*dt)/(1+a*q0*(1-exp(-b*dt))/b). Each comparison restarts from the actual previous endpoint; it is not a rerun continuous reference trajectory or accumulated global error estimate. Electrical/thermal coupling does not alter this explicitly fixed-lifetime population law. Finite collection current can persist in darkness because declared carriers remain. No dark-current noise, trapping-tail distribution, diffusion transport, measured afterglow or timestep convergence is inferred. No candidate dark interval is also reported as illuminated.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_s,end_s,old_carrier_C,actual_carrier_C,continuous_local_C,local_difference_C,linear_only_bound_C,collection_A,recombination_A,carrier_store_J\n");
            foreach(var p in Rows) text.AppendLine(string.Join(",",N(p.Start),N(p.End),N(p.OldCharge),N(p.ActualCharge),N(p.ContinuousLocalCharge),N(p.LocalDifference),N(p.LinearOnlyUpperBound),N(p.CollectionRate),N(p.RecombinationRate),N(p.StoredEnergy)));
            return text.ToString();
        }
    }
}
