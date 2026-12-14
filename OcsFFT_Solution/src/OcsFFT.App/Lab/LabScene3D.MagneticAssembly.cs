using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void AddMagneticAssembly(ComponentInstance component,PartTemplate template,Placement pose)
        {
            if(PartValues!=null&&PartValues.TryGet(component.Id,out var transformerValue)&&transformerValue.Magnetic?.Transformer!=null)
            {
                AddTransformerConstruction(component,template,pose,transformerValue.Magnetic.Transformer);
                return;
            }
            var f=template.Footprint;
            int count=component.Pins.Count/2;
            bool reverse=PartValues!=null&&PartValues.TryGet(component.Id,out var configured)&&configured.Magnetic?.ReverseSecondary==true;
            var ferrite=MakeMaterial(Color.FromRgb(48,51,54),Color.FromRgb(88,91,94),15);
            var copper=MakeMaterial(Color.FromRgb(184,108,47),Color.FromRgb(245,186,110),55);
            var enamel=MakeMaterial(Color.FromRgb(145,73,32),null,25);
            var metal=MakeMaterial(Color.FromRgb(164,170,176),null,40);
            // Rectangular shared core: two longitudinal yokes and end pillars.
            // Windings surround the same central limb, never floating toroids.
            foreach(int sign in new[]{-1,1})
            {
                AddDynamicMesh(LocalPackageBox(pose,0,sign*f.BodyWidthM*.40,0,
                    f.BodyLengthM*.92,f.BodyWidthM*.18,f.BodyHeightM*.78),ferrite);
                AddDynamicMesh(LocalPackageBox(pose,sign*f.BodyLengthM*.40,0,0,
                    f.BodyLengthM*.14,f.BodyWidthM*.80,f.BodyHeightM*.78),ferrite);
            }
            AddDynamicMesh(LocalPackageBox(pose,0,0,0,f.BodyLengthM*.76,f.BodyWidthM*.23,f.BodyHeightM*.43),ferrite);
            for(int winding=0;winding<count;winding++)
            {
                double center=((double)winding/(count-1)-.5)*f.BodyLengthM*.51;
                double width=f.BodyLengthM*.43/count;
                double ry=f.BodyWidthM*.23,rz=f.BodyHeightM*.32;
                var path=new List<Point3D>();
                for(int k=0;k<=192;k++)
                {
                    double t=k/192.0,angle=t*2*Math.PI*8;
                    path.Add(StorageLocalPoint(pose,center+(t-.5)*width,Math.Cos(angle)*ry,Math.Sin(angle)*rz));
                }
                AddDynamicMesh(CreateTubePath(path,f.LeadDiameterM*.38,8),winding%2==0?copper:enamel);
                for(int end=0;end<2;end++)
                {
                    int pin=winding*2+end;
                    double root=((double)pin/(component.Pins.Count-1)-.5)*f.PinPitchM;
                    int coilEnd=winding>0&&reverse?1-end:end;
                    var from=path[coilEnd==0?0:path.Count-1];
                    var to=StorageLocalPoint(pose,root,0,-f.BodyHeightM*.5);
                    var bend=StorageLocalPoint(pose,root,ry,-f.BodyHeightM*.39);
                    AddDynamicMesh(CreateTubePath(new[]{from,bend,to},f.LeadDiameterM*.32,8),metal);
                }
                // Dot-side index is tied to the actual first lead of each
                // winding. A flipped magnetic sign is explained by the editor,
                // not by silently renaming or reconnecting the physical pins.
                int dotPin=winding*2+(winding>0&&reverse?1:0);
                double dotX=((double)dotPin/(component.Pins.Count-1)-.5)*f.PinPitchM;
                AddDynamicMesh(CylinderZ(f.LeadDiameterM*.8,.0002,16,StorageLocalPoint(pose,dotX,-f.BodyWidthM*.40,f.BodyHeightM*.40)),
                    MakeMaterial(Color.FromRgb(224,222,193),null,5));
            }
        }
    }
}
