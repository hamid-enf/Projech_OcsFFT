using System;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private bool AddPinCarrierPackageFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            if(component.Definition.Value!="diode.pin.carrier.educational") return false;
            var f=template.Footprint;
            double half=f.BodyLengthM*.5,radius=f.BodyWidthM*.5;
            var contact=MakeMaterial(Color.FromRgb(170,175,179),Color.FromRgb(234,235,230),70);
            var seal=MakeMaterial(Color.FromRgb(111,105,87),null,13);
            var cathode=MakeMaterial(Color.FromRgb(54,57,63),null,10);
            foreach(int side in new[]{-1,1})
            {
                AddDynamicCylinder(radius*.99,f.BodyLengthM*.14,28,
                    AlongComponentAxis(pose,side*half*.88,0),pose.RotationRadians,contact);
                AddDynamicCylinder(radius*1.008,f.BodyLengthM*.025,28,
                    AlongComponentAxis(pose,side*half*.73,0),pose.RotationRadians,seal);
                AddDynamicCylinder(radius*.66,f.BodyLengthM*.035,24,
                    AlongComponentAxis(pose,side*half*1.005,0),pose.RotationRadians,contact);
            }
            AddDynamicCylinder(radius*1.012,f.BodyLengthM*.095,32,
                AlongComponentAxis(pose,half*.46,0),pose.RotationRadians,cathode);
            // No cutaway is scaled from Wi: that coefficient describes a
            // microscopic effective intrinsic region, not the outer package.
            // No glow or animated body color is used as a carrier-density meter.
            return true;
        }
    }
}
