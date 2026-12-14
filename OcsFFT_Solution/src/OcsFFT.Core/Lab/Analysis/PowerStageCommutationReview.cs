using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStageCommutationWitness
    {
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public bool FirstConducting { get; }
        public bool SecondConducting { get; }
        public bool BothConducting => FirstConducting&&SecondConducting;
        public bool BothOff => !FirstConducting&&!SecondConducting;
        public double FirstAmps { get; }
        public double SecondAmps { get; }
        internal PowerStageCommutationWitness(GeneralIcInterval first,GeneralIcInterval second)
        {
            if(first.Start!=second.Start||first.End!=second.End) throw new ArgumentException("Same actual accepted interval required.");
            Start=first.Start;
            End=first.End;
            FirstConducting=first.IntervalEnabled&&(first.DrivenWord&1)!=0;
            SecondConducting=second.IntervalEnabled&&(second.DrivenWord&1)!=0;
            FirstAmps=first.Branches.Single(p=>p.Name=="power.P-N").Amps;
            SecondAmps=second.Branches.Single(p=>p.Name=="power.P-N").Amps;
        }
    }
    public sealed class PowerStageCommutationReview
    {
        public string First { get; }
        public string Second { get; }
        public IReadOnlyList<PowerStageCommutationWitness> Intervals { get; }
        public double BothConductingSeconds { get; }
        public double BothOffSeconds { get; }
        public double FirstOnlySeconds { get; }
        public double SecondOnlySeconds { get; }
        public PowerStageCommutationReview(PhysicalAssemblyRun run,PowerStagePorts ports,string first,string second)
        {
            if(run==null||ports==null||first==second) throw new ArgumentException("Actual run/window and two distinct explicitly selected switches required.");
            foreach(string id in new[] {first,second})
            {
                var part=run.Document.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing actual switch component required.");
                if(part.Analog?.GeneralIc?.Function!=GeneralIcFunction.FloatingPowerSwitch)
                    throw new ArgumentException("Only explicit finite bilateral power switches have this commutation contract.");
            }
            var records=new List<PowerStageCommutationWitness>();
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            for(int index=1;index<run.Samples.Count;index++)
            {
                if(run.Samples[index-1].Seconds<ports.WindowStart-tolerance||run.Samples[index].Seconds>ports.WindowEnd+tolerance) continue;
                records.Add(new PowerStageCommutationWitness(new GeneralIcInterval(run,first,index),new GeneralIcInterval(run,second,index)));
            }
            if(records.Count==0) throw new ArgumentException("Actual switch pair has no complete selected intervals.");
            First=first;
            Second=second;
            Intervals=records.AsReadOnly();
            BothConductingSeconds=records.Where(p=>p.BothConducting).Sum(p=>p.Step);
            BothOffSeconds=records.Where(p=>p.BothOff).Sum(p=>p.Step);
            FirstOnlySeconds=records.Where(p=>p.FirstConducting&&!p.SecondConducting).Sum(p=>p.Step);
            SecondOnlySeconds=records.Where(p=>!p.FirstConducting&&p.SecondConducting).Sum(p=>p.Step);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independently selected power-switch pair commutation\n");
            text.AppendLine("First / second actual components = "+First+" / "+Second);
            text.AppendLine("Both conducting / both off = "+N(BothConductingSeconds)+" / "+N(BothOffSeconds)+" s");
            text.AppendLine("First-only / second-only = "+N(FirstOnlySeconds)+" / "+N(SecondOnlySeconds)+" s");
            text.AppendLine("States come from the word and supply/shutdown state actually used to stamp each preceding interval, not newly committed requests or raw source clock levels. Even off paths retain finite leakage/capacitance. Simultaneous conduction is not automatically shoot-through: the user must inspect the actual terminal topology. Conversely, nonoverlap of this pair does not certify all bridge/pump paths, gate-charge physics or hardware safety.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("first,second,start_s,end_s,first_conducting,second_conducting,both_on,both_off,first_path_A,second_path_A\n");
            foreach(var p in Intervals)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(First),InstrumentationComplexSystem.Quote(Second),N(p.Start),N(p.End),p.FirstConducting?"true":"false",p.SecondConducting?"true":"false",p.BothConducting?"true":"false",p.BothOff?"true":"false",N(p.FirstAmps),N(p.SecondAmps)));
            return text.ToString();
        }
    }
}
