using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class PeripheralIcRecipes
    {
        public static PhysicalAssemblyDocument Wired(GeneralIcFunction function)
        {
            return function switch {
                GeneralIcFunction.FloatingPowerSwitch=>SwitchedPowerStageRecipes.TransferExample(function),
                GeneralIcFunction.PiecewisePowerRectifier=>SwitchedPowerStageRecipes.TransferExample(function),
                GeneralIcFunction.ParallelAdc8=>Adc(),
                GeneralIcFunction.ParallelDac8=>Dac(),
                GeneralIcFunction.SpiSram256=>Sram(),
                GeneralIcFunction.ExternalRampPwm=>Pwm(),
                GeneralIcFunction.HBridgeDriver=>Bridge(),
                _=>throw new ArgumentException("Explicit independently wired peripheral example required.")
            };
        }
        private static AssemblyRecipeBuilder Start(string name)
        {
            var b=new AssemblyRecipeBuilder("peripheral-ic."+name);
            b.Node("supply",5);
            b.Source("supply-source","supply",5,-.13,.07,1);
            return b;
        }
        private static void Constant(AssemblyRecipeBuilder b,string name,double volts,double x,double y,double ohms=100)
        {
            b.Node(name,volts);
            b.Source(name+"-source",name,volts,x,y,ohms);
        }
        private static void Pulse(AssemblyRecipeBuilder b,string name,double before,double active,double on,double off,double x,double y)
        {
            b.Node(name,before);
            b.Source(name+"-source",name,before,x,y,20,AssemblyRecipeBuilder.Pulse(before,active,on,off,1e-6));
        }
        private static void Load(AssemblyRecipeBuilder b,string node,int index,double resistance=10000)
        {
            b.Node(node,0);
            b.Primitive(node+"-load",AssemblyPrimitive.Resistor,node,"0",resistance,.07+(index%4)*.025,-.04+(index/4)*.04);
        }
        public static PhysicalAssemblyDocument Adc()
        {
            var b=Start("parallel-adc8");
            Constant(b,"reference",4.096,-.10,.035);
            Pulse(b,"analog-input",1.2,3.2,60e-6,110e-6,-.10,0);
            Pulse(b,"start",0,4.5,20e-6,30e-6,-.10,-.04);
            var links=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","VREF","reference","AIN","analog-input","START","start","OEN","0","RESETN","supply");
            for(int bit=0;bit<8;bit++)
            {
                string node="result-"+bit;
                Load(b,node,bit);
                links.Add("Q"+bit,node);
            }
            Load(b,"busy",8);
            links.Add("BUSY","busy");
            b.Analog("ic",GeneralIcRecipes.Construction(GeneralIcFunction.ParallelAdc8),0,0,links);
            return b.Build(2e-7,140e-6);
        }
        public static PhysicalAssemblyDocument Dac()
        {
            var b=Start("latched-passive-dac8");
            Constant(b,"reference",4.096,-.10,.035,25);
            Pulse(b,"loadn",4.5,0,30e-6,45e-6,-.10,-.035);
            Pulse(b,"data-high",0,4.5,10e-6,90e-6,-.10,0);
            var links=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","VREF","reference","OUT","output","LOADN","loadn","RESETN","supply","EN","supply");
            for(int bit=0;bit<8;bit++) links.Add("D"+bit,bit==7||bit==5||bit==3?"data-high":"0");
            Load(b,"output",0,4700);
            b.Primitive("external-filter",AssemblyPrimitive.Capacitor,"output","0",1e-8,.09,.035);
            b.Analog("ic",GeneralIcRecipes.Construction(GeneralIcFunction.ParallelDac8),0,0,links);
            return b.Build(2e-7,140e-6);
        }
        public static PhysicalAssemblyDocument Sram()
        {
            var b=Start("spi-sram256-status-read");
            var stimulus=SpiBusStimulus.StatusRead(20e-6,5e-6);
            stimulus.AddTo(b);
            Load(b,"miso",0,47000);
            b.Analog("ic",GeneralIcRecipes.Construction(GeneralIcFunction.SpiSram256),0,0,
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","CSN","spi-csn","SCLK","spi-clock","MOSI","spi-mosi","RESETN","supply","MISO","miso"));
            return b.Build(2e-7,stimulus.EndSeconds+20e-6);
        }
        public static PhysicalAssemblyDocument Pwm()
        {
            var b=Start("external-ramp-pwm");
            Constant(b,"demand",2.5,-.10,.035);
            Pulse(b,"ramp",0,4.5,30e-6,90e-6,-.10,0);
            Pulse(b,"sense",0,.7,110e-6,130e-6,-.10,-.035);
            Load(b,"gate",0,10000);
            Load(b,"fault",1,10000);
            b.Analog("ic",GeneralIcRecipes.Construction(GeneralIcFunction.ExternalRampPwm),0,0,
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","supply","RESETN","supply","RAMP","ramp","DEMAND","demand","CS","sense","GATE","gate","FAULT","fault"));
            return b.Build(2e-7,150e-6);
        }
        public static PhysicalAssemblyDocument Bridge()
        {
            var b=Start("finite-bridge-resistive-load");
            Pulse(b,"direction-one",0,4.5,20e-6,70e-6,-.10,.03);
            Pulse(b,"direction-two",0,4.5,80e-6,120e-6,-.10,-.03);
            b.Node("out-one",0).Node("out-two",0);
            b.Primitive("actual-bridge-load",AssemblyPrimitive.Resistor,"out-one","out-two",470,.09,0);
            Load(b,"fault",2,10000);
            b.Analog("ic",GeneralIcRecipes.Construction(GeneralIcFunction.HBridgeDriver),0,0,
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","supply","IN1","direction-one","IN2","direction-two","CS","0","OUT1","out-one","OUT2","out-two","FAULT","fault"));
            return b.Build(2e-7,150e-6);
        }
    }
}
