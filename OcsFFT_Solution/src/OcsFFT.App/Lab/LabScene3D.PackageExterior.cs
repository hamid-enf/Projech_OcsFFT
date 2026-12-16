using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private bool AddClosedCapacitorBody(ComponentInstance component, PartFootprint footprint, Placement pose)
        {
            if(!PackageExteriorVisual.IsCapacitor(component) || footprint == null) return false;
            var exterior = PackageExterior.For(footprint);
            var material = PackageExteriorVisual.Material(PackageExteriorVisual.Colour(component.Definition.Value));
            if(PackageExteriorVisual.TryCreateCadShell(exterior,component.Definition.Value,out var imported))
            {
                var posed=new Model3DGroup(); posed.Children.Add(imported);
                var transform=new Transform3DGroup();
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),pose.RotationRadians*180/System.Math.PI)));
                transform.Children.Add(new TranslateTransform3D(pose.X,pose.Y,pose.Z)); posed.Transform=transform;
                _scene.Children.Add(posed);
                RegisterProjectPhysicalMeshes(posed,component.Id);
            }
            else Add(exterior.Shell(), material);
            if(exterior.HasCarrier)
                Add(exterior.Carrier(), PackageExteriorVisual.Material(Color.FromRgb(28, 85, 62)));
            var markings = new Model3DGroup();
            PackageExteriorVisual.AddMarkings(markings, exterior, component.Definition.Value, pose);
            foreach(var child in markings.Children)
            {
                _scene.Children.Add(child);
                if(child is GeometryModel3D model)
                    _pickables.Add(new MeshHit(model, component.Id, default(PinId)));
            }
            return true;

            void Add(PackageExteriorMesh mesh, Material paint)
            {
                var model = new GeometryModel3D(PackageExteriorVisual.Mesh(mesh, pose), paint) {BackMaterial = paint};
                FreezeGeometryAndMaterial(model);
                _scene.Children.Add(model);
                _pickables.Add(new MeshHit(model, component.Id, default(PinId)));
            }
        }
    }
}
