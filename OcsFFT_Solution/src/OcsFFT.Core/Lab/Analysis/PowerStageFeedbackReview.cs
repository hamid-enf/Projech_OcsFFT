using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageFeedbackWitness
    {
        public double Seconds { get; }
        public double Step { get; }
        public double Output { get; }
        public double ActualRamp { get; }
        public double Reference { get; }
        public double Sense { get; }
        public double Gate { get; }
        public double SenseShuntAmps { get; }
        public double ExtraLoadAmps { get; }
        public double SummingNodeResidual { get; }
        public double SenseLawResidual { get; }
        public bool ExpectedFault { get; }
        public bool RetainedFault { get; }
        public bool FaultMatches => ExpectedFault==RetainedFault;
        public bool IntervalGateRequest { get; }
        internal PowerStageFeedbackWitness(PhysicalAssemblyRun run,int index)
        {
            var sample=run.Samples[index];
            var before=run.Samples[index-1];
            var controller=run.Document.Components.Single(p=>p.Id=="controller");
            var model=controller.Analog?.GeneralIc??throw new ArgumentException("Actual PWM controller required.");
            if(model.Function!=GeneralIcFunction.ExternalRampPwm) throw new ArgumentException("This independent feedback review requires the explicit external-ramp controller law.");
            double V(string pin) => sample.NodeVolts[controller.Node(pin)]-sample.NodeVolts[controller.Node("VSS")];
            double Old(string key) => before.NextMemory.Get(GeneralIcHybrid.Key(controller.Id,key));
            double Now(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(controller.Id,key));
            var feedback=run.Document.Components.Single(p=>p.Id=="feedback-summing");
            var injection=run.Document.Components.Single(p=>p.Id=="ramp-summing");
            var shunt=run.Document.Components.Single(p=>p.Id=="sense-shunt");
            var extra=run.Document.Components.Single(p=>p.Id=="extra-load");
            foreach(var resistor in new[] {feedback,injection,shunt,extra})
                if(resistor.Primitive!=AssemblyPrimitive.Resistor) throw new ArgumentException("Actual separately retained feedback/sense/load resistors required; no replacement law is guessed.");
            if(controller.Node("RAMP")!=feedback.Node("N")||controller.Node("RAMP")!=injection.Node("N"))
                throw new ArgumentException("Actual summing resistor endpoints must still share the selected PWM RAMP node.");
            if(controller.Node("CS")!=shunt.Node("P")||controller.Node("VSS")!=shunt.Node("N"))
                throw new ArgumentException("Actual CS must still span the retained low-side sense shunt.");
            Seconds=sample.Seconds;
            Step=sample.Seconds-before.Seconds;
            Output=sample.NodeVolts[feedback.Node("P")]-sample.NodeVolts[controller.Node("VSS")];
            ActualRamp=V("RAMP");
            Reference=V("DEMAND");
            Sense=V("CS");
            Gate=V("GATE");
            SenseShuntAmps=sample.TerminalCurrents[shunt.Id+":P"];
            ExtraLoadAmps=sample.TerminalCurrents[extra.Id+":P"];
            double feedbackCurrent=(sample.NodeVolts[feedback.Node("N")]-sample.NodeVolts[feedback.Node("P")])/feedback.Value.Typ;
            double rampCurrent=(sample.NodeVolts[injection.Node("N")]-sample.NodeVolts[injection.Node("P")])/injection.Value.Typ;
            SummingNodeResidual=feedbackCurrent+rampCurrent+sample.TerminalCurrents[controller.Id+":RAMP"];
            SenseLawResidual=SenseShuntAmps-Sense/shunt.Value.Typ;
            bool resetWas=Old("input.RESETN")!=0;
            double supply=V("VDD");
            double resetV=V("RESETN");
            bool reset=resetV<=supply*model.V("inputLowFraction")?false:resetV>=supply*model.V("inputHighFraction")?true:resetWas;
            bool enabled=Now("powered")!=0&&Now("shutdown")==0;
            bool expected=enabled&&reset&&(Old("peripheral.fault")!=0||Sense>=model.V("currentSenseLimit"));
            ExpectedFault=expected;
            RetainedFault=Now("peripheral.fault")!=0;
            IntervalGateRequest=sample.Observation(controller.Id,"general-ic.interval-enabled")!=0&&((int)sample.Observation(controller.Id,"general-ic.interval-driven-word")&1)!=0;
        }
    }
    public sealed class PowerStageFeedbackReview
    {
        public IReadOnlyList<PowerStageFeedbackWitness> Points { get; }
        public int FaultMismatchCount { get; }
        public double MaximumSummingResidual { get; }
        public double MaximumSenseResidual { get; }
        public PowerStageFeedbackReview(PhysicalAssemblyRun run)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted feedback experiment required.");
            var points=new List<PowerStageFeedbackWitness>();
            for(int index=1;index<run.Samples.Count;index++) points.Add(new PowerStageFeedbackWitness(run,index));
            Points=points.AsReadOnly();
            FaultMismatchCount=points.Count(p=>!p.FaultMatches);
            MaximumSummingResidual=points.Max(p=>Math.Abs(p.SummingNodeResidual));
            MaximumSenseResidual=points.Max(p=>Math.Abs(p.SenseLawResidual));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Independent actual resistive-feedback / shunt-fault review\n");
            text.AppendLine("Accepted intervals = "+Points.Count+"; fault-latch decision mismatches = "+FaultMismatchCount);
            text.AppendLine("Actual summing-node KCL / sense-resistor law residual = "+N(MaximumSummingResidual)+" / "+N(MaximumSenseResidual)+" A");
            text.AppendLine("Actual sensed shunt current peak = "+N(Points.Max(p=>Math.Abs(p.SenseShuntAmps)))+" A; actual additional-load peak = "+N(Points.Max(p=>Math.Abs(p.ExtraLoadAmps)))+" A");
            text.AppendLine("The output feeds an actual summing resistor into the externally generated ramp node. Load changes alter that node through solved current/voltage; no reference target is imposed on output. CS measures actual shunt voltage, and over-threshold faults latch until the real RESETN source is low. Fault disables requested switching only after accepted decisions/delays; it never clips inductor current ideally.");
            text.AppendLine("This is an explicit proportional ramp-feedback educational experiment, not a compensated commercial controller, cycle-by-cycle peak-current regulator, loop-stability guarantee or automatic fault-safe boost supply. Boost still has a passive input-to-output rectifier path when its switch is disabled.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("seconds,step_s,output_V,ramp_sum_V,demand_V,sense_V,gate_V,shunt_A,extra_load_A,summing_residual_A,sense_residual_A,expected_fault,retained_fault,interval_gate\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",N(p.Seconds),N(p.Step),N(p.Output),N(p.ActualRamp),N(p.Reference),N(p.Sense),N(p.Gate),N(p.SenseShuntAmps),N(p.ExtraLoadAmps),N(p.SummingNodeResidual),N(p.SenseLawResidual),p.ExpectedFault?"true":"false",p.RetainedFault?"true":"false",p.IntervalGateRequest?"true":"false"));
            return text.ToString();
        }
    }
}
