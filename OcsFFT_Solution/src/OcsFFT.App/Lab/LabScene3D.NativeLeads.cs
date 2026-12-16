using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void AddExteriorNativeLead(ComponentInstance component, PartFootprint footprint,
            Placement pose, int index)
        {
            var id = PinId.Of(component.Id, component.Pins[index].Name);
            var geometry = NativeLeadGeometry.Create(component, footprint, pose, index,
                _activeBreadboardSeats, _activeBreadboards, _activeGraph.NetOf(id), true);
            var path = new List<Point3D>();
            foreach(var p in geometry.Path) path.Add(new Point3D(p.X, p.Y, p.Z));
            var metal = MakeMaterial(Color.FromRgb(173, 180, 184), Color.FromRgb(224, 230, 234), 42);
            if(path.Count > 1)
                AddPickable(CreateTubePath(path, geometry.Radius, 10), metal);
            var tip = geometry.Tip;
            var tipColour = geometry.Contact == NativeLeadContactDisplay.InvalidSavedSeat
                ? Color.FromRgb(230, 134, 57) : Color.FromRgb(205, 180, 90);
            AddPickable(Sphere(3.6e-4, 10, new Point3D(tip.X, tip.Y, tip.Z)),
                MakeMaterial(tipColour, null, 18));

            void AddPickable(MeshGeometry3D mesh, Material material)
            {
                var model = new GeometryModel3D(mesh, material) {BackMaterial = material};
                FreezeGeometryAndMaterial(model);
                _scene.Children.Add(model);
                // Both the shaft and tip belong to this exact terminal. Body
                // and ink keep their existing separate component-level hits.
                _pickables.Add(new MeshHit(model, component.Id, id));
            }
        }
    }
}
