using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class FunctionalCircuitRecipes
    {
        public static PhysicalAssemblyDocument Create(FunctionalCircuitDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var b=new FunctionalCircuitBuilder(design);
            if(design.Kind!=FunctionalCircuitKind.AdjustableReference) b.Supply();
            switch(design.Kind)
            {
                case FunctionalCircuitKind.TimerAstable:
                    Timer(b,design,false);
                    break;
                case FunctionalCircuitKind.TimerTriggered:
                    Timer(b,design,true);
                    break;
                case FunctionalCircuitKind.ComparatorSchmitt:
                    Schmitt(b,design,false);
                    break;
                case FunctionalCircuitKind.ComparatorRelaxation:
                    Schmitt(b,design,true);
                    break;
                case FunctionalCircuitKind.ComparatorWindow:
                    Window(b,design);
                    break;
                case FunctionalCircuitKind.LogicRing:
                    Ring(b,design);
                    break;
                case FunctionalCircuitKind.MultiplexerHold:
                    Mux(b,design);
                    break;
                case FunctionalCircuitKind.AdcDacLoop:
                    Conversion(b,design);
                    break;
                case FunctionalCircuitKind.AudioAcCoupled:
                    Audio(b,design);
                    break;
                case FunctionalCircuitKind.AdjustableReference:
                    Reference(b,design);
                    break;
                default:
                    throw new ArgumentException("No inferred generic circuit fallback.");
            }
            return b.Finish();
        }
        private static void Timer(FunctionalCircuitBuilder b,FunctionalCircuitDesign d,bool triggered)
        {
            b.Node("timing",0);
            b.Node("discharge",0);
            b.Node("control",0);
            b.Output("output",.12,.08);
            b.Reset("reset",-.15,-.10);
            b.Passive("control-bypass",AssemblyPrimitive.Capacitor,"control","0","controlFarads",.07,-.08);
            b.Passive("timing-capacitor",AssemblyPrimitive.Capacitor,"timing","0","timingFarads",.07,.01);
            if(triggered)
            {
                b.Source("trigger-source","trigger",d.Supply*.9,
                    FunctionalCircuitPrograms.Pulses(d,d.Supply*.9,d.Supply*.1,.1,.06),-.16,.04);
                b.Passive("timing-charge",AssemblyPrimitive.Resistor,"supply","timing","timingTopOhms",-.05,.07);
                b.Resistor("discharge-link","timing","discharge",1,.025,.04,"finite monostable timing-to-discharge conductor");
            }
            else
            {
                b.Passive("timing-charge",AssemblyPrimitive.Resistor,"supply","discharge","timingTopOhms",-.08,.07);
                b.Passive("timing-discharge",AssemblyPrimitive.Resistor,"discharge","timing","timingBottomOhms",-.04,.07);
            }
            var links=AssemblyRecipeBuilder.Links(
                "VDD","supply",
                "VSS","0",
                "TRIG",triggered?"trigger":"timing",
                "THRESH","timing",
                "CTRL","control",
                "DISCH","discharge",
                "RESET","reset",
                "OUT","output");
            b.General("timer",GeneralIcFunction.TimerLatch,0,0,links);
        }
        private static void Schmitt(FunctionalCircuitBuilder b,FunctionalCircuitDesign d,bool relaxation)
        {
            b.Constant("reference",d.Supply*.5,-.15,-.04,"thresholdOhms");
            b.Node("threshold",d.Supply*.5);
            b.Output("output",.12,.07);
            b.Passive("threshold-feed",AssemblyPrimitive.Resistor,"reference","threshold","thresholdOhms",-.06,-.03);
            b.Passive("positive-feedback",AssemblyPrimitive.Resistor,"output","threshold","positiveFeedbackOhms",.045,-.04);
            b.Passive("output-pullup",AssemblyPrimitive.Resistor,"supply","output","pullupOhms",.075,.10);
            if(relaxation)
            {
                b.Node("signal",0);
                b.Passive("relaxation-charge",AssemblyPrimitive.Resistor,"output","signal","timingBottomOhms",.04,.035);
                b.Passive("relaxation-capacitor",AssemblyPrimitive.Capacitor,"signal","0","timingFarads",-.05,.015);
            }
            else b.Signal("signal",-.15,.04,.1);
            b.General("comparator",GeneralIcFunction.OpenDrainComparator,0,0,
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","INP","threshold","INN","signal","OUT","output"));
        }
        private static void Window(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            b.Source("signal-source","signal",d.Supply*d.V("signalLowFraction"),FunctionalCircuitPrograms.Triangle(d),-.15,.06);
            b.Constant("lower-reference",d.Supply*d.V("thresholdLowFraction"),-.15,-.01,"thresholdOhms");
            b.Constant("upper-reference",d.Supply*d.V("thresholdHighFraction"),-.15,-.07,"thresholdOhms");
            b.Output("output",.12,.04);
            b.Passive("shared-pullup",AssemblyPrimitive.Resistor,"supply","output","pullupOhms",.08,.08);
            b.General("lower-comparator",GeneralIcFunction.OpenDrainComparator,0,.04,
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","INP","signal","INN","lower-reference","OUT","output"));
            b.General("upper-comparator",GeneralIcFunction.OpenDrainComparator,0,.04-d.V("unitPitch"),
                AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","INP","upper-reference","INN","signal","OUT","output"));
        }
        private static void Ring(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            for(int index=0;index<3;index++)
            {
                b.Node("ring-input-"+index,index==0?d.Supply*.8:0);
                b.Node("ring-output-"+index,0);
            }
            b.Output("output",.14,.03);
            for(int index=0;index<3;index++)
            {
                string input="ring-input-"+index;
                string output="ring-output-"+index;
                string next="ring-input-"+((index+1)%3);
                double x=(index-1)*d.V("unitPitch");
                b.General("inverter-"+index,GeneralIcFunction.SchmittInverter,x,0,
                    AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","A",input,"OUT",output));
                b.Passive("ring-resistor-"+index,AssemblyPrimitive.Resistor,output,next,"filterOhms",x,.05);
                b.Passive("ring-capacitor-"+index,AssemblyPrimitive.Capacitor,next,"0","timingFarads",x,-.05);
            }
            b.Resistor("output-sense-link","ring-output-2","output",100,.11,.03,"finite ring observation/load coupling");
        }
        private static void Mux(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            b.Digital("address-zero",-.15,.06,.1,.5);
            b.Digital("address-one",-.15,.02,.1,.5,2);
            b.Reset("enable",-.15,-.02);
            b.Node("mux-common",0);
            b.Node("output",0);
            b.Passive("sample-resistor",AssemblyPrimitive.Resistor,"mux-common","output","filterOhms",.06,.04);
            b.Passive("hold-capacitor",AssemblyPrimitive.Capacitor,"output","0","holdFarads",.11,.04);
            b.Passive("hold-leak",AssemblyPrimitive.Resistor,"output","0","holdLeakOhms",.11,0);
            b.Passive("output-load",AssemblyPrimitive.Resistor,"output","0","loadOhms",.11,-.035);
            var links=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","A0","address-zero","A1","address-one","EN","enable","COM","mux-common");
            for(int channel=0;channel<4;channel++)
            {
                string node="channel-"+channel;
                double value=d.Supply*(.15+.2*channel);
                b.Constant(node,value,-.08,.11-channel*.035);
                links.Add("X"+channel,node);
            }
            b.General("multiplexer",GeneralIcFunction.AnalogMux4,0,0,links);
        }
        private static void Conversion(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            b.Signal("signal",-.16,.08,.1);
            b.Constant("reference",d.Supply*.82,-.16,.04,"thresholdOhms");
            b.Digital("start",-.16,0,.12,.04);
            b.Source("load-source","load",d.Supply*.9,
                FunctionalCircuitPrograms.Pulses(d,d.Supply*.9,0,.4,.04),-.16,-.04);
            b.Reset("reset",-.16,-.08);
            b.Output("output",.17,.05);
            b.Output("busy",.05,-.09);
            var adc=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","VREF","reference","AIN","signal","START","start","OEN","0","RESETN","reset","BUSY","busy");
            var dac=AssemblyRecipeBuilder.Links("VDD","supply","VSS","0","VREF","reference","LOADN","load","EN","supply","RESETN","reset","OUT","output");
            for(int bit=0;bit<8;bit++)
            {
                string node="data-"+bit;
                b.Node(node,0);
                b.Passive("data-load-"+bit,AssemblyPrimitive.Resistor,node,"0","loadOhms",.025+bit*.015,.13);
                adc.Add("Q"+bit,node);
                dac.Add("D"+bit,node);
            }
            b.General("adc",GeneralIcFunction.ParallelAdc8,-d.V("unitPitch")*.5,0,adc);
            b.General("dac",GeneralIcFunction.ParallelDac8,d.V("unitPitch")*.5,0,dac);
        }
        private static void Audio(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            b.Source("signal-source","signal",d.Supply*.5,FunctionalCircuitPrograms.StaircaseSine(d),-.17,.07);
            b.Node("bias",d.Supply*.5);
            b.Node("coupled-input",d.Supply*.5);
            b.Node("feedback",d.Supply*.5);
            b.Output("output",.14,.07,d.Supply*.5);
            b.Passive("bias-upper",AssemblyPrimitive.Resistor,"supply","bias","biasOhms",-.10,-.04);
            b.Passive("bias-lower",AssemblyPrimitive.Resistor,"bias","0","biasOhms",-.06,-.04);
            b.Passive("bias-bypass",AssemblyPrimitive.Capacitor,"bias","0","biasFarads",-.02,-.07);
            b.Passive("input-coupling",AssemblyPrimitive.Capacitor,"signal","coupled-input","couplingFarads",-.10,.07);
            b.Passive("input-bias",AssemblyPrimitive.Resistor,"coupled-input","bias","biasOhms",-.05,.045);
            b.Passive("audio-feedback",AssemblyPrimitive.Resistor,"output","feedback","feedbackOhms",.06,.09);
            b.Passive("audio-gain-return",AssemblyPrimitive.Resistor,"feedback","bias","gainOhms",.06,.02);
            var model=OperationalAmplifierModel.Educational();
            var pins=new[] {"IN+","IN-","OUT","V+","V-"};
            var package=FunctionalCircuitPackages.TwoRow(d,"audio-amplifier",pins);
            var construction=new AssemblyAnalogConstruction(AssemblyAnalogFamily.OperationalAmplifier,package,amplifier:model);
            b.Analog("audio-amplifier",construction,0,.025,
                AssemblyRecipeBuilder.Links("IN+","coupled-input","IN-","feedback","OUT","output","V+","supply","V-","0"));
        }
        private static void Reference(FunctionalCircuitBuilder b,FunctionalCircuitDesign d)
        {
            b.Source("input-source","input",0,new AssemblyDrive(0,d.Supply,Math.Min(d.Step*10,d.Duration*.01),d.Duration,
                new Provenance(SourceKind.UserDefined,"Actual finite startup input source for adjustable reference/pass experiment")),-.15,.045,"supplyOhms");
            b.Node("feedback",0);
            b.Node("reservoir",0);
            b.Output("output",.14,.06);
            b.Passive("reference-upper",AssemblyPrimitive.Resistor,"output","feedback","gainOhms",.05,-.02);
            b.Passive("reference-lower",AssemblyPrimitive.Resistor,"feedback","0","feedbackOhms",.10,-.02);
            b.Resistor("reservoir-esr","output","reservoir",.2,.08,.04,"finite output reference reservoir ESR");
            b.Passive("reference-reservoir",AssemblyPrimitive.Capacitor,"reservoir","0","biasFarads",.12,.02);
            var model=LinearPassIcModel.Educational(LinearPassPolarity.Positive,true);
            var values=model.Inputs.Export().Select(p=>p.Name=="initialKelvin"?d.Scalar("initialKelvin",p.Name,p.Unit):p);
            model=new LinearPassIcModel(model.Id,model.Polarity,model.Adjustable,values);
            var package=FunctionalCircuitPackages.TwoRow(d,"reference-pass",model.Pins);
            b.Analog("reference-pass",new AssemblyAnalogConstruction(AssemblyAnalogFamily.LinearPassRegulator,package,linearPass:model),0,.025,
                AssemblyRecipeBuilder.Links("IN","input","OUT","output","ADJ","feedback","RETURN","0"));
        }
        public static IReadOnlyList<string> ExpectedUnits(FunctionalCircuitKind kind)
        {
            return Array.AsReadOnly(kind switch {
                FunctionalCircuitKind.TimerAstable or FunctionalCircuitKind.TimerTriggered=>new[] {"timer"},
                FunctionalCircuitKind.ComparatorSchmitt or FunctionalCircuitKind.ComparatorRelaxation=>new[] {"comparator"},
                FunctionalCircuitKind.ComparatorWindow=>new[] {"lower-comparator","upper-comparator"},
                FunctionalCircuitKind.LogicRing=>new[] {"inverter-0","inverter-1","inverter-2"},
                FunctionalCircuitKind.MultiplexerHold=>new[] {"multiplexer"},
                FunctionalCircuitKind.AdcDacLoop=>new[] {"adc","dac"},
                FunctionalCircuitKind.AudioAcCoupled=>new[] {"audio-amplifier"},
                FunctionalCircuitKind.AdjustableReference=>new[] {"reference-pass"},
                _=>throw new ArgumentException("Known external construction required.")
            });
        }
    }
}
