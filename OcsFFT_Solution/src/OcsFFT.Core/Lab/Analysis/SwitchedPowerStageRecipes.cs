using System;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class SwitchedPowerStageRecipes
    {
        private static Provenance Evidence(string meaning)
            => new Provenance(SourceKind.UserDefined,"Independent actual educational power stage: "+meaning+"; no manufacturer PN, certified isolation, offline mains, calibrated material limits or commercial converter qualification");
        public static AssemblyAnalogConstruction Transfer(SwitchedPowerStageDesign design,bool rectifier)
        {
            var function=rectifier?GeneralIcFunction.PiecewisePowerRectifier:GeneralIcFunction.FloatingPowerSwitch;
            var original=GeneralIcModel.Educational(function);
            double Select(string key,double fallback)
            {
                return key switch {
                    "maximumStep"=>design.V("maximumStep"),
                    "minimumSupply"=>2,
                    "maximumSupply"=>15,
                    "offOhms"=>design.V("offOhms"),
                    "inputOhms"=>1e12,
                    "idleAmps"=>0,
                    "pinCapacitance"=>design.V("powerPinFarads"),
                    "powerOnOhms"=>design.V("onOhms"),
                    "rectifierKneeVolts"=>design.V("rectifierKnee"),
                    "rectifierSlopeOhms"=>design.V("rectifierOhms"),
                    "rectifierKneeAlpha"=>0,
                    "switchAlpha"=>design.V("powerAlpha"),
                    "powerTerminalVolts"=>design.V("powerVoltageSupport"),
                    "maximumPinAmps"=>design.V("pinCurrentSupport"),
                    "thermalCapacity"=>design.V("thermalCapacity"),
                    "ambientConductance"=>design.V("ambientConductance"),
                    "initialKelvin"=>design.V("initialKelvin"),
                    "delayRise"=>1e-8,
                    "delayFall"=>1e-8,
                    _=>fallback
                };
            }
            string Origin(string key)
            {
                return key switch {
                    "maximumStep"=>"maximumStep",
                    "offOhms"=>"offOhms",
                    "pinCapacitance"=>"powerPinFarads",
                    "powerOnOhms"=>"onOhms",
                    "rectifierKneeVolts"=>"rectifierKnee",
                    "rectifierSlopeOhms"=>"rectifierOhms",
                    "switchAlpha"=>"powerAlpha",
                    "powerTerminalVolts"=>"powerVoltageSupport",
                    "maximumPinAmps"=>"pinCurrentSupport",
                    "thermalCapacity"=>"thermalCapacity",
                    "ambientConductance"=>"ambientConductance",
                    "initialKelvin"=>"initialKelvin",
                    _=>null
                };
            }
            var values=original.Inputs.Export().Select(p=>
            {
                double value=Select(p.Name,p.Typ);
                string origin=Origin(p.Name);
                if(origin!=null)
                {
                    var source=design.Inputs.Export().Single(spec=>spec.Name==origin);
                    return ParameterSpec.Exact(p.Name,p.Unit,value,source.Provenance);
                }
                return value==p.Typ?p:ParameterSpec.Exact(p.Name,p.Unit,value,Evidence("explicit independent fixed "+function+" coefficient "+p.Name));
            });
            var model=new GeneralIcModel(original.Id,function,values);
            var package=AssemblyAnalogEnvelope.Inline("power-transfer."+function.ToString().ToLowerInvariant(),rectifier?.008:.012,.007,.004,model.Pins,Evidence("independent explanatory power carrier geometry, not MOSFET/diode commercial CAD"));
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,package,generalIc:model);
        }
        private static void Switch(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d,string id,string positive,string negative,string phase,double x,double y)
        {
            b.Analog(id,Transfer(d,false),x,y,AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN",phase,"P",positive,"N",negative),AssemblyDrive.Constant(d.V("initialKelvin")));
        }
        private static void Rectifier(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d,string id,string anode,string cathode,double x,double y)
        {
            b.Analog(id,Transfer(d,true),x,y,AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","A",anode,"K",cathode),AssemblyDrive.Constant(d.V("initialKelvin")));
        }
        public static PhysicalAssemblyDocument Create(SwitchedPowerStageDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            var b=new AssemblyRecipeBuilder(design.Id);
            b.Node("input",design.V("inputVolts")).Node("logic-supply",design.V("logicVolts"));
            b.Node("output",0).Node("reservoir",0);
            b.Source("input-source","input",design.V("inputVolts"),-.14,.07,design.V("inputSourceOhms"));
            b.Source("logic-source","logic-supply",design.V("logicVolts"),-.14,.035,design.V("logicSourceOhms"));
            new PowerStageClockProgram(design).AddTo(b,design);
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",design.V("loadOhms"),.13,.04);
            b.Primitive("output-bleeder",AssemblyPrimitive.Resistor,"output","0",design.V("bleederOhms"),.13,0);
            b.Primitive("output-esr",AssemblyPrimitive.Resistor,"output","reservoir",design.V("reservoirEsr"),.09,.055);
            b.Primitive("output-capacitor",AssemblyPrimitive.Capacitor,"reservoir","0",design.V("reservoirFarads"),.09,.025);
            switch(design.Topology)
            {
                case SwitchedPowerTopology.Buck:
                    Buck(b,design);
                    break;
                case SwitchedPowerTopology.Boost:
                    Boost(b,design);
                    break;
                case SwitchedPowerTopology.InvertingBuckBoost:
                    Inverting(b,design);
                    break;
                case SwitchedPowerTopology.FourSwitchBuckBoost:
                    FourSwitch(b,design);
                    break;
                case SwitchedPowerTopology.ChargePumpInverter:
                case SwitchedPowerTopology.ChargePumpDoubler:
                    ChargePump(b,design);
                    break;
                case SwitchedPowerTopology.CommonReturnFlyback:
                    Flyback(b,design);
                    break;
                default:
                    throw new ArgumentException("Known explicitly wired stage topology required.");
            }
            return b.Build(design.V("maximumStep"),design.Duration);
        }
        private static void Inductor(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d,string positive,string negative,double x,double y)
        {
            b.Node("inductor-series",0);
            b.Primitive("winding-dcr",AssemblyPrimitive.Resistor,positive,"inductor-series",d.V("inductorDcr")*.5,x-.025,y);
            b.Primitive("energy-inductor",AssemblyPrimitive.Inductor,"inductor-series",negative,d.V("inductance"),x,y,seriesOhms:d.V("inductorDcr")*.5);
        }
        private static void Buck(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("switch-node",0);
            Switch(b,d,"main-switch","input","switch-node","phase-a",-.055,.05);
            Rectifier(b,d,"freewheel","0","switch-node",-.045,.005);
            Inductor(b,d,"switch-node","output",.025,.05);
        }
        private static void Boost(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("switch-node",0);
            Inductor(b,d,"input","switch-node",-.055,.05);
            Switch(b,d,"main-switch","switch-node","0","phase-a",0,.005);
            Rectifier(b,d,"output-rectifier","switch-node","output",.045,.05);
        }
        private static void Inverting(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("switch-node",0);
            Switch(b,d,"main-switch","input","switch-node","phase-a",-.06,.05);
            Inductor(b,d,"switch-node","0",0,.01);
            Rectifier(b,d,"negative-rectifier","output","switch-node",.045,.05);
        }
        private static void FourSwitch(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("left-node",0).Node("right-node",0);
            Switch(b,d,"left-high","input","left-node","phase-a",-.065,.055);
            Switch(b,d,"left-low","left-node","0","phase-b",-.065,.005);
            Switch(b,d,"right-high","right-node","output","phase-b",.05,.055);
            Switch(b,d,"right-low","right-node","0","phase-a",.05,.005);
            Inductor(b,d,"left-node","right-node",0,.05);
            Rectifier(b,d,"left-recirculation","0","left-node",-.095,-.035);
            Rectifier(b,d,"right-recirculation","right-node","output",.085,-.035);
        }
        private static void ChargePump(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("flying-high",0).Node("flying-low",0).Node("flying-series",0);
            b.Primitive("flying-esr",AssemblyPrimitive.Resistor,"flying-high","flying-series",d.V("flyingEsr"),-.01,.055);
            b.Primitive("flying-capacitor",AssemblyPrimitive.Capacitor,"flying-series","flying-low",d.V("flyingFarads"),-.01,.025);
            Switch(b,d,"charge-top","input","flying-high","phase-a",-.065,.06);
            Switch(b,d,"charge-bottom","flying-low","0","phase-a",-.065,.005);
            if(d.Topology==SwitchedPowerTopology.ChargePumpInverter)
            {
                Switch(b,d,"transfer-top","flying-high","0","phase-b",.035,.06);
                Switch(b,d,"transfer-bottom","flying-low","output","phase-b",.035,.005);
            }
            else
            {
                Switch(b,d,"transfer-bottom","input","flying-low","phase-b",.035,.005);
                Switch(b,d,"transfer-top","flying-high","output","phase-b",.035,.06);
            }
        }
        private static void Flyback(AssemblyRecipeBuilder b,SwitchedPowerStageDesign d)
        {
            b.Node("switch-node",0).Node("secondary-hot",0).Node("clamp-node",d.V("inputVolts"));
            var core=TransformerPresets.Create("transformer.flyback.educational")
                .With("w1.turns",d.V("primaryTurns"),Evidence("actual primary turns"))
                .With("w2.turns",d.V("secondaryTurns"),Evidence("actual secondary turns"))
                .With("coreGap",d.V("coreGap"),Evidence("independent actual core gap"));
            b.Analog("energy-transformer",AssemblyAnalogConstruction.FromTransformer(core),-.025,.055,
                AssemblyRecipeBuilder.Links("W1D","input","W1E","switch-node","W2D","0","W2E","secondary-hot"));
            Switch(b,d,"main-switch","switch-node","0","phase-a",-.035,.005);
            Rectifier(b,d,"secondary-rectifier","secondary-hot","output",.045,.055);
            Rectifier(b,d,"clamp-rectifier","switch-node","clamp-node",-.07,-.03);
            b.Primitive("clamp-capacitor",AssemblyPrimitive.Capacitor,"clamp-node","input",d.V("reservoirFarads")*.1,-.01,-.04);
            b.Primitive("clamp-bleeder",AssemblyPrimitive.Resistor,"clamp-node","input",d.V("snubberOhms"),.03,-.04);
        }
        public static PhysicalAssemblyDocument TransferExample(GeneralIcFunction function)
        {
            if(!PowerTransferDefinition.IsTransfer(function)) throw new ArgumentException("Power transfer example function required.");
            var d=SwitchedPowerStageDesign.Educational(SwitchedPowerTopology.Buck);
            var b=new AssemblyRecipeBuilder("power-transfer."+function.ToString().ToLowerInvariant());
            b.Node("logic-supply",5).Node("input",8).Node("output",0).Node("phase-a",0);
            b.Source("logic-source","logic-supply",5,-.10,.04,1);
            b.Source("input-source","input",8,-.10,0,.2);
            b.Source("gate-source","phase-a",0,-.10,-.04,20,AssemblyRecipeBuilder.Pulse(0,4.5,20e-6,70e-6,1e-6));
            b.Primitive("load",AssemblyPrimitive.Resistor,"output","0",220,.07,0);
            if(function==GeneralIcFunction.FloatingPowerSwitch)
                Switch(b,d,"ic","input","output","phase-a",0,0);
            else Rectifier(b,d,"ic","input","output",0,0);
            return b.Build(1e-6,100e-6);
        }
    }
}
