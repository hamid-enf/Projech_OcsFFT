using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ThermoelectricHeatTerm
    {
        public string Face { get; }
        public string Mechanism { get; }
        public double SignedWork { get; }
        public double GrossIn { get; }
        public double GrossOut { get; }
        public double LargestAbsoluteWatts { get; }
        public double LargestAtSeconds { get; }
        internal ThermoelectricHeatTerm(string face,string mechanism,double net,double inward,double outward,double largest,double seconds)
        {
            Face=face;
            Mechanism=mechanism;
            SignedWork=net;
            GrossIn=inward;
            GrossOut=outward;
            LargestAbsoluteWatts=largest;
            LargestAtSeconds=seconds;
        }
    }
    public sealed class ThermoelectricHeatBudget
    {
        public IReadOnlyList<ThermoelectricHeatTerm> Terms { get; }
        public double HotSensibleIncrement { get; }
        public double ColdSensibleIncrement { get; }
        public double HotBalance => Terms.Where(p=>p.Face=="hot").Sum(p=>p.SignedWork)-HotSensibleIncrement;
        public double ColdBalance => Terms.Where(p=>p.Face=="cold").Sum(p=>p.SignedWork)-ColdSensibleIncrement;
        public ThermoelectricHeatBudget(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual noninitial module trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent reciprocal module required.");
            string[] mechanisms={"Peltier","half-Joule","half-insulation","internal-conduction","reservoir-contact"};
            var net=new double[2,5];
            var inward=new double[2,5];
            var outward=new double[2,5];
            var maximum=new double[2,5];
            var at=new double[2,5];
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                double dt=point.Seconds-run.Samples[index-1].Seconds;
                double hot=point.State(run.Layout,part,ThermoelectricModel.Hot),cold=point.State(run.Layout,part,ThermoelectricModel.Cold);
                double amps=point.State(run.Layout,part,ThermoelectricModel.Current);
                double volts=point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")];
                double joule=m.Resistance(hot,cold)*amps*amps;
                double leak=volts*volts/m.V("leakOhms");
                double conduction=m.V("conductance")*(hot-cold);
                double chamber=part.Environment.At((point.Seconds+run.Samples[index-1].Seconds)*.5);
                double[,] powers={
                    {m.V("seebeck")*hot*amps,.5*joule,.5*leak,-conduction,-m.V("hotAmbientConductance")*(hot-chamber-m.V("hotAmbientOffset"))},
                    {-m.V("seebeck")*cold*amps,.5*joule,.5*leak,conduction,-m.V("coldAmbientConductance")*(cold-chamber-m.V("coldAmbientOffset"))}
                };
                for(int face=0;face<2;face++)
                    for(int term=0;term<5;term++)
                    {
                        double watts=powers[face,term];
                        net[face,term]+=dt*watts;
                        inward[face,term]+=dt*Math.Max(0,watts);
                        outward[face,term]+=dt*Math.Max(0,-watts);
                        if(Math.Abs(watts)>maximum[face,term])
                        {
                            maximum[face,term]=Math.Abs(watts);
                            at[face,term]=point.Seconds;
                        }
                    }
            }
            var terms=new List<ThermoelectricHeatTerm>();
            for(int face=0;face<2;face++)
                for(int term=0;term<5;term++) terms.Add(new ThermoelectricHeatTerm(face==0?"hot":"cold",mechanisms[term],net[face,term],inward[face,term],outward[face,term],maximum[face,term],at[face,term]));
            Terms=terms.AsReadOnly();
            var first=run.Samples[0];
            var last=run.Samples.Last();
            HotSensibleIncrement=m.V("hotCapacity")*(last.State(run.Layout,part,ThermoelectricModel.Hot)-first.State(run.Layout,part,ThermoelectricModel.Hot));
            ColdSensibleIncrement=m.V("coldCapacity")*(last.State(run.Layout,part,ThermoelectricModel.Cold)-first.State(run.Layout,part,ThermoelectricModel.Cold));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual signed face-power decomposition\n");
            foreach(var group in Terms.GroupBy(p=>p.Face))
            {
                text.AppendLine(group.Key+" face, ranked by gross exchanged energy:");
                foreach(var term in group.OrderByDescending(p=>p.GrossIn+p.GrossOut)) text.AppendLine("  "+term.Mechanism+" | net "+N(term.SignedWork)+" J | gross in/out "+N(term.GrossIn)+" / "+N(term.GrossOut)+" J | peak magnitude "+N(term.LargestAbsoluteWatts)+" W at "+N(term.LargestAtSeconds)+" s");
            }
            text.AppendLine("Hot/cold heat-input minus actual sensible increment "+N(HotBalance)+" / "+N(ColdBalance)+" J");
            text.AppendLine("All terms are positive INTO the named face. Gross in/out retain cancellations and are not additional energy. Peltier terms are reversible signed conversion/transport, while half-Joule and half-insulation are dissipative. Internal conduction cancels between faces, but Peltier difference equals Seebeck electrical conversion and does not cancel. Ranking is descriptive of actual retained terms, not a counterfactual effect-on-output estimate or proof that omitted phenomena are negligible. No stamping evaluator or extra solve is invoked.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("face,mechanism,signed_into_face_J,gross_into_J,gross_out_J,largest_absolute_W,largest_at_s\n");
            foreach(var p in Terms) text.AppendLine(string.Join(",",p.Face,p.Mechanism,N(p.SignedWork),N(p.GrossIn),N(p.GrossOut),N(p.LargestAbsoluteWatts),N(p.LargestAtSeconds)));
            return text.ToString();
        }
    }
}
