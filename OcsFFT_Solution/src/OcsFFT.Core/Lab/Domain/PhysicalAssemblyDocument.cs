using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum AssemblyPrimitive { Resistor, Capacitor, Inductor, VoltageDriver }
    public sealed class AssemblyDrive
    {
        public AssemblyDriveTimeline Timeline { get; }
        public double Before { get; }
        public double During { get; }
        public double On { get; }
        public double Off { get; }
        public Provenance Evidence { get; }
        public double RampSeconds { get; }
        public AssemblyDrive(AssemblyDriveTimeline timeline):this(timeline?.Initial??throw new ArgumentNullException(nameof(timeline)),timeline.Initial,0,10,timeline.Evidence)
        {
            Timeline=timeline;
        }
        public AssemblyDrive(double before,double during,double on,double off,Provenance evidence,double rampSeconds=0)
        {
            if(!double.IsFinite(before)||!double.IsFinite(during)||Math.Abs(before)>10000||Math.Abs(during)>10000) throw new ArgumentException("Bounded explicit source/environment values required.");
            CoupledTimeGrid.RequirePulse(on,off);
            if(off>10||string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Attributed bounded drive required.");
            InstrumentedInputs.Range(rampSeconds,0,off-on,"Explicit linear edge ramp duration");
            if(rampSeconds>0&&rampSeconds<1e-10) throw new ArgumentException("Ramp below supported clock resolution.");
            RampSeconds=rampSeconds;
            Before=before;
            During=during;
            On=on;
            Off=off;
            Evidence=evidence;
        }
        public double At(double seconds)
        {
            InstrumentedInputs.Range(seconds,0,10,"Drive sampling time");
            if(Timeline!=null) return Timeline.At(seconds);
            if(RampSeconds==0) return seconds>=On&&seconds<Off?During:Before;
            double rise=Math.Clamp((seconds-On)/RampSeconds,0,1);
            double fall=Math.Clamp((seconds-Off)/RampSeconds,0,1);
            return Before+(During-Before)*(rise-fall);
        }
        public static AssemblyDrive Constant(double value) => new AssemblyDrive(value,value,0,10,new Provenance(SourceKind.UserDefined,"Explicit constant assembly environment/source"));
    }
    public sealed class AssemblyPose
    {
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double Degrees { get; }
        public AssemblyPose(double x,double y,double z,double degrees)
        {
            foreach(double value in new[] {x,y,z}) InstrumentedInputs.Range(value,-1,1,"Assembly placement in metres");
            InstrumentedInputs.Range(degrees,-360,360,"Assembly rotation in degrees");
            X=x;
            Y=y;
            Z=z;
            Degrees=degrees;
        }
        public IsolatedPackagePoint Apply(double x,double y,double z)
        {
            double a=Degrees*Math.PI/180;
            // Package points are bounded to .5 m; the board has its own wider pose domain.
            return new IsolatedPackagePoint(X+x*Math.Cos(a)-y*Math.Sin(a),Y+x*Math.Sin(a)+y*Math.Cos(a),Z+z);
        }
    }
    public sealed class AssemblyNode
    {
        public string Id { get; }
        public double InitialVolts { get; }
        public AssemblyNode(string id,double initialVolts)
        {
            PhysicalAssemblyDocument.Identifier(id,"node");
            InstrumentedInputs.Range(initialVolts,-1000,1000,"Explicit initial node potential");
            if(id=="0"&&initialVolts!=0) throw new ArgumentException("Reference node is exactly zero volts.");
            Id=id;
            InitialVolts=initialVolts;
        }
    }
    public sealed class AssemblyComponent
    {
        public string Id { get; }
        public AssemblyPrimitive? Primitive { get; }
        public ParameterSpec Value { get; }
        public double SeriesOhms { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public string BodyMaterial { get; }
        public string LeadMaterial { get; }
        public Provenance BodyEvidence { get; }
        public AssemblyAnalogConstruction Analog { get; }
        public AssemblyInfrastructure Infrastructure { get; }
        public InstrumentedExperiment Instrumented { get; }
        public CoupledFamilyExperiment Coupled { get; }
        public AssemblyDrive Drive { get; }
        public AssemblyDrive Environment { get; }
        public AssemblyPose Pose { get; }
        public IReadOnlyDictionary<string,string> Terminals { get; }
        public IReadOnlyList<string> PinIds { get; }
        public AssemblyComponent(string id,AssemblyPrimitive? primitive,ParameterSpec value,double seriesOhms,double length,double width,double height,
            InstrumentedExperiment instrumented,CoupledFamilyExperiment coupled,AssemblyDrive drive,AssemblyDrive environment,AssemblyPose pose,IEnumerable<KeyValuePair<string,string>> terminals,string bodyMaterial="Assumed generic insulating body",string leadMaterial="Assumed copper-alloy leads",Provenance bodyEvidence=null,AssemblyAnalogConstruction analog=null,AssemblyInfrastructure infrastructure=null)
        {
            PhysicalAssemblyDocument.Identifier(id,"component");
            int choices=(primitive.HasValue?1:0)+(instrumented!=null?1:0)+(coupled!=null?1:0)+(analog!=null?1:0)+(infrastructure!=null?1:0);
            if(choices!=1) throw new ArgumentException("Exactly one independent primitive, instrumented, coupled or analog construction required.");
            if(primitive.HasValue)
            {
                if(!Enum.IsDefined(primitive.Value)||value==null||!value.IsExact||string.IsNullOrWhiteSpace(value.Provenance?.Reference)) throw new ArgumentException("Attributed exact primitive law required.");
                string unit=primitive==AssemblyPrimitive.Resistor?"ohm":primitive==AssemblyPrimitive.Capacitor?"F":primitive==AssemblyPrimitive.Inductor?"H":"V";
                if(value.Unit!=unit||!double.IsFinite(value.Typ)||value.Typ<=0||value.Typ>1e12||value.FrequencyValidity!=null||value.Validity!=null&&!value.Validity.Contains(value.Typ)) throw new ArgumentException("Positive dimensional primitive value required; driver value is its declared voltage support.");
            }
            if(primitive.HasValue)
            {
                double lower=primitive==AssemblyPrimitive.Resistor?1e-6:primitive==AssemblyPrimitive.Capacitor?1e-15:primitive==AssemblyPrimitive.Inductor?1e-12:1e-6;
                double upper=primitive==AssemblyPrimitive.Resistor?1e12:primitive==AssemblyPrimitive.Capacitor?1:primitive==AssemblyPrimitive.Inductor?100:1000;
                InstrumentedInputs.Range(value.Typ,lower,upper,"Primitive constitutive support");
            }
            else if(value!=null) throw new ArgumentException("A package-backed device cannot inherit a primitive equivalent.");
            InstrumentedInputs.Range(seriesOhms,1e-6,1e9,"Explicit winding/driver series resistance");
            foreach(double size in new[] {length,width,height}) InstrumentedInputs.Range(size,.0001,.2,"Independent primitive body dimensions");
            var pins=primitive.HasValue?new[] {"P","N"}:instrumented!=null?instrumented.Package.Pins.Select(p=>p.Id).ToArray():coupled!=null?coupled.Package.Pins.Select(p=>p.Id).ToArray():infrastructure!=null?infrastructure.Pins.ToArray():analog.Package.Pins.Select(p=>p.Id).ToArray();
            var links=terminals?.ToArray()??throw new ArgumentNullException(nameof(terminals));
            if(links.Length!=pins.Length||links.Select(t=>t.Key).Distinct(StringComparer.Ordinal).Count()!=links.Length||pins.Any(pin=>!links.Any(t=>t.Key==pin))) throw new ArgumentException("Every physical terminal must be mapped exactly once to an explicit electrical node.");
            foreach(var link in links) PhysicalAssemblyDocument.Identifier(link.Value,"terminal node");
            if(instrumented?.Buck!=null&&links.Single(t=>t.Key=="EN").Value!=links.Single(t=>t.Key=="VIN").Value) throw new ArgumentException("This buck macro requires EN explicitly wired to VIN; inductive disabled operation is not modeled.");
            Id=id;
            Primitive=primitive;
            Value=value==null?null:ParameterSpec.Exact(value.Name,value.Unit,value.Typ,value.Provenance);
            if(value?.Validity!=null) Value.ValidWithin(value.Validity.Min,value.Validity.Max);
            SeriesOhms=seriesOhms;
            Length=length;
            Width=width;
            Height=height;
            if(string.IsNullOrWhiteSpace(bodyMaterial)||bodyMaterial.Length>300||string.IsNullOrWhiteSpace(leadMaterial)||leadMaterial.Length>300) throw new ArgumentException("Explicit bounded independent primitive body/lead descriptions required.");
            BodyMaterial=bodyMaterial;
            LeadMaterial=leadMaterial;
            BodyEvidence=bodyEvidence??new Provenance(SourceKind.UserDefined,"Independent assumed primitive body dimensions/materials entered in assembly; not inferred from electrical value or manufacturer CAD");
            if(string.IsNullOrWhiteSpace(BodyEvidence.Reference)) throw new ArgumentException("Independent physical evidence required.");
            Infrastructure=infrastructure;
            Analog=analog;
            Instrumented=instrumented;
            Coupled=coupled;
            Drive=drive??throw new ArgumentNullException(nameof(drive));
            if(primitive==AssemblyPrimitive.VoltageDriver)
            {
                double amplitude=drive.Timeline?.MaximumAbsoluteValue??Math.Max(Math.Abs(drive.Before),Math.Abs(drive.During));
                if(amplitude>Value.Typ) throw new ArgumentException("Prescribed source boundary exceeds retained declared voltage support.");
            }
            Environment=environment??throw new ArgumentNullException(nameof(environment));
            Pose=pose??throw new ArgumentNullException(nameof(pose));
            PinIds=Array.AsReadOnly(pins);
            Terminals=new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(links.ToDictionary(t=>t.Key,t=>t.Value,StringComparer.Ordinal));
        }
        public string Node(string pin) => Terminals.TryGetValue(pin,out var node)?node:throw new ArgumentException("Unknown physical terminal: "+Id+"."+pin);
        public string FamilyName => Primitive?.ToString()??Instrumented?.Family.ToString()??Coupled?.Family.ToString()??Analog?.Family.ToString()??(Infrastructure?.Branches.Any(b=>b.JunctionLaw!=null)==true?"Retained independent junction conduction":Infrastructure?.PhysicalLeads.Count>0?"Retained physical passive equivalent":"Derived physical bench infrastructure");
        public double Span => Primitive.HasValue?Math.Max(Length+.008,Math.Max(Width,Height)):Instrumented?.Package.MaximumSpan??Coupled?.Package.MaximumSpan??(Infrastructure!=null ? Infrastructure.PhysicalLeads.Count==0?.001:Math.Max(Math.Max(Length,Math.Max(Width,Height)),Infrastructure.PhysicalLeads.Max(l=>2*Math.Max(Math.Abs(l.X),Math.Max(Math.Abs(l.Y),Math.Abs(l.Z))))) : AssemblyAnalogGeometry.MaximumSpan(Analog));
        public IsolatedPackagePoint LocalEnd(string pin,double connectorDepth=0)
        {
            if(pin==null||!PinIds.Contains(pin,StringComparer.Ordinal))
                throw new ArgumentException("Unknown physical terminal: "+Id+"."+pin,nameof(pin));
            if(Infrastructure!=null)
            {
                var lead=Infrastructure.PhysicalLeads.SingleOrDefault(l=>l.Pin==pin);
                return lead==null?new IsolatedPackagePoint(0,0,0):new IsolatedPackagePoint(lead.X,lead.Y,lead.Z);
            }
            if(Primitive.HasValue) return new IsolatedPackagePoint(pin=="P"?-Length*.5-.004:Length*.5+.004,0,0);
            if(Analog!=null) return Analog.Package.Pins.Single(p=>p.Id==pin).End;
            if(Coupled!=null) return Coupled.Package.Pins.Single(p=>p.Id==pin).End;
            var terminal=Instrumented.Package.Pins.Single(p=>p.Id==pin);
            double offset=Instrumented.Connector!=null&&pin.EndsWith(".B",StringComparison.Ordinal)?Instrumented.Package.MovingClearance*(1-connectorDepth/Instrumented.Model["fullEngagement"]):0;
            return new IsolatedPackagePoint(terminal.EndX+offset,terminal.EndY,terminal.EndZ);
        }
    }
    public sealed class PhysicalAssemblyDocument
    {
        public string Id { get; }
        public double Step { get; }
        public double Duration { get; }
        public IReadOnlyList<AssemblyNode> Nodes { get; }
        public IReadOnlyList<AssemblyComponent> Components { get; }
        public PhysicalAssemblyDocument(string id,double step,double duration,IEnumerable<AssemblyNode> nodes,IEnumerable<AssemblyComponent> components)
        {
            Identifier(id,"assembly");
            CoupledTimeGrid.RequireRun(step,duration,16000);
            var n=nodes?.ToArray()??throw new ArgumentNullException(nameof(nodes));
            var c=components?.ToArray()??throw new ArgumentNullException(nameof(components));
            if(n.Length<2||n.Length>64||n.Any(v=>v==null)||n.Select(v=>v.Id).Distinct(StringComparer.Ordinal).Count()!=n.Length||!n.Any(v=>v.Id=="0")) throw new ArgumentException("Two to sixty-four unique explicit nodes including reference 0 required.");
            if(c.Length<1||c.Length>40||c.Any(v=>v==null)||c.Select(v=>v.Id).Distinct(StringComparer.Ordinal).Count()!=c.Length) throw new ArgumentException("One to forty uniquely identified independent components required.");
            var names=new HashSet<string>(n.Select(v=>v.Id),StringComparer.Ordinal);
            foreach(var part in c)
            {
                if(part.Terminals.Values.Any(node=>!names.Contains(node))) throw new ArgumentException("Terminal references an undeclared node: "+part.Id);
                if(part.Pose.X-part.Span<-.5||part.Pose.X+part.Span>.5||part.Pose.Y-part.Span<-.5||part.Pose.Y+part.Span>.5||Math.Abs(part.Pose.Z)+part.Span>.5) throw new ArgumentException("Placed assembly must fit inside the supported one-metre physical view domain.");
            }
            if(n.Any(node=>node.Id!="0"&&!c.Any(part=>part.Terminals.Values.Contains(node.Id)))) throw new ArgumentException("Unused declared nodes are refused, not silently shunted to reference.");
            if(c.Any(part=>part.Coupled?.Fuse!=null)&&c.Any(part=>part.Primitive==AssemblyPrimitive.Inductor||part.Instrumented?.Buck!=null||part.Coupled?.Relay!=null||part.Analog?.Transformer!=null||part.Analog?.Motor!=null||part.Analog?.Thermoelectric!=null||part.Analog?.MovingCoil!=null||part.Infrastructure?.Branches.Any(b=>b.Kind==InfrastructureBranchKind.Inductance)==true))
                throw new ArgumentException("Fuse assemblies conservatively refuse any inductive construction: no arc/inductive-clearing law is available, including unproven isolated subcircuits.");
            Id=id;
            Step=step;
            Duration=duration;
            Nodes=Array.AsReadOnly(n);
            Components=Array.AsReadOnly(c);
        }
        public static void Identifier(string id,string kind)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>80||id.Any(ch=>!char.IsAsciiLetterOrDigit(ch)&&ch!='_'&&ch!='-'&&ch!='.')) throw new ArgumentException("Bounded ASCII "+kind+" identity required.");
        }
    }
}
