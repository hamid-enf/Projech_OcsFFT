using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum InfrastructureJunctionDynamicsKind
    {
        ReverseDepletion,
        QuasistaticDiffusion,
        IndependentPinPopulation
    }
    public sealed class InfrastructureJunctionDynamics
    {
        public InfrastructureJunctionDynamicsKind Kind { get; }
        public IReadOnlyList<RetainedPhysicalScalar> Parameters { get; }
        [JsonIgnore] public JunctionDepletionModel Depletion { get; }
        [JsonIgnore] public JunctionDiffusionModel Diffusion { get; }
        [JsonIgnore] public PinCarrierModel Pin { get; }
        [JsonIgnore] public double MinimumVoltage => Depletion?.MinimumVoltage.Typ??Diffusion?.MinimumVoltage.Typ??Pin.MinimumVoltage.Typ;
        [JsonIgnore] public double MaximumVoltage => Depletion!=null?0:Diffusion?.MaximumVoltage.Typ??Pin.MaximumVoltage.Typ;
        [JsonIgnore] public double MaximumHertz => Depletion?.MaximumFrequency.Typ??Diffusion?.MaximumFrequency.Typ??Pin.MaximumFrequency.Typ;
        [JsonConstructor]
        public InfrastructureJunctionDynamics(InfrastructureJunctionDynamicsKind kind,IReadOnlyList<RetainedPhysicalScalar> parameters)
        {
            if(!Enum.IsDefined(kind)||parameters==null||parameters.Count>32||parameters.Any(p=>p==null))
                throw new ArgumentException("Complete bounded independently attributed junction dynamics required.");
            var map=new Dictionary<string,RetainedPhysicalScalar>(StringComparer.Ordinal);
            foreach(var parameter in parameters)
                if(!map.TryAdd(parameter.Name,parameter)) throw new ArgumentException("Duplicate original junction dynamic coefficient.");
            ParameterSpec P(string name,string unit)
            {
                if(!map.TryGetValue(name,out var p)) throw new ArgumentException("Missing actual dynamic junction coefficient: "+name);
                return p.RequireExact(unit);
            }
            Kind=kind;
            switch(kind)
            {
                case InfrastructureJunctionDynamicsKind.ReverseDepletion:
                    if(map.Count!=5) throw new ArgumentException("Exact five-coefficient reverse depletion inventory required.");
                    Depletion=new JunctionDepletionModel(P("Cj0","F"),P("Vj","V"),P("M","1"),P("VreverseMin","V"),P("FchargeMax","Hz"));
                    break;
                case InfrastructureJunctionDynamicsKind.QuasistaticDiffusion:
                    if(map.Count!=5) throw new ArgumentException("Exact five-coefficient diffusion inventory required.");
                    Diffusion=new JunctionDiffusionModel(P("TT","s"),P("Cbase","F"),P("VdiffMin","V"),P("VdiffMax","V"),P("FdiffMax","Hz"));
                    break;
                case InfrastructureJunctionDynamicsKind.IndependentPinPopulation:
                    if(map.Count!=14) throw new ArgumentException("Exact fourteen-coefficient independent PIN population inventory required.");
                    Pin=PinCarrierModel.FromParameters(parameters.Select(p=>p.RequireExact(p.Unit)));
                    break;
                default:
                    throw new ArgumentException("Unknown actual junction dynamic law.");
            }
            Parameters=Array.AsReadOnly(parameters.ToArray());
            CheckFrequency(0);
        }
        public static InfrastructureJunctionDynamics From(JunctionExtension extension)
        {
            if(extension==null) return null;
            if(extension.Depletion!=null)
                return Freeze(InfrastructureJunctionDynamicsKind.ReverseDepletion,extension.Depletion.Parameters);
            if(extension.Diffusion!=null)
                return Freeze(InfrastructureJunctionDynamicsKind.QuasistaticDiffusion,extension.Diffusion.Parameters);
            if(extension.Pin!=null)
                return Freeze(InfrastructureJunctionDynamicsKind.IndependentPinPopulation,extension.Pin.Parameters);
            return null;
        }
        private static InfrastructureJunctionDynamics Freeze(InfrastructureJunctionDynamicsKind kind,IEnumerable<ParameterSpec> values)
        {
            return new InfrastructureJunctionDynamics(kind,values.Select(RetainedPhysicalScalar.Exact).ToArray());
        }
        public void CheckFrequency(double hertz)
        {
            if(!double.IsFinite(hertz)||hertz<0) throw new ArgumentException("Finite nonnegative junction frequency required.");
            Depletion?.CheckFrequency(hertz);
            Diffusion?.CheckFrequency(hertz);
            Pin?.CheckFrequency(hertz);
        }
        public string Describe()
        {
            if(Depletion!=null) return Depletion.Describe();
            if(Diffusion!=null) return Diffusion.Describe();
            return "Independent lumped PIN mobile-charge population: electrical transport and recombination determine dQ/dt in the actual wired network. Nonnegative accepted population and explicit field/voltage/charge/frequency domains remain enforced. No prescribed reverse-recovery waveform, transit-time-to-trr substitution, spatial transport or manufacturer qualification is asserted.";
        }
    }
    public sealed class InfrastructureOpticalLine
    {
        public RetainedPhysicalScalar Wavelength { get; }
        public RetainedPhysicalScalar Irradiance { get; }
        public RetainedPhysicalScalar QuantumEfficiency { get; }
        public RetainedPhysicalScalar Transmission { get; }
        [JsonConstructor]
        public InfrastructureOpticalLine(RetainedPhysicalScalar wavelength,RetainedPhysicalScalar irradiance,RetainedPhysicalScalar quantumEfficiency,RetainedPhysicalScalar transmission)
        {
            var line=new PhotodiodeSpectralLine(wavelength?.RequireExact("m"),irradiance?.RequireExact("W/m2"),quantumEfficiency?.RequireExact("1"),transmission?.RequireExact("1"));
            Wavelength=wavelength;
            Irradiance=irradiance;
            QuantumEfficiency=quantumEfficiency;
            Transmission=transmission;
        }
        public PhotodiodeSpectralLine Restore()
        {
            return new PhotodiodeSpectralLine(Wavelength.RequireExact("m"),Irradiance.RequireExact("W/m2"),QuantumEfficiency.RequireExact("1"),Transmission.RequireExact("1"));
        }
        public IEnumerable<RetainedPhysicalScalar> Coefficients()
        {
            yield return Wavelength;
            yield return Irradiance;
            yield return QuantumEfficiency;
            yield return Transmission;
        }
    }
    public sealed class InfrastructureJunctionOptics
    {
        public IReadOnlyList<RetainedPhysicalScalar> Geometry { get; }
        public IReadOnlyList<InfrastructureOpticalLine> Lines { get; }
        [JsonIgnore] public PhotodiodeIlluminationModel Model { get; }
        [JsonConstructor]
        public InfrastructureJunctionOptics(IReadOnlyList<RetainedPhysicalScalar> geometry,IReadOnlyList<InfrastructureOpticalLine> lines)
        {
            if(geometry==null||geometry.Count!=5||geometry.Any(p=>p==null)||geometry.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=5)
                throw new ArgumentException("Complete original optical aperture/angle/collection-domain inventory required.");
            if(lines==null||lines.Count<1||lines.Count>PhotodiodeIlluminationModel.MaximumLines||lines.Any(l=>l==null))
                throw new ArgumentException("Complete bounded stationary spectral-line inventory required.");
            ParameterSpec P(string name,string unit) => (geometry.SingleOrDefault(p=>p.Name==name)??throw new ArgumentException("Missing optical input: "+name)).RequireExact(unit);
            Model=new PhotodiodeIlluminationModel(P("activeArea","m2"),P("incidenceAngle","rad"),P("azimuthAngle","rad"),P("maximumPhotocurrent","A"),P("maximumFrequency","Hz"),lines.Select(l=>l.Restore()));
            Geometry=Array.AsReadOnly(geometry.ToArray());
            Lines=Array.AsReadOnly(lines.ToArray());
        }
        public static InfrastructureJunctionOptics From(PhotodiodeIlluminationModel model)
        {
            if(model==null) return null;
            return new InfrastructureJunctionOptics(model.GeometryParameters.Select(RetainedPhysicalScalar.Exact).ToArray(),model.Lines.Select(line=>new InfrastructureOpticalLine(
                RetainedPhysicalScalar.Exact(line.Wavelength),RetainedPhysicalScalar.Exact(line.Irradiance),RetainedPhysicalScalar.Exact(line.QuantumEfficiency),RetainedPhysicalScalar.Exact(line.Transmission))).ToArray());
        }
        public IEnumerable<RetainedPhysicalScalar> Coefficients()
        {
            foreach(var p in Geometry) yield return p;
            foreach(var line in Lines)
                foreach(var p in line.Coefficients()) yield return p;
        }
    }
}
