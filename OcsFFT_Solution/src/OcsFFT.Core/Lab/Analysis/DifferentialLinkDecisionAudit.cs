using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkDecisionMismatch
    {
        public int Index { get; }
        public double Seconds { get; }
        public string State { get; }
        public double Expected { get; }
        public double Actual { get; }
        public double Residual => Actual-Expected;
        internal DifferentialLinkDecisionMismatch(int index,double seconds,string state,double expected,double actual)
        {
            Index=index;
            Seconds=seconds;
            State=state;
            Expected=expected;
            Actual=actual;
        }
    }
    public sealed class DifferentialLinkDecisionAudit
    {
        public string Component { get; }
        public int ComparedEndpoints { get; }
        public int ComparedStates { get; }
        public IReadOnlyList<DifferentialLinkDecisionMismatch> Mismatches { get; }
        public double MaximumTimeResidual { get; }
        public int UnsupportedCommonModeEndpoints { get; }
        public DifferentialLinkDecisionAudit(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted link trajectory required for independent decision reconstruction.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Actual independent differential link required.");
            Component=component;
            var rows=new List<DifferentialLinkDecisionMismatch>();
            int compared=0,unsupported=0;
            double timeResidual=0;
            double Read(int endpoint,string key) => run.Samples[endpoint].NextMemory.Get(DifferentialLinkHybrid.Key(component,key));
            bool Bit(int endpoint,string key) => Read(endpoint,key)!=0;
            void Compare(int endpoint,string key,double expected,bool time=false)
            {
                double actual=Read(endpoint,key),residual=Math.Abs(actual-expected);
                compared++;
                double tolerance=time?CoupledTimeGrid.Resolution(run.Samples[endpoint].Seconds,run.Document.Duration):0;
                if(time) timeResidual=Math.Max(timeResidual,residual);
                if(residual>tolerance) rows.Add(new DifferentialLinkDecisionMismatch(endpoint,run.Samples[endpoint].Seconds,key,expected,actual));
            }
            // Reconstruct endpoint decisions directly from the public law, not by calling Commit.
            for(int index=1;index<run.Samples.Count;index++)
            {
                var point=run.Samples[index];
                double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
                double supply=V("VDD"),kelvin=point.State(run.Layout,part,DifferentialLinkModel.Temperature);
                bool powered=Bit(index-1,"powered")?supply>model.V("powerOff"):supply>=model.V("powerOn");
                bool shutdown=Bit(index-1,"shutdown")?kelvin>model.V("restartKelvin"):kelvin>=model.V("shutdownKelvin");
                bool live=powered&&!shutdown;
                var inputs=new Dictionary<string,bool>(StringComparer.Ordinal);
                int gray=0;
                foreach(string pin in new[] {"D","DE","REN"})
                {
                    double volts=V(pin);
                    bool decision;
                    if(supply<=0||volts<=model.V("logicLow")*supply) decision=false;
                    else if(volts>=model.V("logicHigh")*supply) decision=true;
                    else {decision=Bit(index-1,pin);gray++;}
                    inputs.Add(pin,decision);
                    Compare(index,pin,decision?1:0);
                }
                Compare(index,"powered",powered?1:0);
                Compare(index,"shutdown",shutdown?1:0);
                Compare(index,"driver-enabled",live&&inputs["DE"]?1:0);
                Compare(index,"receiver-enabled",live&&!inputs["REN"]?1:0);
                Compare(index,"gray-count",Read(index-1,"gray-count")+gray);
                Compare(index,"trips",Read(index-1,"trips")+(shutdown&&!Bit(index-1,"shutdown")?1:0));
                Compare(index,"last-commit",point.Seconds,true);
                double candidate=Read(index-1,"candidate"),receiver=Read(index-1,"receiver"),pending=Read(index-1,"pending"),due=Read(index-1,"due");
                double decisions=Read(index-1,"decisions"),transitions=Read(index-1,"transitions");
                if(!live)
                {
                    candidate=model.V("initialReceiver");
                    receiver=model.V("initialReceiver");
                    pending=0;
                }
                else
                {
                    double common=(V("A")+V("B"))*.5;
                    if(!inputs["REN"]&&(common<model.V("commonModeLow")||common>model.V("commonModeHigh"))) unsupported++;
                    double differential=V("A")-V("B")+model.V("receiverOffset"),half=model.V("receiverHysteresis")*.5;
                    double desired=differential>=half?1:differential<=-half?0:candidate;
                    decisions++;
                    if(desired!=candidate)
                    {
                        candidate=desired;
                        pending=desired!=receiver?1:0;
                        due=point.Seconds+model.V(desired!=0?"receiverRise":"receiverFall");
                    }
                    if(pending!=0&&due<=point.Seconds)
                    {
                        receiver=candidate;
                        pending=0;
                        transitions++;
                    }
                }
                Compare(index,"candidate",candidate);
                Compare(index,"receiver",receiver);
                Compare(index,"pending",pending);
                Compare(index,"due",due,true);
                Compare(index,"decisions",decisions);
                Compare(index,"transitions",transitions);
            }
            ComparedEndpoints=run.Samples.Count-1;
            ComparedStates=compared;
            UnsupportedCommonModeEndpoints=unsupported;
            MaximumTimeResidual=timeResidual;
            Mismatches=rows.AsReadOnly();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" independently reconstructed retained endpoint decision audit\n");
            text.AppendLine("Compared endpoints "+ComparedEndpoints+"; individual state comparisons "+ComparedStates+"; mismatches "+Mismatches.Count+"; unsupported enabled common-mode endpoints "+UnsupportedCommonModeEndpoints);
            text.AppendLine("Maximum absolute time-state residual "+N(MaximumTimeResidual)+" s; bit/counter comparisons exact, deadline comparisons use shared time resolution");
            foreach(var row in Mismatches)
                text.AppendLine("#"+row.Index+" at "+N(row.Seconds)+" s | "+row.State+" | expected "+N(row.Expected)+" | actual "+N(row.Actual));
            text.AppendLine("Reconstruction reads the preceding retained NextMemory and actual endpoint pin/temperature values and directly applies published threshold/delay equations without calling the production Commit routine. It checks local state transitions, not the physical validity of those endpoint values or the independence of their numerical solution. No hidden continuous crossings, transistor behavior, standard compliance or commercial profile are established. This report is authored production analysis; creating it in the UI is a runtime action, not a claim it was executed during source development.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,state,expected,actual,residual\n");
            foreach(var row in Mismatches)
                text.AppendLine(string.Join(",",row.Index,N(row.Seconds),row.State,N(row.Expected),N(row.Actual),N(row.Residual)));
            return text.ToString();
        }
    }
}
