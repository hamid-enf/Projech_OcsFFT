using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Seconds => End-Start;
        public double InputDifferential { get; }
        public double InputCommon { get; }
        public double GainPortDifferential { get; }
        public double FrontDifferential { get; }
        public double OutputRelativeReference { get; }
        public double PositiveFeedbackCurrent { get; }
        public double NegativeFeedbackCurrent { get; }
        public double FrontPositiveResidual { get; }
        public double FrontNegativeResidual { get; }
        public double TerminalKclResidual { get; }
        public double TerminalWork { get; }
        public double StageWork { get; }
        public double PassiveResistorHeat { get; }
        public double IdleWork { get; }
        public double SignedBiasWork { get; }
        public double StoredBefore { get; }
        public double StoredAfter { get; }
        public double StorageIncrement => StoredAfter-StoredBefore;
        public double BackwardEulerDefect { get; }
        public double WorkClosure => TerminalWork-StageWork-PassiveResistorHeat-IdleWork-SignedBiasWork-StorageIncrement-BackwardEulerDefect;
        public double PositiveCommandRate { get; }
        public double NegativeCommandRate { get; }
        public double DifferenceCommandRate { get; }
        public bool PositiveCompliant { get; }
        public bool NegativeCompliant { get; }
        public bool DifferenceCompliant { get; }
        public bool AnyCompliant => PositiveCompliant||NegativeCompliant||DifferenceCompliant;
        public double ResidualNorm { get; }
        public int NewtonIterations { get; }
        public IReadOnlyDictionary<string,double> ActualTerminalCurrents { get; }
        public InstrumentationInterval(PhysicalAssemblyRun run,string componentId,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("A real accepted instrumentation interval is required.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            if(part.Analog?.Instrumentation==null) throw new ArgumentException("Actual independently retained three-stage instrumentation construction required.");
            var before=run.Samples[index-1];
            var after=run.Samples[index];
            if(!after.HasIntervalReceipt||after.Seconds<=before.Seconds) throw new ArgumentException("Strictly increasing accepted endpoints required; initial rows have no invented currents or work.");
            Component=componentId;
            Start=before.Seconds;
            End=after.Seconds;
            double O(string key,string unit)
            {
                if(!after.Observations.TryGetValue(part.Id+"."+key,out var value)||value.Unit!=unit) throw new ArgumentException("Missing dimensioned actual instrumentation observation: "+key);
                return value.Value;
            }
            InputDifferential=O("actual-input-differential","V");
            InputCommon=.5*(after.NodeVolts[part.Node("IN+")]+after.NodeVolts[part.Node("IN-")]);
            GainPortDifferential=O("actual-gain-port-differential","V");
            FrontDifferential=O("actual-front-differential","V");
            OutputRelativeReference=O("actual-output-relative-reference","V");
            PositiveFeedbackCurrent=O("feedback-plus-current","A");
            NegativeFeedbackCurrent=O("feedback-minus-current","A");
            FrontPositiveResidual=O("front-plus.balance-residual","A");
            FrontNegativeResidual=O("front-minus.balance-residual","A");
            var currents=new Dictionary<string,double>(StringComparer.Ordinal);
            double total=0,power=0;
            foreach(string pin in part.PinIds)
            {
                if(!after.TerminalCurrents.TryGetValue(part.Id+":"+pin,out double current)||!double.IsFinite(current)) throw new ArgumentException("Missing accepted actual instrumentation pin current: "+pin);
                currents.Add(pin,current);
                total+=current;
                power+=current*after.NodeVolts[part.Node(pin)];
            }
            ActualTerminalCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(currents);
            TerminalKclResidual=total;
            TerminalWork=power*Seconds;
            StageWork=Seconds*O("stage-dissipation","W");
            PassiveResistorHeat=Seconds*O("passive-resistor-heat","W");
            IdleWork=Seconds*O("idle-power","W");
            SignedBiasWork=Seconds*O("input-bias-work-rate","W");
            StoredBefore=O("terminal-capacitor-previous","J");
            StoredAfter=O("terminal-capacitor-stored","J");
            BackwardEulerDefect=O("terminal-capacitor-defect","J");
            PositiveCommandRate=O("front-plus.command-rate","V/s");
            NegativeCommandRate=O("front-minus.command-rate","V/s");
            DifferenceCommandRate=O("difference.command-rate","V/s");
            PositiveCompliant=Flag(O("front-plus.compliance","1"));
            NegativeCompliant=Flag(O("front-minus.compliance","1"));
            DifferenceCompliant=Flag(O("difference.compliance","1"));
            ResidualNorm=after.ResidualNorm;
            NewtonIterations=after.NewtonIterations;
            foreach(double value in new[] {TerminalWork,StageWork,PassiveResistorHeat,IdleWork,SignedBiasWork,StoredBefore,StoredAfter,BackwardEulerDefect,WorkClosure})
                if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite accepted instrumentation interval energy inventory.");
        }
        private static bool Flag(double value)
        {
            if(value!=0&&value!=1) throw new ArgumentException("Actual dimensionless instrumentation state flag must be exactly zero or one.");
            return value==1;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted three-stage instrumentation interval / "+Component+"\n");
            text.AppendLine("Interval ("+N(Start)+", "+N(End)+"] s; dt = "+N(Seconds)+" s");
            text.AppendLine("Actual signal differential = "+N(InputDifferential)+" V; common = "+N(InputCommon)+" V");
            text.AppendLine("Actual gain-terminal differential = "+N(GainPortDifferential)+" V; front-output differential = "+N(FrontDifferential)+" V");
            text.AppendLine("Actual final output relative REF = "+N(OutputRelativeReference)+" V");
            text.AppendLine("Actual feedback currents = "+N(PositiveFeedbackCurrent)+", "+N(NegativeFeedbackCurrent)+" A");
            foreach(var pin in ActualTerminalCurrents) text.AppendLine("Into "+pin.Key+" = "+N(pin.Value)+" A");
            text.AppendLine("Front internal KCL residuals = "+N(FrontPositiveResidual)+", "+N(FrontNegativeResidual)+" A");
            text.AppendLine("Sum actual external pin currents = "+N(TerminalKclResidual)+" A");
            text.AppendLine("Terminal absorbed work = "+N(TerminalWork)+" J");
            text.AppendLine("Stage output-path work = "+N(StageWork)+" J; passive resistor heat = "+N(PassiveResistorHeat)+" J");
            text.AppendLine("Idle supply work = "+N(IdleWork)+" J; signed bias-source work = "+N(SignedBiasWork)+" J");
            text.AppendLine("Physical terminal capacitance storage before/after = "+N(StoredBefore)+" / "+N(StoredAfter)+" J");
            text.AppendLine("Physical terminal capacitance storage increment = "+N(StorageIncrement)+" J; BE defect = "+N(BackwardEulerDefect)+" J");
            text.AppendLine("Port-accounting closure = "+N(WorkClosure)+" J");
            text.AppendLine("This closes actual ports, explicit terminal C, retained output stages and resistors; the command poles are phenomenological signal memories, not material capacitors or a thermal model. Signed bias-source work is not silently called positive heat.");
            text.AppendLine("Actual command rates = "+N(PositiveCommandRate)+", "+N(NegativeCommandRate)+", "+N(DifferenceCommandRate)+" V/s");
            text.AppendLine("Actual compliance plus/minus/final = "+PositiveCompliant+" / "+NegativeCompliant+" / "+DifferenceCompliant);
            text.AppendLine("Accepted scaled residual = "+N(ResidualNorm)+"; Newton iterations = "+NewtonIterations);
            return text.ToString();
        }
    }
    public sealed class InstrumentationIntervalHistory
    {
        public string Component { get; }
        public bool RunComplete { get; }
        public IReadOnlyList<InstrumentationInterval> Intervals { get; }
        public double RepresentedSeconds { get; }
        public double TerminalWork { get; }
        public double StageWork { get; }
        public double PassiveHeat { get; }
        public double IdleWork { get; }
        public double SignedBiasWork { get; }
        public double StorageIncrement { get; }
        public double MethodDefect { get; }
        public double Closure { get; }
        public double MaximumIntervalClosure { get; }
        public double MaximumFrontResidual { get; }
        public double MaximumTerminalKclResidual { get; }
        public double RepresentedComplianceSeconds { get; }
        public InstrumentationIntervalHistory(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Represented accepted instrumentation trajectory required.");
            var rows=Enumerable.Range(1,run.Samples.Count-1).Select(i=>new InstrumentationInterval(run,component,i)).ToArray();
            for(int index=1;index<rows.Length;index++)
                if(rows[index].Start!=rows[index-1].End) throw new ArgumentException("Instrumentation accepted interval inventory has a time gap.");
            Component=component;
            RunComplete=run.IsComplete;
            Intervals=Array.AsReadOnly(rows);
            RepresentedSeconds=rows.Sum(r=>r.Seconds);
            TerminalWork=rows.Sum(r=>r.TerminalWork);
            StageWork=rows.Sum(r=>r.StageWork);
            PassiveHeat=rows.Sum(r=>r.PassiveResistorHeat);
            IdleWork=rows.Sum(r=>r.IdleWork);
            SignedBiasWork=rows.Sum(r=>r.SignedBiasWork);
            StorageIncrement=rows.Last().StoredAfter-rows.First().StoredBefore;
            MethodDefect=rows.Sum(r=>r.BackwardEulerDefect);
            Closure=TerminalWork-StageWork-PassiveHeat-IdleWork-SignedBiasWork-StorageIncrement-MethodDefect;
            MaximumIntervalClosure=rows.Max(r=>Math.Abs(r.WorkClosure));
            MaximumFrontResidual=rows.Max(r=>Math.Max(Math.Abs(r.FrontPositiveResidual),Math.Abs(r.FrontNegativeResidual)));
            MaximumTerminalKclResidual=rows.Max(r=>Math.Abs(r.TerminalKclResidual));
            RepresentedComplianceSeconds=rows.Where(r=>r.AnyCompliant).Sum(r=>r.Seconds);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("ACTUAL represented instrumentation history / "+Component+"\n");
            text.AppendLine("Run complete = "+RunComplete+"; represented accepted intervals = "+Intervals.Count+"; represented time = "+N(RepresentedSeconds)+" s");
            text.AppendLine("Terminal work = "+N(TerminalWork)+" J; stage work = "+N(StageWork)+" J");
            text.AppendLine("Passive resistor heat = "+N(PassiveHeat)+" J; idle work = "+N(IdleWork)+" J; signed bias-source work = "+N(SignedBiasWork)+" J");
            text.AppendLine("Actual explicit terminal C storage increment = "+N(StorageIncrement)+" J; method defect = "+N(MethodDefect)+" J");
            text.AppendLine("Cumulative closure = "+N(Closure)+" J; maximum absolute interval closure = "+N(MaximumIntervalClosure)+" J");
            text.AppendLine("Maximum actual internal front residual = "+N(MaximumFrontResidual)+" A; external pin-sum residual = "+N(MaximumTerminalKclResidual)+" A");
            text.AppendLine("Represented endpoint-held time in any output current compliance = "+N(RepresentedComplianceSeconds)+" s; no hidden substep crossings or unrepresented future intervals are inferred.");
            text.AppendLine("No lifetime, package temperature, damage or calibrated settling-time conclusion follows from this macro accounting.");
            return text.ToString();
        }
        public static string TerminalCsv(PhysicalAssemblyRun run,string componentId)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Accepted instrumentation pin history required, not initial-condition currents.");
            var component=run.Document.Components.Single(c=>c.Id==componentId);
            if(component.Analog?.Instrumentation==null) throw new ArgumentException("Independent actual three-stage instrumentation component required.");
            var text=new StringBuilder("component,accepted_seconds,pin,actual_node,actual_volts,into_device_amperes,absorbed_watts,run_complete,scope\n");
            foreach(var sample in run.Samples.Skip(1))
            {
                if(!sample.HasIntervalReceipt) throw new ArgumentException("Missing actual accepted instrumentation pin-current interval evidence.");
                foreach(string pin in component.PinIds)
                {
                    string node=component.Node(pin);
                    if(!sample.TerminalCurrents.TryGetValue(component.Id+":"+pin,out double amps)) throw new ArgumentException("Missing actual accepted instrumentation terminal current: "+pin);
                    double volts=sample.NodeVolts[node];
                    var fields=new[] {
                        InstrumentationComplexSystem.Quote(componentId),InstrumentationComplexSystem.Number(sample.Seconds),
                        InstrumentationComplexSystem.Quote(pin),InstrumentationComplexSystem.Quote(node),
                        InstrumentationComplexSystem.Number(volts),InstrumentationComplexSystem.Number(amps),
                        InstrumentationComplexSystem.Number(volts*amps),run.IsComplete?"true":"false","actual_MAIN_accepted_interval_endpoint"
                    };
                    text.AppendLine(string.Join(",",fields));
                }
            }
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("component,start_s,end_s,input_difference_v,input_common_v,gain_port_difference_v,front_difference_v,output_minus_ref_v,terminal_work_j,stage_work_j,resistor_heat_j,idle_work_j,signed_bias_work_j,stored_before_j,stored_after_j,BE_defect_j,closure_j,front_plus_residual_a,front_minus_residual_a,pin_sum_a,plus_compliant,minus_compliant,final_compliant,scaled_residual,Newton_iterations\n");
            foreach(var r in Intervals)
            {
                var fields=new List<string> {InstrumentationComplexSystem.Quote(Component)};
                fields.AddRange(new[] {r.Start,r.End,r.InputDifferential,r.InputCommon,r.GainPortDifferential,r.FrontDifferential,r.OutputRelativeReference,r.TerminalWork,r.StageWork,r.PassiveResistorHeat,r.IdleWork,r.SignedBiasWork,r.StoredBefore,r.StoredAfter,r.BackwardEulerDefect,r.WorkClosure,r.FrontPositiveResidual,r.FrontNegativeResidual,r.TerminalKclResidual}.Select(InstrumentationComplexSystem.Number));
                fields.Add(r.PositiveCompliant?"true":"false");
                fields.Add(r.NegativeCompliant?"true":"false");
                fields.Add(r.DifferenceCompliant?"true":"false");
                fields.Add(InstrumentationComplexSystem.Number(r.ResidualNorm));
                fields.Add(r.NewtonIterations.ToString(CultureInfo.InvariantCulture));
                text.AppendLine(string.Join(",",fields));
            }
            return text.ToString();
        }
    }
}
