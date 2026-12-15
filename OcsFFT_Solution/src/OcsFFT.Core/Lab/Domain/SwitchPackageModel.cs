using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum SwitchPackageStyle { PushButton, Toggle, Rocker, Slide, Rotary, MicroLever, DipBank, GlassReed, LimitLever }
    public enum SwitchBodyMaterial { Polymer, MetalPanel, GlassEnvelope }
    public readonly struct SwitchPoint
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public SwitchPoint(double x,double y,double z)
        {
            if(!double.IsFinite(x)||!double.IsFinite(y)||!double.IsFinite(z)) throw new ArgumentException("Finite physical switch point required.");
            X=x;
            Y=y;
            Z=z;
        }
        public double Distance(SwitchPoint other)
        {
            double x=X-other.X,y=Y-other.Y,z=Z-other.Z;
            double scale=Math.Max(Math.Abs(x),Math.Max(Math.Abs(y),Math.Abs(z)));
            if(!double.IsFinite(scale)) throw new ArgumentException("Physical point separation is not representable.");
            if(scale==0) return 0;
            x/=scale;
            y/=scale;
            z/=scale;
            double distance=scale*Math.Sqrt(x*x+y*y+z*z);
            if(!double.IsFinite(distance)) throw new ArgumentException("Physical point distance is not representable.");
            return distance;
        }
        public static SwitchPoint Interpolate(SwitchPoint a,SwitchPoint b,double fraction)
        {
            if(!double.IsFinite(fraction)||fraction<0||fraction>1) throw new ArgumentException("Interpolation fraction must be inside [0,1].");
            if(fraction==0) return a;
            if(fraction==1) return b;
            double Blend(double first,double last)
            {
                return Math.Sign(first)==Math.Sign(last)
                    ?first+(last-first)*fraction
                    :first*(1-fraction)+last*fraction;
            }
            return new SwitchPoint(Blend(a.X,b.X),Blend(a.Y,b.Y),Blend(a.Z,b.Z));
        }
    }
    public sealed class SwitchPackagePin
    {
        public string Id { get; }
        public SwitchPoint BodyAnchor { get; }
        public SwitchPoint TerminalEnd { get; }
        public double Diameter { get; }
        public SwitchPackagePin(string id,SwitchPoint bodyAnchor,SwitchPoint terminalEnd,double diameter)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Finite(diameter,"terminal diameter",1e-5,.02);
            if(bodyAnchor.Distance(terminalEnd)<diameter) throw new ArgumentException("Physical terminal needs a nonzero exposed length.");
            Id=id;
            BodyAnchor=bodyAnchor;
            TerminalEnd=terminalEnd;
            Diameter=diameter;
        }
    }
    public sealed class SwitchPackageModel
    {
        public string Id { get; }
        public SwitchPackageStyle Style { get; }
        public SwitchBodyMaterial BodyMaterial { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public double ActuatorLength { get; }
        public double ActuatorWidth { get; }
        public double ActuatorHeight { get; }
        public double ActuatorAngleRadians { get; }
        public IReadOnlyList<SwitchPackagePin> Pins { get; }
        public Provenance Provenance { get; }
        public SwitchPackageModel(string id,SwitchPackageStyle style,SwitchBodyMaterial bodyMaterial,double length,double width,double height,
            double actuatorLength,double actuatorWidth,double actuatorHeight,double actuatorAngleRadians,IEnumerable<SwitchPackagePin> pins,Provenance provenance)
        {
            SwitchModelRules.Id(id);
            SwitchModelRules.Enum(style);
            SwitchModelRules.Enum(bodyMaterial);
            SwitchModelRules.Finite(length,"body length",.0005,.5);
            SwitchModelRules.Finite(width,"body width",.0005,.5);
            SwitchModelRules.Finite(height,"body height",.0005,.5);
            SwitchModelRules.Finite(actuatorLength,"actuator length",.0001,.5);
            SwitchModelRules.Finite(actuatorWidth,"actuator width",.0001,.5);
            SwitchModelRules.Finite(actuatorHeight,"actuator height",.0001,.5);
            SwitchModelRules.Finite(actuatorAngleRadians,"angular travel",0,2*Math.PI);
            var pinList=InstrumentedInputs.Bounded(pins,136,nameof(pins)).ToList();
            if(pinList.Count<2||pinList.Count>136||pinList.Any(p=>p==null)||pinList.Select(p=>p.Id).Distinct().Count()!=pinList.Count)
                throw new ArgumentException("Package requires unique explicit terminal geometry.");
            foreach(var pin in pinList)
            {
                var p=pin.BodyAnchor;
                if(Math.Abs(p.X)>length*.5+pin.Diameter||Math.Abs(p.Y)>width*.5+pin.Diameter||Math.Abs(p.Z)>height*.5+pin.Diameter)
                    throw new ArgumentException("Terminal body anchor lies outside its independently retained package.");
            }
            for(int i=0;i<pinList.Count;i++)
                for(int j=i+1;j<pinList.Count;j++)
                    if(pinList[i].TerminalEnd.Distance(pinList[j].TerminalEnd)<(pinList[i].Diameter+pinList[j].Diameter)*.55)
                        throw new ArgumentException("Package terminal endpoints collide.");
            Id=id;
            Style=style;
            BodyMaterial=bodyMaterial;
            Length=length;
            Width=width;
            Height=height;
            ActuatorLength=actuatorLength;
            ActuatorWidth=actuatorWidth;
            ActuatorHeight=actuatorHeight;
            ActuatorAngleRadians=actuatorAngleRadians;
            Pins=pinList.AsReadOnly();
            Provenance=provenance??throw new ArgumentNullException(nameof(provenance));
        }
        public void RequireBinding(ContactSwitchModel model)
        {
            if(model==null) throw new ArgumentNullException(nameof(model));
            if(Pins.Count!=model.TerminalIds.Count||Pins.Any(p=>!model.TerminalIds.Contains(p.Id)))
                throw new ArgumentException("Physical/electrical terminal binding must be explicit and complete; no first-two-pin fallback.");
            if(model["travelMetres"].Typ>ActuatorHeight*.8&&Style==SwitchPackageStyle.PushButton)
                throw new ArgumentException("Push-button travel would consume the actuator; no display-only rescaling.");
            if(Style==SwitchPackageStyle.DipBank&&model.Action!=ContactSwitchAction.IndependentBank)
                throw new ArgumentException("DIP package requires independent retained pole actuators.");
            if(Style==SwitchPackageStyle.GlassReed&&model.Action!=ContactSwitchAction.MagneticHysteresis)
                throw new ArgumentException("Glass reed visualization requires explicit field actuation, not a hidden push button.");
        }
        public SwitchPackagePin Pin(string id)
        {
            return Pins.SingleOrDefault(p=>p.Id==id)??throw new ArgumentException("Unknown physical terminal.");
        }
    }
    public sealed class SwitchGeometrySnapshot
    {
        public SwitchPackageModel Package { get; }
        public SwitchActuationPlan Plan { get; }
        public double Seconds { get; }
        public IReadOnlyList<SwitchActuatorPose> Actuators { get; }
        public IReadOnlyList<SwitchContactPose> Contacts { get; }
        public SwitchGeometrySnapshot(SwitchPackageModel package,SwitchActuationPlan plan,double seconds,bool rightSided=false)
        {
            Package=package??throw new ArgumentNullException(nameof(package));
            Plan=plan??throw new ArgumentNullException(nameof(plan));
            package.RequireBinding(plan.Model);
            SwitchModelRules.Finite(seconds,"geometry time",0,1e6);
            Seconds=seconds;
            var actuators=new List<SwitchActuatorPose>();
            int count=package.Style==SwitchPackageStyle.DipBank?plan.Model.PoleCount:1;
            for(int i=0;i<count;i++)
            {
                double normalized=plan.PositionAt(i,seconds)/(plan.Model.PositionCount-1);
                double x=count==1?0:package.Length*((i+.5)/count-.5);
                double z=package.Height*.5+package.ActuatorHeight*.5;
                double angle=0,y=0;
                switch(package.Style)
                {
                    case SwitchPackageStyle.PushButton: z-=normalized*plan.Model["travelMetres"].Typ; break;
                    case SwitchPackageStyle.Slide: x+=(normalized-.5)*(package.Length-package.ActuatorLength)*.6; break;
                    case SwitchPackageStyle.DipBank: y=(normalized-.5)*package.Width*.35; break;
                    case SwitchPackageStyle.Toggle: case SwitchPackageStyle.Rocker: case SwitchPackageStyle.MicroLever: case SwitchPackageStyle.LimitLever:
                        angle=(normalized-.5)*package.ActuatorAngleRadians; break;
                    case SwitchPackageStyle.Rotary: angle=normalized*package.ActuatorAngleRadians; break;
                    case SwitchPackageStyle.GlassReed: z=0; break;
                    default: throw new ArgumentException("Unsupported actuator geometry.");
                }
                actuators.Add(new SwitchActuatorPose(i,new SwitchPoint(x,y,z),angle,normalized));
            }
            var contacts=new List<SwitchContactPose>();
            foreach(var route in plan.Model.Routes)
            {
                var common=package.Pin(route.CommonPin).BodyAnchor;
                var fixedContact=package.Pin(route.ThrowPin).BodyAnchor;
                bool closed=plan.ClosedAt(route.Id,seconds,rightSided);
                var raised=new SwitchPoint(fixedContact.X,fixedContact.Y,fixedContact.Z+package.Height*.22);
                contacts.Add(new SwitchContactPose(route.Id,common,fixedContact,closed?fixedContact:raised,closed));
            }
            Actuators=actuators.AsReadOnly();
            Contacts=contacts.AsReadOnly();
        }
    }
    public sealed class SwitchActuatorPose
    {
        public int Pole { get; }
        public SwitchPoint Centre { get; }
        public double AngleRadians { get; }
        public double NormalizedPosition { get; }
        public SwitchActuatorPose(int pole,SwitchPoint centre,double angle,double normalized)
        {
            if(pole<0||pole>7) throw new ArgumentException("Bounded actuator pole required.");
            SwitchModelRules.Finite(angle,"actuator pose angle",-2*Math.PI,2*Math.PI);
            SwitchModelRules.Finite(normalized,"normalized actuator pose",0,1);
            Pole=pole;
            Centre=centre;
            AngleRadians=angle;
            NormalizedPosition=normalized;
        }
    }
    public sealed class SwitchContactPose
    {
        public string RouteId { get; }
        public SwitchPoint Common { get; }
        public SwitchPoint FixedContact { get; }
        public SwitchPoint MovingContact { get; }
        public bool Closed { get; }
        public SwitchContactPose(string id,SwitchPoint common,SwitchPoint fixedContact,SwitchPoint movingContact,bool closed)
        {
            SwitchModelRules.Id(id);
            RouteId=id;
            Common=common;
            FixedContact=fixedContact;
            MovingContact=movingContact;
            Closed=closed;
        }
    }
}
