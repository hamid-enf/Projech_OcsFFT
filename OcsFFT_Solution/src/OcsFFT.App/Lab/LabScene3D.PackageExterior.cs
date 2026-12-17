using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private bool AddImportedDiscreteBody(ComponentInstance component,PartFootprint footprint,Placement pose)
        {
            if(footprint==null||footprint.Style!=FootprintStyle.Axial) return false;
            string definition=component.Definition.Value;
            string asset=definition.StartsWith("resistor.",System.StringComparison.Ordinal)?"axial-resistor":
                definition.StartsWith("diode.",System.StringComparison.Ordinal)?"axial-diode":null;
            if(asset==null) return false;
            if(asset=="axial-diode"&&DiscreteLibraryProfiles.Find(definition)?.BodyFinish=="glass") asset="axial-glass-diode";
            // Body mesh and electrical marking are independent: axial
            // resistor bands are generated only from its saved Primary value;
            // diode cathode polarity remains defined by the package asset.
            var group=new Model3DGroup();
            group.Children.Add(PackageAssetLibrary.Create(asset,footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM));
            if(asset=="axial-resistor"&&PartValues!=null
                &&PartValues.TryGet(component.Id,out var savedValue)
                &&savedValue.Primary!=null&&savedValue.Primary.Unit=="ohm")
                PackageValueMarkingVisual.AddAxialResistorBands(group,footprint,savedValue);
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),pose.RotationRadians*180/System.Math.PI)));
            transform.Children.Add(new TranslateTransform3D(pose.X,pose.Y,pose.Z));
            group.Transform=transform; _scene.Children.Add(group);
            RegisterProjectPhysicalMeshes(group,component.Id);
            return true;
        }
        private bool AddClosedCapacitorBody(ComponentInstance component, PartFootprint footprint, Placement pose)
        {
            if(!PackageExteriorVisual.IsCapacitor(component)
                ||!PackageExteriorVisual.SupportsClosedCapacitorExterior(footprint)) return false;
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
            string savedValue=PartValues!=null&&PartValues.TryGet(component.Id,out var componentValue)
                ?PackageValueMarkingVisual.Format(componentValue):null;
            PackageExteriorVisual.AddMarkings(markings, exterior, component.Definition.Value, pose,savedValue);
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
