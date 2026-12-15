using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class SwitchEducationalAssembly
    {
        public ContactSwitchModel Electrical { get; }
        public SwitchPackageModel Physical { get; }
        public SwitchBouncePattern Bounce { get; }
        public SwitchEducationalAssembly(ContactSwitchModel electrical,SwitchPackageModel physical,SwitchBouncePattern bounce)
        {
            Electrical=electrical??throw new ArgumentNullException(nameof(electrical));
            Physical=physical??throw new ArgumentNullException(nameof(physical));
            Bounce=bounce??throw new ArgumentNullException(nameof(bounce));
            physical.RequireBinding(electrical);
        }
    }
    public static class SwitchEducationalFactory
    {
        public static SwitchEducationalAssembly Create(SwitchPackageStyle style,int poles=1,int positions=2,bool normallyClosed=false,
            ContactSwitchAction? actionOverride=null,ContactTransfer transfer=ContactTransfer.BreakBeforeMake)
        {
            SwitchModelRules.Enum(style);
            if(poles<1||poles>8||positions<2||positions>8) throw new ArgumentException("Educational assembly supports 1 .. 8 poles and 2 .. 8 positions.");
            var action=actionOverride??DefaultAction(style);
            if(style==SwitchPackageStyle.DipBank&&positions!=2) throw new ArgumentException("This educational DIP bank has two positions per independent pole.");
            var provenance=new Provenance(SourceKind.UserDefined,"Explicit editable educational switch assembly; no manufacturer ordering code, dimensional drawing, ratings or calibrated bounce/arc/wear law");
            var routes=new List<SwitchContactRoute>();
            bool singleThrow=style==SwitchPackageStyle.PushButton||style==SwitchPackageStyle.GlassReed||style==SwitchPackageStyle.DipBank;
            if(normallyClosed&&!singleThrow) throw new ArgumentException("NC checkbox applies only to a single-throw assembly; selector rest closures are explicit route positions.");
            if(singleThrow&&positions!=2) throw new ArgumentException("Single-throw educational body requires two actuator positions.");
            for(int pole=0;pole<poles;pole++)
            {
                if(singleThrow)
                    routes.Add(new SwitchContactRoute("p"+pole+".t0",pole,0,"c"+pole,"t"+pole+".0",new[] {normallyClosed?0:1}));
                else
                    for(int contact=0;contact<positions;contact++)
                        routes.Add(new SwitchContactRoute("p"+pole+".t"+contact,pole,contact,"c"+pole,"t"+pole+"."+contact,new[] {contact}));
            }
            double[] values={.05,1e8,.001,.001,.003,.002,.001,.004,1.5,-20,70,.003,.005,.002};
            var parameters=new Dictionary<string,ParameterSpec>(StringComparer.Ordinal);
            for(int i=0;i<ContactSwitchModel.Keys.Count;i++)
            {
                string key=ContactSwitchModel.Keys[i];
                parameters.Add(key,ParameterSpec.Exact(key,ContactSwitchModel.Unit(key),values[i],provenance));
            }
            var electrical=new ContactSwitchModel("educational."+style.ToString().ToLowerInvariant(),action,transfer,poles,positions,0,routes,parameters);
            double length=Math.Max(.012,.003*(electrical.TerminalIds.Count+1));
            double width=style==SwitchPackageStyle.GlassReed?.004:.012;
            double height=style==SwitchPackageStyle.GlassReed?.004:.008;
            var pins=new List<SwitchPackagePin>();
            for(int i=0;i<electrical.TerminalIds.Count;i++)
            {
                double x=length*((i+1.0)/(electrical.TerminalIds.Count+1)-.5);
                double y=i%2==0?-width*.32:width*.32;
                pins.Add(new SwitchPackagePin(electrical.TerminalIds[i],new SwitchPoint(x,y,-height*.5),new SwitchPoint(x,y,-height*.5-.006),.0006));
            }
            var material=style==SwitchPackageStyle.GlassReed?SwitchBodyMaterial.GlassEnvelope:SwitchBodyMaterial.Polymer;
            var physical=new SwitchPackageModel("educational.body."+style.ToString().ToLowerInvariant(),style,material,length,width,height,
                Math.Min(length*.4,.012),width*.45,.005,style==SwitchPackageStyle.Rotary?Math.PI*1.5:Math.PI*.35,pins,provenance);
            return new SwitchEducationalAssembly(electrical,physical,new SwitchBouncePattern(new[] {.1,.25,.45,.7}));
        }
        public static ContactSwitchAction DefaultAction(SwitchPackageStyle style)
        {
            SwitchModelRules.Enum(style);
            switch(style)
            {
                case SwitchPackageStyle.PushButton:
                case SwitchPackageStyle.MicroLever:
                case SwitchPackageStyle.LimitLever: return ContactSwitchAction.Momentary;
                case SwitchPackageStyle.DipBank: return ContactSwitchAction.IndependentBank;
                case SwitchPackageStyle.GlassReed: return ContactSwitchAction.MagneticHysteresis;
                default: return ContactSwitchAction.Maintained;
            }
        }
        public static IReadOnlyList<SwitchActuationCommand> ExampleCommands(ContactSwitchModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            var commands=new List<SwitchActuationCommand>();
            switch(model.Action)
            {
                case ContactSwitchAction.Momentary:
                case ContactSwitchAction.PushLatch:
                    commands.Add(new SwitchActuationCommand("press",.02,SwitchCommandKind.Press));
                    commands.Add(new SwitchActuationCommand("release",.08,SwitchCommandKind.Release));
                    commands.Add(new SwitchActuationCommand("press-again",.12,SwitchCommandKind.Press));
                    commands.Add(new SwitchActuationCommand("release-again",.18,SwitchCommandKind.Release));
                    break;
                case ContactSwitchAction.EmergencyLatch:
                    commands.Add(new SwitchActuationCommand("stop",.02,SwitchCommandKind.Press));
                    commands.Add(new SwitchActuationCommand("release",.08,SwitchCommandKind.Release));
                    commands.Add(new SwitchActuationCommand("reset",.12,SwitchCommandKind.Reset));
                    break;
                case ContactSwitchAction.MagneticHysteresis:
                    commands.Add(new SwitchActuationCommand("field-on",.02,SwitchCommandKind.MagneticField,fieldTesla:Math.Min(10,model["fieldOperateTesla"].Typ*1.1)));
                    commands.Add(new SwitchActuationCommand("hold-field",.08,SwitchCommandKind.MagneticField,fieldTesla:(model["fieldOperateTesla"].Typ+model["fieldReleaseTesla"].Typ)*.5));
                    commands.Add(new SwitchActuationCommand("field-off",.12,SwitchCommandKind.MagneticField,fieldTesla:0));
                    break;
                case ContactSwitchAction.IndependentBank:
                    for(int pole=0;pole<model.PoleCount;pole++)
                        commands.Add(new SwitchActuationCommand("bank-on-"+pole,.02+pole*.02,SwitchCommandKind.Select,1,pole));
                    break;
                case ContactSwitchAction.Maintained:
                    for(int position=1;position<model.PositionCount;position++)
                        commands.Add(new SwitchActuationCommand("select-"+position,.02*position,SwitchCommandKind.Select,position));
                    commands.Add(new SwitchActuationCommand("select-rest",.02*(model.PositionCount+1),SwitchCommandKind.Select,model.RestPosition));
                    break;
                default: throw new ArgumentException("Unknown educational action.");
            }
            double settling=Math.Max(model["motionSeconds"].Typ,
                Math.Max(model["operateDelay"].Typ,model["releaseDelay"].Typ)
                +model["transferSeconds"].Typ+model["bounceSeconds"].Typ);
            for(int i=1;i<commands.Count;i++)
            {
                var c=commands[i];
                double earliest=commands[i-1].Seconds+settling+.001;
                if(c.Seconds<earliest)
                    commands[i]=new SwitchActuationCommand(c.Id,earliest,c.Kind,c.Position,c.Pole,c.FieldTesla);
            }
            return commands.AsReadOnly();
        }
    }
}
