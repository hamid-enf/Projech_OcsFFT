using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PeripheralIcVisual
    {
        private static Material Material(byte r,byte g,byte b)
            => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        public static void Add(Model3DGroup group,AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample)
        {
            var model=part.Analog.GeneralIc;
            if(!PeripheralIcDefinition.IsPeripheral(model.Function)) return;
            var package=part.Analog.Package;
            double l=package.Length*.38,w=package.Width*.38,z=package.Height*.12;
            double h=package.Height*.035;
            var metal=Material(188,161,99);
            var idle=Material(64,91,128);
            var high=Material(80,206,153);
            var warning=Material(225,121,67);
            double Read(string key,double initial=0)
                => sample==null?initial:sample.NextMemory.Get(GeneralIcHybrid.Key(part.Id,key));
            bool powered=sample!=null&&Read("powered")!=0&&Read("shutdown")==0;
            int word=(int)Read("driven",model.V("initialOutputWord"));
            switch(model.Function)
            {
                case GeneralIcFunction.ParallelAdc8:
                    bool busy=Read("peripheral.adc-busy")!=0;
                    Box(group,-l*.36,0,z,l*.17,w*.68,h,busy?warning:idle);
                    Box(group,-l*.21,0,z,l*.08,w*.02,h,metal);
                    for(int bit=0;bit<8;bit++)
                    {
                        double y=w*(bit/7.0-.5)*.8;
                        bool on=(word&(1<<bit))!=0;
                        Box(group,l*.06,y,z,l*.32,w*.055,h,powered&&on?high:idle);
                        Box(group,-l*.09,y,z,l*.10,w*.012,h,metal);
                    }
                    if(busy&&sample!=null)
                    {
                        double aperture=Read("peripheral.last-aperture");
                        double due=Read("peripheral.adc-due");
                        double progress=due>aperture?Math.Clamp((sample.Seconds-aperture)/(due-aperture),0,1):0;
                        if(progress>0)
                            Box(group,(-.4+.4*progress)*l,-w*.47,z,l*.8*progress,w*.035,h,warning);
                    }
                    break;
                case GeneralIcFunction.ParallelDac8:
                    for(int bit=0;bit<8;bit++)
                    {
                        double x=l*(bit/7.0-.5)*.85;
                        bool on=(word&(1<<bit))!=0;
                        Box(group,x,0,z,l*.035,w*.52,h,powered&&(word&256)!=0&&on?high:idle);
                        Box(group,x,-w*.35,z,l*.04,w*.14,h,metal);
                        Box(group,x,w*.35,z,l*.04,w*.14,h,metal);
                    }
                    Box(group,0,-w*.43,z,l*.9,w*.025,h,metal);
                    Box(group,0,w*.43,z,l*.9,w*.025,h,metal);
                    break;
                case GeneralIcFunction.SpiSram256:
                    for(int row=0;row<16;row++)
                        for(int col=0;col<16;col++)
                        {
                            int address=row*16+col;
                            int value=(int)Read(SpiSramHybrid.Cell(address),model.V("initialMemoryByte"));
                            double fraction=value/255.0;
                            var color=sample==null?idle:Material((byte)(55+145*fraction),(byte)(95+95*fraction),(byte)(155-65*fraction));
                            double x=l*(col/15.0-.5)*.85;
                            double y=w*(row/15.0-.5)*.85;
                            Box(group,x,y,z,l*.038,w*.038,h,color);
                        }
                    bool selected=Read("spi.selected")!=0;
                    int selectedAddress=(int)Read("spi.address");
                    if(selected&&sample!=null)
                    {
                        double x=l*((selectedAddress%16)/15.0-.5)*.85;
                        double y=w*((selectedAddress/16)/15.0-.5)*.85;
                        Box(group,x,y,z+h,l*.047,w*.047,h,warning);
                    }
                    break;
                case GeneralIcFunction.ExternalRampPwm:
                    Box(group,-l*.28,0,z,l*.18,w*.38,h,idle);
                    Box(group,0,0,z,l*.18,w*.25,h,Read("peripheral.fault")!=0?warning:idle);
                    Box(group,l*.28,0,z,l*.18,w*.58,h,powered&&(word&1)!=0?high:idle);
                    Box(group,-l*.14,0,z,l*.10,w*.025,h,metal);
                    Box(group,l*.14,0,z,l*.10,w*.025,h,metal);
                    break;
                case GeneralIcFunction.HBridgeDriver:
                    bool active=powered&&(word&4)==0;
                    for(int leg=0;leg<2;leg++)
                    {
                        double x=(leg==0?-.25:.25)*l;
                        bool on=(word&(1<<leg))!=0;
                        Box(group,x,w*.25,z,l*.24,w*.20,h,active&&on?high:idle);
                        Box(group,x,-w*.25,z,l*.24,w*.20,h,active&&!on?high:idle);
                        Box(group,x,0,z,l*.035,w*.23,h,metal);
                    }
                    Box(group,0,w*.43,z,l*.85,w*.025,h,metal);
                    Box(group,0,-w*.43,z,l*.85,w*.025,h,metal);
                    if(Read("peripheral.fault")!=0)
                        Box(group,0,0,z+h,l*.10,w*.15,h,warning);
                    break;
            }
        }
    }
}
