using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private static MeshGeometry3D LocalPackageBox(Placement pose,double x,double y,double z,double length,double width,double height)
        {
            var mesh=Box(new Point3D(x,y,z),length,width,height).Clone();
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            for(int i=0;i<mesh.Positions.Count;i++)
            {
                var p=mesh.Positions[i];
                mesh.Positions[i]=new Point3D(pose.X+p.X*c-p.Y*s,pose.Y+p.X*s+p.Y*c,pose.Z+p.Z);
            }
            RotatePackageNormals(mesh,c,s);
            return mesh;
        }
        private static void RotatePackageNormals(MeshGeometry3D mesh,double c,double s)
        {
            for(int i=0;i<mesh.Normals.Count;i++)
            {
                var n=mesh.Normals[i];
                mesh.Normals[i]=new Vector3D(n.X*c-n.Y*s,n.X*s+n.Y*c,n.Z);
            }
        }
        private static MeshGeometry3D PackageHelix(Placement pose,PartFootprint f,bool axial,int turns)
        {
            int steps=turns*32;
            var points=new List<Point3D>(steps+1);
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            double wire=Math.Min(f.LeadDiameterM*.38,Math.Min(f.BodyWidthM,f.BodyHeightM)*.06);
            if(axial) points.Add(new Point3D(pose.X-f.BodyLengthM*.5*c,pose.Y-f.BodyLengthM*.5*s,pose.Z));
            for(int i=0;i<=steps;i++)
            {
                double t=i/(double)steps,a=t*2*Math.PI*turns;
                double x,y,z;
                if(axial)
                {
                    x=(t-.5)*f.BodyLengthM*.8;
                    y=Math.Cos(a)*(f.BodyWidthM*.5-wire);
                    z=Math.Sin(a)*(f.BodyHeightM*.5-wire);
                }
                else
                {
                    x=Math.Cos(a)*f.BodyLengthM*.34;
                    y=Math.Sin(a)*f.BodyWidthM*.34;
                    z=(t-.5)*f.BodyHeightM*.64;
                }
                points.Add(new Point3D(pose.X+x*c-y*s,pose.Y+x*s+y*c,pose.Z+z));
            }
            if(axial) points.Add(new Point3D(pose.X+f.BodyLengthM*.5*c,pose.Y+f.BodyLengthM*.5*s,pose.Z));
            return CreateTubePath(points,wire,8);
        }
        private static MeshGeometry3D BobbinPackage(Placement pose,PartFootprint f)
        {
            var mesh=ProfileBody(pose,f.BodyHeightM,f.BodyWidthM*.5,false,
                new double[,] {{-.5,1},{-.40,1},{-.38,.58},{.38,.58},{.40,1},{.5,1}});
            return StretchPackageX(mesh,pose,f.BodyLengthM/f.BodyWidthM);
        }
        private static MeshGeometry3D LaminatedCorePackage(Placement pose,PartFootprint f)
        {
            var combined=new MeshGeometry3D();
            double leg=f.BodyLengthM*.22,bar=f.BodyHeightM*.22;
            for(int sign=-1;sign<=1;sign+=2)
            {
                AppendMesh(combined,LocalPackageBox(pose,sign*(f.BodyLengthM-leg)/2,0,0,leg,f.BodyWidthM,f.BodyHeightM));
                AppendMesh(combined,LocalPackageBox(pose,0,0,sign*(f.BodyHeightM-bar)/2,f.BodyLengthM-leg*2,f.BodyWidthM,bar));
            }
            return combined;
        }
        private static MeshGeometry3D AirVariablePackage(Placement pose,PartFootprint f)
        {
            var mesh=new MeshGeometry3D();
            int plates=9;
            for(int plate=0;plate<plates;plate++)
            {
                double y=(plate/(double)(plates-1)-.5)*f.BodyWidthM*.88;
                AppendMesh(mesh,LocalPackageBox(pose,0,y,0,f.BodyLengthM*.85,f.BodyWidthM*.035,f.BodyHeightM*.72));
            }
            AppendMesh(mesh,LocalPackageBox(pose,0,0,-f.BodyHeightM*.44,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM*.12));
            return mesh;
        }
        private static MeshGeometry3D ExtendedPackageBody(Placement pose,PartFootprint f)
        {
            switch(f.Style)
            {
                case FootprintStyle.SupercapModule: return SupercapModuleBody(pose,f);
                case FootprintStyle.RadialFilmCylinder: return Cylinder(f.BodyWidthM*.5,f.BodyLengthM,40,CentreOf(pose),pose.RotationRadians);
                case FootprintStyle.AirSolenoid: return PackageHelix(pose,f,true,8);
                case FootprintStyle.FerriteRod:
                    return Cylinder(f.BodyWidthM*.28,f.BodyLengthM,32,CentreOf(pose),pose.RotationRadians);
                case FootprintStyle.Bobbin: return BobbinPackage(pose,f);
                case FootprintStyle.LaminatedChoke: return LaminatedCorePackage(pose,f);
                case FootprintStyle.CoinCan:
                    return CylinderZ(f.BodyWidthM*.5,f.BodyHeightM,48,CentreOf(pose));
                case FootprintStyle.AirVariable: return AirVariablePackage(pose,f);
                case FootprintStyle.CeramicTrimmer:
                    return CylinderZ(f.BodyWidthM*.5,f.BodyHeightM,40,CentreOf(pose));
                case FootprintStyle.AxialCan:
                    return Cylinder(f.BodyWidthM*.5,f.BodyLengthM,48,CentreOf(pose),pose.RotationRadians);
                case FootprintStyle.PhotodiodeWindow: return OrientedPackageBox(pose,f);
                default: throw new ArgumentException("Not an extended discrete package.");
            }
        }
        private bool AddExtendedPackageFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var f=template.Footprint;
            if(AddFilmRollFinish(component,template,pose)) return true;
            if(AddPhysicalWindingFinish(component,template,pose)) return true;
            if(AddMechanicalTuningFinish(component,template,pose)) return true;
            if(f.Style==FootprintStyle.SupercapModule) { AddSupercapModuleFinish(pose,f); return true; }
            if(f.Style==FootprintStyle.RadialFilmCylinder) { AddRadialFilmFinish(pose,f); return true; }
            var copper=MakeMaterial(Color.FromRgb(184,109,48),Color.FromRgb(237,181,119),50);
            var metal=MakeMaterial(Color.FromRgb(182,192,201),Color.FromRgb(244,248,250),65);
            var dark=MakeMaterial(Color.FromRgb(38,43,48),null,12);
            switch(f.Style)
            {
                case FootprintStyle.AirSolenoid:
                    return true;
                case FootprintStyle.FerriteRod:
                    AddDynamicMesh(PackageHelix(pose,f,true,10),copper);
                    return true;
                case FootprintStyle.Bobbin:
                    AddDynamicMesh(PackageHelix(pose,f,false,14),copper);
                    if(component.Definition.Value=="inductor.variable.slug.educational")
                    {
                        var slug=new Point3D(pose.X,pose.Y,pose.Z+f.BodyHeightM*.43);
                        AddDynamicMesh(CylinderZ(f.BodyWidthM*.2,f.BodyHeightM*.13,24,slug),metal);
                        AddDynamicMesh(LocalPackageBox(pose,0,0,f.BodyHeightM*.5,f.BodyLengthM*.26,f.BodyWidthM*.035,f.BodyHeightM*.012),dark);
                    }
                    return true;
                case FootprintStyle.LaminatedChoke:
                    for(int i=0;i<12;i++)
                    {
                        double y=(i/11.0-.5)*f.BodyWidthM;
                        AddDynamicMesh(LocalPackageBox(pose,0,y,f.BodyHeightM*.505,f.BodyLengthM,f.BodyWidthM*.018,f.BodyHeightM*.01),metal);
                    }
                    AddDynamicMesh(LocalPackageBox(pose,0,0,0,f.BodyLengthM*.34,f.BodyWidthM*.85,f.BodyHeightM*.48),copper);
                    return true;
                case FootprintStyle.CoinCan:
                    AddDynamicMesh(CylinderZ(f.BodyWidthM*.41,f.BodyHeightM*.04,40,new Point3D(pose.X,pose.Y,pose.Z+f.BodyHeightM*.51)),metal);
                    AddPackagePlus(pose,f,-f.PinPitchM*.5,f.BodyHeightM*.54,metal);
                    return true;
                case FootprintStyle.CeramicTrimmer:
                    AddDynamicMesh(CylinderZ(f.BodyWidthM*.32,f.BodyHeightM*.06,32,new Point3D(pose.X,pose.Y,pose.Z+f.BodyHeightM*.49)),metal);
                    AddDynamicMesh(LocalPackageBox(pose,0,0,f.BodyHeightM*.53,f.BodyLengthM*.48,f.BodyWidthM*.07,f.BodyHeightM*.018),dark);
                    return true;
                case FootprintStyle.AirVariable:
                    for(int i=0;i<8;i++)
                    {
                        double y=(i/7.0-.5)*f.BodyWidthM*.8;
                        AddDynamicMesh(LocalPackageBox(pose,f.BodyLengthM*.1,y,f.BodyHeightM*.1,f.BodyLengthM*.6,f.BodyWidthM*.025,f.BodyHeightM*.6),metal);
                    }
                    // Shaft is a visual mechanical axis only, not a third pin.
                    AddDynamicMesh(LocalPackageBox(pose,0,0,f.BodyHeightM*.42,f.BodyLengthM*.12,f.BodyWidthM,f.BodyHeightM*.08),dark);
                    return true;
                case FootprintStyle.AxialCan:
                    AddDynamicCylinder(f.BodyWidthM*.507,f.BodyLengthM*.1,40,AlongComponentAxis(pose,f.BodyLengthM*.35,0),pose.RotationRadians,metal);
                    AddDynamicMesh(LocalPackageBox(pose,f.BodyLengthM*.35,0,f.BodyHeightM*.515,f.BodyLengthM*.055,f.BodyWidthM*.45,f.BodyHeightM*.015),dark);
                    return true;
                case FootprintStyle.PhotodiodeWindow:
                    if(AddPhotodiodeAperture(component,template,pose)) return true;
                    AddDynamicMesh(LocalPackageBox(pose,0,0,f.BodyHeightM*.51,f.BodyLengthM*.7,f.BodyWidthM*.7,f.BodyHeightM*.05),
                        MakeMaterial(Color.FromRgb(83,38,48),Color.FromRgb(232,200,195),90));
                    AddDynamicMesh(LocalPackageBox(pose,f.BodyLengthM*.38,0,f.BodyHeightM*.54,f.BodyLengthM*.08,f.BodyWidthM*.75,f.BodyHeightM*.025),metal);
                    return true;
                default: return false;
            }
        }
        private void AddPackagePlus(Placement pose,PartFootprint f,double x,double z,Material material)
        {
            double size=Math.Min(f.BodyLengthM,f.BodyWidthM)*.17;
            AddDynamicMesh(LocalPackageBox(pose,x,0,z,size,size*.17,f.BodyHeightM*.025),material);
            AddDynamicMesh(LocalPackageBox(pose,x,0,z,size*.17,size,f.BodyHeightM*.025),material);
        }
    }
}
