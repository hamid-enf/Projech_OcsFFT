using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PeripheralPowerWitness
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public bool IntervalEnabled { get; }
        public int IntervalWord { get; }
        public int NextWord { get; }
        public bool Coast { get; }
        public bool Fault { get; }
        public bool GateHigh { get; }
        public double ActualDifferentialVolts { get; }
        public double ActualOutputAmps { get; }
        public double LegHeatWatts { get; }
        public double ActualOutputWork { get; }
        public double ActualSupplyWork { get; }
        public double ActualHeatWork { get; }
        public double ActualCurrentSense { get; }
        public double? RemainingDeadSeconds { get; }
        internal PeripheralPowerWitness(PhysicalAssemblyRun run,string component,int index)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog.GeneralIc;
            var receipt=new GeneralIcInterval(run,component,index);
            var sample=run.Samples[index];
            double Read(string key) => sample.NextMemory.Get(GeneralIcHybrid.Key(component,key));
            Start=receipt.Start;
            End=receipt.End;
            IntervalEnabled=receipt.IntervalEnabled;
            IntervalWord=receipt.DrivenWord;
            NextWord=receipt.CommittedWord;
            Fault=Read("peripheral.fault")!=0;
            ActualCurrentSense=receipt.PinVoltages["CS"];
            ActualSupplyWork=Step*receipt.Supply*receipt.ActualPinCurrents["VDD"];
            ActualHeatWork=Step*receipt.HeatWatts;
            if(model.Function==GeneralIcFunction.HBridgeDriver)
            {
                Coast=!IntervalEnabled||(IntervalWord&4)!=0;
                ActualDifferentialVolts=receipt.PinVoltages["OUT1"]-receipt.PinVoltages["OUT2"];
                ActualOutputAmps=-receipt.ActualPinCurrents["OUT1"];
                ActualOutputWork=-Step*(receipt.PinVoltages["OUT1"]*receipt.ActualPinCurrents["OUT1"]+receipt.PinVoltages["OUT2"]*receipt.ActualPinCurrents["OUT2"]);
                LegHeatWatts=receipt.Branches.Where(p=>p.Name.StartsWith("output.OUT",StringComparison.Ordinal)).Sum(p=>p.Watts);
                RemainingDeadSeconds=Read("peripheral.bridge-wait")!=0?Math.Max(0,Read("peripheral.bridge-due")-End):null;
            }
            else
            {
                GateHigh=IntervalEnabled&&(IntervalWord&1)!=0;
                ActualDifferentialVolts=receipt.PinVoltages["GATE"];
                ActualOutputAmps=-receipt.ActualPinCurrents["GATE"];
                ActualOutputWork=-Step*receipt.PinVoltages["GATE"]*receipt.ActualPinCurrents["GATE"];
                LegHeatWatts=receipt.Branches.Where(p=>p.Name.StartsWith("output.GATE",StringComparison.Ordinal)).Sum(p=>p.Watts);
            }
        }
    }
    public sealed class PeripheralPowerReview
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public bool CompleteRun { get; }
        public IReadOnlyList<PeripheralPowerWitness> Intervals { get; }
        public double RepresentedDuration { get; }
        public double PoweredDuration { get; }
        public double GateHighDuration { get; }
        public double CoastDuration { get; }
        public double FaultDuration { get; }
        public double PositiveDriveDuration { get; }
        public double NegativeDriveDuration { get; }
        public double BrakeDuration { get; }
        public double ActualSupplyWork { get; }
        public double ActualOutputWork { get; }
        public double ActualInternalHeatWork { get; }
        public double GateHighFraction => RepresentedDuration>0?GateHighDuration/RepresentedDuration:0;
        public PeripheralPowerReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted bridge/PWM history required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.GeneralIc??throw new ArgumentException("Actual bridge/PWM construction required.");
            if(model.Function!=GeneralIcFunction.HBridgeDriver&&model.Function!=GeneralIcFunction.ExternalRampPwm)
                throw new ArgumentException("Power-control exposure review applies only to explicit bridge/PWM functions.");
            var intervals=new List<PeripheralPowerWitness>();
            for(int index=1;index<run.Samples.Count;index++) intervals.Add(new PeripheralPowerWitness(run,component,index));
            Component=component;
            Function=model.Function;
            CompleteRun=run.IsComplete;
            Intervals=intervals.AsReadOnly();
            RepresentedDuration=intervals.Sum(p=>p.Step);
            PoweredDuration=intervals.Where(p=>p.IntervalEnabled).Sum(p=>p.Step);
            GateHighDuration=intervals.Where(p=>p.GateHigh).Sum(p=>p.Step);
            CoastDuration=intervals.Where(p=>p.Coast).Sum(p=>p.Step);
            FaultDuration=intervals.Where(p=>Function==GeneralIcFunction.HBridgeDriver?(p.IntervalWord&8)!=0:(p.IntervalWord&2)!=0).Sum(p=>p.Step);
            PositiveDriveDuration=intervals.Where(p=>Function==GeneralIcFunction.HBridgeDriver&&!p.Coast&&(p.IntervalWord&3)==1).Sum(p=>p.Step);
            NegativeDriveDuration=intervals.Where(p=>Function==GeneralIcFunction.HBridgeDriver&&!p.Coast&&(p.IntervalWord&3)==2).Sum(p=>p.Step);
            BrakeDuration=intervals.Where(p=>Function==GeneralIcFunction.HBridgeDriver&&!p.Coast&&((p.IntervalWord&3)==0||(p.IntervalWord&3)==3)).Sum(p=>p.Step);
            ActualSupplyWork=intervals.Sum(p=>p.ActualSupplyWork);
            ActualOutputWork=intervals.Sum(p=>p.ActualOutputWork);
            ActualInternalHeatWork=intervals.Sum(p=>p.ActualHeatWork);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual accepted power-control exposure / "+Component+" / "+Function+"\n");
            text.AppendLine("Complete run = "+CompleteRun+"; represented duration = "+N(RepresentedDuration)+" s; operating duration = "+N(PoweredDuration)+" s");
            if(Function==GeneralIcFunction.ExternalRampPwm)
            {
                text.AppendLine("Interval gate-high duration = "+N(GateHighDuration)+" s; represented-window gate-high fraction = "+N(GateHighFraction));
                text.AppendLine("This is an exact sum over represented driven intervals, not an inferred continuous waveform duty cycle or switching frequency.");
            }
            else
            {
                text.AppendLine("Forward / reverse / brake / coast durations = "+N(PositiveDriveDuration)+" / "+N(NegativeDriveDuration)+" / "+N(BrakeDuration)+" / "+N(CoastDuration)+" s");
                text.AppendLine("Direction labels describe commanded leg states, not a solved mechanical shaft direction. Actual differential voltage and signed output current remain separate evidence.");
            }
            text.AppendLine("Interval driven-fault exposure = "+N(FaultDuration)+" s; this differs from endpoint detection time because electrical FAULT itself is delayed.");
            text.AppendLine("Actual VDD work = "+N(ActualSupplyWork)+" J; signed output export = "+N(ActualOutputWork)+" J; all internal branch/idle heat = "+N(ActualInternalHeatWork)+" J");
            text.AppendLine("These three selected quantities are not a complete energy balance: other signal/control terminals, capacitor fields, method defects and junction/ambient exchange are separately present in the full all-pin receipt. No efficiency is fabricated from an incomplete port set.");
            text.AppendLine("Current-sense is the actual external CS voltage, not inferred motor/load current. No hidden motor inertia, diode recirculation, ideal current clamp or offline isolation/protection model is included.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,enabled,interval_word,next_word,coast,next_fault,gate_high,output_difference_V,output_export_A,leg_heat_W,output_export_J,supply_work_J,all_heat_J,sense_V,remaining_dead_s\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(p.Start),N(p.End),p.IntervalEnabled?"true":"false",p.IntervalWord,p.NextWord,p.Coast?"true":"false",p.Fault?"true":"false",p.GateHigh?"true":"false",N(p.ActualDifferentialVolts),N(p.ActualOutputAmps),N(p.LegHeatWatts),N(p.ActualOutputWork),N(p.ActualSupplyWork),N(p.ActualHeatWork),N(p.ActualCurrentSense),p.RemainingDeadSeconds.HasValue?N(p.RemainingDeadSeconds.Value):""));
            return text.ToString();
        }
    }
}
