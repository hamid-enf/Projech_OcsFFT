using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class MotorDriveRecipes
    {
        public static PhysicalAssemblyDocument Create(MotorDriveDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            return design.IsBridge?Bridge(design):Direct(design);
        }
        public static PhysicalAssemblyDocument Direct(MotorDriveDesign design)
        {
            if(design==null||design.IsBridge) throw new ArgumentException("Explicit direct-drive motor experiment required.");
            var b=new MotorGraphBuilder(design);
            double emf=design.Experiment==MotorDriveExperiment.SpringReturn?0:design.V("busVolts");
            b.Source("bus-source","bus",emf,AssemblyDrive.Constant(emf),"sourceOhms",-.12,.06);
            b.Node("bus-capacitor",emf);
            b.Passive("bus-esr",AssemblyPrimitive.Resistor,"bus","bus-capacitor","busEsr",-.06,.07);
            b.Passive("bus-reservoir",AssemblyPrimitive.Capacitor,"bus-capacitor","0","busFarads",-.06,.02);
            b.Motor("motor","bus","0",.04,.035);
            return b.Finish();
        }
        public static PhysicalAssemblyDocument Bridge(MotorDriveDesign d)
        {
            if(d==null||!d.IsBridge) throw new ArgumentException("Explicit actual four-path motor bridge experiment required.");
            var b=new MotorGraphBuilder(d);
            double logic=d.V("logicVolts"),high=logic*.9;
            b.Source("bus-source","bus",d.V("busVolts"),AssemblyDrive.Constant(d.V("busVolts")),"sourceOhms",-.19,.13);
            b.Source("logic-source","logic-supply",logic,AssemblyDrive.Constant(logic),"logicOhms",-.19,-.04);
            b.Node("bus-capacitor",d.V("busVolts"));
            b.Passive("bus-esr",AssemblyPrimitive.Resistor,"bus","bus-capacitor","busEsr",-.12,.13);
            b.Passive("bus-reservoir",AssemblyPrimitive.Capacitor,"bus-capacitor","0","busFarads",-.12,.095);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit finite gate direction and enable source programs; not a hidden motor command or arbitrary ideal switch dispatch");
            if(d.Experiment==MotorDriveExperiment.BridgeReversal)
            {
                double time=d.Duration*d.V("reverseFraction");
                b.Source("forward-source","forward",high,new AssemblyDrive(high,0,time,d.Duration,evidence),"logicOhms",-.19,.065);
                b.Source("reverse-source","reverse",0,new AssemblyDrive(0,high,time,d.Duration,evidence),"logicOhms",-.19,.025);
            }
            else
            {
                b.Source("forward-source","forward",high,AssemblyDrive.Constant(high),"logicOhms",-.19,.065);
                b.Source("reverse-source","reverse",0,AssemblyDrive.Constant(0),"logicOhms",-.19,.025);
            }
            var enable=d.Experiment==MotorDriveExperiment.BridgePwm?Pwm(d):new AssemblyDrive(0,high,d.Step*5,d.Duration,evidence);
            b.Source("enable-source","enable",enable.At(0),enable,"logicOhms",-.19,-.085);
            b.Node("gate-forward",0);
            b.Node("gate-reverse",0);
            b.Node("fault",0);
            b.Node("left",0);
            b.Node("right",0);
            b.Passive("gate-forward-pulldown",AssemblyPrimitive.Resistor,"gate-forward","0","gatePulldown",-.08,-.04);
            b.Passive("gate-reverse-pulldown",AssemblyPrimitive.Resistor,"gate-reverse","0","gatePulldown",-.04,-.04);
            if(d.V("gateFarads")>0)
            {
                b.Passive("gate-forward-load",AssemblyPrimitive.Capacitor,"gate-forward","0","gateFarads",-.08,-.08);
                b.Passive("gate-reverse-load",AssemblyPrimitive.Capacitor,"gate-reverse","0","gateFarads",-.04,-.08);
            }
            b.Resistor("fault-load","fault","0",10000,-.11,-.08,"Actual finite driver FAULT output load");
            b.Analog("gate-driver",Driver(d),-.11,.005,
                AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN","enable","IN1","forward","IN2","reverse","CS","0","OUT1","gate-forward","OUT2","gate-reverse","FAULT","fault"));
            b.Switch("upper-left","bus","left","gate-forward",.015,.10);
            b.Switch("lower-right","right","0","gate-forward",.13,-.03);
            b.Switch("upper-right","bus","right","gate-reverse",.13,.10);
            b.Switch("lower-left","left","0","gate-reverse",.015,-.03);
            b.Rectifier("recirculate-left-upper","left","bus",.015,.065);
            b.Rectifier("recirculate-left-lower","0","left",.015,.01);
            b.Rectifier("recirculate-right-upper","right","bus",.13,.065);
            b.Rectifier("recirculate-right-lower","0","right",.13,.01);
            b.Motor("motor","left","right",.075,.035);
            return b.Finish();
        }
        public static AssemblyDrive Pwm(MotorDriveDesign design)
        {
            if(design==null) throw new ArgumentNullException(nameof(design));
            double period=1/design.V("frequency"),high=design.V("logicVolts")*.9;
            var edges=new List<AssemblyDriveEdge>();
            for(int cycle=0;cycle<=Math.Ceiling(design.Duration/period);cycle++)
            {
                double on=(cycle+.05)*period,off=on+design.V("duty")*period;
                if(on>0&&on<design.Duration) edges.Add(new AssemblyDriveEdge(on,high));
                if(off>0&&off<design.Duration) edges.Add(new AssemblyDriveEdge(off,0));
            }
            edges.Add(new AssemblyDriveEdge(design.Duration,0));
            return new AssemblyDrive(new AssemblyDriveTimeline(0,edges.OrderBy(p=>p.Seconds),
                new Provenance(SourceKind.UserDefined,"Actual finite external PWM enable staircase with explicit on/off edges and final disable; not exact shaft speed/duty enforcement")));
        }
        public static AssemblyAnalogConstruction Driver(MotorDriveDesign d)
        {
            var original=GeneralIcModel.Educational(GeneralIcFunction.HBridgeDriver);
            var evidence=new Provenance(SourceKind.UserDefined,"Educational finite electrical H-bridge macro used ONLY as two diagonal gate signals; separate switches carry armature current; CS explicitly tied to return, no current sensing/limit claim");
            var values=original.Inputs.Export().Select(p=>p.Name switch {
                "maximumStep"=>d.Scalar("maximumStep",p.Name,p.Unit),
                "bridgeDeadSeconds"=>d.Scalar("driverDeadSeconds",p.Name,p.Unit),
                "delayRise"=>ParameterSpec.Exact(p.Name,p.Unit,1e-8,evidence),
                "delayFall"=>ParameterSpec.Exact(p.Name,p.Unit,1e-8,evidence),
                _=>p
            });
            var model=new GeneralIcModel(original.Id,original.Function,values);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,GeneralIcRecipes.Construction(original.Function).Package,generalIc:model);
        }
        public static AssemblyAnalogConstruction Transfer(MotorDriveDesign d,bool rectifier)
        {
            var original=GeneralIcModel.Educational(rectifier?GeneralIcFunction.PiecewisePowerRectifier:GeneralIcFunction.FloatingPowerSwitch);
            string Origin(string key) => key switch {
                "maximumStep"=>"maximumStep",
                "offOhms"=>"offOhms",
                "pinCapacitance"=>"powerPinFarads",
                "powerOnOhms"=>"switchOhms",
                "rectifierKneeVolts"=>"diodeKnee",
                "rectifierSlopeOhms"=>"diodeOhms",
                "powerTerminalVolts"=>"powerVoltageSupport",
                "maximumPinAmps"=>"powerCurrentSupport",
                "thermalCapacity"=>"powerThermalCapacity",
                "ambientConductance"=>"powerAmbientConductance",
                _=>null
            };
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit independent motor external finite power-transfer path assumptions, not a manufacturer MOSFET/diode or motor IC");
            var values=original.Inputs.Export().Select(p=>
            {
                string key=Origin(p.Name);
                if(key!=null) return d.Scalar(key,p.Name,p.Unit);
                double value=p.Name switch {
                    "idleAmps"=>0,
                    "inputOhms"=>1e12,
                    "delayRise"=>1e-8,
                    "delayFall"=>1e-8,
                    "switchAlpha"=>.002,
                    _=>p.Typ
                };
                return value==p.Typ?p:ParameterSpec.Exact(p.Name,p.Unit,value,evidence);
            });
            var model=new GeneralIcModel(original.Id,original.Function,values);
            var body=GeneralIcRecipes.Construction(original.Function).Package;
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.GeneralPurposeIc,body,generalIc:model);
        }
    }
    internal sealed class MotorGraphBuilder
    {
        private readonly MotorDriveDesign _d;
        private readonly List<AssemblyNode> _nodes=new List<AssemblyNode> {new AssemblyNode("0",0)};
        private readonly List<AssemblyComponent> _parts=new List<AssemblyComponent>();
        internal MotorGraphBuilder(MotorDriveDesign design) {_d=design;}
        internal void Node(string id,double initial=0) => _nodes.Add(new AssemblyNode(id,initial));
        internal void Source(string id,string node,double initial,AssemblyDrive drive,string resistance,double x,double y)
        {
            Node(node,initial);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit finite motor experiment source voltage support; not a commercial supply sink rating");
            _parts.Add(new AssemblyComponent(id,AssemblyPrimitive.VoltageDriver,ParameterSpec.Exact("value","V",100,evidence),_d.V(resistance),.012,.005,.005,null,null,drive,
                AssemblyDrive.Constant(_d.V("ambientKelvin")),new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",node,"N","0")));
        }
        internal void Passive(string id,AssemblyPrimitive kind,string p,string n,string key,double x,double y)
        {
            string unit=kind==AssemblyPrimitive.Resistor?"ohm":kind==AssemblyPrimitive.Capacitor?"F":throw new ArgumentException("Actual external motor R/C branch required.");
            var value=_d.Scalar(key,"value",unit);
            _parts.Add(new AssemblyComponent(id,kind,value,.1,.012,.005,.005,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(_d.V("ambientKelvin")),
                new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
        }
        internal void Resistor(string id,string p,string n,double ohms,double x,double y,string attribution)
        {
            var value=ParameterSpec.Exact("value","ohm",ohms,new Provenance(SourceKind.UserDefined,attribution));
            _parts.Add(new AssemblyComponent(id,AssemblyPrimitive.Resistor,value,.1,.012,.005,.005,null,null,AssemblyDrive.Constant(0),AssemblyDrive.Constant(_d.V("ambientKelvin")),
                new AssemblyPose(x,y,0,0),AssemblyRecipeBuilder.Links("P",p,"N",n)));
        }
        internal void Analog(string id,AssemblyAnalogConstruction construction,double x,double y,Dictionary<string,string> links,AssemblyDrive shaft=null)
        {
            _parts.Add(new AssemblyComponent(id,null,null,.1,.01,.01,.01,null,null,shaft??AssemblyDrive.Constant(0),AssemblyDrive.Constant(_d.V("ambientKelvin")),
                new AssemblyPose(x,y,0,0),links,analog:construction));
        }
        internal void Motor(string id,string p,string n,double x,double y)
        {
            AssemblyDrive torque=AssemblyDrive.Constant(0);
            if(_d.Experiment==MotorDriveExperiment.ExternalTorqueStep)
                torque=new AssemblyDrive(0,_d.V("shaftTorque"),_d.Duration*_d.V("torqueFraction"),_d.Duration,
                    new Provenance(SourceKind.UserDefined,"Actual prescribed external shaft-torque source, not a hidden resisting current or forced shaft motion"));
            Analog(id,_d.Motor.Analog(),x,y,AssemblyRecipeBuilder.Links("M+",p,"M-",n),torque);
        }
        internal void Switch(string id,string p,string n,string gate,double x,double y)
            => Analog(id,MotorDriveRecipes.Transfer(_d,false),x,y,AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","EN",gate,"P",p,"N",n));
        internal void Rectifier(string id,string a,string k,double x,double y)
            => Analog(id,MotorDriveRecipes.Transfer(_d,true),x,y,AssemblyRecipeBuilder.Links("VDD","logic-supply","VSS","0","A",a,"K",k));
        internal PhysicalAssemblyDocument Finish() => new PhysicalAssemblyDocument(_d.Inputs.Id,_d.Step,_d.Duration,_nodes,_parts);
    }
}
