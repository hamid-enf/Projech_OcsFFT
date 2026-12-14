using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitCommandRow
    {
        public int Word { get; }
        public bool Enabled { get; }
        public int Intervals { get; }
        public double Duration { get; }
        public double HeatJoules { get; }
        public double TerminalJoules { get; }
        public double MaximumPinResidual { get; }
        internal IcCircuitCommandRow(int word,bool enabled,IReadOnlyList<IcCircuitGraph> graphs)
        {
            Word=word;
            Enabled=enabled;
            Intervals=graphs.Count;
            Duration=graphs.Sum(p=>p.Step);
            HeatJoules=graphs.Sum(p=>p.Elements.Sum(e=>e.HeatWork));
            TerminalJoules=graphs.Sum(p=>p.ActualWork);
            MaximumPinResidual=graphs.Max(p=>p.MaximumPinResidual);
        }
    }
    public sealed class IcCircuitCommandExposure
    {
        public IReadOnlyList<IcCircuitCommandRow> Commands { get; }
        public double Duration => Commands.Sum(p=>p.Duration);
        public IcCircuitCommandExposure(PhysicalAssemblyRun run,string component,int first=0,int? last=null)
        {
            int end=last??(run?.Samples.Count-1??-1);
            if(run==null||first<0||end<=first||end>=run.Samples.Count) throw new ArgumentException("Actual nonempty interval-command window required.");
            var graphs=Enumerable.Range(first+1,end-first).Select(i=>new IcCircuitGraph(run,component,i)).ToArray();
            Commands=Array.AsReadOnly(graphs.GroupBy(p=>(p.IntervalWord,p.IntervalEnabled)).OrderBy(g=>g.Key.IntervalWord).ThenBy(g=>g.Key.IntervalEnabled).Select(g=>new IcCircuitCommandRow(g.Key.IntervalWord,g.Key.IntervalEnabled,g.ToArray())).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual interval-used general IC word/enable exposure\n");
            foreach(var p in Commands) text.AppendLine("Word "+p.Word+" / enabled "+p.Enabled+" | intervals "+p.Intervals+" | duration "+N(p.Duration)+" s | fraction "+N(p.Duration/Duration)+" | heat "+N(p.HeatJoules)+" J | signed terminal "+N(p.TerminalJoules)+" J | max reconstruction "+N(p.MaximumPinResidual)+" A");
            text.AppendLine("Groups use preceding-interval drive memory recorded by accepted stamping, not next committed state. The same word can have enabled and disabled rows. Work and heat can differ because capacitor fields and die sensible energy cross group boundaries. No unobserved truth-table combinations are assigned zero-energy success. Command fractions are not transistor conduction duty, complete state-space coverage or probability estimates for future workloads.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("used_word,enabled,intervals,duration_s,fraction,heat_J,terminal_J,max_pin_residual_A\n");
            foreach(var p in Commands) text.AppendLine(string.Join(",",p.Word,p.Enabled?"1":"0",p.Intervals,N(p.Duration),N(p.Duration/Duration),N(p.HeatJoules),N(p.TerminalJoules),N(p.MaximumPinResidual)));
            return text.ToString();
        }
    }
}
