using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        internal static MeshGeometry3D OrientedPackageBox(Placement pose,PartFootprint footprint)
        {
            var mesh=Box(CentreOf(pose),footprint.BodyLengthM,footprint.BodyWidthM,footprint.BodyHeightM).Clone();
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            for(int i=0;i<mesh.Positions.Count;i++)
            {
                var p=mesh.Positions[i];
                double x=p.X-pose.X,y=p.Y-pose.Y;
                mesh.Positions[i]=new Point3D(pose.X+x*c-y*s,pose.Y+x*s+y*c,p.Z);
            }
            RotatePackageNormals(mesh,c,s);
            return mesh;
        }
        private static MeshGeometry3D ToroidalPackage(Placement pose,PartFootprint footprint)
        {
            const int rings=48,sides=16;
            var mesh=new MeshGeometry3D();
            double outer=footprint.BodyWidthM*.5-footprint.LeadDiameterM*.3;
            double radial=outer*.34;
            double major=outer-radial;
            double halfHeight=footprint.BodyHeightM*.5-footprint.LeadDiameterM*.3;
            for(int ring=0;ring<rings;ring++)
            {
                double theta=2*Math.PI*ring/rings+pose.RotationRadians;
                for(int side=0;side<sides;side++)
                {
                    double phi=2*Math.PI*side/sides;
                    double radius=major+radial*Math.Cos(phi);
                    mesh.Positions.Add(new Point3D(pose.X+radius*Math.Cos(theta),pose.Y+radius*Math.Sin(theta),pose.Z+halfHeight*Math.Sin(phi)));
                }
            }
            for(int ring=0;ring<rings;ring++)
            {
                for(int side=0;side<sides;side++)
                {
                    int a=ring*sides+side;
                    int b=((ring+1)%rings)*sides+side;
                    int c=ring*sides+(side+1)%sides;
                    int d=((ring+1)%rings)*sides+(side+1)%sides;
                    mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(c);
                    mesh.TriangleIndices.Add(c); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(d);
                }
            }
            return mesh;
        }
        private static double RoundedDiscreteLeadExit(Placement pose,PartFootprint footprint,double along,double fallback)
        {
            if(footprint.Style==FootprintStyle.RadialDisc)
            {
                double radius=footprint.BodyLengthM*.5;
                double position=Math.Min(Math.Abs(along),radius);
                return pose.Z-Math.Sqrt(Math.Max(0,radius*radius-position*position));
            }
            if(footprint.Style==FootprintStyle.Toroid)
            {
                double outer=footprint.BodyWidthM*.5-footprint.LeadDiameterM*.3;
                double minor=outer*.34,major=outer-minor;
                double normalized=(Math.Abs(along)-major)/minor;
                if(Math.Abs(normalized)>1) return fallback;
                return pose.Z-(footprint.BodyHeightM*.5-footprint.LeadDiameterM*.3)*Math.Sqrt(Math.Max(0,1-normalized*normalized));
            }
            return fallback;
        }
        private static MeshGeometry3D StretchPackageX(MeshGeometry3D mesh,Placement pose,double ratio)
        {
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            for(int i=0;i<mesh.Positions.Count;i++)
            {
                var point=mesh.Positions[i];
                double x=point.X-pose.X,y=point.Y-pose.Y;
                double along=x*c+y*s,lateral=-x*s+y*c;
                mesh.Positions[i]=new Point3D(pose.X+ratio*along*c-lateral*s,pose.Y+ratio*along*s+lateral*c,point.Z);
            }
            return mesh;
        }
        private static Color DiscreteBodyColour(string definition,Color fallback)
        {
            var profile=DiscreteLibraryProfiles.Find(definition);
            if(profile==null) return fallback;
            switch(profile.BodyFinish)
            {
                case "pin-ceramic": return Color.FromRgb(211,207,188);
                case "rectifier": return Color.FromRgb(30,32,35);
                case "rgb": return Color.FromRgb(167,178,186);
                case "blue": return Color.FromRgb(45,87,211);
                case "yellow": return Color.FromRgb(216,196,39);
                case "white": return Color.FromRgb(210,224,226);
                case "infrared": return Color.FromRgb(53,26,34);
                case "uv": return Color.FromRgb(91,43,140);
                case "air-coil": return Color.FromRgb(184,109,48);
                case "ferrite": return Color.FromRgb(47,51,55);
                case "powder": return Color.FromRgb(188,146,42);
                case "laminated": return Color.FromRgb(95,103,111);
                case "slug": return Color.FromRgb(225,221,193);
                case "mica": return Color.FromRgb(118,65,40);
                case "supercap": return Color.FromRgb(39,76,67);
                case "trimmer": return Color.FromRgb(215,213,183);
                case "air-variable": return Color.FromRgb(162,173,183);
                case "photo": return Color.FromRgb(42,46,54);
                case "tvs": return Color.FromRgb(34,37,42);
                case "electrolytic": return Color.FromRgb(48,65,84);
                case "ceramic-class2": return Color.FromRgb(166,106,47);
                case "cement": return Color.FromRgb(218,215,202);
                case "wound": return Color.FromRgb(82,117,94);
                case "film": return Color.FromRgb(155,69,42);
                case "film-pp": return Color.FromRgb(62,98,164);
                case "tantalum": return Color.FromRgb(190,139,36);
                case "glass": return Color.FromRgb(179,103,46);
                case "green": return Color.FromRgb(48,162,72);
                case "amber": return Color.FromRgb(215,143,29);
                case "drum": return Color.FromRgb(51,55,58);
                case "toroid": return Color.FromRgb(65,100,65);
                case "ceramic-class1": return Color.FromRgb(202,153,97);
                default: return fallback;
            }
        }
        private bool AddSpecialDiscreteFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            // Ordinary closed capacitor packages have already returned through
            // AddClosedCapacitorBody. Keep them opaque; specialized mechanical
            // capacitor families must continue into their own finish builders.
            if(PackageExteriorVisual.IsCapacitor(component)
                &&PackageExteriorVisual.SupportsClosedCapacitorExterior(template.Footprint))
                return true;
            if(template.Footprint.Style==FootprintStyle.Potentiometer) { AddPotentiometer(component,template,pose); return true; }
            if(template.Footprint.Style==FootprintStyle.MagneticAssembly) { AddMagneticAssembly(component,template,pose); return true; }
            if(template.Footprint.Style==FootprintStyle.RgbLedRadial) { AddRgbPackageFinish(component,template,pose); return true; }
            if(AddConstructedInductorFinish(component,template,pose)) return true;
            if(AddDoubleLayerCapacitorFinish(component,template,pose)) return true;
            if(AddOxideCapacitorFinish(component,template,pose)) return true;
            if(AddLayeredCapacitorFinish(component,template,pose)) return true;
            if(template.Footprint.IsSmdCarrier) { AddSmdCarrierFinish(component,template,pose); return true; }
            if(PartValues!=null&&PartValues.TryGet(component.Id,out var value)&&value.Junction?.SymmetricBreakdown==true)
            {
                foreach(int sign in new[]{-1,1})
                    AddDynamicCylinder(template.Footprint.BodyWidthM*.53,.0004,24,
                        AlongComponentAxis(pose,sign*template.Footprint.BodyLengthM*.28,0),pose.RotationRadians,
                        MakeMaterial(Color.FromRgb(202,205,209),null,15));
                return true;
            }
            if(AddPinCarrierPackageFinish(component,template,pose)) return true;
            if(AddDiffusionPackageFinish(component,template,pose)) return true;
            if(AddExtendedPackageFinish(component,template,pose)) return true;
            var style=template.Footprint.Style;
            var f=template.Footprint;
            if(style==FootprintStyle.RadialDrum)
            {
                var copper=MakeMaterial(Color.FromRgb(166,90,43),null,22);
                for(int i=0;i<12;i++)
                {
                    double z=pose.Z+f.BodyHeightM*(-.32+.64*i/11.0);
                    AddDynamicMesh(CylinderZ(f.BodyWidthM*.43,f.BodyHeightM*.025,32,new Point3D(pose.X,pose.Y,z)),copper);
                }
                return true;
            }
            if(style==FootprintStyle.Toroid)
            {
                var wire=new List<Point3D>();
                double outer=f.BodyWidthM*.5-f.LeadDiameterM*.3,minor=outer*.34,major=outer-minor;
                for(int i=0;i<=720;i++)
                {
                    double t=i/720.0,theta=t*2*Math.PI+pose.RotationRadians,phi=t*2*Math.PI*18;
                    double radius=major+(minor+f.LeadDiameterM*.15)*Math.Cos(phi);
                    wire.Add(new Point3D(pose.X+radius*Math.Cos(theta),pose.Y+radius*Math.Sin(theta),pose.Z+(f.BodyHeightM*.5-f.LeadDiameterM*.15)*Math.Sin(phi)));
                }
                AddDynamicMesh(CreateTubePath(wire,f.LeadDiameterM*.15,6),MakeMaterial(Color.FromRgb(178,103,48),null,20));
                return true;
            }
            if(style==FootprintStyle.RadialBead)
            {
                // Positive-side mark, not an electrolytic negative stripe.
                var mark=Box(new Point3D(pose.X-f.PinPitchM*.5*Math.Cos(pose.RotationRadians),pose.Y-f.PinPitchM*.5*Math.Sin(pose.RotationRadians),pose.Z+f.BodyHeightM*.39),f.BodyWidthM*.15,f.BodyWidthM*.15,.0001);
                AddDynamicMesh(mark,MakeMaterial(Colors.Black,null,4));
                return true;
            }
            if(style==FootprintStyle.AxialBox||style==FootprintStyle.RadialBox)
                return true; // No invented resistor bands, winding or can stripe.
            return false;
        }
    }
}
