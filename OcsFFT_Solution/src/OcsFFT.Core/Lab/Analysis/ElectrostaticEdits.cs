using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class ElectrostaticEdits
    {
        public static PhysicalAssemblyDocument Replace(PhysicalAssemblyDocument graph,string component,ElectrostaticModel model,AssemblyAnalogEnvelope package=null,AssemblyDrive environment=null,AssemblyDrive force=null)
        {
            if(graph==null||model==null) throw new ArgumentNullException();
            var part=graph.Components.Single(p=>p.Id==component);
            if(part.Analog?.Electrostatic==null) throw new ArgumentException("An unrelated construction cannot be silently replaced by a electrostatic.");
            var body=package??part.Analog.Package;
            body.RequirePins(ElectrostaticModel.Pins);
            var ambient=environment??part.Environment;
            model.RequireAmbient(ambient.Before);
            model.RequireAmbient(ambient.During);
            if(ambient.Timeline!=null)
                foreach(var edge in ambient.Timeline.Edges)
                {
                    model.RequireAmbient(edge.ValueAfter);
                    if(edge.Seconds>graph.Duration) throw new ArgumentException("Electrostatic environment timeline extends beyond retained graph duration.");
                }
            var mechanical=force??part.Drive;
            model.RequireForce(mechanical.Before);
            model.RequireForce(mechanical.During);
            if(mechanical.Timeline!=null)
                foreach(var edge in mechanical.Timeline.Edges)
                {
                    model.RequireForce(edge.ValueAfter);
                    if(edge.Seconds>graph.Duration) throw new ArgumentException("Mechanical-force edge outside retained graph duration.");
                }
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.ElectrostaticTransducer,body,electrostatic:model);
            var replacement=new AssemblyComponent(part.Id,null,null,part.SeriesOhms,part.Length,part.Width,part.Height,null,null,mechanical,ambient,part.Pose,part.Terminals,
                part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,analog);
            model.RequirePins(pin=>graph.Nodes.Single(n=>n.Id==part.Node(pin)).InitialVolts-graph.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts);
            return new PhysicalAssemblyDocument(graph.Id,graph.Step,graph.Duration,graph.Nodes,graph.Components.Select(p=>ReferenceEquals(p,part)?replacement:p));
        }
        public static PhysicalAssemblyDocument Coefficient(PhysicalAssemblyDocument graph,string component,string key,double selected,Provenance evidence)
        {
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Electrostatic??throw new ArgumentException("Actual editable electrostatic model required.");
            return Replace(graph,component,model.With(key,selected,evidence));
        }
        public static PhysicalAssemblyDocument Force(PhysicalAssemblyDocument graph,string component,double newtons,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Electrostatic??throw new ArgumentException("Actual editable reciprocal electrostatic required.");
            model.RequireForce(newtons);
            return Replace(graph,component,model,force:new AssemblyDrive(newtons,newtons,0,graph.Duration,evidence));
        }
        public static PhysicalAssemblyDocument Environment(PhysicalAssemblyDocument graph,string component,double kelvin,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Electrostatic??throw new ArgumentException("Actual editable electrostatic model required.");
            return Replace(graph,component,model,environment:new AssemblyDrive(kelvin,kelvin,0,graph.Duration,evidence));
        }
    }
}
