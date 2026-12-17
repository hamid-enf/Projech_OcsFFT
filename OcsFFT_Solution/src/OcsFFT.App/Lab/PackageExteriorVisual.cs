using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>Opaque outer packages. No internal geometry builders are called.</summary>
    internal static class PackageExteriorVisual
    {
        public static bool IsCapacitor(ComponentInstance component)
        {
            return component != null && component.Definition.Value.StartsWith("capacitor.", StringComparison.Ordinal);
        }

        /// <summary>
        /// Only ordinary closed package families use the generic exterior CAD
        /// path. Mechanical capacitors (drums, trimmers, air variables, coin
        /// cans, radial film cylinders and SMD carriers) have dedicated
        /// production finish builders and must not be intercepted here.
        /// </summary>
        public static bool SupportsClosedCapacitorExterior(PartFootprint footprint)
        {
            if(footprint==null) return false;
            switch(footprint.Style)
            {
                case FootprintStyle.Axial:
                case FootprintStyle.RadialDisc:
                case FootprintStyle.RadialCan:
                case FootprintStyle.AxialBox:
                case FootprintStyle.RadialBox:
                case FootprintStyle.RadialBead:
                case FootprintStyle.AxialCan:
                    return true;
                default:
                    return false;
            }
        }

        public static Color Colour(string definition)
        {
            if(definition == "capacitor.ceramic.x7r") return Color.FromRgb(174, 111, 51);
            if(definition == "capacitor.electrolytic.generic") return Color.FromRgb(43, 63, 88);
            var finish = DiscreteLibraryProfiles.Find(definition)?.BodyFinish;
            switch(finish)
            {
                case "ceramic-class2": return Color.FromRgb(174, 111, 51);
                case "ceramic-class1": return Color.FromRgb(205, 160, 104);
                case "mica": return Color.FromRgb(128, 68, 42);
                case "electrolytic": return Color.FromRgb(43, 63, 88);
                case "supercap": return Color.FromRgb(38, 78, 65);
                case "tantalum": return Color.FromRgb(197, 147, 39);
                case "film-pp": return Color.FromRgb(48, 91, 160);
                case "film": return Color.FromRgb(157, 61, 40);
                default: return Color.FromRgb(75, 108, 147);
            }
        }

        public static MeshGeometry3D Mesh(PackageExteriorMesh source, Placement? pose = null)
        {
            var mesh = new MeshGeometry3D();
            foreach(var original in source.Points)
            {
                var p = pose.HasValue ? original.World(pose.Value) : original;
                mesh.Positions.Add(new Point3D(p.X, p.Y, p.Z));
            }
            foreach(int index in source.Indices) mesh.TriangleIndices.Add(index);
            mesh.Freeze();
            return mesh;
        }

        public static Model3DGroup Create(PartFootprint footprint, string definition = null)
        {
            var exterior = PackageExterior.For(footprint);
            var group = new Model3DGroup();
            if(TryCreateCadShell(exterior,definition,out var shell)) group.Children.Add(shell);
            else Add(group, exterior.Shell(), Material(Colour(definition)), null);
            if(exterior.HasCarrier)
                Add(group, exterior.Carrier(), Material(Color.FromRgb(28, 85, 62)), null);
            AddMarkings(group, exterior, definition, null);
            return group;
        }

        internal static bool TryCreateCadShell(PackageExterior exterior,string definition,out Model3DGroup shell)
        {
            shell=null;
            // Keep accepted native resistor previews on the same artwork as
            // the unenergized library/bench; no solver-state appearance swap.
            if(definition!=null&&definition.StartsWith("resistor.",StringComparison.Ordinal)
                &&exterior.Footprint.Style==FootprintStyle.Axial)
            {
                shell=PackageAssetLibrary.Create("axial-resistor",exterior.ShellLength,exterior.ShellWidth,
                    exterior.ShellHeight,exterior.ShellCentreZ);
                return true;
            }
            // Other unrelated body styles retain their own renderer.
            if(definition==null||!definition.StartsWith("capacitor.",StringComparison.Ordinal)) return false;
            string asset;
            if(exterior.Footprint.Style==FootprintStyle.RadialBead) asset="tantalum-bead";
            else switch(exterior.Shape)
            {
                case PackageExteriorShape.AxialCan: asset="axial-can"; break;
                case PackageExteriorShape.CoatedDisc: asset="coated-disc"; break;
                case PackageExteriorShape.UprightCan:
                case PackageExteriorShape.CarrierCan: asset="radial-can"; break;
                default: asset="film-box"; break;
            }
            shell=PackageAssetLibrary.Create(asset,exterior.ShellLength,exterior.ShellWidth,
                exterior.ShellHeight,exterior.ShellCentreZ,Colour(definition),IsPolarized(definition));
            return true;
        }

        public static void AddMarkings(Model3DGroup group, PackageExterior exterior,
            string definition, Placement? pose,string savedValue=null)
        {
            var ink = Material(Color.FromRgb(216, 222, 222));
            if(!string.IsNullOrWhiteSpace(savedValue))
            {
                var point=exterior.TopMark(0,0);
                double labelWidth=Math.Min(exterior.ShellLength*.74,.0072);
                double labelHeight=Math.Min(Math.Min(exterior.ShellWidth,exterior.ShellHeight)*.30,.0022);
                var labelInk=DiscreteLibraryProfiles.Find(definition)?.BodyFinish=="tantalum"
                    ?Brushes.Black:Brushes.White;
                var labelGroup=new Model3DGroup();
                if(exterior.Shape==PackageExteriorShape.CoatedDisc)
                    BreakoutCarrierVisual.AddLabelXZ(labelGroup,savedValue,point.X,point.Y,point.Z,
                        labelWidth,labelHeight,labelInk);
                else if(exterior.Shape==PackageExteriorShape.UprightCan
                    ||exterior.Shape==PackageExteriorShape.CarrierCan)
                {
                    labelHeight=Math.Min(exterior.ShellHeight*.40,.0036);
                    BreakoutCarrierVisual.AddLabelOnUprightCylinder(labelGroup,savedValue,
                        exterior.ShellLength*.5,exterior.ShellWidth*.5,exterior.ShellCentreZ,
                        labelWidth,labelHeight,labelInk);
                }
                else if(exterior.Shape==PackageExteriorShape.AxialCan)
                    BreakoutCarrierVisual.AddLabelOnAxialCylinder(labelGroup,savedValue,
                        exterior.ShellWidth*.5,exterior.ShellHeight*.5,0,labelWidth,labelHeight,labelInk);
                else
                    BreakoutCarrierVisual.AddLabel(labelGroup,savedValue,point.X,point.Y,point.Z,
                        labelWidth,labelHeight,labelInk);
                if(pose.HasValue)
                {
                    var transform=new Transform3DGroup();
                    transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(
                        new Vector3D(0,0,1),pose.Value.RotationRadians*180/Math.PI)));
                    transform.Children.Add(new TranslateTransform3D(pose.Value.X,pose.Value.Y,pose.Value.Z));
                    labelGroup.Transform=transform;
                }
                group.Children.Add(labelGroup);
            }
            // Abstract ink bars are not ratings, a manufacturer logo or a
            // claimed part number. They remain on the outer package surface.
            AddLine(-.55, .12, .4, .12);
            AddLine(-.55, -.12, .05, -.12);
            if(IsPolarized(definition))
            {
                bool positive=DiscreteLibraryProfiles.Find(definition)?.BodyFinish=="tantalum";
                // Pin 1 is at -X, pin 2 at +X in the retained footprint.
                // Tantalum marks positive; electrolytic cans mark negative.
                double side=positive?-1:1;
                AddLine(side*.65, -.65, side*.65, .65);
                AddLine(side*.48, -.65, side*.48, .65);
                AddLine(side*.45, 0, side*.7, 0);
                if(positive) AddLine(-.575,-.18,-.575,.18);
            }
            void AddLine(double ax, double ay, double bx, double by)
            {
                var a = exterior.TopMark(ax, ay);
                var b = exterior.TopMark(bx, by);
                if(pose.HasValue)
                {
                    a = a.World(pose.Value);
                    b = b.World(pose.Value);
                }
                PhysicalAssemblyVisual.AddRod(group, new Point3D(a.X, a.Y, a.Z),
                    new Point3D(b.X, b.Y, b.Z), Math.Min(exterior.Width, exterior.Height) * .008, ink);
            }
        }

        private static bool IsPolarized(string definition)
        {
            if(definition == null) return false;
            if(definition == "capacitor.electrolytic.generic") return true;
            var finish = DiscreteLibraryProfiles.Find(definition)?.BodyFinish;
            // No polarity is inferred merely from a cylindrical body.
            return finish == "electrolytic" || finish == "supercap" || finish == "tantalum";
        }

        public static Material Material(Color colour)
        {
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            var material = new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(brush));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromRgb(90, 98, 106)), 30));
            material.Freeze();
            return material;
        }

        public static void Add(Model3DGroup group, PackageExteriorMesh mesh, Material material, Placement? pose)
        {
            var model = new GeometryModel3D(Mesh(mesh, pose), material) {BackMaterial = material};
            model.Freeze();
            group.Children.Add(model);
        }
    }
}
