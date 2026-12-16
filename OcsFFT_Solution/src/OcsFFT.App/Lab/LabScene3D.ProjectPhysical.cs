using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public ProjectPhysicalPartMap PhysicalParts { get; set; }=new ProjectPhysicalPartMap();
        private ProjectPhysicalRun _physicalPublication;
        private string _physicalVisualSignature;
        public ProjectPhysicalRun PhysicalPublication
        {
            get => _physicalPublication;
            set { _physicalPublication=value; _physicalVisualSignature=null; }
        }
        public int PhysicalPublicationIndex { get; set; }
        public bool PhysicalCutaway { get; set; }=false;
        /// <summary>Preview geometry is not a new accepted physical run or document.</summary>
        public void RebuildPlacementPreview(CircuitGraph graph,
            IDictionary<ComponentInstanceId,Placement> placements,BreadboardSeatMap seats,
            BreadboardWorkspace boards,WireRouteMap routes)
        {
            var publication=_physicalPublication;
            var signature=_physicalVisualSignature;
            int sample=PhysicalPublicationIndex;
            // Do not draw accepted sample overlays at a temporary, unaccepted pose.
            _physicalPublication=null;
            try
            {
                Rebuild(graph,placements,seats,boards,routes);
            }
            finally
            {
                _physicalPublication=publication;
                _physicalVisualSignature=signature;
                PhysicalPublicationIndex=sample;
            }
        }
        private void CheckProjectPhysicalPublication(IDictionary<ComponentInstanceId,Placement> placements)
        {
            if(PhysicalPublication==null) return;
            try
            {
                var signatureProject=new LabProject {Graph=_activeGraph,Values=PartValues??new ValueMap(),PhysicalParts=PhysicalParts??new ProjectPhysicalPartMap()};
                foreach(var pair in placements) signatureProject.Placements.Set(pair.Key,pair.Value);
                string signature=ProjectPhysicalRun.Fingerprint(signatureProject);
                if(_physicalVisualSignature==null) _physicalVisualSignature=signature;
                else if(_physicalVisualSignature!=signature) PhysicalPublication=null;
            }
            catch(ArgumentException) { PhysicalPublication=null; }
            catch(InvalidOperationException) { PhysicalPublication=null; }
        }
        private bool TryAddProjectPhysical(ComponentInstance component,Placement placement)
        {
            if(PhysicalParts==null||!PhysicalParts.TryGet(component.Id,out var physical))
            {
                if(ProjectPhysicalPart.IsDefinition(component.Definition)) throw new InvalidOperationException("Main-scene physical construction is missing; refusing a generic replacement body: "+component.Id);
                return TryAddAcceptedLegacyConstruction(component,placement);
            }
            physical.Validate(component);
            var construction=physical.Construction();
            PhysicalAssemblySnapshot sample=null;
            PhysicalAssemblyRun run=null;
            if(PhysicalPublication!=null)
            {
                var compiled=PhysicalPublication.Compilation;
                string solver=compiled.ComponentOwners.FirstOrDefault(p=>p.Value==component.Id).Key;
                if(solver!=null)
                {
                    run=PhysicalPublication.Run;
                    construction=run.Document.Components.Single(p=>p.Id==solver);
                    int index=Math.Clamp(PhysicalPublicationIndex,0,run.Samples.Count-1);
                    sample=run.Samples[index];
                }
            }
            var body=BreakoutCarrierVisual.Wrap(physical,PhysicalAssemblyVisual.Body(construction,run,sample,PhysicalCutaway));
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),placement.RotationRadians*180/Math.PI)));
            transform.Children.Add(new TranslateTransform3D(placement.X,placement.Y,placement.Z));
            body.Transform=transform;
            _scene.Children.Add(body);
            RegisterProjectPhysicalMeshes(body,component.Id);
            foreach(string name in physical.Pins)
            {
                var local=physical.Carrier==null?construction.LocalEnd(name,construction.Instrumented?.Connector==null?0:construction.Drive.At(sample?.Seconds??0)):physical.LocalEndpoint(name);
                Point3D end=transform.Transform(new Point3D(local.X,local.Y,local.Z));
                var material=MakeMaterial(Color.FromRgb(204,180,88),Colors.White,35);
                var terminal=new GeometryModel3D(Sphere(.00055,8,end),material) {BackMaterial=material};
                _scene.Children.Add(terminal);
                _pickables.Add(new MeshHit(terminal,component.Id,PinId.Of(component.Id,name)));
            }
            return true;
        }
        private bool TryAddAcceptedLegacyConstruction(ComponentInstance component,Placement placement)
        {
            if(PhysicalPublication==null||PartValues==null||!PartValues.TryGet(component.Id,out var value)||(value.Passive==null&&value.Junction==null&&value.Magnetic==null&&PartLibrary.Resolve(component,PartValues)?.IsDiode!=true)) return false;
            var owner=PhysicalPublication.Compilation.ComponentOwners.FirstOrDefault(p=>p.Value==component.Id);
            if(owner.Key==null) return false;
            var part=PhysicalPublication.Run.Document.Components.Single(c=>c.Id==owner.Key);
            if(part.Infrastructure==null) return false;
            var template=PartLibrary.Resolve(component,PartValues)??throw new ArgumentException("Actual published legacy construction lost its retained independent package.");
            int index=Math.Clamp(PhysicalPublicationIndex,0,PhysicalPublication.Samples.Count-1);
            var sample=PhysicalPublication.Run.Samples[index];
            var temperatures=part.Infrastructure.Branches.Where(b=>b.ThermalLaw!=null).Select(b=>sample.HasIntervalReceipt?sample.Observations[part.Id+"."+b.Id+".temperature"].Value:b.ThermalLaw.InitialKelvin).ToArray();
            double? kelvin=temperatures.Length==0?null:temperatures.Max();
            var body=part.Infrastructure.MutualFields.Count>0?RetainedMutualFieldVisual.Create(part,sample,PhysicalCutaway):part.Infrastructure.Branches.Any(b=>b.JunctionLaw!=null)?RetainedJunctionConstructionVisual.Create(part,template.Footprint,sample,PhysicalCutaway,template.Definition.Value):RetainedPassiveConstructionVisual.Create(value,template.Footprint,PhysicalCutaway,kelvin,template.Definition.Value);
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),placement.RotationRadians*180/Math.PI)));
            transform.Children.Add(new TranslateTransform3D(placement.X,placement.Y,placement.Z));
            body.Transform=transform;
            _scene.Children.Add(body);
            RegisterProjectPhysicalMeshes(body,component.Id);
            foreach(var pin in part.PinIds)
            {
                var point=part.LocalEnd(pin);
                var centre=transform.Transform(new Point3D(point.X,point.Y,point.Z));
                var material=MakeMaterial(Color.FromRgb(205,184,108),Colors.White,30);
                var terminal=new GeometryModel3D(Sphere(.0005,8,centre),material) {BackMaterial=material};
                _scene.Children.Add(terminal);
                _pickables.Add(new MeshHit(terminal,component.Id,PhysicalPublication.Compilation.TerminalOwners[part.Id+":"+pin]));
            }
            return true;
        }
        private void RegisterProjectPhysicalMeshes(Model3D model,ComponentInstanceId id)
        {
            if(model is GeometryModel3D geometry)
            {
                string pin=PhysicalTerminalVisualIdentity.Pin(geometry);
                _pickables.Add(new MeshHit(geometry,id,pin==null?default(PinId):PinId.Of(id,pin)));
                return;
            }
            if(model is Model3DGroup group)
                foreach(var child in group.Children) RegisterProjectPhysicalMeshes(child,id);
        }
        private bool TryProjectPhysicalEndpoint(ComponentInstance component,Placement placement,string pin,out Point3D point)
        {
            point=default(Point3D);
            if(PhysicalParts==null||!PhysicalParts.TryGet(component.Id,out var physical)) return false;
            physical.Validate(component);
            var local=physical.LocalEndpoint(pin);
            if(PhysicalPublication!=null&&physical.Carrier==null)
            {
                var pair=PhysicalPublication.Compilation.ComponentOwners.FirstOrDefault(p=>p.Value==component.Id);
                if(pair.Key!=null)
                {
                    var run=PhysicalPublication.Run;
                    var sample=run.Samples[Math.Clamp(PhysicalPublicationIndex,0,run.Samples.Count-1)];
                    var part=run.Document.Components.Single(p=>p.Id==pair.Key);
                    local=part.LocalEnd(pin,part.Instrumented?.Connector==null?0:part.Drive.At(sample.Seconds));
                }
            }
            double cosine=Math.Cos(placement.RotationRadians),sine=Math.Sin(placement.RotationRadians);
            point=new Point3D(placement.X+local.X*cosine-local.Y*sine,placement.Y+local.X*sine+local.Y*cosine,placement.Z+local.Z);
            return true;
        }
    }
}
