using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PumpCycleWitness
    {
        public int StartIndex { get; }
        public int EndIndex { get; }
        public double Start { get; }
        public double End { get; }
        public double OutputMinimum { get; }
        public double OutputMaximum { get; }
        public double OutputMean { get; }
        public double FlyingStateChange { get; }
        public double OutputStateChange { get; }
        public double TemperatureChange { get; }
        public double IcHeat { get; }
        public double IcWorkClosure { get; }
        public double ChargeExposure { get; }
        public double TransferExposure { get; }
        public double OffExposure { get; }
        public bool CompleteOscillatorCycle { get; }
        internal PumpCycleWitness(PhysicalAssemblyRun run,string component,int first,int last,bool complete)
        {
            var part=run.Document.Components.Single(p=>p.Id==component);
            var samples=run.Samples;
            StartIndex=first;
            EndIndex=last;
            Start=samples[first].Seconds;
            End=samples[last].Seconds;
            CompleteOscillatorCycle=complete;
            double V(int index,string positive,string negative) => samples[index].NodeVolts[part.Node(positive)]-samples[index].NodeVolts[part.Node(negative)];
            double minimum=double.PositiveInfinity,maximum=double.NegativeInfinity,work=0,heat=0,closure=0,charge=0,transfer=0,off=0;
            for(int index=first+1;index<=last;index++)
            {
                var p=new ChargePumpInterval(run,component,index);
                double output=V(index,"OUT","VSS");
                minimum=Math.Min(minimum,output);
                maximum=Math.Max(maximum,output);
                work+=p.Step*output;
                heat+=p.Step*p.Heat;
                closure+=p.CombinedClosure;
                if(p.Phase==ChargePumpPhase.Charge) charge+=p.Step;
                else if(p.Phase==ChargePumpPhase.Transfer) transfer+=p.Step;
                else off+=p.Step;
            }
            OutputMinimum=minimum;
            OutputMaximum=maximum;
            OutputMean=work/(End-Start);
            FlyingStateChange=V(last,"CP","CN")-V(first,"CP","CN");
            OutputStateChange=V(last,"OUT","VSS")-V(first,"OUT","VSS");
            TemperatureChange=samples[last].State(run.Layout,part,ChargePumpModel.Temperature)-samples[first].State(run.Layout,part,ChargePumpModel.Temperature);
            IcHeat=heat;
            IcWorkClosure=closure;
            ChargeExposure=charge;
            TransferExposure=transfer;
            OffExposure=off;
        }
    }
    public sealed class ChargePumpCycleReview
    {
        public IReadOnlyList<PumpCycleWitness> Cycles { get; }
        public int CompleteCount { get; }
        public int InterruptedCount { get; }
        public ChargePumpCycleReview(PhysicalAssemblyRun run,string component)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual autonomous pump trajectory required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual autonomous pump required.");
            var rows=new List<PumpCycleWitness>();
            int? begin=null;
            double? origin=null;
            long? cycle=null;
            bool startedAtBoundary=false;
            double tolerance=Math.Max(1e-14,run.Samples.Last().Seconds*1e-11);
            for(int index=1;index<run.Samples.Count;index++)
            {
                var previous=run.Samples[index-1];
                var point=run.Samples[index];
                double midpoint=(previous.Seconds+point.Seconds)*.5;
                var phase=ChargePumpHybrid.Phase(model,component,previous.NextMemory,midpoint);
                bool active=phase==ChargePumpPhase.Charge||phase==ChargePumpPhase.FirstGap||phase==ChargePumpPhase.Transfer||phase==ChargePumpPhase.SecondGap;
                double actualOrigin=ChargePumpHybrid.Origin(previous.NextMemory,component);
                long number=active?(long)Math.Floor((midpoint-actualOrigin)/model.Period):-1;
                bool same=begin.HasValue&&active&&origin==actualOrigin&&cycle==number;
                if(!same&&begin.HasValue)
                {
                    double expected=origin.Value+(cycle.Value+1)*model.Period;
                    bool complete=startedAtBoundary&&Math.Abs(previous.Seconds-expected)<=tolerance;
                    rows.Add(new PumpCycleWitness(run,component,begin.Value,index-1,complete));
                    begin=null;
                }
                if(active&&!begin.HasValue)
                {
                    begin=index-1;
                    origin=actualOrigin;
                    cycle=number;
                    startedAtBoundary=Math.Abs(previous.Seconds-(actualOrigin+number*model.Period))<=tolerance;
                }
            }
            if(begin.HasValue)
            {
                int last=run.Samples.Count-1;
                double expected=origin.Value+(cycle.Value+1)*model.Period;
                bool complete=startedAtBoundary&&Math.Abs(run.Samples[last].Seconds-expected)<=tolerance;
                rows.Add(new PumpCycleWitness(run,component,begin.Value,last,complete));
            }
            Cycles=rows.AsReadOnly();
            CompleteCount=rows.Count(p=>p.CompleteOscillatorCycle);
            InterruptedCount=rows.Count-CompleteCount;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual autonomous oscillator cycles / state drift, not presumed steady-state\n");
            text.AppendLine("Complete cycles "+CompleteCount+"; partial/interrupted "+InterruptedCount);
            foreach(var p in Cycles)
                text.AppendLine("["+N(p.Start)+", "+N(p.End)+"] s | complete "+p.CompleteOscillatorCycle+" | OUT min/max/mean "+N(p.OutputMinimum)+" / "+N(p.OutputMaximum)+" / "+N(p.OutputMean)+" V | CP-CN/OUT/T drift "+N(p.FlyingStateChange)+" V / "+N(p.OutputStateChange)+" V / "+N(p.TemperatureChange)+" K | charge/transfer/off "+N(p.ChargeExposure)+" / "+N(p.TransferExposure)+" / "+N(p.OffExposure)+" s | IC heat "+N(p.IcHeat)+" J | IC closure "+N(p.IcWorkClosure)+" J");
            text.AppendLine("Grouping uses actual retained hybrid origin and midpoint cycle, never a nominal global period starting at zero. UVLO, EN or thermal restarts create new origins; interrupted cycles are retained but not called complete. No cycle is generated or interpolated. CP-CN is pin differential, not external flying field alone. Small selected endpoint drift cannot establish all hidden state periodicity, stability, settled ripple, efficiency, thermal equilibrium or hardware compliance.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("start_index,end_index,start_s,end_s,complete,output_min_V,output_max_V,output_mean_V,flying_pin_drift_V,output_drift_V,thermal_drift_K,ic_heat_J,ic_closure_J,charge_s,transfer_s,off_s\n");
            foreach(var p in Cycles)
                text.AppendLine(string.Join(",",p.StartIndex,p.EndIndex,N(p.Start),N(p.End),p.CompleteOscillatorCycle?"true":"false",N(p.OutputMinimum),N(p.OutputMaximum),N(p.OutputMean),N(p.FlyingStateChange),N(p.OutputStateChange),N(p.TemperatureChange),N(p.IcHeat),N(p.IcWorkClosure),N(p.ChargeExposure),N(p.TransferExposure),N(p.OffExposure)));
            return text.ToString();
        }
    }
}
