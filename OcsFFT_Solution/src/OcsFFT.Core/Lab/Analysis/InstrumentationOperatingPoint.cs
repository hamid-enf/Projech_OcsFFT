using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationOperatingPoint
    {
        private readonly Dictionary<string,double> _pins;
        public AssemblyComponent Component { get; }
        public ThreeStageInstrumentationModel Model => Component.Analog.Instrumentation;
        public double Seconds { get; }
        public double PositiveCommand { get; }
        public double NegativeCommand { get; }
        public double DifferenceCommand { get; }
        public double PositiveFrontOutput { get; }
        public double NegativeFrontOutput { get; }
        public double PlusTarget { get; }
        public double MinusTarget { get; }
        public double DifferenceTarget { get; }
        public double PositivePoleSlope { get; }
        public double NegativePoleSlope { get; }
        public double DifferencePoleSlope { get; }
        public double PositiveTargetSlope { get; }
        public double NegativeTargetSlope { get; }
        public double DifferenceTargetSlope { get; }
        public InstrumentationStagePoint PositiveStage { get; }
        public InstrumentationStagePoint NegativeStage { get; }
        public InstrumentationStagePoint DifferenceStage { get; }
        public IReadOnlyList<string> Warnings { get; }
        public IReadOnlyDictionary<string,double> Pins => new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(_pins);
        public double Pin(string id) => _pins.TryGetValue(id,out double value)?value:throw new ArgumentException("Unknown actual instrumentation terminal: "+id);
        public InstrumentationOperatingPoint(PhysicalAssemblyRun run,string componentId,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted instrumentation interval endpoint required, not initial-condition substitutes.");
            Component=run.Document.Components.Single(c=>c.Id==componentId);
            if(Component.Analog?.Instrumentation==null) throw new ArgumentException("Independent three-stage construction required; the older single-command fixture is not interchangeable.");
            var sample=run.Samples[index];
            if(!sample.HasIntervalReceipt) throw new ArgumentException("No actual accepted instrumentation interval receipt.");
            _pins=ThreeStageInstrumentationModel.Pins.ToDictionary(p=>p,p=>sample.NodeVolts[Component.Node(p)],StringComparer.Ordinal);
            Seconds=sample.Seconds;
            double State(string key) => sample.State(run.Layout,Component,key);
            PositiveCommand=State(ThreeStageInstrumentationModel.PlusCommand);
            NegativeCommand=State(ThreeStageInstrumentationModel.MinusCommand);
            DifferenceCommand=State(ThreeStageInstrumentationModel.OutputCommand);
            double positive=Pin("V+"),negative=Pin("V-");
            PositiveFrontOutput=negative+State(ThreeStageInstrumentationModel.PlusOutput);
            NegativeFrontOutput=negative+State(ThreeStageInstrumentationModel.MinusOutput);
            Model.RequireSignalInputs(Pin("IN+"),Pin("IN-"),positive,negative);
            Model.RequireGainPins(Pin("RG1"),Pin("RG2"),positive,negative);
            Model.RequireOutput(PositiveFrontOutput,positive,negative);
            Model.RequireOutput(NegativeFrontOutput,positive,negative);
            Model.RequireOutput(Pin("OUT"),positive,negative);
            double error=Model.InputError(Pin("IN+"),Pin("IN-"),positive,negative);
            PlusTarget=Model.FrontTarget(Pin("IN+"),Pin("RG1"),error*.5,positive,negative);
            MinusTarget=Model.FrontTarget(Pin("IN-"),Pin("RG2"),-error*.5,positive,negative);
            DifferenceTarget=Model.DifferenceTarget(PositiveFrontOutput,NegativeFrontOutput,Pin("REF"),positive,negative);
            PositivePoleSlope=PoleSlope(PositiveCommand,PlusTarget,true);
            NegativePoleSlope=PoleSlope(NegativeCommand,MinusTarget,true);
            DifferencePoleSlope=PoleSlope(DifferenceCommand,DifferenceTarget,false);
            double half=(positive-negative)*.5-Model.Value("outputHeadroom");
            double offset=(positive-negative)*.5;
            double plusT=(PlusTarget-offset)/half;
            double minusT=(MinusTarget-offset)/half;
            PositiveTargetSlope=Model.Value("frontOpenLoopGain")*Math.Max(0,1-plusT*plusT);
            NegativeTargetSlope=Model.Value("frontOpenLoopGain")*Math.Max(0,1-minusT*minusT);
            double unclipped=Pin("REF")-negative+Model.Value("differenceGain")*(PositiveFrontOutput-NegativeFrontOutput)+Model.Value("differenceOffsetVolts");
            DifferenceTargetSlope=unclipped>Model.Value("outputHeadroom")&&unclipped<positive-negative-Model.Value("outputHeadroom")?1:0;
            PositiveStage=Model.Stage(PositiveCommand,PositiveFrontOutput,positive,negative,true);
            NegativeStage=Model.Stage(NegativeCommand,NegativeFrontOutput,positive,negative,true);
            DifferenceStage=Model.Stage(DifferenceCommand,Pin("OUT"),positive,negative,false);
            var warnings=new List<string>();
            if(PositivePoleSlope==0||NegativePoleSlope==0||DifferencePoleSlope==0) warnings.Add("At least one accepted command is slew-limited: its infinitesimal rate derivative is zero away from the limiter corner, not the nominal unslewed pole.");
            if(PositiveTargetSlope<Model.Value("frontOpenLoopGain")*.99||NegativeTargetSlope<Model.Value("frontOpenLoopGain")*.99) warnings.Add("Actual front command saturation changes local loop gain; an ideal gain-resistor equation is not the local device transfer.");
            if(DifferenceTargetSlope==0) warnings.Add("The actual final command is rail-clipped; local command-target derivative is zero.");
            if(new[] {PositiveStage,NegativeStage,DifferenceStage}.Any(s=>s.InCurrentCompliance)) warnings.Add("Actual accepted current compliance reduces one or more output incremental conductances.");
            if(new[] {PositiveStage,NegativeStage,DifferenceStage}.Any(s=>Math.Abs(s.DeliveredAmps)<1e-12)) warnings.Add("A stage is near output-current zero: rail-current splitting has a directional corner; total output conductance remains continuous.");
            if(Math.Max(Math.Abs(Model.Rate(PositiveCommand,PlusTarget,true)),Math.Abs(Model.Rate(NegativeCommand,MinusTarget,true)))>1)
                warnings.Add("The accepted front states are moving. Frequency-domain results below are frozen-time local Jacobians, not an assertion of steady periodic operation.");
            warnings.Add("Rail voltages are fixed AC reference for local characterization. The actual main transient still solves finite rail sources and complete rail currents.");
            warnings.Add("No unconnected gain terminal is silently strapped; local resistor loading must be explicitly supplied separately.");
            Warnings=warnings.AsReadOnly();
        }
        private double PoleSlope(double command,double target,bool front)
        {
            double omega=2*Math.PI*Model.Value(front?"frontPoleHz":"differencePoleHz");
            double slew=Model.Value(front?"frontSlew":"differenceSlew");
            return Math.Abs(omega*(target-command))<slew?omega:0;
        }
        public double StageConductance(InstrumentationStagePoint point,bool front)
        {
            double resistance=Model.Value(front?"frontOutputOhms":"outputOhms");
            double limit=Model.Value(front?"frontCurrentLimit":"outputCurrentLimit");
            double fraction=point.DeliveredAmps/limit;
            return Math.Max(0,1-fraction*fraction)/resistance;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G10",CultureInfo.InvariantCulture);
            var text=new StringBuilder();
            text.AppendLine("Actual independent instrumentation operating endpoint / "+Component.Id);
            text.AppendLine("Time = "+N(Seconds)+" s; actual terminal voltages:");
            foreach(var pin in _pins) text.AppendLine(pin.Key+" = "+N(pin.Value)+" V; actual node "+Component.Node(pin.Key));
            void Stage(string name,double command,double target,double terminal,double pole,double targetSlope,InstrumentationStagePoint point,bool front)
            {
                text.AppendLine(name+": command relative V- = "+N(command)+" V; target = "+N(target)+" V; terminal = "+N(terminal)+" V");
                text.AppendLine("  actual delivered = "+N(point.DeliveredAmps)+" A; incremental output conductance = "+N(StageConductance(point,front))+" S");
                text.AppendLine("  local command-rate derivative = "+N(pole)+" /s; local target slope = "+N(targetSlope));
            }
            Stage("Front plus",PositiveCommand,PlusTarget,PositiveFrontOutput,PositivePoleSlope,PositiveTargetSlope,PositiveStage,true);
            Stage("Front minus",NegativeCommand,MinusTarget,NegativeFrontOutput,NegativePoleSlope,NegativeTargetSlope,NegativeStage,true);
            Stage("Independent difference",DifferenceCommand,DifferenceTarget,Pin("OUT"),DifferencePoleSlope,DifferenceTargetSlope,DifferenceStage,false);
            foreach(string warning in Warnings) text.AppendLine("LIMIT: "+warning);
            text.AppendLine(Model.Describe());
            return text.ToString();
        }
    }
}
