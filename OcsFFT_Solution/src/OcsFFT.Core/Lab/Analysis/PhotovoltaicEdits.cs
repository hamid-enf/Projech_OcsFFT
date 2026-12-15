using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PhotovoltaicEdits
    {
        public static PhysicalAssemblyDocument Replace(PhysicalAssemblyDocument graph,string component,PhotovoltaicModel model,AssemblyAnalogEnvelope package=null,AssemblyDrive environment=null,AssemblyDrive illumination=null)
        {
            if(graph==null||model==null) throw new ArgumentNullException();
            var part=graph.Components.Single(p=>p.Id==component);
            if(part.Analog?.Photovoltaic==null) throw new ArgumentException("An unrelated construction cannot be silently replaced by a photovoltaic.");
            var body=package??part.Analog.Package;
            body.RequirePins(PhotovoltaicModel.Pins);
            var ambient=environment??part.Environment;
            model.RequireAmbient(ambient.Before);
            model.RequireAmbient(ambient.During);
            if(ambient.Timeline!=null)
                foreach(var edge in ambient.Timeline.Edges)
                {
                    model.RequireAmbient(edge.ValueAfter);
                    if(edge.Seconds>graph.Duration) throw new ArgumentException("Photovoltaic environment timeline extends beyond retained graph duration.");
                }
            var light=illumination??part.Drive;
            model.RequireLight(light.Before);
            model.RequireLight(light.During);
            if(light.Timeline!=null)
                foreach(var edge in light.Timeline.Edges)
                {
                    model.RequireLight(edge.ValueAfter);
                    if(edge.Seconds>graph.Duration) throw new ArgumentException("Optical illumination edge extends beyond actual graph duration.");
                }
            var analog=new AssemblyAnalogConstruction(AssemblyAnalogFamily.PhotovoltaicJunction,body,photovoltaic:model);
            var replacement=new AssemblyComponent(part.Id,null,null,part.SeriesOhms,part.Length,part.Width,part.Height,null,null,light,ambient,part.Pose,part.Terminals,
                part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,analog);
            model.RequirePins(pin=>graph.Nodes.Single(n=>n.Id==part.Node(pin)).InitialVolts-graph.Nodes.Single(n=>n.Id==part.Node("N")).InitialVolts);
            return new PhysicalAssemblyDocument(graph.Id,graph.Step,graph.Duration,graph.Nodes,graph.Components.Select(p=>ReferenceEquals(p,part)?replacement:p));
        }
        public static PhysicalAssemblyDocument Illumination(PhysicalAssemblyDocument graph,string component,AssemblyDrive illumination)
        {
            if(illumination==null) throw new ArgumentNullException(nameof(illumination));
            DifferentialLinkModel.RequireUser(illumination.Evidence);
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Photovoltaic??throw new ArgumentException("Actual illuminated model required.");
            return Replace(graph,component,model,illumination:illumination);
        }
        public static PhysicalAssemblyDocument Coefficient(PhysicalAssemblyDocument graph,string component,string key,double selected,Provenance evidence)
        {
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Photovoltaic??throw new ArgumentException("Actual editable photovoltaic model required.");
            return Replace(graph,component,model.With(key,selected,evidence));
        }
        public static PhysicalAssemblyDocument Environment(PhysicalAssemblyDocument graph,string component,double kelvin,Provenance evidence)
        {
            DifferentialLinkModel.RequireUser(evidence);
            var model=graph?.Components.Single(p=>p.Id==component).Analog?.Photovoltaic??throw new ArgumentException("Actual editable photovoltaic model required.");
            return Replace(graph,component,model,environment:new AssemblyDrive(kelvin,kelvin,0,graph.Duration,evidence));
        }
    }
}
