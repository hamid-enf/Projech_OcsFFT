using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ThermoelectricVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Thermoelectric??throw new ArgumentException("Independent reciprocal module required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual state needs authoritative run layout.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            double hot=sample==null?m.V("initialHotKelvin"):sample.State(run.Layout,part,ThermoelectricModel.Hot);
            double cold=sample==null?m.V("initialColdKelvin"):sample.State(run.Layout,part,ThermoelectricModel.Cold);
            double amps=sample==null?m.V("initialCurrent"):sample.State(run.Layout,part,ThermoelectricModel.Current);
            var group=new Model3DGroup();
            var ceramic=Material(225,225,217);
            var copper=Material(180,117,65);
            Box(group,0,0,-h*.4,l,w,h*.2,ceramic);
            Box(group,0,0,-h*.28,l*.92,w*.92,h*.035,Temperature(m,cold));
            if(!cutaway)
            {
                Box(group,0,0,h*.4,l,w,h*.2,ceramic);
                Box(group,0,0,h*.51,l*.88,w*.88,h*.015,Temperature(m,hot));
                Box(group,0,0,0,l*.94,w*.94,h*.6,Material(170,177,179));
            }
            else
            {
                Box(group,l*.36,0,h*.4,l*.28,w,h*.2,ceramic);
                Box(group,l*.36,0,h*.28,l*.25,w*.92,h*.035,Temperature(m,hot));
                for(int row=0;row<4;row++)
                {
                    for(int pair=0;pair<4;pair++)
                    {
                        double x=(pair-1.5)*l*.2,y=(row-1.5)*w*.2;
                        Box(group,x-l*.035,y,0,l*.05,w*.08,h*.48,Material(77,112,143));
                        Box(group,x+l*.035,y,0,l*.05,w*.08,h*.48,Material(146,101,133));
                        Box(group,x,y,h*.255,l*.12,w*.09,h*.025,copper);
                        Box(group,x+l*.09,y,-h*.255,l*.13,w*.09,h*.025,copper);
                    }
                }
                double strength=Math.Clamp(Math.Abs(amps)/m.V("maximumAmps"),0,1);
                var transport=Material((byte)(90+150*strength),(byte)(180-80*strength),80);
                for(int mark=0;mark<3;mark++)
                {
                    double z=(mark-1)*h*.13;
                    Box(group,-l*.42,0,z,l*.025,w*.035,h*.07,transport);
                    double side=amps>=0?1:-1;
                    Box(group,-l*.42,w*.026,z+side*h*.02,l*.025,w*.06,h*.015,transport);
                }
            }
            Box(group,-l*.3,-w*.3,-h*.52,l*.06,w*.04,h*.025,Material(205,62,62));
            Box(group,l*.3,-w*.3,-h*.52,l*.06,w*.04,h*.025,Material(45,54,63));
            return group;
        }
        private static Material Temperature(ThermoelectricModel model,double kelvin)
        {
            double t=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            return Material((byte)(45+200*t),(byte)(150-65*t),(byte)(225-180*t));
        }
        private static Material Material(byte red,byte green,byte blue) => PotentiometerVisual.Material(Color.FromRgb(red,green,blue));
        private static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,length,width,height),material);
    }
}
