using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PowerTransferVisual
    {
        private static Material Color(byte r,byte g,byte b)
            => PotentiometerVisual.Material(System.Windows.Media.Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        public static void Add(Model3DGroup group,AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample)
        {
            var model=part.Analog.GeneralIc;
            if(!PowerTransferDefinition.IsTransfer(model.Function)) return;
            double l=part.Analog.Package.Length,w=part.Analog.Package.Width,h=part.Analog.Package.Height;
            bool diode=model.Function==GeneralIcFunction.PiecewisePowerRectifier;
            bool conducting=false;
            double watts=0,current=0,kelvin=model.V("initialKelvin");
            if(sample!=null)
            {
                kelvin=sample.State(run.Layout,part,GeneralIcModel.Junction);
                if(sample.HasIntervalReceipt)
                {
                    string key=diode?"rectifier.A-K":"power.P-N";
                    watts=sample.Observation(part.Id,"general-ic."+key+".heat");
                    current=sample.Observation(part.Id,"general-ic."+key+".current");
                    conducting=diode?sample.NodeVolts[part.Node("A")]-sample.NodeVolts[part.Node("K")]>PowerTransferDefinition.Knee(model,kelvin)
                        :sample.Observation(part.Id,"general-ic.interval-enabled")!=0&&((int)sample.Observation(part.Id,"general-ic.interval-driven-word")&1)!=0;
                }
            }
            var copper=Color(187,129,73);
            var inert=Color(56,77,106);
            var active=Color(72,202,152);
            double thermal=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var die=Color((byte)(70+170*thermal),(byte)(132-70*thermal),(byte)(175-100*thermal));
            Box(group,-l*.19,0,h*.1,l*.25,w*.35,h*.05,copper);
            Box(group,l*.19,0,h*.1,l*.25,w*.35,h*.05,copper);
            Box(group,0,0,h*.12,l*.18,w*.30,h*.08,die);
            Box(group,0,0,h*.18,l*.14,w*.13,h*.025,sample!=null&&conducting?active:inert);
            if(!diode) Box(group,0,w*.24,h*.12,l*.12,w*.08,h*.04,copper);
            else
            {
                Box(group,l*.035,0,h*.18,l*.015,w*.28,h*.035,Color(201,212,219));
                Box(group,-l*.06,0,h*.18,l*.07,w*.10,h*.035,inert);
            }
            if(sample?.HasIntervalReceipt==true&&Math.Abs(current)>1e-12)
            {
                double direction=current>0?1:-1;
                Box(group,direction*l*.12,-w*.28,h*.12,l*.06,w*.04,h*.025,active);
            }
            if(sample?.HasIntervalReceipt==true&&watts>0)
            {
                double scale=Math.Clamp(Math.Log10(1+watts),0,2)/2;
                Box(group,0,-w*.35,h*.12,l*(.05+.2*scale),w*.03,h*.025,Color(229,135,66));
            }
        }
    }
}
