using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private bool AddPhotodiodeAperture(ComponentInstance component,PartTemplate template,Placement pose)
        {
            if(template.Definition.Value!=PhotodiodeIlluminationModel.Definition||PartValues==null
                ||!PartValues.TryGet(component.Id,out var value)||value.Junction?.Illumination==null) return false;
            var optical=value.Junction.Illumination;
            var f=template.Footprint;
            optical.ValidatePackage(component.Definition.Value,f);
            double radius=optical.ApertureRadiusMetres;
            double top=f.BodyHeightM*.53;
            var rim=MakeMaterial(Color.FromRgb(171,179,188),Color.FromRgb(232,240,249),70);
            var active=MakeMaterial(Color.FromRgb(87,38,53),Color.FromRgb(173,111,133),80);
            // The silicon disk is exactly area-derived; the larger ring is
            // packaging, not an additional photosensitive collection surface.
            AddTuningMesh(component,CylinderZ(radius,f.BodyHeightM*.025,64,TuningWorld(pose,0,0,top)),active);
            AddTuningMesh(component,TuningRing(pose,radius,radius*1.08,top,f.BodyHeightM*.035,false),rim);
            var contact=MakeMaterial(Color.FromRgb(197,165,87),Color.FromRgb(255,228,150),45);
            double contactWidth=Math.Min(radius*.08,f.BodyLengthM*.012);
            foreach(int sign in new[] {-1,1})
            {
                double x=sign*radius*.85;
                AddTuningMesh(component,LocalPackageBox(pose,x,0,top+f.BodyHeightM*.02,contactWidth,radius*.65,f.BodyHeightM*.015),contact);
            }
            // Cathode stripe follows the package, not camera-facing text or
            // an animation. The same component owner remains pickable.
            AddTuningMesh(component,LocalPackageBox(pose,f.BodyLengthM*.38,0,top,
                f.BodyLengthM*.065,f.BodyWidthM*.72,f.BodyHeightM*.025),rim);
            // A separate thin transparent cover is package geometry only.
            // Its visual alpha is not the spectral transmission coefficient.
            var glass=new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(35,161,197,221)));
            AddTuningMesh(component,LocalPackageBox(pose,0,0,top+f.BodyHeightM*.055,
                f.BodyLengthM*.76,f.BodyWidthM*.76,f.BodyHeightM*.012),glass);
            return true;
        }
    }
}
