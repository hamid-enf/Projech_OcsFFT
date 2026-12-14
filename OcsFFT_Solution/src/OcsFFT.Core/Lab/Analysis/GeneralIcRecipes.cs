using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class GeneralIcRecipes
    {
        public static AssemblyAnalogConstruction Construction(GeneralIcFunction function)
        {
            var model=GeneralIcModel.Educational(function);
            var evidence=new Provenance(SourceKind.UserDefined,"Independent explanatory "+function+" macro body, explicitly NOT a commercial numbered DIP/SOIC/NE555/LM393/74HC595 pinout or CAD model");
            var package=AssemblyAnalogEnvelope.Inline("general-ic."+function.ToString().ToLowerInvariant()+".body",.015,.008,.004,model.Pins,evidence);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,package,generalIc:model);
        }
        public static PhysicalAssemblyDocument Wired(GeneralIcFunction function)
        {
            if(PeripheralIcDefinition.IsPeripheral(function)) return PeripheralIcRecipes.Wired(function);
            if(function==GeneralIcFunction.TimerLatch) return Timer();
            if(function==GeneralIcFunction.OpenDrainComparator) return Comparator();
            if(function==GeneralIcFunction.DFlipFlop) return FlipFlop();
            if(function==GeneralIcFunction.ShiftRegister8) return ShiftRegister();
            if(function==GeneralIcFunction.BilateralSwitch||function==GeneralIcFunction.AnalogMux4) return Analog(function);
            return Gate(function);
        }
        private static AssemblyRecipeBuilder Start(string id)
        {
            var b=new AssemblyRecipeBuilder("general-ic."+id);
            b.Node("supply",5);
            b.Source("supply-source","supply",5,-.10,.05,1);
            return b;
        }
        private static void Signal(AssemblyRecipeBuilder b,string id,double before,double during,double on,double off,double y)
        {
            b.Node(id,before);
            b.Source(id+"-driver",id,before,-.08,y,20,AssemblyRecipeBuilder.Pulse(before,during,on,off,.000001));
        }
        public static PhysicalAssemblyDocument Timer()
        {
            var b=Start("external-rc-timer");
            b.Node("timing",0).Node("discharge",0).Node("control",0).Node("output",0);
            b.Primitive("charge-top",AssemblyPrimitive.Resistor,"supply","discharge",1000,-.04,.04);
            b.Primitive("charge-bottom",AssemblyPrimitive.Resistor,"discharge","timing",4700,-.04,.01);
            b.Primitive("timing-capacitor",AssemblyPrimitive.Capacitor,"timing","0",1e-9,.05,.035);
            b.Primitive("control-capacitor",AssemblyPrimitive.Capacitor,"control","0",1e-9,.05,-.035);
            b.Primitive("output-load",AssemblyPrimitive.Resistor,"output","0",1000,.09,0);
            b.Analog("ic",Construction(GeneralIcFunction.TimerLatch),0,0,AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","TRIG","timing","THRESH","timing","CTRL","control","DISCH","discharge","RESET","supply","OUT","output"));
            return b.Build(2e-7,.0002);
        }
        public static PhysicalAssemblyDocument Comparator()
        {
            var b=Start("open-drain-comparator");
            Signal(b,"signal",1,4,.00002,.00012,-.03);
            b.Node("reference",2.5).Node("output",0);
            b.Source("reference-driver","reference",2.5,-.07,.015,100);
            b.Primitive("external-pullup",AssemblyPrimitive.Resistor,"supply","output",4700,.05,.03);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",100000,.08,-.03);
            b.Analog("ic",Construction(GeneralIcFunction.OpenDrainComparator),0,0,AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","INP","signal","INN","reference","OUT","output"));
            return b.Build(2e-7,.00018);
        }
        public static PhysicalAssemblyDocument Gate(GeneralIcFunction function)
        {
            var model=Construction(function);
            if(model.GeneralIc.IsAnalog||model.GeneralIc.DigitalInputs.Count==0||!model.GeneralIc.DigitalInputs.Contains("A")) throw new ArgumentException("Explicit combinational gate function required.");
            var b=Start(function.ToString().ToLowerInvariant());
            Signal(b,"input-a",0,4.5,.00002,.00012,-.035);
            b.Node("output",0);
            var links=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","A","input-a","OUT","output");
            if(function!=GeneralIcFunction.SchmittInverter)
            {
                Signal(b,"input-b",0,4.5,.00006,.00015,.005);
                links.Add("B","input-b");
            }
            b.Primitive("output-load",AssemblyPrimitive.Resistor,"output","0",4700,.07,0);
            b.Analog("ic",model,0,0,links);
            return b.Build(2e-7,.00018);
        }
        public static PhysicalAssemblyDocument FlipFlop()
        {
            var b=Start("d-flip-flop");
            Signal(b,"data",0,4.5,.00002,.00010,-.035);
            Signal(b,"clock",0,4.5,.00004,.00008,.005);
            b.Node("q",0).Node("qn",5);
            b.Primitive("q-load",AssemblyPrimitive.Resistor,"q","0",4700,.07,.03);
            b.Primitive("qn-load",AssemblyPrimitive.Resistor,"qn","0",4700,.07,-.03);
            b.Analog("ic",Construction(GeneralIcFunction.DFlipFlop),0,0,AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","D","data","CLK","clock","RESETN","supply","SETN","supply","Q","q","QN","qn"));
            return b.Build(2e-7,.00016);
        }
        public static PhysicalAssemblyDocument ShiftRegister()
        {
            var b=Start("shift-register-storage-latch");
            Signal(b,"serial",0,4.5,.00001,.00014,-.04);
            Signal(b,"shift-clock",0,4.5,.00003,.00005,-.01);
            Signal(b,"storage-clock",0,4.5,.00008,.00010,.02);
            b.Node("serial-out",0);
            var links=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","SER","serial","SCLK","shift-clock","RCLK","storage-clock","CLEARN","supply","OEN","0","SEROUT","serial-out");
            b.Primitive("serial-load",AssemblyPrimitive.Resistor,"serial-out","0",10000,.07,-.05);
            for(int index=0;index<8;index++)
            {
                string node="output-"+index;
                b.Node(node,0);
                links.Add("Q"+index,node);
                b.Primitive("load-"+index,AssemblyPrimitive.Resistor,node,"0",10000,.06+(index%4)*.015,.02+(index/4)*.03);
            }
            b.Analog("ic",Construction(GeneralIcFunction.ShiftRegister8),0,0,links);
            return b.Build(2e-7,.00016);
        }
        public static PhysicalAssemblyDocument Analog(GeneralIcFunction function)
        {
            if(function!=GeneralIcFunction.BilateralSwitch&&function!=GeneralIcFunction.AnalogMux4) throw new ArgumentException("Explicit analog switch/multiplexer required.");
            var b=Start(function.ToString().ToLowerInvariant());
            Signal(b,"enable",0,4.5,.00002,.00013,-.04);
            b.Node("signal",2).Node("output",0);
            b.Source("analog-signal","signal",2,-.08,0,50);
            b.Primitive("output-load",AssemblyPrimitive.Resistor,"output","0",4700,.07,0);
            if(function==GeneralIcFunction.BilateralSwitch)
                b.Analog("ic",Construction(function),0,0,AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","enable","A","signal","B","output"));
            else
            {
                Signal(b,"address-low",0,4.5,.00006,.00010,.03);
                b.Analog("ic",Construction(function),0,0,AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","EN","enable","A0","address-low","A1","0","COM","output","X0","signal","X1","supply","X2","0","X3","0"));
            }
            return b.Build(2e-7,.00016);
        }
    }
}
