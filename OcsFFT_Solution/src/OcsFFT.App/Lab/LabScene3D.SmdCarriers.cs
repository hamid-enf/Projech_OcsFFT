using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private static MeshGeometry3D SmdCarrierBase(Placement pose,PartFootprint f)
        {
            // The complete assembly envelope belongs to the footprint. The
            // board is visible; no bare SMD body is silently given long leads.
            return LocalPackageBox(pose,0,0,-f.BodyHeightM*.4,f.BodyLengthM,f.BodyWidthM,f.BodyHeightM*.2);
        }
        private void AddSmdCarrierFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var f=template.Footprint;
            var solder=MakeMaterial(Color.FromRgb(184,190,194),Color.FromRgb(250,250,250),75);
            var copper=MakeMaterial(Color.FromRgb(177,114,38),Color.FromRgb(241,198,107),45);
            var dark=MakeMaterial(Color.FromRgb(40,44,47),null,20);
            double padZ=-f.BodyHeightM*.285;
            double padWidth=Math.Min(.0014,f.BodyWidthM*.2);
            double bodyLength=f.BodyLengthM*.48,bodyWidth=f.BodyWidthM*.42;
            double bodyHeight=f.BodyHeightM*.73,bodyZ=padZ+bodyHeight*.5;
            var bodyMaterial=MakeMaterial(DiscreteBodyColour(component.Definition.Value,Color.FromRgb(169,146,91)),Color.FromRgb(218,216,193),38);
            for(int sign=-1;sign<=1;sign+=2)
            {
                double pinX=sign*f.PinPitchM*.5;
                double endX=sign*(bodyLength*.5+padWidth*.3);
                AddDynamicMesh(LocalPackageBox(pose,pinX,0,padZ,padWidth,padWidth,.00018),copper);
                AddDynamicMesh(LocalPackageBox(pose,endX,0,padZ,padWidth,bodyWidth*.8,.00018),solder);
                var first=AlongComponentAxis(pose,pinX,padZ);
                var last=AlongComponentAxis(pose,endX,padZ);
                AddDynamicMesh(CreateTubePath(new[]{first,last},Math.Min(.00012,padWidth*.12),8),copper);
            }
            if(f.Style==FootprintStyle.SmdCanCarrier)
            {
                double diameter=Math.Min(bodyLength,bodyWidth)*1.25;
                AddDynamicMesh(CylinderZ(diameter*.5,bodyHeight,40,new Point3D(pose.X,pose.Y,pose.Z+bodyZ)),bodyMaterial);
                AddDynamicMesh(CylinderZ(diameter*.46,.00015,40,new Point3D(pose.X,pose.Y,pose.Z+bodyZ+bodyHeight*.51)),solder);
                // Negative side is terminal 2 / +local-X, including rotation.
                AddDynamicMesh(LocalPackageBox(pose,diameter*.29,0,bodyZ+bodyHeight*.52,diameter*.13,diameter*.55,.00016),dark);
            }
            else if(f.Style==FootprintStyle.SmdShieldedCarrier)
            {
                AddDynamicMesh(LocalPackageBox(pose,0,0,bodyZ,bodyLength,bodyWidth,bodyHeight),bodyMaterial);
                AddDynamicMesh(LocalPackageBox(pose,0,0,bodyZ+bodyHeight*.505,bodyLength*.72,bodyWidth*.72,.00016),dark);
            }
            else
            {
                AddDynamicMesh(LocalPackageBox(pose,0,0,bodyZ,bodyLength,bodyWidth,bodyHeight),bodyMaterial);
                for(int sign=-1;sign<=1;sign+=2)
                    AddDynamicMesh(LocalPackageBox(pose,sign*bodyLength*.44,0,bodyZ,bodyLength*.12,bodyWidth*1.02,bodyHeight*1.02),solder);
                var profile=DiscreteLibraryProfiles.Find(component.Definition.Value);
                if(template.IsDiode)
                    AddDynamicMesh(LocalPackageBox(pose,bodyLength*.24,0,bodyZ+bodyHeight*.51,bodyLength*.09,bodyWidth,.00016),solder);
                else if(profile?.Polarized==true)
                {
                    double x=-bodyLength*.28,z=bodyZ+bodyHeight*.52;
                    AddDynamicMesh(LocalPackageBox(pose,x,0,z,bodyLength*.13,bodyWidth*.065,.00017),dark);
                    AddDynamicMesh(LocalPackageBox(pose,x,0,z,bodyLength*.035,bodyWidth*.25,.00017),dark);
                }
            }
            // Adapter terminals really exit the lower board face. Lead holes
            // and body use one rotation/pitch, also used by insertion checks.
            foreach(int sign in new[]{-1,1})
            {
                double x=sign*f.PinPitchM*.5;
                AddDynamicMesh(LocalPackageBox(pose,x,0,-f.BodyHeightM*.39,f.LeadDiameterM*1.5,f.LeadDiameterM*1.5,f.BodyHeightM*.22),solder);
            }
        }
    }
}
