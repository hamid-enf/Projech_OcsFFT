using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitGroup
    {
        public string Name { get; }
        public int Elements { get; }
        public double HeatWatts { get; }
        public double FieldJoules { get; }
        public double AbsoluteAmpsSum { get; }
        public double SignedTerminalJoules { get; }
        internal IcCircuitGroup(string name,IReadOnlyList<IcCircuitElement> elements)
        {
            Name=name;
            Elements=elements.Count;
            HeatWatts=elements.Sum(p=>p.HeatWork/p.Step);
            FieldJoules=elements.Sum(p=>p.FieldEnergy);
            AbsoluteAmpsSum=elements.Sum(p=>Math.Abs(p.Amps));
            SignedTerminalJoules=elements.Sum(p=>p.TerminalWork);
        }
    }
    public sealed class IcCircuitGroups
    {
        public IReadOnlyList<IcCircuitGroup> Groups { get; }
        public double TotalHeat => Groups.Sum(p=>p.HeatWatts);
        public double TotalField => Groups.Sum(p=>p.FieldJoules);
        public IcCircuitGroups(IcCircuitGraph graph)
        {
            if(graph==null) throw new ArgumentNullException(nameof(graph));
            string Category(IcCircuitElement element)
            {
                if(element.Kind==IcCircuitElementKind.Capacitor) return "Pin fields";
                if(element.Kind==IcCircuitElementKind.BiasCurrent) return "Bias";
                if(element.Id.StartsWith("input.",StringComparison.Ordinal)) return "Input loading";
                if(element.Id.StartsWith("output.",StringComparison.Ordinal)) return "Output rail paths";
                if(element.Id.StartsWith("timer.",StringComparison.Ordinal)) return "Timer divider/discharge";
                if(element.Id.StartsWith("dac.",StringComparison.Ordinal)) return "DAC reference ladder";
                if(element.Id.StartsWith("channel.",StringComparison.Ordinal)) return "Bilateral analog paths";
                if(element.Id.StartsWith("power.",StringComparison.Ordinal)) return "Floating power path";
                if(element.Id.StartsWith("rectifier.",StringComparison.Ordinal)) return "Rectifier path";
                return "Other explicit branches";
            }
            Groups=Array.AsReadOnly(graph.Elements.GroupBy(Category,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>new IcCircuitGroup(g.Key,g.ToArray())).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual declared circuit branch physical partitions\n");
            foreach(var group in Groups) text.AppendLine(group.Name+" | count "+group.Elements+" | heat "+N(group.HeatWatts)+" W | field "+N(group.FieldJoules)+" J | absolute branch-current sum "+N(group.AbsoluteAmpsSum)+" A | signed terminal work "+N(group.SignedTerminalJoules)+" J");
            text.AppendLine("Every explicit element belongs to exactly one category; unknown future branch prefixes remain visible in Other rather than disappearing. Absolute branch-current sums are an internal activity descriptor, NOT supply current: circulating and parallel paths may be counted separately. Group heat uses actual branch work/interval duration. Pin field energy is not thermal energy. These semantic categories reveal the implemented macro network but are not transistor area, fabrication technology or measured functional-block power domains.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("group,elements,heat_W,field_J,absolute_branch_A,signed_terminal_J\n");
            foreach(var group in Groups) text.AppendLine(string.Join(",",group.Name,group.Elements,N(group.HeatWatts),N(group.FieldJoules),N(group.AbsoluteAmpsSum),N(group.SignedTerminalJoules)));
            return text.ToString();
        }
    }
}
