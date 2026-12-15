using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Semiconductors;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum AssemblyAnalogFamily
    {
        Npn,
        Pnp,
        NMos,
        PMos,
        Igbt,
        ContactSwitch,
        Transformer,
        ManualPotentiometer,
        IncandescentLamp,
        OperationalAmplifier,
        DigitalPotentiometer,
        ThreeStageInstrumentationAmplifier,
        LinearPassRegulator,
        GeneralPurposeIc,
        BrushMotor,
        AutonomousChargePump,
        DifferentialTransceiver,
        OpticalCoupler,
        AnalogMultiplexer,
        TrackAndHold,
        WeightedResistorDac,
        ThermoelectricModule,
        MovingCoilTransducer,
        AvalancheShuntReference,
        PhotovoltaicJunction,
        ElectrochemicalCell,
        PiezoelectricTransducer,
        ElectrostaticTransducer
    }
    public sealed class AssemblyAnalogPin
    {
        public string Id { get; }
        public IsolatedPackagePoint Anchor { get; }
        public IsolatedPackagePoint End { get; }
        public double Radius { get; }
        public AssemblyAnalogPin(string id,IsolatedPackagePoint anchor,IsolatedPackagePoint end,double radius)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>80||id.Any(char.IsWhiteSpace)) throw new ArgumentException("Explicit bounded physical terminal name required.");
            InstrumentedInputs.Range(radius,.00001,.005,"Physical terminal radius");
            if(Math.Abs(anchor.X-end.X)+Math.Abs(anchor.Y-end.Y)+Math.Abs(anchor.Z-end.Z)<radius)
                throw new ArgumentException("Analog package needs an exposed terminal segment.");
            Id=id;
            Anchor=anchor;
            End=end;
            Radius=radius;
        }
    }
    public sealed class AssemblyAnalogEnvelope
    {
        public string Id { get; }
        public string BodyMaterial { get; }
        public string LeadMaterial { get; }
        public double Length { get; }
        public double Width { get; }
        public double Height { get; }
        public IReadOnlyList<AssemblyAnalogPin> Pins { get; }
        public Provenance Evidence { get; }
        public double Span { get; }
        public AssemblyAnalogEnvelope(string id,double length,double width,double height,string body,string lead,Provenance evidence,IEnumerable<AssemblyAnalogPin> pins)
        {
            PhysicalAssemblyDocument.Identifier(id,"independent analog package");
            foreach(double size in new[] {length,width,height}) InstrumentedInputs.Range(size,.0001,.3,"Independent physical envelope");
            if(string.IsNullOrWhiteSpace(body)||body.Length>300||string.IsNullOrWhiteSpace(lead)||lead.Length>300||string.IsNullOrWhiteSpace(evidence?.Reference))
                throw new ArgumentException("Independent attributed package materials required.");
            var inventory=InstrumentedInputs.Bounded(pins,32,nameof(pins));
            if(inventory.Length<2||inventory.Length>32||inventory.Any(p=>p==null)||inventory.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=inventory.Length)
                throw new ArgumentException("Distinct complete bounded analog physical pin inventory required.");
            Id=id;
            Length=length;
            Width=width;
            Height=height;
            BodyMaterial=body;
            LeadMaterial=lead;
            Evidence=evidence;
            Pins=Array.AsReadOnly(inventory);
            Span=Math.Max(length,Math.Max(width,height));
            foreach(var pin in inventory)
                Span=Math.Max(Span,2*Math.Max(Math.Abs(pin.End.X),Math.Max(Math.Abs(pin.End.Y),Math.Abs(pin.End.Z))));
        }
        public void RequirePins(IEnumerable<string> names)
        {
            var expected=InstrumentedInputs.Bounded(names,32,nameof(names));
            if(expected.Length!=Pins.Count||expected.Distinct(StringComparer.Ordinal).Count()!=expected.Length||expected.Any(n=>!Pins.Any(p=>p.Id==n)))
                throw new ArgumentException("Electrical terminal inventory differs from the independent physical package.");
        }
        public static AssemblyAnalogEnvelope Inline(string id,double length,double width,double height,IEnumerable<string> names,Provenance evidence)
        {
            foreach(double size in new[] {length,width,height}) InstrumentedInputs.Range(size,.0001,.3,"Independent physical envelope");
            var list=InstrumentedInputs.Bounded(names,32,nameof(names));
            if(list.Length<2||list.Any(string.IsNullOrWhiteSpace)||list.Distinct(StringComparer.Ordinal).Count()!=list.Length)
                throw new ArgumentException("Inline envelope needs 2..32 distinct explicit terminal names.");
            var pins=new List<AssemblyAnalogPin>();
            for(int i=0;i<list.Length;i++)
            {
                double x=length*((i+1.0)/(list.Length+1)-.5);
                pins.Add(new AssemblyAnalogPin(list[i],new IsolatedPackagePoint(x,0,-height*.5),new IsolatedPackagePoint(x,0,-height*.5-.006),.0003));
            }
            return new AssemblyAnalogEnvelope(id,length,width,height,"Assumed molded insulating body","Assumed copper-alloy leads",evidence,pins);
        }
    }
    public sealed class AssemblyAnalogConstruction
    {
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcModel GeneralIc { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassIcModel LinearPass { get; }
        public DigitalPotentiometerSpecification DigitalPot { get; }
        public ThreeStageInstrumentationModel Instrumentation { get; }
        public AssemblyAnalogFamily Family { get; }
        public DeviceExperiment Semiconductor { get; }
        public SwitchExperimentDocument Switch { get; }
        public TransformerConstruction Transformer { get; }
        public PotentiometerModel Potentiometer { get; }
        public PotentiometerPackage PotentiometerBody { get; }
        public IncandescentLampModel Lamp { get; }
        public LampPackage LampBody { get; }
        public OperationalAmplifierModel Amplifier { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrostaticModel Electrostatic { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.PiezoelectricModel Piezoelectric { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrochemicalCellModel ElectrochemicalCell { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.PhotovoltaicModel Photovoltaic { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.ShuntReferenceModel ShuntReference { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.MovingCoilModel MovingCoil { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.ThermoelectricModel Thermoelectric { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.WeightedDacModel WeightedDac { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.TrackHoldModel TrackHold { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.AnalogMultiplexerModel Multiplexer { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.OpticalCouplerModel OpticalCoupler { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.DifferentialLinkModel DifferentialLink { get; }
        public Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel ChargePump { get; }
        public BrushMotorConstruction Motor { get; }
        public AssemblyAnalogEnvelope Package { get; }
        public AssemblyAnalogConstruction(AssemblyAnalogFamily family,AssemblyAnalogEnvelope package,DeviceExperiment semiconductor=null,
            SwitchExperimentDocument contactSwitch=null,TransformerConstruction transformer=null,PotentiometerModel potentiometer=null,
            PotentiometerPackage potentiometerBody=null,IncandescentLampModel lamp=null,LampPackage lampBody=null,OperationalAmplifierModel amplifier=null,DigitalPotentiometerSpecification digitalPot=null,ThreeStageInstrumentationModel instrumentation=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassIcModel linearPass=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcModel generalIc=null,BrushMotorConstruction motor=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel chargePump=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.DifferentialLinkModel differentialLink=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.OpticalCouplerModel opticalCoupler=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.AnalogMultiplexerModel multiplexer=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.TrackHoldModel trackHold=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.WeightedDacModel weightedDac=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ThermoelectricModel thermoelectric=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.MovingCoilModel movingCoil=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ShuntReferenceModel shuntReference=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.PhotovoltaicModel photovoltaic=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrochemicalCellModel electrochemicalCell=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.PiezoelectricModel piezoelectric=null,Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrostaticModel electrostatic=null)
        {
            if(!Enum.IsDefined(family)) throw new ArgumentException("Unknown analog assembly family.");
            int count=(semiconductor!=null?1:0)+(contactSwitch!=null?1:0)+(transformer!=null?1:0)+(potentiometer!=null?1:0)+(lamp!=null?1:0)+(amplifier!=null?1:0)+(digitalPot!=null?1:0)+(instrumentation!=null?1:0)+(linearPass!=null?1:0)+(generalIc!=null?1:0)+(motor!=null?1:0)+(chargePump!=null?1:0)+(differentialLink!=null?1:0)+(opticalCoupler!=null?1:0)+(multiplexer!=null?1:0)+(trackHold!=null?1:0)+(weightedDac!=null?1:0)+(thermoelectric!=null?1:0)+(movingCoil!=null?1:0)+(shuntReference!=null?1:0)+(photovoltaic!=null?1:0)+(electrochemicalCell!=null?1:0)+(piezoelectric!=null?1:0)+(electrostatic!=null?1:0);
            if(count!=1) throw new ArgumentException("Exactly one retained analog constitutive construction required.");
            Electrostatic=electrostatic;
            Piezoelectric=piezoelectric;
            ElectrochemicalCell=electrochemicalCell;
            Photovoltaic=photovoltaic;
            ShuntReference=shuntReference;
            MovingCoil=movingCoil;
            Thermoelectric=thermoelectric;
            WeightedDac=weightedDac;
            TrackHold=trackHold;
            Multiplexer=multiplexer;
            OpticalCoupler=opticalCoupler;
            DifferentialLink=differentialLink;
            ChargePump=chargePump;
            Motor=motor;
            GeneralIc=generalIc;
            LinearPass=linearPass;
            DigitalPot=digitalPot;
            Instrumentation=instrumentation;
            Family=family;
            Package=package??throw new ArgumentNullException(nameof(package));
            Semiconductor=semiconductor;
            Switch=contactSwitch;
            Transformer=transformer;
            Potentiometer=potentiometer;
            PotentiometerBody=potentiometerBody;
            Lamp=lamp;
            LampBody=lampBody;
            Amplifier=amplifier;
            if(electrostatic!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ElectrostaticTransducer);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrostaticModel.Pins);
                double plateThickness=Math.Min(package.Height*.06,electrostatic.V("restGap")*.12);
                if(package.Height<electrostatic.V("restGap")+2*electrostatic.V("maximumPosition")+2*plateThickness)
                    throw new ArgumentException("Independent electrostatic frame height must accommodate the actual rest gap, supported travel and explanatory plate thickness; electrical capacitance is not derived from this envelope.");
            }
            if(piezoelectric!=null)
            {
                RequireFamily(AssemblyAnalogFamily.PiezoelectricTransducer);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.PiezoelectricModel.Pins);
            }
            if(electrochemicalCell!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ElectrochemicalCell);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ElectrochemicalCellModel.Pins);
            }
            if(photovoltaic!=null)
            {
                RequireFamily(AssemblyAnalogFamily.PhotovoltaicJunction);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.PhotovoltaicModel.Pins);
            }
            if(shuntReference!=null)
            {
                RequireFamily(AssemblyAnalogFamily.AvalancheShuntReference);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ShuntReferenceModel.Pins);
            }
            if(movingCoil!=null)
            {
                RequireFamily(AssemblyAnalogFamily.MovingCoilTransducer);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.MovingCoilModel.Pins);
            }
            if(thermoelectric!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ThermoelectricModule);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ThermoelectricModel.Pins);
            }
            if(weightedDac!=null)
            {
                RequireFamily(AssemblyAnalogFamily.WeightedResistorDac);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.WeightedDacModel.Pins);
            }
            if(trackHold!=null)
            {
                RequireFamily(AssemblyAnalogFamily.TrackAndHold);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.TrackHoldModel.Pins);
            }
            if(multiplexer!=null)
            {
                RequireFamily(AssemblyAnalogFamily.AnalogMultiplexer);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.AnalogMultiplexerModel.Pins);
            }
            if(opticalCoupler!=null)
            {
                RequireFamily(AssemblyAnalogFamily.OpticalCoupler);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.OpticalCouplerModel.Pins);
            }
            if(differentialLink!=null)
            {
                RequireFamily(AssemblyAnalogFamily.DifferentialTransceiver);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.DifferentialLinkModel.Pins);
            }
            if(chargePump!=null)
            {
                RequireFamily(AssemblyAnalogFamily.AutonomousChargePump);
                package.RequirePins(Enf.OcsFFT.Core.Lab.IntegratedCircuits.ChargePumpModel.Pins);
            }
            if(motor!=null)
            {
                RequireFamily(AssemblyAnalogFamily.BrushMotor);
                motor.RequireEnvelope(package);
            }
            if(generalIc!=null)
            {
                RequireFamily(AssemblyAnalogFamily.GeneralPurposeIc);
                package.RequirePins(generalIc.Pins);
            }
            if(linearPass!=null)
            {
                RequireFamily(AssemblyAnalogFamily.LinearPassRegulator);
                package.RequirePins(linearPass.Pins);
            }
            if(instrumentation!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier);
                package.RequirePins(ThreeStageInstrumentationModel.Pins);
            }
            if(digitalPot!=null)
            {
                RequireFamily(AssemblyAnalogFamily.DigitalPotentiometer);
                package.RequirePins(new[] {"A","W","B","VDD","VSS","CS","SCLK","SDI"});
            }
            if(semiconductor!=null)
            {
                var m=semiconductor.Model;
                var expected=m.Family==DeviceFamily.Igbt?AssemblyAnalogFamily.Igbt:m.Family==DeviceFamily.Bipolar?
                    (m.Polarity==DevicePolarity.N?AssemblyAnalogFamily.Npn:AssemblyAnalogFamily.Pnp):
                    (m.Polarity==DevicePolarity.N?AssemblyAnalogFamily.NMos:AssemblyAnalogFamily.PMos);
                RequireFamily(expected);
                package.RequirePins(m.TerminalNames);
                RequireDeviceGeometry(semiconductor,package);
            }
            if(contactSwitch!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ContactSwitch);
                package.RequirePins(contactSwitch.Assembly.Electrical.TerminalIds);
                RequireSwitchGeometry(contactSwitch,package);
            }
            if(transformer!=null)
            {
                RequireFamily(AssemblyAnalogFamily.Transformer);
                package.RequirePins(WindingPins(transformer.WindingCount));
                RequireDimension(package.Length,transformer.Value("bodyLength"));
                RequireDimension(package.Width,transformer.Value("bodyWidth"));
                RequireDimension(package.Height,transformer.Value("bodyHeight"));
                for(int i=0;i<package.Pins.Count;i++)
                {
                    var p=package.Pins.Single(p=>p.Id==WindingPins(transformer.WindingCount)[i]);
                    double x=((double)i/(package.Pins.Count-1)-.5)*package.Length*.8;
                    RequireDimension(p.Radius,transformer.Value("leadDiameter")*.5);
                    RequirePoint(p.Anchor,new IsolatedPackagePoint(x,0,-package.Height*.5));
                    RequirePoint(p.End,new IsolatedPackagePoint(x,0,-package.Height*.5-.006));
                }
            }
            if(potentiometer!=null)
            {
                RequireFamily(AssemblyAnalogFamily.ManualPotentiometer);
                if(potentiometerBody==null) throw new ArgumentException("Manual potentiometer requires a separately retained body/actuator construction.");
                package.RequirePins(new[] {"A","W","B"});
                RequireDimension(package.Length,potentiometerBody.Length);
                RequireDimension(package.Width,potentiometerBody.Width);
                RequireDimension(package.Height,potentiometerBody.Height+potentiometerBody.ActuatorHeight);
            }
            else if(potentiometerBody!=null) throw new ArgumentException("Orphan potentiometer body refused.");
            if(lamp!=null)
            {
                RequireFamily(AssemblyAnalogFamily.IncandescentLamp);
                if(lampBody==null) throw new ArgumentException("Lamp requires independent retained envelope and filament-display geometry.");
                package.RequirePins(new[] {"P","N"});
                RequireDimension(package.Length,2*lampBody.BulbRadius);
                RequireDimension(package.Width,2*lampBody.BulbRadius);
                RequireDimension(package.Height,lampBody.BulbHeight+lampBody.BaseHeight*2.4);
            }
            else if(lampBody!=null) throw new ArgumentException("Orphan lamp body refused.");
            if(amplifier!=null)
            {
                RequireFamily(AssemblyAnalogFamily.OperationalAmplifier);
                package.RequirePins(new[] {"IN+","IN-","OUT","V+","V-"});
            }
            AssemblyAnalogGeometry.RequireCanonicalAttachment(this);
        }
        private void RequireFamily(AssemblyAnalogFamily family)
        {
            if(Family!=family) throw new ArgumentException("Family label cannot substitute another constitutive law.");
        }
        private static void RequireDimension(double a,double b)
        {
            if(Math.Abs(a-b)>1e-12) throw new ArgumentException("Retained physical envelope and rendered construction differ.");
        }
        private static void RequirePoint(IsolatedPackagePoint a,IsolatedPackagePoint b)
        {
            RequireDimension(a.X,b.X);
            RequireDimension(a.Y,b.Y);
            RequireDimension(a.Z,b.Z);
        }
        private static void RequireDeviceGeometry(DeviceExperiment device,AssemblyAnalogEnvelope package)
        {
            var body=device.Package;
            if(package.BodyMaterial!=body.Material.ToString()) throw new ArgumentException("Semiconductor rendered body material differs from retained physical evidence.");
            RequireDimension(body.WidthMetres,package.Length);
            RequireDimension(body.DepthMetres,package.Width);
            RequireDimension(body.HeightMetres,package.Height);
            foreach(var pin in body.Pins)
            {
                var mapped=package.Pins.Single(p=>p.Id==device.Model.TerminalNames[pin.TerminalIndex]);
                RequireDimension(mapped.Radius,pin.WidthMetres*.5);
                RequirePoint(mapped.Anchor,new IsolatedPackagePoint(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z));
                RequirePoint(mapped.End,new IsolatedPackagePoint(pin.End.X,pin.End.Y,pin.End.Z));
            }
        }
        private static void RequireSwitchGeometry(SwitchExperimentDocument document,AssemblyAnalogEnvelope package)
        {
            var body=document.Assembly.Physical;
            if(package.BodyMaterial!=body.BodyMaterial.ToString()) throw new ArgumentException("Switch rendered body material differs from retained physical evidence.");
            RequireDimension(body.Length,package.Length);
            RequireDimension(body.Width,package.Width);
            RequireDimension(body.Height,package.Height);
            foreach(var pin in body.Pins)
            {
                var mapped=package.Pins.Single(p=>p.Id==pin.Id);
                RequireDimension(mapped.Radius,pin.Diameter*.5);
                RequirePoint(mapped.Anchor,new IsolatedPackagePoint(pin.BodyAnchor.X,pin.BodyAnchor.Y,pin.BodyAnchor.Z));
                RequirePoint(mapped.End,new IsolatedPackagePoint(pin.TerminalEnd.X,pin.TerminalEnd.Y,pin.TerminalEnd.Z));
            }
        }
        public static string[] WindingPins(int count)
        {
            if(count<2||count>3) throw new ArgumentException("Only explicitly supported two/three winding transformer constructions accepted.");
            return Enumerable.Range(1,count).SelectMany(i=>new[] {"W"+i+"D","W"+i+"E"}).ToArray();
        }
        public static AssemblyAnalogConstruction FromDevice(DeviceExperiment device)
        {
            var p=device.Package;
            var pins=p.Pins.Select(pin=>new AssemblyAnalogPin(device.Model.TerminalNames[pin.TerminalIndex],
                new IsolatedPackagePoint(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),new IsolatedPackagePoint(pin.End.X,pin.End.Y,pin.End.Z),pin.WidthMetres*.5));
            var package=new AssemblyAnalogEnvelope(p.Id,p.WidthMetres,p.DepthMetres,p.HeightMetres,p.Material.ToString(),"Assumed plated metal leads",p.Provenance,pins);
            var m=device.Model;
            var family=m.Family==DeviceFamily.Igbt?AssemblyAnalogFamily.Igbt:m.Family==DeviceFamily.Bipolar?
                (m.Polarity==DevicePolarity.N?AssemblyAnalogFamily.Npn:AssemblyAnalogFamily.Pnp):
                (m.Polarity==DevicePolarity.N?AssemblyAnalogFamily.NMos:AssemblyAnalogFamily.PMos);
            return new AssemblyAnalogConstruction(family,package,semiconductor:device);
        }
        public static AssemblyAnalogConstruction FromSwitch(SwitchExperimentDocument document)
        {
            var p=document.Assembly.Physical;
            var pins=p.Pins.Select(pin=>new AssemblyAnalogPin(pin.Id,new IsolatedPackagePoint(pin.BodyAnchor.X,pin.BodyAnchor.Y,pin.BodyAnchor.Z),
                new IsolatedPackagePoint(pin.TerminalEnd.X,pin.TerminalEnd.Y,pin.TerminalEnd.Z),pin.Diameter*.5));
            var package=new AssemblyAnalogEnvelope(p.Id,p.Length,p.Width,p.Height,p.BodyMaterial.ToString(),"Assumed plated contact alloy",p.Provenance,pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.ContactSwitch,package,contactSwitch:document);
        }
        public static AssemblyAnalogConstruction FromTransformer(TransformerConstruction construction)
        {
            double l=construction.Value("bodyLength"),w=construction.Value("bodyWidth"),h=construction.Value("bodyHeight");
            var names=WindingPins(construction.WindingCount);
            var pins=new List<AssemblyAnalogPin>();
            for(int i=0;i<names.Length;i++)
            {
                double x=((double)i/(names.Length-1)-.5)*l*.8;
                pins.Add(new AssemblyAnalogPin(names[i],new IsolatedPackagePoint(x,0,-h*.5),new IsolatedPackagePoint(x,0,-h*.5-.006),construction.Value("leadDiameter")*.5));
            }
            var p=new AssemblyAnalogEnvelope("transformer-explicit-body",l,w,h,"Explicit core/bobbin/copper construction","Assumed copper-alloy terminals",construction.Parameter("bodyLength").Provenance,pins);
            return new AssemblyAnalogConstruction(AssemblyAnalogFamily.Transformer,p,transformer:construction);
        }
        public static AssemblyAnalogConstruction Educational(AssemblyAnalogFamily family)
        {
            if(family==AssemblyAnalogFamily.ElectrostaticTransducer) return Enf.OcsFFT.Core.Lab.Analysis.ElectrostaticRecipes.Construction();
            if(family==AssemblyAnalogFamily.PiezoelectricTransducer) return Enf.OcsFFT.Core.Lab.Analysis.PiezoelectricRecipes.Construction();
            if(family==AssemblyAnalogFamily.ElectrochemicalCell) return Enf.OcsFFT.Core.Lab.Analysis.ElectrochemicalCellRecipes.Construction();
            if(family==AssemblyAnalogFamily.PhotovoltaicJunction) return Enf.OcsFFT.Core.Lab.Analysis.PhotovoltaicRecipes.Construction();
            if(family==AssemblyAnalogFamily.AvalancheShuntReference) return Enf.OcsFFT.Core.Lab.Analysis.ShuntReferenceRecipes.Construction();
            if(family==AssemblyAnalogFamily.MovingCoilTransducer) return Enf.OcsFFT.Core.Lab.Analysis.MovingCoilRecipes.Construction();
            if(family==AssemblyAnalogFamily.ThermoelectricModule) return Enf.OcsFFT.Core.Lab.Analysis.ThermoelectricRecipes.Construction();
            if(family==AssemblyAnalogFamily.WeightedResistorDac) return Enf.OcsFFT.Core.Lab.Analysis.WeightedDacRecipes.Construction();
            if(family==AssemblyAnalogFamily.TrackAndHold) return Enf.OcsFFT.Core.Lab.Analysis.TrackHoldRecipes.Construction();
            if(family==AssemblyAnalogFamily.AnalogMultiplexer) return Enf.OcsFFT.Core.Lab.Analysis.MuxRecipes.Construction();
            if(family==AssemblyAnalogFamily.OpticalCoupler) return Enf.OcsFFT.Core.Lab.Analysis.OpticalCouplerRecipes.Construction();
            if(family==AssemblyAnalogFamily.DifferentialTransceiver) return Enf.OcsFFT.Core.Lab.Analysis.DifferentialBusRecipes.Construction();
            if(family==AssemblyAnalogFamily.AutonomousChargePump) return Enf.OcsFFT.Core.Lab.Analysis.ChargePumpRecipes.Construction();
            if(family==AssemblyAnalogFamily.BrushMotor) return BrushMotorConstruction.Educational().Analog();
            if(family==AssemblyAnalogFamily.GeneralPurposeIc) return Enf.OcsFFT.Core.Lab.Analysis.GeneralIcRecipes.Construction(Enf.OcsFFT.Core.Lab.IntegratedCircuits.GeneralIcFunction.TimerLatch);
            if(family==AssemblyAnalogFamily.LinearPassRegulator) return Enf.OcsFFT.Core.Lab.Analysis.LinearPassRecipes.Construction(Enf.OcsFFT.Core.Lab.IntegratedCircuits.LinearPassPolarity.Positive,true);
            var evidence=new Provenance(SourceKind.UserDefined,"Explicit educational analog assembly body and model assumptions; not manufacturer CAD, ordering code or calibrated limits");
            if(family<=AssemblyAnalogFamily.Igbt)
            {
                var f=family==AssemblyAnalogFamily.Igbt?DeviceFamily.Igbt:family==AssemblyAnalogFamily.Npn||family==AssemblyAnalogFamily.Pnp?DeviceFamily.Bipolar:DeviceFamily.Mosfet;
                var polarity=family==AssemblyAnalogFamily.Pnp||family==AssemblyAnalogFamily.PMos?DevicePolarity.P:DevicePolarity.N;
                var model=EducationalDevices.Create(f,polarity);
                return FromDevice(new DeviceExperiment(model,DevicePhysicalPackage.Educational(f==DeviceFamily.Bipolar?DeviceBodyStyle.RoundedThroughHole:DeviceBodyStyle.PowerTab),DeviceFixtureSettings.Educational(f)));
            }
            if(family==AssemblyAnalogFamily.Transformer) return FromTransformer(TransformerPresets.Create("transformer.power.educational"));
            if(family==AssemblyAnalogFamily.ContactSwitch)
            {
                var assembly=SwitchEducationalFactory.Create(SwitchPackageStyle.Toggle);
                var plan=new SwitchActuationPlan(assembly.Electrical,assembly.Bounce,SwitchEducationalFactory.ExampleCommands(assembly.Electrical));
                return FromSwitch(new SwitchExperimentDocument(assembly,plan,new SwitchExperimentSettings(SwitchExperimentLoad.ResistorCapacitor,5,1,1000,1e-6,1e8,25,.0001,.3,Enf.OcsFFT.Core.Lab.Solver.IntegrationMethod.BackwardEuler)));
            }
            if(family==AssemblyAnalogFamily.ManualPotentiometer)
            {
                var body=PotentiometerPackage.ForDefinition("potentiometer.rotary.educational");
                var p=AssemblyAnalogGeometry.ManualPotentiometer(body);
                return new AssemblyAnalogConstruction(family,p,potentiometer:PotentiometerModel.Educational("potentiometer.rotary.educational"),potentiometerBody:body);
            }
            if(family==AssemblyAnalogFamily.IncandescentLamp)
            {
                var body=LampPackage.Educational();
                var p=AssemblyAnalogGeometry.Lamp(body);
                return new AssemblyAnalogConstruction(family,p,lamp:IncandescentLampModel.Educational(),lampBody:body);
            }
            if(family==AssemblyAnalogFamily.DigitalPotentiometer)
            {
                var p=AssemblyAnalogEnvelope.Inline("digital-pot-ic-body",.01,.006,.003,new[] {"A","W","B","VDD","VSS","CS","SCLK","SDI"},evidence);
                return new AssemblyAnalogConstruction(family,p,digitalPot:DigitalPotentiometerSpecification.Educational());
            }
            if(family==AssemblyAnalogFamily.ThreeStageInstrumentationAmplifier)
                return new AssemblyAnalogConstruction(family,ThreeStageInstrumentationModel.EducationalPackage(),instrumentation:ThreeStageInstrumentationModel.Educational());
            if(family==AssemblyAnalogFamily.OperationalAmplifier)
            {
                var p=AssemblyAnalogEnvelope.Inline("opamp-body",.012,.008,.004,new[] {"IN+","IN-","OUT","V+","V-"},evidence);
                return new AssemblyAnalogConstruction(family,p,amplifier:OperationalAmplifierModel.Educational());
            }
            throw new ArgumentException("Unsupported analog construction.");
        }
    }
}
