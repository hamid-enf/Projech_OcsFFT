using System;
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
                AddPickable(CreateTubePath(path, geometry.VisualRadius, 12), metal);
            var tip = geometry.Tip;
            var tipColour = geometry.Contact == NativeLeadContactDisplay.InvalidSavedSeat
                ? Color.FromRgb(230, 134, 57) : Color.FromRgb(205, 180, 90);
            AddPickable(Sphere(geometry.TipRadius, 12, new Point3D(tip.X, tip.Y, tip.Z)),
                MakeMaterial(tipColour, null, 24));

            // A compact terminal identifier beside the exact saved aperture.
            // This is a visual annotation only; it neither creates nor moves a
            // CircuitGraph connection or a breadboard contact.
            if(geometry.Contact==NativeLeadContactDisplay.ActualSeat&&geometry.Seat.HasValue
                &&_activeBreadboards!=null
                &&_activeBreadboards.TryGet(geometry.Seat.Value.BoardId,out var board))
            {
                double offset=Math.Min(board.Definition.PitchM*.52,.00140);
                double angle=pose.RotationRadians;
                double lx=tip.X-Math.Sin(angle)*offset;
                double ly=tip.Y+Math.Cos(angle)*offset;
                double labelZ=board.Placement.Z+.00012;
                string pinName=component.Pins[index].Name;
                string number=component.Pins[index].Number>0
                    ?component.Pins[index].Number.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    :(index+1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                string alias=PackagePinMarkingVisual.ShortName(pinName);
                string label=!string.IsNullOrWhiteSpace(alias)
                    &&!string.Equals(alias,number,System.StringComparison.Ordinal)?number+":"+alias:number;
                var annotation=new Model3DGroup();
                BreakoutCarrierVisual.AddLabel(annotation,label,lx,ly,labelZ,.00124,.00042,
                    Brushes.DarkSlateGray);
                annotation.Freeze();
                _scene.Children.Add(annotation);
            }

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
