using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkEvent
    {
        public int Index { get; }
        public double Seconds { get; }
        public string State { get; }
        public double Before { get; }
        public double After { get; }
        public double Supply { get; }
        public double Differential { get; }
        public double CommonMode { get; }
        public double Kelvin { get; }
        public string Meaning { get; }
        internal DifferentialLinkEvent(int index,double seconds,string state,double before,double after,double supply,double differential,double common,double kelvin,string meaning)
        {
            Index=index;
            Seconds=seconds;
            State=state;
            Before=before;
            After=after;
            Supply=supply;
            Differential=differential;
            CommonMode=common;
            Kelvin=kelvin;
            Meaning=meaning;
        }
    }
    public sealed class DifferentialLinkEvents
    {
        public IReadOnlyList<DifferentialLinkEvent> Events { get; }
        public double MaximumDecisionLag { get; }
        public int GraySamples { get; }
        public int OutputTransitions { get; }
        public int ThermalTrips { get; }
        public DifferentialLinkEvents(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted differential link history required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Actual independent link required.");
            var meanings=new Dictionary<string,string> {
                ["powered"]="Endpoint supply hysteresis; affects next accepted interval",
                ["shutdown"]="Endpoint thermal hysteresis; no irreversible damage or current limiting",
                ["driver-enabled"]="Actual DE and live power/thermal gate; all disabled paths retain leakage",
                ["receiver-enabled"]="Actual active-low REN and live power/thermal gate",
                ["D"]="Actual D Schmitt sample; gray interval holds last input state",
                ["DE"]="Actual DE Schmitt sample",
                ["REN"]="Actual active-low receiver-enable Schmitt sample",
                ["candidate"]="Differential Schmitt candidate, not yet committed RO bit",
                ["pending"]="Inertial receiver candidate delay active/cancelled",
                ["receiver"]="Committed internal receiver bit; RO terminal remains finite loaded rail output"
            };
            var rows=new List<DifferentialLinkEvent>();
            double lag=0;
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                var prior=run.Samples[index-1];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double supply=V("VDD"),differential=V("A")-V("B"),common=(V("A")+V("B"))*.5;
                double kelvin=point.State(run.Layout,part,DifferentialLinkModel.Temperature);
                foreach(var entry in meanings)
                {
                    double before=prior.NextMemory.Get(DifferentialLinkHybrid.Key(component,entry.Key));
                    double after=point.NextMemory.Get(DifferentialLinkHybrid.Key(component,entry.Key));
                    if(before==after) continue;
                    rows.Add(new DifferentialLinkEvent(index,point.Seconds,entry.Key,before,after,supply,differential,common,kelvin,entry.Value));
                }
                if(DifferentialLinkHybrid.Bit(prior.NextMemory,component,"pending"))
                {
                    double due=prior.NextMemory.Get(DifferentialLinkHybrid.Key(component,"due"));
                    if(point.Seconds>=due&&point.NextMemory.Get(DifferentialLinkHybrid.Key(component,"transitions"))>prior.NextMemory.Get(DifferentialLinkHybrid.Key(component,"transitions")))
                        lag=Math.Max(lag,point.Seconds-due);
                }
            }
            var final=run.Samples.Last().NextMemory;
            GraySamples=(int)final.Get(DifferentialLinkHybrid.Key(component,"gray-count"));
            OutputTransitions=(int)final.Get(DifferentialLinkHybrid.Key(component,"transitions"));
            ThermalTrips=(int)final.Get(DifferentialLinkHybrid.Key(component,"trips"));
            MaximumDecisionLag=lag;
            Events=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted differential link hybrid decisions\n");
            text.AppendLine("Gray pin samples "+GraySamples+" (per pin per endpoint); output transitions "+OutputTransitions+"; thermal trips "+ThermalTrips);
            text.AppendLine("Maximum retained due-to-commit receiver lag "+N(MaximumDecisionLag)+" s; no analog crossing interpolation or continuous-time timing guarantee");
            foreach(var row in Events)
                text.AppendLine(N(row.Seconds)+" s | "+row.State+" "+N(row.Before)+" -> "+N(row.After)+" | supply "+N(row.Supply)+" V | A-B "+N(row.Differential)+" V | CM "+N(row.CommonMode)+" V | "+N(row.Kelvin)+" K | "+row.Meaning);
            text.AppendLine("All rows derive from accepted NextMemory; interval reconstruction uses PREVIOUS NextMemory. A DE source edge need not instantly change the enabled state: actual finite pin storage/input threshold is solved first. Candidate reversal cancels an uncommitted pulse. These are sampled educational timings, not a manufacturer's propagation-delay qualification.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,state,before,after,supply_V,differential_V,common_mode_V,junction_K\n");
            foreach(var row in Events)
                text.AppendLine(string.Join(",",row.Index,N(row.Seconds),row.State,N(row.Before),N(row.After),N(row.Supply),N(row.Differential),N(row.CommonMode),N(row.Kelvin)));
            return text.ToString();
        }
    }
}
