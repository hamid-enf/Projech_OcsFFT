using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DielectricBoundaryPoint
    {
        public double Seconds { get; }
        public bool HasInterval { get; }
        public double AddedChargeMemory { get; }
        public double? ActualCompleteBoundaryAmps { get; }
        public double? AddedDielectricAmps { get; }
        public double? OriginalCoreBoundaryAmps { get; }
        public double? FastDisplacementAmps { get; }
        public double? RelaxationAmps { get; }
        public double? RetainedLeakageAmps { get; }
        public double? CompletePinKclResidual { get; }
        internal DielectricBoundaryPoint(double seconds,bool interval,double charge,double? complete,double? added,double? fast,double? relaxation,double? leakage,double? kcl)
        {
            Seconds=seconds;
            HasInterval=interval;
            AddedChargeMemory=charge;
            ActualCompleteBoundaryAmps=complete;
            AddedDielectricAmps=added;
            OriginalCoreBoundaryAmps=complete.HasValue&&added.HasValue?complete.Value-added.Value:null;
            FastDisplacementAmps=fast;
            RelaxationAmps=relaxation;
            RetainedLeakageAmps=leakage;
            CompletePinKclResidual=kcl;
        }
    }
    public sealed class DielectricBoundaryHistory
    {
        public string Component { get; }
        public IReadOnlyList<string> InsidePins { get; }
        public IReadOnlyList<string> OutsidePins { get; }
        public IReadOnlyList<string> CrossingPaths { get; }
        public IReadOnlyList<string> SharedActualNodes { get; }
        public IReadOnlyList<DielectricBoundaryPoint> Points { get; }
        public bool AllCrossingLeakageRetained { get; }
        public double IntegratedAddedCharge { get; }
        public double IntegratedFastCharge { get; }
        public double IntegratedRelaxationCharge { get; }
        public double? IntegratedRetainedLeakageCharge { get; }
        public double AddedMemoryIncrement { get; }
        public double RetainedModelChargeClosure { get; }
        public double MaximumAbsoluteAddedCurrent { get; }
        public double MaximumAbsoluteOriginalCoreCurrent { get; }
        public bool CompleteRun { get; }
        public DielectricBoundaryHistory(PhysicalAssemblyRun run,string componentId,IEnumerable<string> insidePins)
        {
            if(run==null||run.Samples.Count<2) throw new ArgumentException("Actual accepted component trajectory required for a dielectric terminal partition.");
            var part=run.Document.Components.Single(c=>c.Id==componentId);
            var network=part.Coupled?.Dielectrics??throw new ArgumentException("Actual retained dielectric network required.");
            var inside=insidePins?.ToArray()??throw new ArgumentNullException(nameof(insidePins));
            if(inside.Length==0||inside.Length>=part.PinIds.Count||inside.Distinct(StringComparer.Ordinal).Count()!=inside.Length||inside.Any(p=>!part.PinIds.Contains(p)))
                throw new ArgumentException("Explicit unique nonempty proper subset of actual component pins required; no implicit primary/secondary classification is guessed.");
            var membership=new HashSet<string>(inside,StringComparer.Ordinal);
            var outside=part.PinIds.Where(p=>!membership.Contains(p)).ToArray();
            var crossing=network.Paths.Where(p=>membership.Contains(p.PositivePin)!=membership.Contains(p.NegativePin)).ToArray();
            var points=new List<DielectricBoundaryPoint>();
            double integrated=0,fastIntegrated=0,relaxationIntegrated=0,leakageIntegrated=0;
            for(int index=0;index<run.Samples.Count;index++)
            {
                var sample=run.Samples[index];
                double charge=0;
                foreach(var path in crossing)
                {
                    int sign=membership.Contains(path.PositivePin)?1:-1;
                    double voltage=sample.NodeVolts[part.Node(path.PositivePin)]-sample.NodeVolts[part.Node(path.NegativePin)];
                    double polarization=sample.State(run.Layout,part,path.PolarizationKey);
                    charge+=sign*(path.Value("fastCapacitance")*voltage+path.Value("relaxationCapacitance")*polarization);
                }
                if(index==0)
                {
                    points.Add(new DielectricBoundaryPoint(sample.Seconds,false,charge,null,null,null,null,null,null));
                    continue;
                }
                if(!sample.HasIntervalReceipt) throw new ArgumentException("Every represented noninitial boundary endpoint needs accepted current evidence.");
                double actual=0,kcl=0,added=0,fast=0,relaxation=0,leakage=0;
                foreach(string pin in part.PinIds)
                {
                    if(!sample.TerminalCurrents.TryGetValue(componentId+":"+pin,out double current)) throw new ArgumentException("Missing actual accepted complete terminal current: "+pin);
                    kcl+=current;
                    if(membership.Contains(pin)) actual+=current;
                }
                foreach(var path in crossing)
                {
                    int sign=membership.Contains(path.PositivePin)?1:-1;
                    var receipt=new DielectricIntervalReceipt(run,componentId,path.Id,index);
                    added+=sign*receipt.TotalAmps;
                    fast+=sign*receipt.FastAmps;
                    relaxation+=sign*receipt.RelaxationAmps;
                    leakage+=sign*(receipt.RetainedLeakageAmps??0);
                }
                double dt=sample.Seconds-run.Samples[index-1].Seconds;
                integrated+=dt*added;
                fastIntegrated+=dt*fast;
                relaxationIntegrated+=dt*relaxation;
                leakageIntegrated+=dt*leakage;
                points.Add(new DielectricBoundaryPoint(sample.Seconds,true,charge,actual,added,fast,relaxation,crossing.All(p=>p.HasRetainedConductiveLeakage)?leakage:null,kcl));
            }
            Component=componentId;
            CompleteRun=run.IsComplete;
            InsidePins=Array.AsReadOnly(inside);
            OutsidePins=Array.AsReadOnly(outside);
            CrossingPaths=Array.AsReadOnly(crossing.Select(p=>p.Id).ToArray());
            SharedActualNodes=Array.AsReadOnly(inside.Select(part.Node).Intersect(outside.Select(part.Node),StringComparer.Ordinal).OrderBy(n=>n,StringComparer.Ordinal).ToArray());
            AllCrossingLeakageRetained=crossing.All(p=>p.HasRetainedConductiveLeakage);
            Points=points.AsReadOnly();
            IntegratedAddedCharge=integrated;
            IntegratedFastCharge=fastIntegrated;
            IntegratedRelaxationCharge=relaxationIntegrated;
            IntegratedRetainedLeakageCharge=AllCrossingLeakageRetained?leakageIntegrated:null;
            AddedMemoryIncrement=points.Last().AddedChargeMemory-points.First().AddedChargeMemory;
            RetainedModelChargeClosure=integrated-AddedMemoryIncrement-leakageIntegrated;
            MaximumAbsoluteAddedCurrent=points.Skip(1).Max(p=>Math.Abs(p.AddedDielectricAmps.Value));
            MaximumAbsoluteOriginalCoreCurrent=points.Skip(1).Max(p=>Math.Abs(p.OriginalCoreBoundaryAmps.Value));
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G12",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual explicitly selected terminal-boundary current decomposition / "+Component+"\n");
            text.AppendLine("Inside actual pins: "+string.Join(", ",InsidePins)+"; outside: "+string.Join(", ",OutsidePins));
            text.AppendLine("Crossing retained dielectric paths: "+(CrossingPaths.Count==0?"none":string.Join(", ",CrossingPaths)));
            text.AppendLine("Actual graph nodes shared ACROSS the chosen pin partition: "+(SharedActualNodes.Count==0?"none exposed by this component's pin map":string.Join(", ",SharedActualNodes)));
            text.AppendLine("Shared nodes mean the chosen pin groups are externally joined in the actual graph, even if their internal dielectric model is separate. Absence of a shared pin node does NOT exclude an external conductive path through other components or bench infrastructure.");
            text.AppendLine("Maximum actual added-path boundary current magnitude = "+N(MaximumAbsoluteAddedCurrent)+" A; original core boundary-current magnitude = "+N(MaximumAbsoluteOriginalCoreCurrent)+" A");
            text.AppendLine("Integrated added / fast / relaxation boundary charge = "+N(IntegratedAddedCharge)+" / "+N(IntegratedFastCharge)+" / "+N(IntegratedRelaxationCharge)+" C");
            text.AppendLine("Integrated conductive leakage across partition = "+(IntegratedRetainedLeakageCharge.HasValue?N(IntegratedRetainedLeakageCharge.Value)+" C":"Unknown for at least one crossing path; omitted model terms are not certified zero"));
            text.AppendLine("Added charge-memory increment = "+N(AddedMemoryIncrement)+" C; retained-model continuity closure after its explicit leakage terms = "+N(RetainedModelChargeClosure)+" C");
            text.AppendLine("Complete run = "+CompleteRun+". Original-core current = complete accepted pin-sum minus independently reconstructed added-path current; no second transient or imagined no-parasitic reference run is performed. Internal paths wholly inside/outside the partition cancel exactly and are not counted as barrier transfer.");
            text.AppendLine("This is an explicitly chosen current-accounting boundary, not an automatic safety isolation designation, measured CMTI certificate or a claim of zero total charge transfer through real insulation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double? value) => value?.ToString("G17",CultureInfo.InvariantCulture)??"";
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("component,inside_pins,outside_pins,time_s,has_interval,added_memory_c,complete_boundary_a,added_dielectric_a,original_core_boundary_a,fast_a,relaxation_a,retained_leakage_a,all_pin_KCL_a\n");
            foreach(var p in Points)
                text.AppendLine(string.Join(",",new[] {Q(Component),Q(string.Join(";",InsidePins)),Q(string.Join(";",OutsidePins)),N(p.Seconds),p.HasInterval?"true":"false",N(p.AddedChargeMemory),N(p.ActualCompleteBoundaryAmps),N(p.AddedDielectricAmps),N(p.OriginalCoreBoundaryAmps),N(p.FastDisplacementAmps),N(p.RelaxationAmps),N(p.RetainedLeakageAmps),N(p.CompletePinKclResidual)}));
            return text.ToString();
        }
    }
}
