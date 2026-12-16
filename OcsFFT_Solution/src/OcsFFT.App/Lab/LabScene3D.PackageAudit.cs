using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>One real renderer mesh and its authoritative selection identity.</summary>
    internal sealed class PackageMeshAudit
    {
        internal IReadOnlyList<Point3D> WorldPositions { get; }
        internal IReadOnlyList<int> TriangleIndices { get; }
        internal IReadOnlyList<Point> TextureCoordinates { get; }
        internal string FrontFinish { get; }
        internal string BackFinish { get; }
        internal ComponentInstanceId Owner { get; }
        internal PinId Pin { get; }
        internal bool Pickable { get; }
        internal bool HasMaterial { get; }
        internal string SelectionToken { get; }
        internal PackageMeshAudit(GeometryModel3D shape,Matrix3D world,
            ComponentInstanceId owner,PinId pin,bool pickable,string selectionToken=null)
        {
            if(!(shape.Geometry is MeshGeometry3D mesh))
                throw new ArgumentException("Package audit requires the actual triangle mesh.");
            var positions=mesh.Positions.Select(p=>world.Transform(p)).ToArray();
            WorldPositions=Array.AsReadOnly(positions);
            TriangleIndices=Array.AsReadOnly(mesh.TriangleIndices.ToArray());
            TextureCoordinates=Array.AsReadOnly(mesh.TextureCoordinates.ToArray());
            FrontFinish=PackageMaterialSignature.Of(shape.Material);
            BackFinish=PackageMaterialSignature.Of(shape.BackMaterial);
            Owner=owner;
            Pin=pin;
            Pickable=pickable;
            HasMaterial=shape.Material!=null;
            SelectionToken=selectionToken??(!pin.IsEmpty?pin.Value:owner.Value);
        }
        internal Rect3D Bounds
        {
            get
            {
                var bounds=Rect3D.Empty;
                foreach(var position in WorldPositions) bounds.Union(position);
                return bounds;
            }
        }
    }

    /// <summary>
    /// Read-only geometry evidence from the production package drawing path.
    /// No scene lighting, bench scenery, substitute footprints or solver runs.
    /// This is not a screenshot or a mouse-hit acceptance certificate.
    /// </summary>
    internal sealed class PackageSceneAudit
    {
        internal IReadOnlyList<PackageMeshAudit> Meshes { get; }
        internal IReadOnlyDictionary<string,Point3D> TerminalCentres { get; }
        internal Model3DGroup Scene { get; }
        internal Placement Pose { get; }
        internal ComponentInstanceId Owner { get; }
        private readonly Func<Point3D,Vector3D,PickedObject> _pickRay;
        internal PackageSceneAudit(Model3DGroup scene,IEnumerable<PackageMeshAudit> meshes,
            ComponentInstanceId owner,Placement pose,Func<Point3D,Vector3D,PickedObject> pickRay=null)
        {
            _pickRay=pickRay;
            Scene=scene;
            Pose=pose;
            Owner=owner;
            var rows=meshes.ToArray();
            Meshes=Array.AsReadOnly(rows);
            var centres=new Dictionary<string,Point3D>(StringComparer.Ordinal);
            foreach(var row in rows)
            {
                if(row.Pin.IsEmpty) continue;
                // Production lead builders append the terminal tip after its
                // shaft. Retained packages append their independent endpoint
                // sphere after the body. Keep that real last terminal mesh,
                // not an invented point inferred from the package pitch.
                var b=row.Bounds;
                if(!b.IsEmpty)
                    centres[row.Pin.PinName]=new Point3D(b.X+b.SizeX*.5,b.Y+b.SizeY*.5,b.Z+b.SizeZ*.5);
            }
            TerminalCentres=new ReadOnlyDictionary<string,Point3D>(centres);
        }
        internal PickedObject PickRay(Point3D origin,Vector3D direction)
        {
            if(_pickRay==null) throw new InvalidOperationException("No production WPF picking context was captured.");
            return _pickRay(origin,direction);
        }
        internal Rect3D Bounds
        {
            get
            {
                var result=Rect3D.Empty;
                foreach(var mesh in Meshes) result.Union(mesh.Bounds);
                return result;
            }
        }
    }

    public sealed partial class LabScene3D
    {
        /// <summary>
        /// Shared by the actual scene and isolated library/audit previews.
        /// Finish meshes previously had no selection identity. Register only
        /// previously unbound meshes, preserving each real pin's existing tag.
        /// </summary>
        private void AddPlacedComponent(ComponentInstance component,Placement placement)
        {
            int first=_scene.Children.Count;
            int firstHit=_pickables.Count;
            if(!TryAddProjectPhysical(component,placement))
            {
                PartTemplate template = PartLibrary.Resolve(component, PartValues);
                if (template == null || template.Footprint == null)
                    AddSceneWarning("Component '" + component.Id
                        + "' has no verified package footprint. Its 6×6×3 mm box is an approximate visual placeholder; package dimensions and physical clearance are not certified.");
                if (component.Pins.Count > 64)
                    AddSceneWarning("Component '" + component.Id + "' has " + component.Pins.Count
                        + " pins, above the native detailed terminal limit of 64. Generic terminal markers are shown; physical pitch and seating are not certified.");

                AddComponentBody(component,placement);
                for(int index=0;index<component.Pins.Count;index++)
                    AddPin(component.Id,component.Pins[index].Name,placement,index,component.Pins.Count);
                AddComponentDetails(component,placement);
            }
            var known=new HashSet<GeometryModel3D>(_pickables.Skip(firstHit).Select(hit=>hit.Model));
            for(int index=first;index<_scene.Children.Count;index++) Register(_scene.Children[index]);
            void Register(Model3D model)
            {
                if(model is GeometryModel3D mesh)
                {
                    if(known.Add(mesh)) _pickables.Add(new MeshHit(mesh,component.Id,default(PinId)));
                }
                else if(model is Model3DGroup group)
                    foreach(var child in group.Children) Register(child);
            }
        }

        // Only allocated for an isolated acceptance capture. Ordinary scene
        // rebuilds do not retain a parallel list of instrument meshes.
        private List<GeometryModel3D> _instrumentBodyMeshes;

        internal static PackageSceneAudit InspectActualInstrument(LabProject project,string id)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            BenchInstrumentLayout.Index(id);
            var renderer=new LabScene3D(new Viewport3D()) {
                InstrumentLayout=project.InstrumentLayout,
                DcSupply=project.DcSupply,
                Generator=project.Generator,
                Scope=project.Scope,
                _activeBreadboards=project.Breadboards,
                _activeGraph=project.Graph,
                _activeWireRoutes=project.WireRoutes,
                PartValues=project.Values,
                PhysicalParts=project.PhysicalParts,
                _instrumentBodyMeshes=new List<GeometryModel3D>()
            };
            var placements=new Dictionary<ComponentInstanceId,Placement>();
            foreach(var component in project.Graph.Components)
            {
                if(!project.Placements.TryGet(component.Id,out var placement))
                    throw new ArgumentException("Instrument capture requires complete package placements.");
                placements.Add(component.Id,placement);
            }
            renderer.BeginElectricalGeometry(placements);
            renderer.BeginCableRouting(placements);
            if(id=="$supply") renderer.AddDcSupply(project.Breadboards);
            else if(id=="$generator") renderer.AddSignalGenerator(project.Breadboards);
            else renderer.AddBenchScope(project.Breadboards);
            var tags=renderer._pickables.ToDictionary(hit=>hit.Model);
            var root=new Model3DGroup();
            var rows=new List<PackageMeshAudit>();
            foreach(var shape in renderer._instrumentBodyMeshes)
            {
                root.Children.Add(shape);
                bool bound=tags.TryGetValue(shape,out var tag);
                rows.Add(new PackageMeshAudit(shape,shape.Transform.Value,default(ComponentInstanceId),default(PinId),
                    bound,bound?tag.JumperId:null));
            }
            var pose=new Placement(project.InstrumentLayout.X(id),project.InstrumentLayout.Y(id),0,
                project.InstrumentLayout.Angle(id)*Math.PI/180);
            return new PackageSceneAudit(root,rows,default(ComponentInstanceId),pose,
                (origin,direction)=>renderer.Pick(new RayHitTestParameters(origin,direction)));
        }

        internal static PackageSceneAudit InspectActualPackage(LabProject project,
            ComponentInstanceId owner,Placement pose)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            var component=project.Graph.Component(owner)
                ??throw new ArgumentException("Package audit owner does not exist.");
            if(!double.IsFinite(pose.X)||!double.IsFinite(pose.Y)||!double.IsFinite(pose.Z)
                ||!double.IsFinite(pose.RotationRadians))
                throw new ArgumentException("Package audit requires a finite authoritative pose.");
            var renderer=new LabScene3D(new Viewport3D()) {
                PartValues=project.Values,
                PhysicalParts=project.PhysicalParts,
                _activeGraph=project.Graph,
                _activeBreadboardSeats=project.BreadboardSeats,
                _activeBreadboards=project.Breadboards,
                _activeWireRoutes=project.WireRoutes
            };
            renderer.AddPlacedComponent(component,pose);
            var tags=renderer._pickables.ToDictionary(hit=>hit.Model);
            var rows=new List<PackageMeshAudit>();
            Collect(renderer.Scene,Matrix3D.Identity);
            return new PackageSceneAudit(renderer.Scene,rows,owner,pose,
                (origin,direction)=>renderer.Pick(new RayHitTestParameters(origin,direction)));
            void Collect(Model3D model,Matrix3D parent)
            {
                var world=model.Transform.Value;
                world.Append(parent);
                if(model is GeometryModel3D shape)
                {
                    bool bound=tags.TryGetValue(shape,out var tag);
                    rows.Add(new PackageMeshAudit(shape,world,
                        bound?tag.Component:default(ComponentInstanceId),
                        bound?tag.Pin:default(PinId),bound));
                }
                else if(model is Model3DGroup group)
                    foreach(var child in group.Children) Collect(child,world);
            }
        }
    }
}
