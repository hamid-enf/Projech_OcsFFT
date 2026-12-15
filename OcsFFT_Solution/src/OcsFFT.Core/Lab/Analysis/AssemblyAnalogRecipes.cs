using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class AssemblyAnalogRecipes
    {
        public static PhysicalAssemblyDocument Create(AssemblyAnalogFamily family)
        {
            if(family<=AssemblyAnalogFamily.Igbt) return Transistor(family);
            return family switch {
                AssemblyAnalogFamily.ElectrostaticTransducer=>ElectrostaticRecipes.Create(ElectrostaticDesign.Educational()),
                AssemblyAnalogFamily.PiezoelectricTransducer=>PiezoelectricRecipes.Create(PiezoelectricDesign.Educational()),
                AssemblyAnalogFamily.ElectrochemicalCell=>ElectrochemicalCellRecipes.Create(ElectrochemicalCellDesign.Educational()),
                AssemblyAnalogFamily.PhotovoltaicJunction=>PhotovoltaicRecipes.Create(PhotovoltaicDesign.Educational()),
                AssemblyAnalogFamily.AvalancheShuntReference=>ShuntReferenceRecipes.Create(ShuntReferenceDesign.Educational()),
                AssemblyAnalogFamily.MovingCoilTransducer=>MovingCoilRecipes.Create(MovingCoilDesign.Educational()),
                AssemblyAnalogFamily.ThermoelectricModule=>ThermoelectricRecipes.Create(ThermoelectricDesign.Educational()),
                AssemblyAnalogFamily.WeightedResistorDac=>WeightedDacRecipes.Create(WeightedDacDesign.Educational()),
                AssemblyAnalogFamily.TrackAndHold=>TrackHoldRecipes.Create(TrackHoldDesign.Educational()),
                AssemblyAnalogFamily.AnalogMultiplexer=>MuxRecipes.Create(MuxDesign.Educational()),
                AssemblyAnalogFamily.OpticalCoupler=>OpticalCouplerRecipes.Create(OpticalCouplerDesign.Educational()),
                AssemblyAnalogFamily.DifferentialTransceiver=>DifferentialBusRecipes.Create(DifferentialBusDesign.Educational()),
                AssemblyAnalogFamily.AutonomousChargePump=>ChargePumpRecipes.Create(ChargePumpDesign.Educational()),
                AssemblyAnalogFamily.BrushMotor=>MotorDriveRecipes.Direct(MotorDriveDesign.Educational()),
                AssemblyAnalogFamily.GeneralPurposeIc=>GeneralIcRecipes.Timer(),
                AssemblyAnalogFamily.LinearPassRegulator=>LinearPassRecipes.Wired(Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassPolarity.Positive,true),
                AssemblyAnalogFamily.ContactSwitch=>Switch(),
                AssemblyAnalogFamily.Transformer=>Transformer(),
                AssemblyAnalogFamily.ManualPotentiometer=>Potentiometer(),
                AssemblyAnalogFamily.IncandescentLamp=>Lamp(),
                AssemblyAnalogFamily.OperationalAmplifier=>Amplifier(),
                AssemblyAnalogFamily.DigitalPotentiometer=>DigitalPot(),
                AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier=>ThreeStageInstrumentationRecipes.Wired(),
                _=>throw new ArgumentException("Unknown editable analog starting graph.")
            };
        }
        private static AssemblyRecipeBuilder Add(AssemblyRecipeBuilder builder,string id,AssemblyAnalogConstruction construction,double x,double y,Dictionary<string,string> links)
        {
            return builder.Analog(id,construction,x,y,links);
        }
        public static PhysicalAssemblyDocument Transistor(AssemblyAnalogFamily family)
        {
            if(family>AssemblyAnalogFamily.Igbt) throw new ArgumentException("Explicit bipolar/MOS/IGBT family required.");
            var a=AssemblyAnalogConstruction.Educational(family);
            bool bipolar=family==AssemblyAnalogFamily.Npn||family==AssemblyAnalogFamily.Pnp;
            double sign=family==AssemblyAnalogFamily.Pnp||family==AssemblyAnalogFamily.PMos?-1:1;
            var b=new AssemblyRecipeBuilder("wired."+family);
            b.Node("supply",sign*12).Node("drive").Node("output",sign*12).Node("control").Node("return");
            b.Source("supply-source","supply",sign*12,-.09,.03,1);
            b.Source("control-source","drive",0,-.09,-.03,1,AssemblyRecipeBuilder.Pulse(0,sign*(bipolar?3:8),.0001,.0006,.00001));
            b.Primitive("load",AssemblyPrimitive.Resistor,"supply","output",100,-.04,.03);
            b.Primitive("gate-base-resistor",AssemblyPrimitive.Resistor,"drive","control",bipolar?10000:100,-.04,-.03);
            b.Primitive("return-resistor",AssemblyPrimitive.Resistor,"return","0",1,.045,-.025);
            b.Primitive("output-cap",AssemblyPrimitive.Capacitor,"output","0",1e-9,.065,.03);
            b.Primitive("output-bleeder",AssemblyPrimitive.Resistor,"output","0",1e8,.10,.03);
            var names=a.Semiconductor.Model.TerminalNames;
            Add(b,"transistor",a,0,0,AssemblyRecipeBuilder.Links(names[0],"output",names[1],"control",names[2],"return"));
            return b.Build(.000002,.001);
        }
        public static PhysicalAssemblyDocument Switch()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ContactSwitch);
            var b=new AssemblyRecipeBuilder("wired.contact-selector");
            b.Node("supply",5).Node("common",5).Node("left").Node("right");
            b.Source("source","supply",5,-.08,0,1);
            b.Primitive("wire-resistor",AssemblyPrimitive.Resistor,"supply","common",1,-.04,0);
            Add(b,"selector",a,0,0,AssemblyRecipeBuilder.Links("c0","common","t0.0","left","t0.1","right"));
            b.Primitive("left-load",AssemblyPrimitive.Resistor,"left","0",1000,.045,.025);
            b.Primitive("right-load",AssemblyPrimitive.Resistor,"right","0",2200,.045,-.025);
            b.Primitive("left-memory",AssemblyPrimitive.Capacitor,"left","0",1e-6,.09,.025);
            b.Primitive("right-memory",AssemblyPrimitive.Capacitor,"right","0",1e-6,.09,-.025);
            return b.Build(.0001,.3);
        }
        public static PhysicalAssemblyDocument Transformer()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.Transformer);
            var b=new AssemblyRecipeBuilder("wired.transformer-coupled-windings");
            b.Node("source").Node("primary").Node("secondary").Node("secondary-return");
            b.Source("pulse-source","source",0,-.09,.025,2,AssemblyRecipeBuilder.Pulse(0,1,.0005,.0015,.0001));
            b.Primitive("primary-limit",AssemblyPrimitive.Resistor,"source","primary",10,-.045,.025);
            Add(b,"transformer",a,0,0,AssemblyRecipeBuilder.Links("W1D","primary","W1E","0","W2D","secondary","W2E","secondary-return"));
            b.Primitive("secondary-load",AssemblyPrimitive.Resistor,"secondary","secondary-return",1000,.06,.02);
            b.Primitive("secondary-reference",AssemblyPrimitive.Resistor,"secondary-return","0",1e8,.06,-.02);
            b.Primitive("secondary-cap",AssemblyPrimitive.Capacitor,"secondary","secondary-return",1e-8,.10,.02);
            return b.Build(.00001,.004);
        }
        public static PhysicalAssemblyDocument Potentiometer()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.ManualPotentiometer);
            var b=new AssemblyRecipeBuilder("wired.manual-loaded-pot");
            b.Node("supply",5).Node("wiper",2.5);
            b.Source("source","supply",5,-.065,0,1);
            Add(b,"pot",a,0,0,AssemblyRecipeBuilder.Links("A","supply","W","wiper","B","0"));
            b.Primitive("wiper-load",AssemblyPrimitive.Resistor,"wiper","0",10000,.05,.02);
            b.Primitive("wiper-cap",AssemblyPrimitive.Capacitor,"wiper","0",1e-7,.05,-.02);
            return b.Build(.00001,.004);
        }
        public static PhysicalAssemblyDocument Lamp()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.IncandescentLamp);
            var b=new AssemblyRecipeBuilder("wired.filament-thermal-feedback");
            b.Node("supply").Node("lamp-input");
            b.Source("source","supply",0,-.07,0,1,AssemblyRecipeBuilder.Pulse(0,3,.01,.08,.001));
            b.Primitive("series",AssemblyPrimitive.Resistor,"supply","lamp-input",10,-.03,0);
            Add(b,"lamp",a,.02,0,AssemblyRecipeBuilder.Links("P","lamp-input","N","0"));
            return b.Build(.0001,.12);
        }
        public static PhysicalAssemblyDocument Amplifier()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.OperationalAmplifier);
            var b=new AssemblyRecipeBuilder("wired.finite-opamp-feedback");
            b.Node("positive",6).Node("negative",-6).Node("input").Node("output").Node("feedback");
            b.Source("positive-source","positive",6,-.10,.05,1);
            b.Source("negative-source","negative",-6,-.10,-.05,1);
            b.Source("signal-source","input",0,-.06,0,10,AssemblyRecipeBuilder.Pulse(0,.1,.0001,.0007,.00001));
            Add(b,"opamp",a,0,0,AssemblyRecipeBuilder.Links("IN+","input","IN-","feedback","OUT","output","V+","positive","V-","negative"));
            b.Primitive("feedback",AssemblyPrimitive.Resistor,"output","feedback",10000,.045,.025);
            b.Primitive("gain-return",AssemblyPrimitive.Resistor,"feedback","0",10000,.045,-.025);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",10000,.09,.025);
            b.Primitive("load-cap",AssemblyPrimitive.Capacitor,"output","0",1e-9,.09,-.025);
            return b.Build(.000001,.001);
        }
        public static PhysicalAssemblyDocument DigitalPot()
        {
            var a=AssemblyAnalogConstruction.Educational(AssemblyAnalogFamily.DigitalPotentiometer);
            var b=new AssemblyRecipeBuilder("wired.digital-pot-power-on");
            b.Node("supply",5).Node("wiper",2.5);
            b.Source("source","supply",5,-.07,0,.01);
            Add(b,"digital-pot",a,0,0,AssemblyRecipeBuilder.Links("A","supply","W","wiper","B","0","VDD","supply","VSS","0","CS","supply","SCLK","0","SDI","0"));
            b.Primitive("load",AssemblyPrimitive.Resistor,"wiper","0",100000,.06,.02);
            b.Primitive("load-cap",AssemblyPrimitive.Capacitor,"wiper","0",1e-9,.06,-.02);
            return b.Build(.000001,.0002);
        }
    }
}
