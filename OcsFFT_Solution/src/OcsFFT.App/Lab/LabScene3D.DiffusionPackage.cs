using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private bool AddDiffusionPackageFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            string id=component.Definition.Value;
            bool switching=id=="diode.switching.diffusion.educational";
            bool rectifier=id=="diode.rectifier.diffusion.educational";
            if(!switching&&!rectifier) return false;
            var f=template.Footprint;
            double radius=f.BodyWidthM*.5;
            double half=f.BodyLengthM*.5;
            var silver=MakeMaterial(Color.FromRgb(187,190,194),Color.FromRgb(235,238,240),65);
            var cathode=MakeMaterial(switching?Color.FromRgb(48,42,39):Color.FromRgb(205,207,207),null,12);
            // The existing axial body and all seating/lead endpoints remain the
            // physical footprint; these are casing features, not carrier motion.
            AddDynamicCylinder(radius*1.025,f.BodyLengthM*.12,28,
                AlongComponentAxis(pose,half*.62,0),pose.RotationRadians,cathode);
            foreach(int sign in new[]{-1,1})
            {
                double end=sign*(half-f.BodyLengthM*.035);
                AddDynamicCylinder(radius*.78,f.BodyLengthM*.055,24,
                    AlongComponentAxis(pose,end,0),pose.RotationRadians,silver);
            }
            if(switching)
            {
                var seal=MakeMaterial(Color.FromRgb(152,79,38),Color.FromRgb(229,181,111),45);
                foreach(int sign in new[]{-1,1})
                    AddDynamicCylinder(radius*.94,f.BodyLengthM*.07,28,
                        AlongComponentAxis(pose,sign*half*.85,0),pose.RotationRadians,seal);
                var reflection=MakeMaterial(Color.FromArgb(120,237,194,139),null,8);
                for(int i=0;i<3;i++)
                {
                    double offset=-half*.45+i*f.BodyLengthM*.12;
                    AddDynamicCylinder(radius*1.003,f.BodyLengthM*.025,28,
                        AlongComponentAxis(pose,offset,0),pose.RotationRadians,reflection);
                }
            }
            else
            {
                var mould=MakeMaterial(Color.FromRgb(44,45,47),null,4);
                foreach(int sign in new[]{-1,1})
                    AddDynamicCylinder(radius*1.008,f.BodyLengthM*.045,28,
                        AlongComponentAxis(pose,sign*half*.84,0),pose.RotationRadians,mould);
            }
            return true;
        }
    }
}
