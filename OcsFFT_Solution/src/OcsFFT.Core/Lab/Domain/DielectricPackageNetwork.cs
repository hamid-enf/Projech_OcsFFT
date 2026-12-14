using System;
using System.Collections.Generic;
using System.Linq;
using static Enf.OcsFFT.Core.Lab.Domain.InstrumentedInputs;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class DielectricElectrodeGeometry
    {
        public IsolatedPackagePoint PositiveCentre { get; }
        public IsolatedPackagePoint NegativeCentre { get; }
        public double Width { get; }
        public double Height { get; }
        public string Material { get; }
        public Provenance Evidence { get; }
        public double Separation => PositiveCentre.Distance(NegativeCentre);
        public DielectricElectrodeGeometry(IsolatedPackagePoint positive,IsolatedPackagePoint negative,double width,double height,string material,Provenance evidence)
        {
            Range(positive.Distance(negative),1e-6,.2,"Independent electrode separation");
            Range(width,1e-6,.1,"Independent electrode width");
            Range(height,1e-6,.1,"Independent electrode height");
            if(string.IsNullOrWhiteSpace(material)||material.Length>300||string.IsNullOrWhiteSpace(evidence?.Reference)) throw new ArgumentException("Independently attributed dielectric/electrode material required.");
            if(!Enum.IsDefined(evidence.Source)||evidence.Reference.Length>3000||evidence.PageOrFigure.Length>500||evidence.Revision.Length>500
                ||evidence.UncertaintyPct.HasValue&&(!double.IsFinite(evidence.UncertaintyPct.Value)||evidence.UncertaintyPct.Value<0))
                throw new ArgumentException("Bounded original geometry attribution and finite nonnegative stated uncertainty required when present.");
            PositiveCentre=positive;
            NegativeCentre=negative;
            Width=width;
            Height=height;
            Material=material;
            Evidence=evidence;
        }
        public IReadOnlyList<IsolatedPackagePoint> Corners(bool positive)
        {
            var centre=positive?PositiveCentre:NegativeCentre;
            double nx=(PositiveCentre.X-NegativeCentre.X)/Separation,ny=(PositiveCentre.Y-NegativeCentre.Y)/Separation,nz=(PositiveCentre.Z-NegativeCentre.Z)/Separation;
            double ax=Math.Abs(nz)<.9?0:1,ay=0,az=Math.Abs(nz)<.9?1:0;
            double ux=ny*az-nz*ay,uy=nz*ax-nx*az,uz=nx*ay-ny*ax;
            double length=Math.Sqrt(ux*ux+uy*uy+uz*uz);
            ux/=length;
            uy/=length;
            uz/=length;
            double vx=ny*uz-nz*uy,vy=nz*ux-nx*uz,vz=nx*uy-ny*ux;
            var result=new List<IsolatedPackagePoint>();
            foreach(var sign in new[] {(-1,-1),(1,-1),(1,1),(-1,1)})
                result.Add(new IsolatedPackagePoint(centre.X+sign.Item1*Width*.5*ux+sign.Item2*Height*.5*vx,centre.Y+sign.Item1*Width*.5*uy+sign.Item2*Height*.5*vy,centre.Z+sign.Item1*Width*.5*uz+sign.Item2*Height*.5*vz));
            return result.AsReadOnly();
        }
        public void RequireFits(IsolatedFamilyPackage package)
        {
            foreach(var corner in Corners(true).Concat(Corners(false)))
                if(Math.Abs(corner.X)>package.Length*.5||Math.Abs(corner.Y)>package.Width*.5||Math.Abs(corner.Z)>package.Height*.5)
                    throw new ArgumentException("Independently declared dielectric electrode corners must fit the actual retained package.");
        }
    }
    public sealed class DielectricRelaxationPath
    {
        public string Id { get; }
        public string PositivePin { get; }
        public string NegativePin { get; }
        public InstrumentedInputs Inputs { get; }
        public DielectricElectrodeGeometry Geometry { get; }
        private readonly ParameterSpec _leakage;
        public ParameterSpec LeakageResistance => _leakage==null?null:Copy(_leakage);
        public bool HasRetainedConductiveLeakage => _leakage!=null;
        public string PolarizationKey => "dielectric."+Id+".polarization";
        public string TemperatureKey => "dielectric."+Id+".temperature";
        public static IReadOnlyList<InstrumentedRule> Rules { get; }=Array.AsReadOnly(new[] {
            Rule("fastCapacitance","F",0,.001,1e-12,"Independently declared instantaneous terminal capacitance; never inferred from electrode dimensions"),
            Rule("relaxationCapacitance","F",1e-18,.01,3e-12,"Independent absorption/relaxation field capacitance"),
            Rule("relaxationResistance","ohm",.001,1e18,1e7,"Independent finite series polarization relaxation resistance at reference temperature"),
            Rule("relaxationTemperatureSlope","1/K",-.1,.1,0,"Exponential temperature slope of the relaxation resistance"),
            Rule("leakageTemperatureSlope","1/K",-.1,.1,0,"Exponential temperature slope of independently retained leakage resistance, if present"),
            Rule("referenceKelvin","K",1,2000,298.15,"Reference temperature for independent electrical resistor coefficients"),
            Rule("minimumKelvin","K",1,1999,200,"Explicit dielectric thermal support lower boundary, not a material phase claim"),
            Rule("maximumKelvin","K",2,2000,500,"Explicit dielectric thermal support upper boundary, not a safety rating"),
            Rule("initialKelvin","K",1,2000,298.15,"Explicit initial independently solved dielectric temperature"),
            Rule("thermalCapacity","J/K",1e-12,1e6,1e-4,"Independent dielectric thermal capacity, not inferred from rendered volume"),
            Rule("ambientConductance","W/K",1e-12,1e6,.001,"Independent heat conductance to actual prescribed ambient boundary"),
            Rule("maximumVolts","V",1e-6,1e5,500,"Absolute terminal AND polarization voltage support; not a breakdown or withstand certificate"),
            Rule("initialPolarizationVolts","V",-1e5,1e5,0,"Explicit independent absorption memory initialization; not the initial terminal voltage"),
            Rule("maximumFrequency","Hz",1e-6,1e12,1e8,"Declared local dielectric characterization ceiling, not manufacturer CMTI")
        });
        public DielectricRelaxationPath(string id,string positivePin,string negativePin,IEnumerable<ParameterSpec> coefficients,ParameterSpec leakageResistance,DielectricElectrodeGeometry geometry)
        {
            PhysicalAssemblyDocument.Identifier(id,"dielectric path");
            if(string.IsNullOrWhiteSpace(positivePin)||string.IsNullOrWhiteSpace(negativePin)||positivePin==negativePin) throw new ArgumentException("Two distinct existing package terminals required for each independent dielectric path.");
            Inputs=new InstrumentedInputs(id,Rules,coefficients);
            foreach(var parameter in Inputs.Export())
            {
                RetainedPhysicalScalar.Exact(parameter);
                if(parameter.Provenance.Reference.Length>3000||parameter.Provenance.PageOrFigure.Length>500||parameter.Provenance.Revision.Length>500)
                    throw new ArgumentException("Bounded original independently attributed dielectric coefficient evidence required.");
            }
            Id=id;
            PositivePin=positivePin;
            NegativePin=negativePin;
            Geometry=geometry??throw new ArgumentNullException(nameof(geometry));
            if(leakageResistance!=null)
            {
                if(leakageResistance.Name!="leakageResistance"||leakageResistance.Unit!="ohm") throw new ArgumentException("Retained optional leakage must preserve its exact independent dimensional identity.");
                RetainedPhysicalScalar.Exact(leakageResistance);
                _leakage=Copy(leakageResistance);
                Range(leakageResistance.Typ,.001,1e18,"Independent retained leakage resistance");
            }
            if(Value("minimumKelvin")>=Value("maximumKelvin")) throw new ArgumentException("Ordered finite dielectric temperature support required.");
            RequireTemperature(Value("initialKelvin"));
            RequireTemperature(Value("referenceKelvin"));
            RequireVoltage(Value("initialPolarizationVolts"));
            foreach(double kelvin in new[] {Value("minimumKelvin"),Value("maximumKelvin")})
            {
                ResistanceAt(Value("relaxationResistance"),Value("relaxationTemperatureSlope"),kelvin);
                if(_leakage!=null) ResistanceAt(_leakage.Typ,Value("leakageTemperatureSlope"),kelvin);
            }
        }
        private static ParameterSpec Copy(ParameterSpec parameter)
        {
            var copy=ParameterSpec.Exact(parameter.Name,parameter.Unit,parameter.Typ,parameter.Provenance);
            if(parameter.Validity!=null) copy.ValidWithin(parameter.Validity.Min,parameter.Validity.Max);
            return copy;
        }
        public double Value(string key) => Inputs[key];
        private double ResistanceAt(double reference,double slope,double kelvin)
        {
            double exponent=slope*(kelvin-Value("referenceKelvin"));
            Range(exponent,-30,30,"Retained dielectric resistance exponent");
            double resistance=reference*Math.Exp(exponent);
            Range(resistance,1e-6,1e24,"Retained finite dielectric resistor support over full temperature domain");
            return resistance;
        }
        public double RelaxationOhms(double kelvin) => ResistanceAt(Value("relaxationResistance"),Value("relaxationTemperatureSlope"),kelvin);
        public double? LeakageOhms(double kelvin) => _leakage==null?null:ResistanceAt(_leakage.Typ,Value("leakageTemperatureSlope"),kelvin);
        public void RequireTemperature(double kelvin) => Range(kelvin,Value("minimumKelvin"),Value("maximumKelvin"),"Explicit dielectric thermal domain");
        public void RequireVoltage(double volts) => Range(volts,-Value("maximumVolts"),Value("maximumVolts"),"Explicit dielectric electrical domain; no breakdown law is guessed");
        public void RequireFrequency(double hertz) => Range(hertz,0,Value("maximumFrequency"),"Explicit dielectric local frequency support");
        public DielectricRelaxationPath With(string key,double value,Provenance evidence)
        {
            if(evidence?.Source!=SourceKind.UserDefined||string.IsNullOrWhiteSpace(evidence.Reference)) throw new ArgumentException("Changed independent dielectric coefficient requires new explicit UserDefined attribution.");
            if(key=="leakageResistance")
            {
                if(_leakage==null) throw new ArgumentException("No retained leakage resistor exists. Add it explicitly rather than treating Unknown as an editable original value.");
                return new DielectricRelaxationPath(Id,PositivePin,NegativePin,Inputs.Export(),ParameterSpec.Exact(key,"ohm",value,evidence),Geometry);
            }
            var rule=Rules.SingleOrDefault(r=>r.Key==key)??throw new ArgumentException("Existing independent dielectric coefficient key required.");
            return new DielectricRelaxationPath(Id,PositivePin,NegativePin,Inputs.Export().Select(p=>p.Name==key?ParameterSpec.Exact(key,rule.Unit,value,evidence):p),LeakageResistance,Geometry);
        }
        public DielectricRelaxationPath WithLeakage(ParameterSpec value) => new DielectricRelaxationPath(Id,PositivePin,NegativePin,Inputs.Export(),value,Geometry);
        public DielectricRelaxationPath WithGeometry(DielectricElectrodeGeometry geometry) => new DielectricRelaxationPath(Id,PositivePin,NegativePin,Inputs.Export(),LeakageResistance,geometry);
    }
    public sealed class DielectricPackageNetwork
    {
        public const string Law="independent-terminal-dielectric-relaxation-electrothermal-v1";
        public string Id { get; }
        public IReadOnlyList<DielectricRelaxationPath> Paths { get; }
        public DielectricPackageNetwork(string id,IEnumerable<DielectricRelaxationPath> paths)
        {
            PhysicalAssemblyDocument.Identifier(id,"dielectric network");
            var list=paths?.ToArray()??throw new ArgumentNullException(nameof(paths));
            if(list.Length<1||list.Length>12||list.Any(p=>p==null)||list.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=list.Length)
                throw new ArgumentException("One to twelve independently attributed uniquely identified dielectric paths required.");
            Id=id;
            Paths=Array.AsReadOnly(list);
        }
        public void RequirePackage(IsolatedFamilyPackage package)
        {
            if(package==null) throw new ArgumentNullException(nameof(package));
            foreach(var path in Paths)
            {
                if(!package.Pins.Any(p=>p.Id==path.PositivePin)||!package.Pins.Any(p=>p.Id==path.NegativePin)) throw new ArgumentException("Each independent dielectric path must bind to actual existing retained package pins.");
                path.Geometry.RequireFits(package);
            }
        }
        public DielectricPackageNetwork Replace(DielectricRelaxationPath replacement)
        {
            if(replacement==null||!Paths.Any(p=>p.Id==replacement.Id)) throw new ArgumentException("Existing stable dielectric path identity required.");
            return new DielectricPackageNetwork(Id,Paths.Select(p=>p.Id==replacement.Id?replacement:p));
        }
        public string Describe()
        {
            return "Independent terminal dielectric network: fast terminal capacitance in parallel with a finite series-R/absorption-C polarization branch and separately optional conductive leakage. Each path has its own explicitly initialized polarization and thermal state. Actual relaxation/leakage heat feeds its retained thermal capacity and prescribed ambient conductance; actual temperature changes each retained resistor exponentially. Electrical values are NOT derived from package/plate geometry. An omitted leakage resistor is Unknown/unmodeled, not certified infinite isolation. No breakdown, avalanche, discharge arc, dielectric aging, dielectric-strength rating, cross-path thermal coupling or manufacturer CMTI is inferred.";
        }
    }
}
