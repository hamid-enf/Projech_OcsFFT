using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcCircuitPath
    {
        public IReadOnlyList<string> Pins { get; }
        public IReadOnlyList<string> Elements { get; }
        public double FrozenSeriesOhms { get; }
        internal IcCircuitPath(IEnumerable<string> pins,IEnumerable<string> elements,double ohms)
        {
            Pins=Array.AsReadOnly(pins.ToArray());
            Elements=Array.AsReadOnly(elements.ToArray());
            FrozenSeriesOhms=ohms;
        }
    }
    public sealed class IcCircuitCurrentPaths
    {
        public IReadOnlyList<IcCircuitPath> Paths { get; }
        public bool Truncated { get; }
        public double MaximumBranchOhms { get; }
        public IcCircuitCurrentPaths(IcCircuitGraph graph,string from,string to,double maximumBranchOhms,int maximumPaths=128,int maximumDepth=12)
        {
            if(graph==null||from==to||!graph.Pins.Contains(from)||!graph.Pins.Contains(to)||!double.IsFinite(maximumBranchOhms)||maximumBranchOhms<=0||maximumPaths<1||maximumPaths>1024||maximumDepth<1||maximumDepth>32) throw new ArgumentException("Existing distinct terminals, explicit resistance threshold and bounded path search required.");
            MaximumBranchOhms=maximumBranchOhms;
            var resistors=graph.Elements.Where(p=>p.Kind==IcCircuitElementKind.Resistor&&p.Coefficient<=maximumBranchOhms).ToArray();
            var paths=new List<IcCircuitPath>();
            var pinStack=new List<string> {from};
            var branchStack=new List<string>();
            var visited=new HashSet<string>(StringComparer.Ordinal) {from};
            bool truncated=false;
            void Visit(string pin,double ohms)
            {
                if(paths.Count>=maximumPaths) {truncated=true;return;}
                if(pin==to)
                {
                    paths.Add(new IcCircuitPath(pinStack,branchStack,ohms));
                    return;
                }
                if(branchStack.Count>=maximumDepth) {truncated=true;return;}
                foreach(var resistor in resistors.Where(p=>p.From==pin||p.To==pin).OrderBy(p=>p.Id,StringComparer.Ordinal))
                {
                    string next=resistor.From==pin?resistor.To:resistor.From;
                    if(!visited.Add(next)) continue;
                    pinStack.Add(next);
                    branchStack.Add(resistor.Id);
                    Visit(next,ohms+resistor.Coefficient);
                    branchStack.RemoveAt(branchStack.Count-1);
                    pinStack.RemoveAt(pinStack.Count-1);
                    visited.Remove(next);
                    if(paths.Count>=maximumPaths) {truncated=true;break;}
                }
            }
            Visit(from,0);
            Paths=paths.AsReadOnly();
            Truncated=truncated;
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Explicit frozen-resistor simple-path inventory\n");
            text.AppendLine("Per-branch inclusion threshold "+N(MaximumBranchOhms)+" ohm; paths "+Paths.Count+"; search truncated "+Truncated);
            foreach(var path in Paths) text.AppendLine(string.Join(" -> ",path.Pins)+" | "+string.Join(" + ",path.Elements)+" | series sum "+N(path.FrozenSeriesOhms)+" ohm");
            text.AppendLine("A simple path never revisits a pin. Series sums are path descriptors, NOT equivalent resistance in a network with parallel/cross branches. Capacitors and bias-current sources are excluded from this DC connectivity classification; finite off leakage is included only if below the caller threshold. The threshold does not alter the actual device. Absence of a thresholded path is not galvanic isolation, withstand, leakage qualification or proof that no transient displacement current flows.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("pins,elements,frozen_series_ohm\n");
            foreach(var path in Paths) text.AppendLine(string.Join(",",string.Join(" -> ",path.Pins),string.Join(" + ",path.Elements),N(path.FrozenSeriesOhms)));
            return text.ToString();
        }
    }
}
