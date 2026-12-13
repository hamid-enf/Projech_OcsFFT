using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void AddRgbPackageFinish(ComponentInstance component,PartTemplate template,Placement pose)
        {
            var f=template.Footprint;
            var metal=MakeMaterial(Color.FromRgb(151,159,166),Color.FromRgb(238,240,242),55);
            // Four lead roots follow precisely the same inline fractions as
            // placement and AddPin. Internal shapes are schematic, not die CAD.
            for(int i=0;i<4;i++)
            {
                double x=((double)i/3-.5)*f.PinPitchM;
                AddDynamicMesh(LocalPackageBox(pose,x,0,-f.BodyHeightM*.43,
                    f.LeadDiameterM*1.4,f.LeadDiameterM*1.4,f.BodyHeightM*.15),metal);
            }
            Color[] colors={Colors.IndianRed,Colors.MediumSeaGreen,Colors.RoyalBlue};
            for(int channel=0;channel<3;channel++)
            {
                double x=(channel-1)*f.BodyWidthM*.23;
                var marker=StorageLocalPoint(pose,x,-f.BodyWidthM*.40,-f.BodyHeightM*.15);
                AddDynamicMesh(CylinderZ(f.BodyWidthM*.085,f.BodyHeightM*.06,16,marker),MakeMaterial(colors[channel],null,20));
            }
            // A distinctive index tab identifies pin order. It is deliberately
            // not the pin-2 cathode flat of a two-terminal monochrome LED.
            AddDynamicMesh(LocalPackageBox(pose,-f.BodyWidthM*.42,0,-f.BodyHeightM*.43,
                f.BodyWidthM*.10,f.BodyWidthM*.22,f.BodyHeightM*.06),metal);
        }
        public void SetRgbObservation(ComponentInstanceId owner,RgbLedObservation observation)
        {
            if(!_ledBodies.TryGetValue(owner,out var body)) return;
            if(observation!=null&&observation.Owner!=owner) throw new ArgumentException("RGB display owner differs from electrical evidence.");
            var component=_activeGraph?.Component(owner);
            if(component==null||!RgbLedModel.IsDefinition(component.Definition.Value)) return;
            byte[] intensity=new byte[3];
            for(int channel=0;channel<3;channel++)
                intensity[channel]=observation==null?(byte)0:(byte)Math.Round(observation.Channels[channel].DisplayLevel*210);
            var material=new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(79,87,94))));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Colors.LightGray),65));
            material.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(intensity[0],intensity[1],intensity[2]))));
            material.Freeze(); body.Material=material; body.BackMaterial=material;
        }
    }
}
