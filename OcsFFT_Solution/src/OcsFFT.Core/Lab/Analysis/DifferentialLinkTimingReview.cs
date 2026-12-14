using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkDelayBracket
    {
        public bool Rising { get; }
        public double BusBefore { get; }
        public double BusAfter { get; }
        public double CommitSeconds { get; }
        public double DelayLower => CommitSeconds-BusAfter;
        public double DelayUpper => CommitSeconds-BusBefore;
        public int BusEndpoint { get; }
        public int CommitEndpoint { get; }
        internal DifferentialLinkDelayBracket(bool rising,double before,double after,double commit,int busEndpoint,int commitEndpoint)
        {
            Rising=rising;
            BusBefore=before;
            BusAfter=after;
            CommitSeconds=commit;
            BusEndpoint=busEndpoint;
            CommitEndpoint=commitEndpoint;
        }
    }
    public sealed class DifferentialLinkTimingReview
    {
        public string Component { get; }
        public IReadOnlyList<DifferentialLinkDelayBracket> Delays { get; }
        public int UnmatchedTransitions { get; }
        public int CancelledCandidates { get; }
        public double MaximumCommitOvershoot { get; }
        public DifferentialLinkTimingReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted receiver history required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Actual independent differential link required.");
            Component=component;
            var delays=new List<DifferentialLinkDelayBracket>();
            int candidateEndpoint=-1,cancelled=0,unmatched=0;
            double overshoot=0;
            bool Bit(int index,string name) => DifferentialLinkHybrid.Bit(run.Samples[index].NextMemory,component,name);
            double M(int index,string name) => run.Samples[index].NextMemory.Get(DifferentialLinkHybrid.Key(component,name));
            double D(int index) => run.Samples[index].NodeVolts[part.Node("A")]-run.Samples[index].NodeVolts[part.Node("B")]+model.V("receiverOffset");
            for(int index=1;index<run.Samples.Count;index++)
            {
                bool candidate=Bit(index,"candidate"),oldCandidate=Bit(index-1,"candidate");
                bool pending=Bit(index,"pending"),oldPending=Bit(index-1,"pending");
                bool receiver=Bit(index,"receiver"),oldReceiver=Bit(index-1,"receiver");
                if(candidate!=oldCandidate)
                {
                    if(oldPending) cancelled++;
                    candidateEndpoint=pending?index:-1;
                }
                if(!Bit(index,"powered")||Bit(index,"shutdown"))
                {
                    if(oldPending) cancelled++;
                    candidateEndpoint=-1;
                    continue;
                }
                if(receiver==oldReceiver) continue;
                double due=M(index-1,"due");
                overshoot=Math.Max(overshoot,run.Samples[index].Seconds-due);
                if(candidateEndpoint<1||receiver!=candidate)
                {
                    unmatched++;
                    continue;
                }
                double half=model.V("receiverHysteresis")*.5;
                double level=receiver?half:-half,before=D(candidateEndpoint-1),after=D(candidateEndpoint);
                bool bracket=receiver?before<level&&after>=level:before>level&&after<=level;
                if(!bracket)
                {
                    unmatched++;
                    candidateEndpoint=-1;
                    continue;
                }
                delays.Add(new DifferentialLinkDelayBracket(receiver,run.Samples[candidateEndpoint-1].Seconds,run.Samples[candidateEndpoint].Seconds,run.Samples[index].Seconds,candidateEndpoint,index));
                candidateEndpoint=-1;
            }
            Delays=delays.AsReadOnly();
            UnmatchedTransitions=unmatched;
            CancelledCandidates=cancelled;
            MaximumCommitOvershoot=Math.Max(0,overshoot);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual sampled bus-threshold to internal receiver-commit brackets\n");
            text.AppendLine("Matched commits "+Delays.Count+"; unmatched commits "+UnmatchedTransitions+"; cancelled pending candidates "+CancelledCandidates+"; largest retained due overshoot "+N(MaximumCommitOvershoot)+" s");
            foreach(var row in Delays)
                text.AppendLine((row.Rising?"Rising":"Falling")+" | bus threshold in ["+N(row.BusBefore)+", "+N(row.BusAfter)+"] s | commit "+N(row.CommitSeconds)+" s | delay in ["+N(row.DelayLower)+", "+N(row.DelayUpper)+"] s");
            text.AppendLine("Receiver threshold includes actual model offset and direction-dependent Schmitt boundary. Only a candidate with a consecutive-endpoint threshold bracket is paired; power-up in a preexisting level is unmatched. This is internal bit latency, not RO loaded voltage threshold delay, source-to-receiver propagation, protocol latency or manufacturer timing. Candidate reversal cancels pending inertial decisions. Unseen between-endpoint recrossings remain unknown.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("rising,bus_endpoint,commit_endpoint,bus_before_s,bus_after_s,commit_s,delay_lower_s,delay_upper_s\n");
            foreach(var row in Delays)
                text.AppendLine(string.Join(",",row.Rising?"1":"0",row.BusEndpoint,row.CommitEndpoint,N(row.BusBefore),N(row.BusAfter),N(row.CommitSeconds),N(row.DelayLower),N(row.DelayUpper)));
            return text.ToString();
        }
    }
}
