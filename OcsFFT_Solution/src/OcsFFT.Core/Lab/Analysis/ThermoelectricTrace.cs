using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum ThermoelectricQuantity
    {
        TerminalVolts,BranchAmps,HotKelvin,ColdKelvin,DeltaKelvin,SeebeckVolts,TerminalAmps,
        JouleWatts,LeakWatts,HotPeltierWatts,ColdPeltierWatts,ConductionWatts,HotReservoirWatts,ColdReservoirWatts,
        FieldJoules,ClosureJoules,EntropyGeneration,EntropyClosure
    }
    public sealed class ThermoelectricTracePoint
    {
        public int Index { get; }
        public double Seconds { get; }
        public double Value { get; }
        internal ThermoelectricTracePoint(int index,double seconds,double value)
        {
            if(!double.IsFinite(seconds)||!double.IsFinite(value)) throw new ArgumentException("Finite retained trace required.");
            Index=index;
            Seconds=seconds;
            Value=value;
        }
    }
    public sealed class ThermoelectricTrace
    {
        public string Component { get; }
        public ThermoelectricQuantity Quantity { get; }
        public string Unit { get; }
        public IReadOnlyList<ThermoelectricTracePoint> Points { get; }
        public double Minimum => Points.Min(p=>p.Value);
        public double Maximum => Points.Max(p=>p.Value);
        public double TimeMean { get; }
        public bool IncludesInitialization { get; }
        public ThermoelectricTrace(PhysicalAssemblyRun run,string component,ThermoelectricQuantity quantity,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<first||end>=run.Samples.Count||!Enum.IsDefined(quantity)) throw new ArgumentException("Actual known trace and retained window required.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.Thermoelectric??throw new ArgumentException("Independent module required.");
            Component=component;
            Quantity=quantity;
            int start=(int)quantity>=(int)ThermoelectricQuantity.TerminalAmps?Math.Max(1,first):first;
            if(start>end) throw new ArgumentException("Selected quantity needs a noninitial receipt.");
            Unit=quantity switch {
                ThermoelectricQuantity.TerminalVolts or ThermoelectricQuantity.SeebeckVolts=>"V",
                ThermoelectricQuantity.BranchAmps or ThermoelectricQuantity.TerminalAmps=>"A",
                ThermoelectricQuantity.HotKelvin or ThermoelectricQuantity.ColdKelvin or ThermoelectricQuantity.DeltaKelvin=>"K",
                ThermoelectricQuantity.FieldJoules or ThermoelectricQuantity.ClosureJoules=>"J",
                ThermoelectricQuantity.EntropyGeneration=>"W/K",
                ThermoelectricQuantity.EntropyClosure=>"J/K",
                _=>"W"
            };
            var rows=new List<ThermoelectricTracePoint>();
            double weighted=0,duration=0;
            for(int index=start;index<=end;index++)
            {
                var point=run.Samples[index];
                double hot=point.State(run.Layout,part,ThermoelectricModel.Hot),cold=point.State(run.Layout,part,ThermoelectricModel.Cold);
                double O(string name) => point.Observations[component+".thermoelectric."+name].Value;
                double value=quantity switch {
                    ThermoelectricQuantity.TerminalVolts=>point.NodeVolts[part.Node("P")]-point.NodeVolts[part.Node("N")],
                    ThermoelectricQuantity.BranchAmps=>point.State(run.Layout,part,ThermoelectricModel.Current),
                    ThermoelectricQuantity.HotKelvin=>hot,
                    ThermoelectricQuantity.ColdKelvin=>cold,
                    ThermoelectricQuantity.DeltaKelvin=>hot-cold,
                    ThermoelectricQuantity.SeebeckVolts=>m.Emf(hot,cold),
                    ThermoelectricQuantity.TerminalAmps=>point.TerminalCurrents[component+":P"],
                    ThermoelectricQuantity.JouleWatts=>O("joule-heat"),
                    ThermoelectricQuantity.LeakWatts=>O("leak-heat"),
                    ThermoelectricQuantity.HotPeltierWatts=>O("hot-peltier"),
                    ThermoelectricQuantity.ColdPeltierWatts=>O("cold-peltier"),
                    ThermoelectricQuantity.ConductionWatts=>O("conduction"),
                    ThermoelectricQuantity.HotReservoirWatts=>O("hot-ambient"),
                    ThermoelectricQuantity.ColdReservoirWatts=>O("cold-ambient"),
                    ThermoelectricQuantity.FieldJoules=>O("field-energy"),
                    ThermoelectricQuantity.ClosureJoules=>O("closure"),
                    ThermoelectricQuantity.EntropyGeneration=>O("entropy-generation"),
                    ThermoelectricQuantity.EntropyClosure=>O("entropy-closure"),
                    _=>throw new ArgumentException("Unsupported trace quantity.")
                };
                rows.Add(new ThermoelectricTracePoint(index,point.Seconds,value));
                if(index>first)
                {
                    double dt=point.Seconds-run.Samples[index-1].Seconds;
                    weighted+=dt*value;
                    duration+=dt;
                }
            }
            Points=rows.AsReadOnly();
            IncludesInitialization=start==0;
            TimeMean=duration>0?weighted/duration:rows[0].Value;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return Component+" actual "+Quantity+" ["+Unit+"]\nSamples "+Points.Count+"; includes initialization "+IncludesInitialization+"\nMinimum / maximum / right-endpoint time mean "+N(Minimum)+" / "+N(Maximum)+" / "+N(TimeMean)+"\nStates at initialization are explicit inventory; receipt quantities exclude initialization. No interpolation, filtered extrema, hidden refinement or unrecorded solver points are invented. Signed Peltier and reservoir powers are not interchangeable with dissipative heat.";
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("endpoint,seconds,value,unit\n");
            foreach(var p in Points) text.AppendLine(string.Join(",",p.Index,N(p.Seconds),N(p.Value),Unit));
            return text.ToString();
        }
    }
}
