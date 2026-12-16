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
            Add(exterior.Shell(), material);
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
