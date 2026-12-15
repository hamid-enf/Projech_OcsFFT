using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class SwitchPackageFinishVisual
    {
        internal static void Add(Model3DGroup group,SwitchPackageModel package)
        {
            double l=package.Length,w=package.Width,h=package.Height;
            var silver=PotentiometerVisual.Material(Color.FromRgb(163,171,177));
            var black=PotentiometerVisual.Material(Color.FromRgb(27,29,32));
            var white=PotentiometerVisual.Material(Color.FromRgb(218,218,205));
            var baseMaterial=PotentiometerVisual.Material(Color.FromRgb(81,70,58));
            BreakoutCarrierVisual.Box(group,0,0,-h*.46,l*1.01,w*1.01,h*.08,baseMaterial);
            double top=h*.5;
            if(package.Style==SwitchPackageStyle.Toggle||package.Style==SwitchPackageStyle.Rotary)
            {
                double radius=Math.Min(package.ActuatorLength,package.ActuatorWidth)*.58;
                PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,top+.00015,radius,.0003,32),silver);
                PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,top+.00035,radius*.73,.00025,6),silver);
                PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,top+.00052,radius*.5,.00015,28),black);
            }
            else if(package.Style==SwitchPackageStyle.Slide)
            {
                BreakoutCarrierVisual.Box(group,0,0,top+.00003,l*.8,w*.35,.00006,black);
                for(int sign=-1;sign<=1;sign+=2)
                    BreakoutCarrierVisual.Box(group,sign*l*.43,0,top+.00007,l*.05,w*.35,.00005,silver);
            }
            else if(package.Style==SwitchPackageStyle.Rocker)
            {
                BreakoutCarrierVisual.Box(group,0,-w*.44,top+.00008,l*.9,w*.06,.00016,black);
                BreakoutCarrierVisual.Box(group,0,w*.44,top+.00008,l*.9,w*.06,.00016,black);
                BreakoutCarrierVisual.Box(group,-l*.44,0,top+.00008,l*.06,w*.9,.00016,black);
                BreakoutCarrierVisual.Box(group,l*.44,0,top+.00008,l*.06,w*.9,.00016,black);
            }
            else if(package.Style==SwitchPackageStyle.MicroLever||package.Style==SwitchPackageStyle.LimitLever)
            {
                foreach(int sign in new[] {-1,1})
                {
                    double x=sign*l*.36;
                    PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(x,w*.28,top+.00006,
                        Math.Min(l,w)*.055,.00012,20),silver);
                    BreakoutCarrierVisual.Box(group,x,w*.28,top+.00013,l*.07,w*.015,.00004,black);
                }
                BreakoutCarrierVisual.AddLabel(group,"COM  NO  NC",0,-w*.22,top+.00004,l*.7,w*.10);
            }
            else if(package.Style==SwitchPackageStyle.DipBank)
            {
                BreakoutCarrierVisual.Box(group,0,-w*.36,top+.00006,l*.9,w*.05,.00012,white);
                BreakoutCarrierVisual.AddLabel(group,"ON",-l*.37,w*.31,top+.00007,l*.12,w*.10);
            }
            else if(package.Style==SwitchPackageStyle.PushButton)
            {
                double radius=Math.Min(package.ActuatorLength,package.ActuatorWidth)*.57;
                PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,top+.00014,radius,.00028,32),silver);
            }
        }
    }
}
