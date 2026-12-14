using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class RelayContactGeometry
    {
        public double RestX { get; }
        public double LeafAnchorX { get; }
        public double NoY { get; }
        public double NcY { get; }
        public double Z { get; }
        public double PadRadius { get; }
        public double PadThickness { get; }
        public double LeafRadius { get; }
        public string Material { get; }
        public Provenance Evidence { get; }
        public RelayContactGeometry(double restX,double anchorX,double noY,double ncY,double z,double radius,double thickness,double leafRadius,string material,Provenance evidence)
        {
            foreach(double value in new[] {restX,anchorX,noY,ncY,z}) Range(value,-.2,.2,"Independent relay contact coordinate");
            Range(radius,1e-6,.01,"Independent contact pad radius");
            Range(thickness,1e-6,.01,"Independent contact pad thickness");
            Range(leafRadius,1e-6,.005,"Independent contact leaf radius");
            if(string.IsNullOrWhiteSpace(material)||material.Length>300||string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Independent attributed contact/leaf material required.");
            if(!Enum.IsDefined(evidence.Source)||evidence.Reference.Length>3000||evidence.PageOrFigure.Length>500||evidence.Revision.Length>500||evidence.UncertaintyPct.HasValue&&(!double.IsFinite(evidence.UncertaintyPct.Value)||evidence.UncertaintyPct.Value<0))
                throw new ArgumentException("Bounded original contact geometry evidence and finite nonnegative uncertainty required when present.");
            if(Math.Abs(noY-ncY)<2*radius) throw new ArgumentException("Distinct physical contact leaves must not overlap.");
            RestX=restX;
            LeafAnchorX=anchorX;
            NoY=noY;
            NcY=ncY;
            Z=z;
            PadRadius=radius;
            PadThickness=thickness;
            LeafRadius=leafRadius;
            Material=material;
            Evidence=evidence;
        }
        public void RequireFits(IsolatedFamilyPackage package,RelayConstruction relay)
        {
            double travel=relay.Value("travel");
            double furthest=RestX+travel+PadThickness;
            double leafExtent=Math.Max(Math.Abs(LeafAnchorX),Math.Abs(LeafAnchorX+travel))+LeafRadius;
            double verticalExtent=Math.Max(Math.Abs(Z)+PadRadius,Math.Max(Math.Abs(Z-package.Height*.08),Math.Abs(Z+package.Height*.04))+LeafRadius);
            if(Math.Max(Math.Abs(RestX-PadThickness),Math.Abs(furthest))>package.Length*.5||leafExtent>package.Length*.5
                ||Math.Max(Math.Abs(NoY),Math.Abs(NcY))+Math.Max(PadRadius,LeafRadius)>package.Width*.5||verticalExtent>package.Height*.5)
                throw new ArgumentException("Independent relay contact geometry and full physical armature travel must fit the retained package.");
        }
    }
    public sealed class RelayPressureContact
    {
        public bool NormallyOpen { get; }
        public double Compression { get; }
        public double CompressionRate { get; }
        public double ElasticNormalForce { get; }
        public double NormalForce { get; }
        public double ElasticEnergy { get; }
        public double DampingWatts { get; }
        public double Conductance { get; }
        public double Temperature { get; }
        public bool Touching => Compression>0;
        internal RelayPressureContact(RelayContactPhysics model,RelayConstruction relay,bool normallyOpen,double position,double velocity,double kelvin)
        {
            NormallyOpen=normallyOpen;
            string prefix=normallyOpen?"no":"nc";
            double direction=normallyOpen?1:-1;
            double touch=model.Value(prefix+"TouchFraction")*relay.Value("travel");
            Compression=Math.Max(0,direction*(position-touch));
            CompressionRate=Compression>0?direction*velocity:0;
            double stiffness=model.Value(prefix+"Stiffness");
            ElasticNormalForce=stiffness*Compression;
            NormalForce=Compression>0?Math.Max(0,ElasticNormalForce+model.Value(prefix+"Damping")*CompressionRate):0;
            ElasticEnergy=.5*stiffness*Compression*Compression;
            DampingWatts=(NormalForce-ElasticNormalForce)*CompressionRate;
            Conductance=model.PressureConductance(normallyOpen,NormalForce,kelvin);
            Temperature=kelvin;
        }
    }
    public sealed class RelayContactPhysics
    {
        public const string Law="relay-pressure-contact-three-node-thermal-passive-split-v1";
        public const string CoilTemperature="relay-coil-frame-temperature";
        public const string NoTemperature="relay-no-contact-temperature";
        public const string NcTemperature="relay-nc-contact-temperature";
        public string Id { get; }
        public InstrumentedInputs Inputs { get; }
        public RelayContactGeometry Geometry { get; }
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("noTouchFraction","1",.01,.999,.85,"Actual NO contact touch coordinate as a fraction of retained armature travel"),
            Rule("ncTouchFraction","1",.001,.98,.08,"Actual NC contact release coordinate as a fraction of retained armature travel"),
            Rule("noStiffness","N/m",.01,1e8,2000,"Independent normally-open contact spring stiffness"),
            Rule("ncStiffness","N/m",.01,1e8,150,"Independent normally-closed contact spring stiffness"),
            Rule("noDamping","N.s/m",0,1e4,.03,"Unilateral NO compression-rate damping; never a tensile contact force"),
            Rule("ncDamping","N.s/m",0,1e4,.01,"Unilateral NC compression-rate damping"),
            Rule("noFilmOhms","ohm",1e-6,1e5,.02,"Independent NO finite film resistance at reference temperature"),
            Rule("ncFilmOhms","ohm",1e-6,1e5,.025,"Independent NC finite film resistance at reference temperature"),
            Rule("noConstrictionOhms","ohm",1e-6,1e5,.04,"Independent NO constriction resistance at the explicitly retained reference normal force"),
            Rule("ncConstrictionOhms","ohm",1e-6,1e5,.05,"Independent NC constriction resistance at reference normal force"),
            Rule("referenceForce","N",1e-9,1e4,.01,"Reference compressive force for the square-root constriction law"),
            Rule("contactAlpha","1/K",0,.01,.003,"Independent contact resistance temperature coefficient"),
            Rule("referenceKelvin","K",1,2000,298.15,"Contact film/constriction reference temperature, independent of original coil reference"),
            Rule("minimumKelvin","K",1,1999,200,"Retained coil/frame/contact thermal lower support"),
            Rule("maximumKelvin","K",2,2000,500,"Retained thermal upper support, not a damage or manufacturer rating"),
            Rule("initialTravelFraction","1",0,1,0,"Explicit initial armature coordinate; not an inferred DC mechanical equilibrium"),
            Rule("initialVelocity","m/s",-100,100,0,"Explicit initial armature displacement-rate state"),
            Rule("initialTesla","T",-5,5,0,"Explicit initial linear-core flux density, bounded again by original core/current support"),
            Rule("initialCoilKelvin","K",1,2000,298.15,"Explicit initial solved coil/frame thermal state; original imposed coilCelsius is not used by this extension"),
            Rule("initialNoKelvin","K",1,2000,298.15,"Explicit initial normally-open contact temperature"),
            Rule("initialNcKelvin","K",1,2000,298.15,"Explicit initial normally-closed contact temperature"),
            Rule("coilThermalCapacity","J/K",1e-9,1e6,.08,"Independent effective coil/frame thermal capacity; not inferred from package volume"),
            Rule("noThermalCapacity","J/K",1e-9,1e6,.004,"Independent NO contact thermal capacity"),
            Rule("ncThermalCapacity","J/K",1e-9,1e6,.004,"Independent NC contact thermal capacity"),
            Rule("coilAmbientConductance","W/K",1e-9,1e5,.012,"Coil/frame heat conductance to actual prescribed ambient"),
            Rule("noAmbientConductance","W/K",1e-9,1e5,.001,"NO contact heat conductance to actual ambient"),
            Rule("ncAmbientConductance","W/K",1e-9,1e5,.001,"NC contact heat conductance to actual ambient"),
            Rule("coilNoConductance","W/K",0,1e5,.002,"Reciprocal coil/frame-to-NO thermal link"),
            Rule("coilNcConductance","W/K",0,1e5,.002,"Reciprocal coil/frame-to-NC thermal link"),
            Rule("noNcConductance","W/K",0,1e5,.0005,"Reciprocal NO-to-NC thermal link"),
            Rule("maximumNormalForce","N",1e-9,1e5,10,"Explicit compression-force refusal boundary; not welding or contact switching rating"),
            Rule("maximumStep","s",1e-10,.01,2e-6,"Owner-declared maximum integration interval for this compliant contact model, not an accuracy certificate")
        });
        public RelayContactPhysics(string id,IEnumerable<ParameterSpec> coefficients,RelayContactGeometry geometry)
        {
            PhysicalAssemblyDocument.Identifier(id,"relay contact physics");
            Inputs=new InstrumentedInputs(id,Rules,coefficients);
            foreach(var p in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(p);
                if(p.Provenance.Reference.Length>3000||p.Provenance.PageOrFigure.Length>500||p.Provenance.Revision.Length>500) throw new ArgumentException("Bounded original independently attributed relay coefficient evidence required.");
            }
            Geometry=geometry??throw new ArgumentNullException(nameof(geometry));
            Id=id;
            if(Value("ncTouchFraction")>=Value("noTouchFraction")) throw new ArgumentException("This explicit SPDT contact geometry requires a finite break-before-make travel interval.");
            if(Value("minimumKelvin")>=Value("maximumKelvin")) throw new ArgumentException("Ordered relay thermal support required.");
            foreach(string key in new[] {"referenceKelvin","initialCoilKelvin","initialNoKelvin","initialNcKelvin"}) RequireKelvin(Value(key));
            if(1+Value("contactAlpha")*(Value("minimumKelvin")-Value("referenceKelvin"))<=0) throw new ArgumentException("Contact thermal law must stay strictly resistive over its entire retained domain.");
        }
        public double Value(string key) => Inputs[key];
        public void RequireKelvin(double kelvin) => Range(kelvin,Value("minimumKelvin"),Value("maximumKelvin"),"Actual retained relay temperature/ambient support");
        public void RequireRelay(RelayConstruction relay,IsolatedFamilyPackage package)
        {
            if(relay==null||package?.Family!=CoupledDeviceFamily.Relay) throw new ArgumentException("Pressure-contact physics belongs only to an actual electromechanical relay.");
            Geometry.RequireFits(package,relay);
            CoilOhms(relay,Value("minimumKelvin"));
            CoilOhms(relay,Value("maximumKelvin"));
            if(Math.Abs(Value("initialTesla"))>relay.Value("maximumTesla")||Math.Abs(relay.Current(InitialLinkage(relay),InitialPosition(relay)))>relay.Value("maximumCoilAmps")) throw new ArgumentException("Explicit relay initial field/current exceeds original retained support.");
            var no=Contact(relay,true,InitialPosition(relay),Value("initialVelocity"),Value("initialNoKelvin"));
            var nc=Contact(relay,false,InitialPosition(relay),Value("initialVelocity"),Value("initialNcKelvin"));
            if(Math.Max(no.NormalForce,nc.NormalForce)>Value("maximumNormalForce")) throw new ArgumentException("Explicit relay initial contact compression/rate exceeds retained normal-force support.");
        }
        public double InitialPosition(RelayConstruction relay) => Value("initialTravelFraction")*relay.Value("travel");
        public double InitialLinkage(RelayConstruction relay) => Value("initialTesla")*relay.Value("turns")*relay.Value("coreArea");
        public double CoilOhms(RelayConstruction relay,double kelvin)
        {
            double resistance=relay.Value("coilResistance")*(1+relay.Value("copperAlpha")*(kelvin-273.15-relay.Value("referenceCelsius")));
            if(!double.IsFinite(resistance)||resistance<=0) throw new ArgumentException("Original coil Rref/TCR must remain positive throughout the solved relay thermal domain.");
            return resistance;
        }
        public double PressureConductance(bool normallyOpen,double normalForce,double kelvin)
        {
            if(!double.IsFinite(normalForce)||normalForce<0) throw new ArgumentException("Finite nonnegative actual contact normal force required.");
            string prefix=normallyOpen?"no":"nc";
            double factor=1+Value("contactAlpha")*(kelvin-Value("referenceKelvin"));
            if(factor<=0||!double.IsFinite(factor)) throw new ArgumentException("Positive finite retained contact resistance temperature factor required.");
            double root=Math.Sqrt(normalForce);
            return root/(factor*(Value(prefix+"FilmOhms")*root+Value(prefix+"ConstrictionOhms")*Math.Sqrt(Value("referenceForce"))));
        }
        public RelayPressureContact Contact(RelayConstruction relay,bool normallyOpen,double position,double velocity,double kelvin)
            => new RelayPressureContact(this,relay,normallyOpen,position,velocity,kelvin);
        public RelayContactPhysics With(string key,double value,Provenance evidence)
        {
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent pressure-contact coefficient required.");
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("Changed relay contact input requires explicit new UserDefined attribution.");
            return new RelayContactPhysics(Id,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p),Geometry);
        }
        public static RelayContactPhysics Educational(IsolatedFamilyPackage package)
        {
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational compliant relay contacts and three-node thermal construction; no manufacturer bounce, force, temperature, switching or lifetime qualification");
            var geometry=new RelayContactGeometry(0,-package.Length*.20,package.Width*.22,-package.Width*.22,package.Height*.12,Math.Min(package.Width,package.Height)*.04,.00004,.00004,"Assumed plated metal pads and compliant copper-alloy leaves; illustrative internal layout",evidence);
            return new RelayContactPhysics("relay.pressure-contact.educational",Rules.Select(r=>ParameterSpec.Exact(r.Key,r.Unit,r.EducationalValue,evidence)),geometry);
        }
        public string Describe()
        {
            return "Independent pressure-dependent SPDT contact construction: two unilateral compliant contact springs react on the actual armature; contact conduction follows positive compressive force and retained film/constriction/TCR, NOT a logical operated flag. Actual coil/frame, NO and NC temperatures solve reciprocal heat exchange and feed coil/contact resistance. No prescribed bounce pulse train is inserted; resolved rebound follows retained armature inertia, contact compliance and damping. The magnetic-force partition uses prior linkage for passive first-order work splitting, while actual coil current uses present linkage and position; step refinement is required to assess that discretization. Velocity is the accepted backward-Euler displacement rate, including projected hard-stop intervals, not an impact-resolved instantaneous speed. No independent leaf mass, arc, welding, wear, damage, nonlinear core saturation, manufacturer calibration or safety rating is fabricated.";
        }
    }
}
