using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class GeneralIcAnalogDecision
    {
        public double Lower { get; }
        public double Upper { get; }
        public double FirstMargin { get; }
        public double SecondMargin { get; }
        public double ResetMargin { get; }
        public int BeforeLatch { get; }
        public int ExpectedLatch { get; }
        public int CommittedLatch { get; }
        public bool Enabled { get; }
        public string Reason { get; }
        public bool Agrees => ExpectedLatch==CommittedLatch;
        internal GeneralIcAnalogDecision(double lower,double upper,double first,double second,double reset,int before,int expected,int actual,bool enabled,string reason)
        {
            Lower=lower;
            Upper=upper;
            FirstMargin=first;
            SecondMargin=second;
            ResetMargin=reset;
            BeforeLatch=before;
            ExpectedLatch=expected;
            CommittedLatch=actual;
            Enabled=enabled;
            Reason=reason;
        }
    }
    public sealed class GeneralIcAnalogDecisionReview
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public IReadOnlyList<GeneralIcAnalogDecision> Decisions { get; }
        public int MismatchCount { get; }
        public GeneralIcAnalogDecisionReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted analog-decision IC trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.GeneralIc??throw new ArgumentException("Actual retained IC required.");
            if(m.Function!=GeneralIcFunction.TimerLatch&&m.Function!=GeneralIcFunction.OpenDrainComparator) throw new ArgumentException("Timer/comparator analog-decision review does not substitute a logic-gate truth table.");
            var values=new List<GeneralIcAnalogDecision>();
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var sample=run.Samples[index];
                double V(string pin) => sample.NodeVolts[part.Node(pin)]-sample.NodeVolts[part.Node("VSS")];
                double A(string key) => previous.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                double B(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
                bool enabled=B("powered")!=0&&B("shutdown")==0;
                int prior=(int)A("latch"),expected=prior;
                if(A("powered")==0&&enabled) expected=(int)m.V("initialOutputWord");
                double first=0,second=0,reset=0;
                string reason="hold-prior-latch";
                if(m.Function==GeneralIcFunction.TimerLatch)
                {
                    first=V("CTRL")*.5-V("TRIG");
                    second=V("THRESH")-V("CTRL");
                    reset=V("RESET")-V("VDD")*m.V("resetFraction");
                    if(reset<=0) {expected=0;reason="reset-pin-dominates";}
                    else if(second>=0) {expected=0;reason="threshold-reset-dominates-trigger";}
                    else if(first>0) {expected=1;reason="trigger-sets-latch";}
                }
                else
                {
                    double difference=V("INP")-V("INN")-m.V("comparatorOffset");
                    first=difference-m.V("comparatorHysteresis")*.5;
                    second= -difference-m.V("comparatorHysteresis")*.5;
                    if(expected==0&&first>0) {expected=1;reason="positive-crossing-requests-open-drain";}
                    else if(expected!=0&&second>0) {expected=0;reason="negative-crossing-requests-sink";}
                }
                if(!enabled) {expected=0;reason="power-or-thermal-reset";}
                values.Add(new GeneralIcAnalogDecision(previous.Seconds,sample.Seconds,first,second,reset,prior,expected,(int)B("latch"),enabled,reason));
            }
            Component=component;
            Function=m.Function;
            Decisions=values.AsReadOnly();
            MismatchCount=values.Count(p=>!p.Agrees);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual analog threshold-decision witnesses / "+Component+" / "+Function+"\n");
            text.AppendLine("Represented accepted decisions = "+Decisions.Count+"; reconstructed latch mismatches = "+MismatchCount);
            text.AppendLine(Function==GeneralIcFunction.TimerLatch?"Margins [V]: first = CTRL/2 - TRIG; second = THRESH - CTRL; reset = RESET - resetFraction*VDD.":"Margins [V]: first = INP-INN-offset-hysteresis/2; second = -(INP-INN-offset)-hysteresis/2; reset column is unused.");
            foreach(var p in Decisions.Where(p=>p.ExpectedLatch!=p.BeforeLatch||!p.Agrees))
                text.AppendLine("("+N(p.Lower)+", "+N(p.Upper)+"] s: prior / expected / actual latch = "+p.BeforeLatch+" / "+p.ExpectedLatch+" / "+p.CommittedLatch+"; "+p.Reason+"; margins = "+N(p.FirstMargin)+" / "+N(p.SecondMargin)+" / "+N(p.ResetMargin)+" V");
            text.AppendLine("Every decision uses actual accepted pin potentials and original retained coefficients. It does not assign a fabricated exact analog crossing time inside the bracket. Threshold decisions are distinct from later delayed output transitions; an inertially cancelled request may never reach a driven output.");
            text.AppendLine("Agreement means independent reconstruction of this declared macro decision contract, not manufacturer comparator noise/offset calibration, trigger pulse-width qualification, metastability or a hidden RC oscillation law.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,function,lower_s,upper_s,first_margin_V,second_margin_V,reset_margin_V,before_latch,expected_latch,committed_latch,enabled,agrees,reason\n");
            foreach(var p in Decisions) text.AppendLine(string.Join(",",new[] {InstrumentationComplexSystem.Quote(Component),Function.ToString(),N(p.Lower),N(p.Upper),N(p.FirstMargin),N(p.SecondMargin),N(p.ResetMargin),p.BeforeLatch.ToString(CultureInfo.InvariantCulture),p.ExpectedLatch.ToString(CultureInfo.InvariantCulture),p.CommittedLatch.ToString(CultureInfo.InvariantCulture),p.Enabled.ToString(),p.Agrees.ToString(),p.Reason}));
            return text.ToString();
        }
    }
}
