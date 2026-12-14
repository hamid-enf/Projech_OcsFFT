using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PowerStagePorts
    {
        public string OutputPositive { get; }
        public string OutputNegative { get; }
        public string LoadComponent { get; }
        public IReadOnlyList<string> SourceComponents { get; }
        public string PhaseANode { get; }
        public string PhaseBNode { get; }
        public double Period { get; }
        public double WindowStart { get; }
        public double WindowEnd { get; }
        public PowerStagePorts(PhysicalAssemblyRun run,string outputPositive,string outputNegative,string loadComponent,
            IEnumerable<string> sources,string phaseA,string phaseB,double period,double start,double end)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted stage trajectory required.");
            var document=run.Document;
            void Node(string id)
            {
                if(!document.Nodes.Any(n=>n.Id==id)) throw new ArgumentException("Existing explicit port node required: "+id);
            }
            Node(outputPositive);
            Node(outputNegative);
            Node(phaseA);
            Node(phaseB);
            if(outputPositive==outputNegative) throw new ArgumentException("Distinct output measurement nodes required.");
            var load=document.Components.SingleOrDefault(p=>p.Id==loadComponent)
                ??throw new ArgumentException("Explicit actual load component required.");
            if(load.Primitive!=AssemblyPrimitive.Resistor)
                throw new ArgumentException("This stage review uses an explicit passive resistor load; it does not guess a load from arbitrary output wiring.");
            if(!new[] {load.Node("P"),load.Node("N")}.OrderBy(p=>p,StringComparer.Ordinal).SequenceEqual(new[] {outputPositive,outputNegative}.OrderBy(p=>p,StringComparer.Ordinal)))
                throw new ArgumentException("Selected load must span exactly the independently chosen output nodes.");
            var ids=sources?.ToArray()??throw new ArgumentNullException(nameof(sources));
            if(ids.Length<1||ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)
                throw new ArgumentException("Explicit distinct complete source selection required.");
            foreach(string id in ids)
            {
                var source=document.Components.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Existing selected source component required.");
                if(source.Primitive!=AssemblyPrimitive.VoltageDriver) throw new ArgumentException("Selected source must be an actual finite VoltageDriver.");
            }
            if(!double.IsFinite(period)||period<=0||period>10) throw new ArgumentException("Explicit finite positive analysis period required; no frequency is inferred from output ripple.");
            if(!double.IsFinite(start)||!double.IsFinite(end)||start<run.Samples[0].Seconds||end>run.Samples.Last().Seconds||end<=start)
                throw new ArgumentException("Explicit analysis window must lie inside actual accepted coverage, including a partial run's boundary.");
            double tolerance=Math.Max(1e-15,run.Samples.Last().Seconds*1e-12);
            foreach(double boundary in new[] {start,end})
                if(!run.Samples.Any(s=>Math.Abs(s.Seconds-boundary)<=tolerance))
                    throw new ArgumentException("Window boundaries must be actual accepted endpoints; no interpolated work is fabricated.");
            OutputPositive=outputPositive;
            OutputNegative=outputNegative;
            LoadComponent=loadComponent;
            SourceComponents=Array.AsReadOnly(ids);
            PhaseANode=phaseA;
            PhaseBNode=phaseB;
            Period=period;
            WindowStart=start;
            WindowEnd=end;
        }
        public static PowerStagePorts RecipeDefaults(PhysicalAssemblyRun run,double period)
        {
            return new PowerStagePorts(run,"output","0","load",run.Document.Components.Where(p=>p.Primitive==AssemblyPrimitive.VoltageDriver).Select(p=>p.Id),"phase-a",run.Document.Nodes.Any(n=>n.Id=="phase-b")?"phase-b":"0",period,run.Samples[0].Seconds,run.Samples.Last().Seconds);
        }
        public void RequireSameSelection(PowerStagePorts other)
        {
            if(other==null||OutputPositive!=other.OutputPositive||OutputNegative!=other.OutputNegative||LoadComponent!=other.LoadComponent
                ||PhaseANode!=other.PhaseANode||PhaseBNode!=other.PhaseBNode||Period!=other.Period
                ||!SourceComponents.SequenceEqual(other.SourceComponents,StringComparer.Ordinal))
                throw new ArgumentException("Same explicit source/load/output/phase/period selection required.");
        }
    }
}
