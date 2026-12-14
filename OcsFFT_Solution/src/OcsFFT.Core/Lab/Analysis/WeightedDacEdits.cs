using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class WeightedDacEdits
    {
        public static PhysicalAssemblyDocument Replace(PhysicalAssemblyDocument graph,string component,WeightedDacModel model,AssemblyAnalogEnvelope package=null,AssemblyDrive environment=null)
        {
            if(graph==null||model==null) throw new ArgumentNullException();
            var part=graph.Components.Single(p=>p.Id==component);
            if(part.Analog?.WeightedDac==null) throw new ArgumentException("An unrelated construction cannot be silently replaced by a weighted DAC.");
            var body=package??part.Analog.Package;
            body.RequirePins(WeightedDacModel.Pins);
            var ambient=environment??part.Environment;
            model.RequireKelvin(ambient.Before);
            model.RequireKelvin(ambient.During);
            if(ambient.Timeline!=null)
                foreach(var edge in ambient.Timeline.Edges)
                {
                    model.RequireKelvin(edge.ValueAfter);
                    if(edge.Seconds>graph.Duration) throw new ArgumentException("WeightedDac environment timeline extends beyond retained graph duration.");
                }
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.WeightedResistorDac,body,weightedDac:model);
            var replacement=new AssemblyComponent(part.Id,null,null,part.SeriesOhms,part.Length,part.Width,part.Height,null,null,part.Drive,ambient,part.Pose,part.Terminals,
                part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,analog);
            model.RequirePins(pin=>graph.Nodes.Single(n=>n.Id==part.Node(pin)).InitialVolts-graph.Nodes.Single(n=>n.Id==part.Node("VSS")).InitialVolts);
            return new PhysicalAssemblyDocument(graph.Id,graph.Step,graph.Duration,graph.Nodes,graph.Components.Select(p=>ReferenceEquals(p,part)?replacement:p));
        }
        public static PhysicalAssemblyDocument Coefficient(PhysicalAssemblyDocument graph,string component,string key,double selected,Provenance evidence)
        {
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.WeightedDac??throw new ArgumentException("Actual editable weighted DAC model required.");
            return Replace(graph,component,model.With(key,selected,evidence));
        }
        public static PhysicalAssemblyDocument Environment(PhysicalAssemblyDocument graph,string component,double kelvin,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.WeightedDac??throw new ArgumentException("Actual editable weighted DAC model required.");
            return Replace(graph,component,model,environment:new AssemblyDrive(kelvin,kelvin,0,graph.Duration,evidence));
        }
    }
}
