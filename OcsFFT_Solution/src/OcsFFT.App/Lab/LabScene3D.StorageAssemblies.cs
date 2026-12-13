using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private static Point3D StorageLocalPoint(Placement pose,double x,double y,double z)
        {
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            return new Point3D(pose.X+x*c-y*s,pose.Y+x*s+y*c,pose.Z+z);
        }
        private static MeshGeometry3D SupercapModuleBody(Placement pose,PartFootprint f)
        {
            var mesh=new MeshGeometry3D();
            double radius=Math.Min(f.BodyLengthM*.235,f.BodyWidthM*.44);
            double cellHeight=f.BodyHeightM*.84;
            foreach(int sign in new[]{-1,1})
            {
                var centre=StorageLocalPoint(pose,sign*f.BodyLengthM*.25,0,f.BodyHeightM*.03);
                AppendMesh(mesh,CylinderZ(radius,cellHeight,40,centre));
            }
            AppendMesh(mesh,LocalPackageBox(pose,0,0,-f.BodyHeightM*.455,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM*.09));
            return mesh;
        }
        private void AddSupercapModuleFinish(Placement pose,PartFootprint f)
        {
            var metal=MakeMaterial(Color.FromRgb(183,189,194),Color.FromRgb(242,244,247),65);
            var dark=MakeMaterial(Color.FromRgb(34,40,43),null,20);
            double radius=Math.Min(f.BodyLengthM*.235,f.BodyWidthM*.44);
            double top=f.BodyHeightM*.455;
            foreach(int sign in new[]{-1,1})
            {
                double x=sign*f.BodyLengthM*.25;
                AddDynamicMesh(CylinderZ(radius*.91,f.BodyHeightM*.015,40,StorageLocalPoint(pose,x,0,top)),metal);
                // Separate relief marks belong to each visible cell. They are
                // illustrative vents, not a pressure or failure simulation.
                AddDynamicMesh(LocalPackageBox(pose,x,0,top+f.BodyHeightM*.012,radius*.8,radius*.06,.00015),dark);
                AddDynamicMesh(LocalPackageBox(pose,x,0,top+f.BodyHeightM*.012,radius*.06,radius*.8,.00015),dark);
                AddDynamicMesh(LocalPackageBox(pose,sign*f.PinPitchM*.5,0,-f.BodyHeightM*.45,
                    f.LeadDiameterM*2,f.LeadDiameterM*2,f.BodyHeightM*.11),metal);
            }
            // Insulating retaining strap, not an invented cell-to-cell net.
            // Cell-level topology is deliberately not exposed by the aggregate.
            AddDynamicMesh(LocalPackageBox(pose,0,0,f.BodyHeightM*.34,
                f.BodyLengthM*.85,f.BodyWidthM*.08,f.BodyHeightM*.035),dark);
            AddPackagePlus(pose,f,-f.PinPitchM*.5,-f.BodyHeightM*.39,metal);
            AddDynamicMesh(LocalPackageBox(pose,f.PinPitchM*.5,0,-f.BodyHeightM*.39,
                f.BodyLengthM*.1,f.BodyWidthM*.025,.00016),metal);
        }
        private void AddRadialFilmFinish(Placement pose,PartFootprint f)
        {
            var seal=MakeMaterial(Color.FromRgb(211,197,163),null,18);
            var wire=MakeMaterial(Color.FromRgb(166,172,177),Color.FromRgb(239,240,242),60);
            foreach(int sign in new[]{-1,1})
            {
                var end=StorageLocalPoint(pose,sign*f.BodyLengthM*.485,0,0);
                AddDynamicCylinder(f.BodyWidthM*.46,f.BodyLengthM*.025,32,end,pose.RotationRadians,seal);
                // Both terminals exit the underside at the exact footprint
                // pitch. There are no hidden opposite-end axial lead stubs.
                double x=sign*f.PinPitchM*.5;
                var start=StorageLocalPoint(pose,x,0,-f.BodyHeightM*.40);
                var finish=StorageLocalPoint(pose,x,0,-f.BodyHeightM*.50);
                AddDynamicMesh(CreateTubePath(new[]{start,finish},f.LeadDiameterM*.5,8),wire);
            }
        }
    }
}
